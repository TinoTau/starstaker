using System;
using System.Collections.Generic;
using StarStaker.NetBench;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using Xunit;

namespace StarStaker.Sim.Tests
{
    /// <summary>把一条真实格式的快照读回来，供测试核对内容。读的次序就是 ClientCore.ReadSnapshot 的次序，用的是同一组 Proto 函数。</summary>
    public sealed class Wire
    {
        public SnapshotHeader Header;
        public readonly Dictionary<int, RemoteEntity> Entities = new Dictionary<int, RemoteEntity>();
        public readonly List<WireProjectile> Projectiles = new List<WireProjectile>();
        public readonly List<ClientEvent> Events = new List<ClientEvent>();
        public int Bytes;

        public static Wire Snapshot(Simulation s, int viewer, int viewerFaction, List<MatchEvent> events = null)
        {
            var buf = new byte[Proto.MaxMessage];
            var w = new W(buf);
            Proto.WriteSnapshot(ref w, s, viewer, viewerFaction, events);
            var r = new R(buf, 0, w.N);
            Assert.Equal(Proto.SSnapshot, r.U8());
            var o = new Wire { Bytes = w.N };
            o.Header = Proto.ReadSnapshotHeader(ref r);
            for (int kind = 0; kind < Proto.KindCount; kind++)
            {
                int n = r.U16();
                for (int k = 0; k < n; k++) { int id; var e = Proto.ReadEntity(ref r, s.Rules.ArenaSize, (EntityKind)kind, out id); o.Entities.Add(id, e); }
            }
            int pn = r.U16();
            for (int k = 0; k < pn; k++) o.Projectiles.Add(Proto.ReadProjectile(ref r, s.Rules.ArenaSize));
            int en = r.U16();
            for (int k = 0; k < en; k++) o.Events.Add(Proto.ReadEvent(ref r, s.Rules.ArenaSize));
            // 协议 38：开了局内成长、又不是 PvE 对局的快照，事件后面跟一个“带不带成长段”的字节和成长段
            if (!s.Rules.Pve.Active && s.GrowthOn && r.U8() != 0) { var g = new GrowthView(); Proto.ReadGrowth(ref r, s.Rules.ArenaSize, ref g); }
            r.Done(); // 读完正好是写出的长度
            return o;
        }
    }

    /// <summary>线上格式（协议 17 起）：容量不再按 16 名玩家，快照里有机器人与怪物，768 米的场地上位置仍然准确，握手与读包出错时说清原因。</summary>
    public class WireTests
    {
        sealed class Pipe : IOutbox
        {
            public ClientCore Core = new ClientCore(); public double Now;
            public void Send(byte[] data, int len) { Core.OnMessage(data, len, Now); }
        }

        sealed class Capture : IOutbox
        {
            public readonly List<byte[]> Messages = new List<byte[]>();
            public void Send(byte[] data, int len) { var c = new byte[len]; Buffer.BlockCopy(data, 0, c, 0, len); Messages.Add(c); }
        }

        /// <summary>400 台机器人加 60 只怪物的产区，席位开局为空：一共 468 个实体。</summary>
        static MatchRuleSet BigZone()
        {
            var r = MatchRuleSet.ZoneDouble();
            r.DynamicJoin = true;
            return r;
        }

        static float PosStep(MatchRuleSet r) { return r.ArenaSize / 65535f + 1e-3f; }

        static void AssertRowMatches(Simulation s, int id, RemoteEntity e)
        {
            string what = "entity " + id;
            Assert.True(e.Present && e.Alive && !e.Hidden, what);
            Assert.Equal(s.E[id].Kind, e.Kind);
            Assert.Equal((int)s.E[id].Unit, e.Unit);
            Assert.Equal((int)s.E[id].Faction, e.Faction);
            Assert.True(Math.Abs(s.E[id].M.Pos.X - e.Pos.X) <= PosStep(s.Rules), what + " x " + s.E[id].M.Pos.X + " vs " + e.Pos.X);
            Assert.True(Math.Abs(s.E[id].M.Pos.Z - e.Pos.Z) <= PosStep(s.Rules), what + " z " + s.E[id].M.Pos.Z + " vs " + e.Pos.Z);
            Assert.True(Math.Abs(s.E[id].M.Y - e.Y) <= 0.011f, what + " height");
            float df = (s.E[id].M.Facing - e.Facing) % 6.28318548f; if (df < -3.14159274f) df += 6.28318548f; else if (df > 3.14159274f) df -= 6.28318548f;
            Assert.True(Math.Abs(df) <= 6.28318548f / 256f + 1e-3f, what + " facing " + s.E[id].M.Facing + " vs " + e.Facing);
            Assert.True(Math.Abs(s.E[id].Shield / s.Rules.Units[s.E[id].Unit].MaxShield - e.Shield01) <= 1f / 255f + 1e-3f, what + " shield");
            Assert.Equal(s.E[id].M.StaggerLeft > 0, e.Staggered);
        }

