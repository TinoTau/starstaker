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
    public partial class WireTests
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
            Assert.Equal(types, new ArenaHost(MatchRuleSet.Station(), 0).EventCounts.Length);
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
            // 768 米、摆得很密的场地的位图一条消息装不下：服务器分片发，客户端收齐后再换地形
            var t = new Terrain(768f);
            var rng = new Rng(5);
            for (int k = 0; k < 200000; k++) t.Set(rng.Range(0, 768), rng.Range(0, 768), true);   // 摆得够密：位图下发前会把成片的 0 压掉（v118），稀的压完一条消息就装下了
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

    }
}