        [Fact]
        public void EventCountersAreSizedFromTheEventEnum() // M-08
        {
            int types = Enum.GetValues(typeof(MatchEventType)).Length;
            Assert.Equal(types, new EventLog().CountByType.Length);
            Assert.Equal(types, new ArenaHost(MatchRuleSet.PublicArena(), 0).EventCounts.Length);
        }

        [Fact]
        public void SnapshotCarriesEveryEntityOfABigMatchWithIdsAbove255()
        {
            var host = new ArenaHost(BigZone(), 0);
            var seats = NetHarness.SeatEveryone(host, 0);
            var s = host.Sim;
            Assert.Equal(468, s.Count);
            double dt = 1000.0 / s.Rules.TickHz; int tick = 0;
            for (int k = 0; k < 30 * 20; k++) host.Tick(++tick * dt); // 20 秒：运兵舱全部落地，双方在中间交战

            // 观战者看全场。机器人与怪物轮流写：连续 SnapshotFarEvery 次快照里，一直活着的每一个都至少出现一次，内容与模拟一致
            var seen = new HashSet<int>(); var aliveThroughout = new HashSet<int>();
            for (int i = 0; i < s.Count; i++) if (s.E[i].Kind != EntityKind.Player && s.E[i].Alive && s.E[i].Deployed) aliveThroughout.Add(i);
            int most = 0;
            for (int k = 0; k < s.Rules.SnapshotFarEvery; k++)
            {
                host.Tick(++tick * dt);
                var snap = Wire.Snapshot(s, -1, -1);
                most = Math.Max(most, snap.Bytes);
                foreach (var kv in snap.Entities)
                {
                    if (s.E[kv.Key].Kind == EntityKind.Player) { Assert.Equal(EntityKind.Player, kv.Value.Kind); continue; }
                    AssertRowMatches(s, kv.Key, kv.Value);
                    seen.Add(kv.Key);
                }
                // 玩家每次都在（计分牌）
                for (int q = 0; q < s.SlotEntity.Length; q++) Assert.True(snap.Entities.ContainsKey(s.SlotEntity[q]), "player " + s.SlotEntity[q] + " missing");
                aliveThroughout.RemoveWhere(i => !s.E[i].Alive);
            }
            Assert.True(aliveThroughout.Count > 255, "only " + aliveThroughout.Count + " non-player entities stayed alive");
            foreach (int i in aliveThroughout) Assert.True(seen.Contains(i), "entity " + i + " never appeared in " + s.Rules.SnapshotFarEvery + " snapshots");
            int above255 = 0, robots = 0, monsters = 0;
            foreach (int i in seen) { if (i > 255) above255++; if (s.E[i].Kind == EntityKind.Robot) robots++; else monsters++; }
            Assert.True(above255 > 100, "ids above 255: " + above255);
            Assert.True(robots > 200 && monsters > 20, "robots " + robots + " monsters " + monsters);
            Assert.True(most < Proto.MaxMessage / 4, "largest snapshot " + most + " bytes");

            // 一名玩家：近处（SnapshotNearRange 以内）看得见的，每 SnapshotNearEvery 次快照就出现一次；迷雾里的永远不出现
            int me = seats[0].Entity, f = seats[0].Faction;
            var near = new HashSet<int>(); var nearSeen = new HashSet<int>();
            for (int i = 0; i < s.Count; i++)
                if (s.E[i].Kind != EntityKind.Player && s.E[i].Alive && s.E[i].Deployed && s.Vis[f][i] && Vec2.DistSq(s.E[i].M.Pos, s.E[me].M.Pos) < 20f * 20f) near.Add(i);
            Assert.True(near.Count > 0, "nothing near the first player");
            for (int k = 0; k < s.Rules.SnapshotNearEvery; k++)
            {
                var snap = Wire.Snapshot(s, me, f); // 同一刻的状态连写几次，轮次不变；所以推进 tick 来换轮次
                foreach (var kv in snap.Entities)
                {
                    if (s.E[kv.Key].Kind == EntityKind.Player) continue;
                    Assert.True(s.Vis[f][kv.Key], "entity " + kv.Key + " is in the fog but was sent");
                    AssertRowMatches(s, kv.Key, kv.Value);
                    nearSeen.Add(kv.Key);
                }
                host.Tick(++tick * dt);
                near.RemoveWhere(i => !s.E[i].Alive || !s.Vis[f][i] || Vec2.DistSq(s.E[i].M.Pos, s.E[me].M.Pos) >= 20f * 20f);
            }
            foreach (int i in near) Assert.True(nearSeen.Contains(i), "nearby entity " + i + " missing");
        }

        [Fact]
        public void ClientHasRobotsAndMonstersAfterSnapshotsAndForgetsTheDestroyed()
        {
            var host = new ArenaHost(BigZone(), 0);
            var seats = NetHarness.SeatEveryone(host, 0); // 8 个席位全部有人，再来的是观战
            var s = host.Sim;
            var pipe = new Pipe();
            var buf = new byte[64];
            int id = host.Connect(pipe);
            host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(MatchRuleSet.UnitRifle));
            host.Receive(id, buf, pipe.Core.WriteHello(buf, Proto.SideSpectator, Proto.TierNone, "watch"), 0);
            var c = pipe.Core;
            Assert.True(c.Welcomed);
            Assert.Equal(s.Count, c.EntityCount);   // 客户端按握手里的实体总数分配：不再有 16 个的上限
            double dt = 1000.0 / s.Rules.TickHz; int tick = 0;
            // 每走一个 tick 记下服务器上每个单位的位置（留最近一轮远处下发间隔加一个 tick）：后面拿客户端看到的位置和这些真实位置逐个比
            int window = s.Rules.SnapshotFarEvery * s.Rules.SnapshotEveryTicks + 1;
            var trail = new Vec2[window][];
            for (int k = 0; k < window; k++) trail[k] = new Vec2[s.Count];
            Action step = () =>
            {
                pipe.Now = ++tick * dt; host.Tick(pipe.Now); c.Events.Clear();
                var row = trail[tick % window];
                for (int i = 0; i < s.Count; i++) row[i] = s.E[i].M.Pos;
            };
            for (int k = 0; k < 30 * 20; k++) step();
            // 远处的单位每 SnapshotFarEvery 次快照才下发一次：刚刚重新上场的单位客户端可能还没收到。再走几步，直到最近这一段里没有单位重新上场，下面才逐个比对
            int settle = s.Rules.SnapshotFarEvery * s.Rules.SnapshotEveryTicks + 2;
            // 同样，刚刚倒下的单位客户端也可能还没收到（2026-12-11：寻路按身体宽度查之后战况变了，恰好有单位在比对前的这一段里倒下）。
            // 所以要求：最近整整一轮下发间隔里，没有任何单位上场或倒下
            var was = new bool[s.Count];
            bool stable = false;
            for (int guard = 0; guard < 300 && !stable; guard++)
            {
                for (int i = 0; i < s.Count; i++) was[i] = s.E[i].Alive && s.E[i].Deployed;
                // 一次走满一轮远处单位的下发间隔，停下来比对的那一刻仍然是“刚好都发过一遍”的时刻（和上面 600 个 tick 一样）
                for (int k = 0; k < s.Rules.SnapshotFarEvery * s.Rules.SnapshotEveryTicks; k++) step();
                stable = true;
                for (int i = 0; i < s.Count && stable; i++)
                    if (s.E[i].Kind != EntityKind.Player && ((s.E[i].Alive && s.E[i].Deployed) != was[i] || (s.E[i].Alive && s.E[i].Deployed && s.Tick - s.E[i].RespawnTick < settle))) stable = false;
            }
            Assert.True(stable, "the field never held still for one full far-update interval");

            double latest = pipe.Now + 100000; // 取每个单位最新的样本，不做插值
            int robots = 0, monsters = 0, above255 = 0, players = 0, checkedNow = 0;
            for (int i = 0; i < c.EntityCount; i++)
            {
                RemoteEntity e;
                bool there = c.GetRemote(i, latest, out e);
                if (s.E[i].Kind == EntityKind.Player) { Assert.True(there, "player " + i); players++; continue; }
                Assert.Equal(s.E[i].Alive && s.E[i].Deployed, there); // 活着的都在（观战看全场），没了的都不在
                if (!there) continue;
                Assert.Equal(s.E[i].Kind, e.Kind); Assert.Equal((int)s.E[i].Unit, e.Unit); Assert.Equal((int)s.E[i].Faction, e.Faction);
                // 远处的单位每 SnapshotFarEvery 次快照才更新一次：客户端看到的位置必须正好是服务器在最近这一轮间隔里某一个 tick 的真实位置（只差传输的取整）。
                // 原来的写法是“离现在的位置不超过这段时间的路程加一个身位”，那是估计：单位被别的单位挤开的距离没有上限，2026-12-11 寻路按身体宽度查之后就超过了。
                // 现在逐个 tick 对真实位置，比原来严
                float nearest = float.MaxValue;
                for (int k = 0; k < window; k++) nearest = Math.Min(nearest, Vec2.DistSq(trail[k][i], e.Pos));
                Assert.True(nearest <= 0.02f * 0.02f, "entity " + i + " (" + e.Kind + ", " + s.Rules.Units[e.Unit].Name + ") is shown " + Math.Sqrt(nearest) + " m from every position it had in the last " + window + " ticks");
                if (e.Kind == EntityKind.Robot) robots++; else monsters++;
                if (i > 255) above255++;
                checkedNow++;
            }
            Assert.Equal(8, players);
            Assert.True(robots > 200 && monsters > 20 && above255 > 100, "robots " + robots + " monsters " + monsters + " ids above 255: " + above255);

            // 被摧毁的机器人、怪物：击杀事件一到，客户端当场把它拿掉，不等它“过期”（远处的单位要隔好几次快照才轮到一次）
            var wasAlive = new bool[s.Count];
            int destroyed = 0;
            for (int k = 0; k < 30 * 5; k++)
            {
                for (int i = 0; i < s.Count; i++) wasAlive[i] = s.E[i].Alive && s.E[i].Deployed;
                pipe.Now = ++tick * dt; host.Tick(pipe.Now); c.Events.Clear();
                for (int i = 0; i < s.Count; i++)
                {
                    if (s.E[i].Kind == EntityKind.Player || !wasAlive[i] || s.E[i].Alive) continue;
                    RemoteEntity gone;
                    Assert.False(c.GetRemote(i, pipe.Now + 100000, out gone), "entity " + i + " was destroyed this tick but the client still shows it");
                    destroyed++;
                }
            }
            Assert.True(destroyed > 5, "only " + destroyed + " robots or monsters were destroyed in 5 s");
        }

        [Fact]
        public void PositionsAndExplosionsAreExactNear760MetresOnA768MetreMap()
        {
            // 没有掩体的 768 米场地，两个人站在右上角附近；榴弹手朝对方打一发
            var r = new MatchRuleSet
            {
                Name = "test-768", ArenaSize = 768f, WallDensity = 0f, PlayersRespawn = false,
                Weapons = MatchRuleSet.DefaultWeapons(), Units = MatchRuleSet.DefaultUnits(),
                InitialPlayerUnits = new[] { MatchRuleSet.UnitGrenade },
                Factions = new[] { new FactionSetup { Players = 1, Spawn = new Vec2(755f, 760f) }, new FactionSetup { Players = 1, Spawn = new Vec2(761f, 760f) } },
            };
            var s = new Simulation(r);
            var events = new EventLog(); s.Events = events;
            s.E[0].M.Pos = new Vec2(755.25f, 760.5f); s.E[1].M.Pos = new Vec2(761.25f, 763.75f);
            var w = r.Weapons[r.Units[MatchRuleSet.UnitGrenade].Weapon];
            Vec2 to = s.E[1].M.Pos - s.E[0].M.Pos;
            float aim = (float)Math.Atan2(to.Z, to.X), pitch = Ballistics.LowArc(w.ProjectileSpeed, w.ArcGravity, to.Len, -r.SightHeight);
            uint seq = 1;
            for (int k = 0; k < 90; k++)
            {
                s.SubmitInput(0, InputCmd.From(new Vec2(0, 0), aim, k < 12 ? InputCmd.Light : (byte)0, 0f).WithVertical(0f, pitch, false), seq++, 0, -1f);
                s.Step();
            }
            var sent = events.Recent.FindAll(e => e.Type == MatchEventType.Explode);
            Assert.Single(sent);
            Assert.True(sent[0].X > 758f && sent[0].Z > 760f, "the grenade exploded at " + sent[0].X + ", " + sent[0].Z);

            // 经真实格式的快照走一遍：实体位置、爆炸位置都还在 760 米附近，误差不超过一个量化格（约 1.2 厘米）
            var snap = Wire.Snapshot(s, 0, 0, events.Recent);
            float step = PosStep(r);
            Assert.True(step < 0.013f);
            for (int i = 0; i < 2; i++)
            {
                Assert.True(Math.Abs(snap.Entities[i].Pos.X - s.E[i].M.Pos.X) <= step, "entity " + i + " x " + snap.Entities[i].Pos.X);
                Assert.True(Math.Abs(snap.Entities[i].Pos.Z - s.E[i].M.Pos.Z) <= step, "entity " + i + " z " + snap.Entities[i].Pos.Z);
            }
            var got = snap.Events.FindAll(e => e.Type == MatchEventType.Explode);
            Assert.Single(got);
            Assert.True(Math.Abs(got[0].X - sent[0].X) <= step && Math.Abs(got[0].Z - sent[0].Z) <= step, "explosion read back at " + got[0].X + ", " + got[0].Z + "; it was at " + sent[0].X + ", " + sent[0].Z);
            Assert.Equal(sent[0].P, got[0].P);         // 高度（厘米）
            Assert.Equal(sent[0].V, got[0].V, 1);      // 半径
            Assert.Equal(0, got[0].A);                 // 出手者

            // 事件的编号字段不再截成 8 位；“没有”读回来是 -1；整张 1024 米见方的范围都装得下
            var buf = new byte[64];
            var ww = new W(buf);
            Proto.WriteEvent(ref ww, new MatchEvent { Type = MatchEventType.Kill, A = -1, B = 40000, C = unchecked((int)0xFEDCBA98), D = 3, P = 65535, V = 123.4f, X = 1019.5f, Z = 3.25f }, 1024f);
            var rr = new R(buf, 0, ww.N);
            var ev = Proto.ReadEvent(ref rr, 1024f);
            rr.Done();
            Assert.Equal(-1, ev.A); Assert.Equal(40000, ev.B); Assert.Equal(0xFEDCBA98u, ev.C); Assert.Equal(3, ev.D); Assert.Equal(65535, ev.P); Assert.Equal(123.4f, ev.V, 1);
            Assert.Equal(1019.5f, ev.X, 1); Assert.Equal(3.25f, ev.Z, 1);
            // 装不下的值直接报错，不截断
            ww = new W(buf);
            Assert.Throws<InvalidOperationException>(() => { var w2 = new W(new byte[64]); Proto.WriteEvent(ref w2, new MatchEvent { Type = MatchEventType.Kill, A = 70000 }, 1024f); });
        }

        [Fact]
        public void TerrainOfA768MetreMapArrivesInChunksAndIsIdentical()
        {
            // 768 米场地的位图有 22 万字节，一条消息装不下：服务器分片发，客户端收齐后再换地形
            var t = new Terrain(768f);
            var rng = new Rng(5);
            for (int k = 0; k < 20000; k++) t.Set(rng.Range(0, 768), rng.Range(0, 768), true);
            var bits = t.PackBits();
            Assert.True(bits.Length > Proto.MaxMessage, "bitmap " + bits.Length);
            var buf = new byte[Proto.MaxMessage];
            byte[] rx = null; int rxAt = 0, chunks = 0; bool complete = false;
            for (int at = 0; at < bits.Length; )
            {
                var w = new W(buf);
                at += Proto.WriteTerrainChunk(ref w, 0, t.N, bits, at);
                Assert.True(w.N <= Proto.MaxMessage);
                var r = new R(buf, 0, w.N);
                Assert.Equal(Proto.STerrain, r.U8());
                Assert.False(complete);
                complete = Proto.ReadTerrainChunk(ref r, ref rx, ref rxAt).Complete;
                r.Done();
                chunks++;
            }
            Assert.True(complete && chunks > 1, "chunks " + chunks);
            var back = new Terrain(768f);
            back.LoadBits(rx);
            for (int z = 0; z < 768; z++) for (int x = 0; x < 768; x++) Assert.True(t.Kind(x, z) == back.Kind(x, z), "cell " + x + "," + z);

            // 片与片接不上（丢了一片、次序乱了）时报错，不拿残缺的位图去换地形
            byte[] rx2 = null; int rx2At = 0;
            var w1 = new W(buf); Proto.WriteTerrainChunk(ref w1, 0, t.N, bits, Proto.TerrainChunkBytes); // 直接从第二片开始
            Assert.Throws<ProtocolException>(() => { var r2 = new R(buf, 1, w1.N - 1); Proto.ReadTerrainChunk(ref r2, ref rx2, ref rx2At); });
            // 长度不对的位图同样报错
            Assert.Throws<ArgumentException>(() => new Terrain(48f).LoadBits(new byte[100]));
        }

        [Fact]
        public void HandshakeProblemsGetAnExplicitRejectionTheClientCanShow()
        {
            var host = new ArenaHost(MatchRuleSet.PublicArena(), 0);
            var buf = new byte[64];

            // 协议版本不符：以前服务器不回话，客户端永远等下去
            var old = new Pipe(); int oldId = host.Connect(old);
            var w = new W(buf); w.U8(Proto.CHello); w.U8(Proto.Version - 1); w.U8(Proto.SideAuto); w.U8(MatchRuleSet.UnitRifle); w.U8(Proto.TierNone); w.Str("old"); w.U8(0);
            host.Receive(oldId, buf, w.N, 0);
            Assert.Equal(Proto.RejectVersion, old.Core.Rejected);
            Assert.Contains("server speaks protocol " + Proto.Version, old.Core.RejectText); // 拒绝消息里带着服务器的版本号
            Assert.Contains("update the client", old.Core.RejectText);
            Assert.False(old.Core.Welcomed);
            Assert.False(host.GetSession(oldId).Hello);
            Assert.Equal(0, host.Sim.AliveCount());

            // 机体不由客户端指定（协议 42，EQP-69）：入场消息里没有它，用的是服务器按玩家存着的那一身装备里的主武器。
            // 存着的那一身必须合规、必须有主武器，而且主武器得是玩家能用的；不是的交不进来
            {
                var p = new Pipe(); int id = host.Connect(p);
                foreach (int unit in new[] { MatchRuleSet.UnitMonster, MatchRuleSet.UnitRobotMelee, 200 }) Assert.Throws<ArgumentException>(() => host.Rules.Equip.WeaponItem(unit));
                Assert.Throws<ArgumentException>(() => host.SetSavedLoadout(id, "helmet:A:speed2+shield3:-"));       // 没有主武器
                Assert.Throws<ArgumentException>(() => host.SetSavedLoadout(id, "helmet:A:speed5:-;weapon:rifle:1-0-0")); // 不合规
                Assert.Equal(MatchRuleSet.UnitSword, host.GetSession(id).Unit);                                       // 没交过：第一次来的那一身，一把单手剑
                Assert.Equal(0, host.Sim.AliveCount());
            }

            // 不存在的阵营：拒绝，不改成“自动”
            var side = new Pipe(); int sideId = host.Connect(side);
            host.SetSavedLoadout(sideId, host.Rules.Equip.WeaponItem(MatchRuleSet.UnitRifle));
            host.Receive(sideId, buf, side.Core.WriteHello(buf, 7, Proto.TierNone, "side"), 0);
            Assert.Equal(Proto.RejectSide, side.Core.Rejected);
            Assert.Equal(0, host.Sim.AliveCount());

            // 观战者入场时报不存在的阵营：同样拒绝，仍是观战
            var watch = new Pipe(); int watchId = host.Connect(watch);
            host.Receive(watchId, buf, watch.Core.WriteHello(buf, Proto.SideSpectator, Proto.TierNone, "watch"), 0);
            Assert.True(watch.Core.Welcomed); Assert.Equal(0, watch.Core.Rejected);
            host.Receive(watchId, buf, watch.Core.WriteJoin(buf, 7), 0);
            Assert.Equal(Proto.RejectSide, watch.Core.Rejected);
            Assert.Equal(-1, host.GetSession(watchId).Entity);

            // 截短的握手、不认识的消息：记一笔并说明是谁、错在哪；握手另外回一条拒绝
            Assert.Equal(0, host.BadMessages);
            var cut = new Pipe(); int cutId = host.Connect(cut);
            int full = cut.Core.WriteHello(buf, 0, Proto.TierNone, "cut");
            host.Receive(cutId, buf, full - 3, 0);
            Assert.Equal(1, host.BadMessages);
            Assert.Contains("session " + cutId, host.LastBadMessage);
            Assert.Equal(Proto.RejectMalformed, cut.Core.Rejected);
            host.Receive(cutId, new byte[] { 99, 1, 2 }, 3, 0);
            Assert.Equal(2, host.BadMessages);
            Assert.Contains("99", host.LastBadMessage);

            // 正常的握手照常入场
            var ok = new Pipe(); int okId = host.Connect(ok);
            host.SetSavedLoadout(okId, host.Rules.Equip.WeaponItem(MatchRuleSet.UnitHammer));
            host.Receive(okId, buf, ok.Core.WriteHello(buf, 1, Proto.TierNone, "a name that is much longer than sixteen characters"), 0);
            Assert.True(ok.Core.Welcomed); Assert.Equal(0, ok.Core.Rejected);
            Assert.True(ok.Core.Entity >= 0);
            Assert.Equal(Proto.MaxNameChars, host.GetSession(okId).Name.Length);
            Assert.Equal(MatchRuleSet.UnitHammer, (int)host.Sim.E[ok.Core.Entity].Unit);
        }

        [Fact]
        public void ClientReadPathFailsLoudlyOnMessagesThatDoNotFitTheProtocol()
        {
            var host = new ArenaHost(MatchRuleSet.PublicArena(), 3);
            var cap = new Capture(); int id = host.Connect(cap);
            var hello = new ClientCore(); var buf = new byte[64];
            host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(MatchRuleSet.UnitRifle));
            host.Receive(id, buf, hello.WriteHello(buf, 0, Proto.TierNone, "cap"), 0);
            for (int k = 1; k <= 30; k++) host.Tick(k * 1000.0 / 30);
            byte[] welcome = cap.Messages.Find(m => m[0] == Proto.SWelcome), terrain = cap.Messages.Find(m => m[0] == Proto.STerrain), snapshot = cap.Messages.FindLast(m => m[0] == Proto.SSnapshot);
            Assert.NotNull(welcome); Assert.NotNull(terrain); Assert.NotNull(snapshot);

            var c = new ClientCore();
            c.OnMessage(welcome, welcome.Length, 0); c.OnMessage(terrain, terrain.Length, 0); c.OnMessage(snapshot, snapshot.Length, 0);
            Assert.True(c.Welcomed && c.Terrain != null && c.M.Snapshots == 1);

            // 每一种截短都报错，并说明消息类型与长度；多出一个字节也报错
            foreach (var msg in new[] { welcome, terrain, snapshot })
            {
                for (int cutAt = 1; cutAt < msg.Length; cutAt += Math.Max(1, msg.Length / 23))
                {
                    var fresh = new ClientCore();
                    if (msg != welcome) fresh.OnMessage(welcome, welcome.Length, 0);
                    var ex = Assert.Throws<ProtocolException>(() => fresh.OnMessage(msg, cutAt, 0));
                    Assert.Contains("message type " + msg[0], ex.Message);
                    Assert.Contains(cutAt + " bytes", ex.Message);
                }
                var longer = new byte[msg.Length + 1]; Buffer.BlockCopy(msg, 0, longer, 0, msg.Length);
                var again = new ClientCore();
                if (msg != welcome) again.OnMessage(welcome, welcome.Length, 0);
                Assert.Throws<ProtocolException>(() => again.OnMessage(longer, longer.Length, 0));
            }
            Assert.Throws<ProtocolException>(() => new ClientCore().OnMessage(new byte[] { 200, 0 }, 2, 0)); // 不认识的消息类型
            Assert.Throws<ProtocolException>(() => new ClientCore().OnMessage(new byte[0], 0, 0));           // 空消息
            Assert.Throws<ProtocolException>(() => new ClientCore().OnMessage(terrain, terrain.Length, 0));  // 握手之前的地形

            // 快照里的实体编号超出握手给出的总数：报错，不丢弃
            var small = new ArenaHost(MatchRuleSet.PublicArena(), 0);   // 8 个实体
            var big = new ArenaHost(MatchRuleSet.ArenaFourWay(), 0);    // 16 个实体，全部在场
            var scap = new Capture(); int sid = small.Connect(scap);
            small.SetSavedLoadout(sid, small.Rules.Equip.WeaponItem(MatchRuleSet.UnitRifle));
            small.Receive(sid, buf, hello.WriteHello(buf, Proto.SideSpectator, Proto.TierNone, "w"), 0);
            var mixed = new ClientCore();
            byte[] smallWelcome = scap.Messages.Find(m => m[0] == Proto.SWelcome);
            mixed.OnMessage(smallWelcome, smallWelcome.Length, 0);
            Assert.Equal(8, mixed.EntityCount);
            var wb = new byte[Proto.MaxMessage]; var ws = new W(wb);
            big.Tick(33.0);
            Proto.WriteSnapshot(ref ws, big.Sim, -1, -1, null);
            var tooMany = Assert.Throws<ProtocolException>(() => mixed.OnMessage(wb, ws.N, 0));
            Assert.Contains("entity", tooMany.Message);
        }

        // ---------------------------------------------------------------- 规则集的身份（H-05）

        static ClientCore Watch(ArenaHost host)
        {
            var pipe = new Pipe(); var buf = new byte[64];
            int id = host.Connect(pipe);
            host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(MatchRuleSet.UnitRifle));
            host.Receive(id, buf, pipe.Core.WriteHello(buf, Proto.SideSpectator, Proto.TierNone, "watch"), 0);
            Assert.True(pipe.Core.Welcomed);
            return pipe.Core;
        }

        [Fact]
        public void EveryRuleSetHasOneNameAndIsBuiltByThatName()
        {
            Assert.Equal(MatchRuleSet.Names.Length, new HashSet<string>(MatchRuleSet.Names).Count); // 没有重名
            foreach (string name in MatchRuleSet.Names) Assert.Equal(name, MatchRuleSet.Create(name).Name);
            // 每个造规则集的函数都登记在名单里（新增规则集忘了登记，这里会失败）
            foreach (var m in typeof(MatchRuleSet).GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
            {
                if (m.ReturnType != typeof(MatchRuleSet) || m.Name == "Create") continue;
                var args = new object[m.GetParameters().Length];
                for (int i = 0; i < args.Length; i++) args[i] = Type.Missing;
                var made = (MatchRuleSet)m.Invoke(null, System.Reflection.BindingFlags.OptionalParamBinding | System.Reflection.BindingFlags.InvokeMethod, null, args, null);
                Assert.True(Array.IndexOf(MatchRuleSet.Names, made.Name) >= 0, m.Name + "() makes '" + made.Name + "', which MatchRuleSet.Create does not know");
                Assert.Null(MatchRuleSet.FirstDifference(made, MatchRuleSet.Create(made.Name)));
            }
            // 不认识的名字是一个说清楚的错误
            var ex = Assert.Throws<ArgumentException>(() => MatchRuleSet.Create("no-such-rules"));
            Assert.Contains("no-such-rules", ex.Message); Assert.Contains("public-arena", ex.Message);
        }

        [Fact]
        public void FirstDifferenceSeesEveryFieldIncludingTablesAndZones()
        {
            Assert.Null(MatchRuleSet.FirstDifference(MatchRuleSet.PublicArena(), MatchRuleSet.PublicArena()));
            var a = MatchRuleSet.PublicArena(); a.Gravity += 1f;
            Assert.Contains("Gravity", MatchRuleSet.FirstDifference(a, MatchRuleSet.PublicArena()));
            a = MatchRuleSet.PublicArena(); a.Weapons[MatchRuleSet.WeaponHammer].StaggerSec = 9f;
            Assert.Contains("Weapons[" + MatchRuleSet.WeaponHammer + "].StaggerSec", MatchRuleSet.FirstDifference(a, MatchRuleSet.PublicArena()));
            a = MatchRuleSet.PublicArena(); a.Units[MatchRuleSet.UnitMonster].Radius = 2f;
            Assert.Contains("Units[" + MatchRuleSet.UnitMonster + "].Radius", MatchRuleSet.FirstDifference(a, MatchRuleSet.PublicArena()));
            a = MatchRuleSet.PublicArena(); var z = a.Zones[1]; z.Max = new Vec2(47f, 29f); a.Zones[1] = z;
            Assert.Contains("Zones[1].Max.X", MatchRuleSet.FirstDifference(a, MatchRuleSet.PublicArena()));
            a = MatchRuleSet.PublicArena(); a.TerrainTemplates = new[] { "open" };
            Assert.Contains("TerrainTemplates", MatchRuleSet.FirstDifference(a, MatchRuleSet.PublicArena()));
            a = MatchRuleSet.ZonePvp(); a.Pods.PodUnitDefs = new[] { MatchRuleSet.UnitRobotRanged };
            Assert.Contains("Pods.PodUnitDefs", MatchRuleSet.FirstDifference(a, MatchRuleSet.ZonePvp()));
            a = MatchRuleSet.PublicArena(); a.Hostile = new bool[3, 3];
            Assert.Contains("Hostile", MatchRuleSet.FirstDifference(a, MatchRuleSet.PublicArena()));
        }

        [Fact]
        public void ClientBuildsExactlyTheServersRuleSetForEveryRuleSet()
        {
            foreach (string name in MatchRuleSet.Names)
            {
                // 默认值，以及把每个因局而变的量都改掉之后：客户端收到的规则集与服务器的逐字段相同
                var custom = MatchRuleSet.Create(name).Params;
                custom.Seed = 4242; custom.Monsters += 3; custom.DynamicJoin = !custom.DynamicJoin; custom.LagCompMaxMs = 123f; custom.RoundSec = 20f; custom.RoundsPerTerrain = 2;
                foreach (var rules in new[] { MatchRuleSet.Create(name), MatchRuleSet.Create(name, custom) })
                {
                    var host = new ArenaHost(rules, 0);
                    var c = Watch(host);
                    Assert.NotSame(host.Rules, c.Rules);
                    Assert.True(MatchRuleSet.FirstDifference(host.Rules, c.Rules) == null, name + ": " + MatchRuleSet.FirstDifference(host.Rules, c.Rules));
                    Assert.Equal(host.Sim.Count, c.EntityCount);
                    // 场地形状与地形也相同（球面场地的掩体由两边各自按模板名生成）
                    var st = host.Sim.Terrain; var ct = c.Terrain;
                    Assert.NotNull(ct);
                    Assert.Equal(st.RoomCount, ct.RoomCount);
                    for (int rm = 0; rm < st.RoomCount; rm++) { Assert.Equal(st.ShapeOf(rm).Shell, ct.ShapeOf(rm).Shell); Assert.Equal(st.ShapeOf(rm).Sphere, ct.ShapeOf(rm).Sphere); Assert.Equal(st.ShapeOf(rm).Radius, ct.ShapeOf(rm).Radius); }
                    Assert.Equal(st.N, ct.N); Assert.Equal(st.BodyHeight, ct.BodyHeight); Assert.Equal(st.SightHeight, ct.SightHeight); Assert.Equal(st.CoverHeight, ct.CoverHeight);
                    if (st.ShapeOf(Terrain.MainRoom).Sphere) Assert.Equal(st.Covers.Length, ct.Covers.Length);
                    else for (int zc = 0; zc < st.N; zc++) for (int xc = 0; xc < st.N; xc++) Assert.True(st.Kind(xc, zc) == ct.Kind(xc, zc), name + " terrain cell " + xc + "," + zc);
                }
            }
        }

        [Fact]
        public void HostRefusesARuleSetTheClientCouldNotRebuild()
        {
            // 开局前改了 MatchParams 之外的字段：客户端按名字造不出这份规则集。以前是悄悄地两边不一致，现在不开局并指出是哪个字段
            var r = MatchRuleSet.PublicArena(); r.Weapons[MatchRuleSet.WeaponRifle].Range = 28f;
            var ex = Assert.Throws<InvalidOperationException>(() => new ArenaHost(r, 0));
            Assert.Contains("Weapons[" + MatchRuleSet.WeaponRifle + "].Range", ex.Message);
            r = MatchRuleSet.PublicArena(); r.Gravity = 10f;
            Assert.Contains("Gravity", Assert.Throws<InvalidOperationException>(() => new ArenaHost(r, 0)).Message);
            // 没有登记名字的规则集同样不开局
            r = MatchRuleSet.PublicArena(); r.Name = "my-arena";
            Assert.Contains("my-arena", Assert.Throws<ArgumentException>(() => new ArenaHost(r, 0)).Message);

            // 客户端收到不认识的规则集名字：报错，不拿默认的八角笼顶替
            var host = new ArenaHost(MatchRuleSet.PublicArena(), 0);
            var cap = new Capture(); var buf = new byte[64];
            int id = host.Connect(cap);
            host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(MatchRuleSet.UnitRifle));
            host.Receive(id, buf, new ClientCore().WriteHello(buf, Proto.SideSpectator, Proto.TierNone, "w"), 0);
            byte[] welcome = cap.Messages.Find(m => m[0] == Proto.SWelcome);
            int at = Array.IndexOf(welcome, (byte)'p', 11); // 名字 "public-arena" 的第一个字母
            Assert.Equal("public-arena", System.Text.Encoding.UTF8.GetString(welcome, at, 12));
            welcome[at] = (byte)'x';
            var unknown = Assert.Throws<ArgumentException>(() => new ClientCore().OnMessage(welcome, welcome.Length, 0));
            Assert.Contains("xublic-arena", unknown.Message);
        }
    }
}
