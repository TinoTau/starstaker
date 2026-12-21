// WireTests 的第 2 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：HandshakeProblemsGetAnExplicitRejectionTheClientCanShow、ClientReadPathFailsLoudlyOnMessagesThatDoNotFitTheProtocol、Watch、EveryRuleSetHasOneNameAndIsBuiltByThatName、FirstDifferenceSeesEveryFieldIncludingTablesAndZones、ClientBuildsExactlyTheServersRuleSetForEveryRuleSet、HostRefusesARuleSetTheClientCouldNotRebuild
using System;
using System.Collections.Generic;
using StarStaker.NetBench;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public partial class WireTests
    {
        [Fact]
        public void HandshakeProblemsGetAnExplicitRejectionTheClientCanShow()
        {
            var host = new ArenaHost(MatchRuleSet.Station(), 0);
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
            Assert.Equal(StationLayout.TrialDummies, host.Sim.AliveCount());   // 没有人进场：活着的只有试验区的那 6 个对手

            // 机体不由客户端指定（协议 42，EQP-69）：入场消息里没有它，用的是服务器按玩家存着的那一身装备里的主武器。
            // 存着的那一身必须合规、必须有主武器，而且主武器得是玩家能用的；不是的交不进来
            {
                var p = new Pipe(); int id = host.Connect(p);
                foreach (int unit in new[] { MatchRuleSet.UnitMonster, MatchRuleSet.UnitRobotMelee, 200 }) Assert.Throws<ArgumentException>(() => host.Rules.Equip.WeaponItem(unit));
                Assert.Throws<ArgumentException>(() => host.SetSavedLoadout(id, "helmet:A:speed2+shield3:-"));       // 没有主武器
                Assert.Throws<ArgumentException>(() => host.SetSavedLoadout(id, "helmet:A:speed5:-;weapon:rifle:1-0-0")); // 不合规
                Assert.Equal(MatchRuleSet.UnitSword, host.GetSession(id).Unit);                                       // 没交过：第一次来的那一身，一把单手剑
                Assert.Equal(StationLayout.TrialDummies, host.Sim.AliveCount());   // 没有人进场：活着的只有试验区的那 6 个对手
            }

            // 不存在的阵营：拒绝，不改成“自动”
            var side = new Pipe(); int sideId = host.Connect(side);
            host.SetSavedLoadout(sideId, host.Rules.Equip.WeaponItem(MatchRuleSet.UnitRifle));
            host.Receive(sideId, buf, side.Core.WriteHello(buf, 7, Proto.TierNone, "side"), 0);
            Assert.Equal(Proto.RejectSide, side.Core.Rejected);
            Assert.Equal(StationLayout.TrialDummies, host.Sim.AliveCount());   // 没有人进场：活着的只有试验区的那 6 个对手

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
            host.Receive(okId, buf, ok.Core.WriteHello(buf, Proto.SideAuto, Proto.TierNone, "a name that is much longer than sixteen characters"), 0);   // 空间站里所有人都是访客，不选边
            Assert.True(ok.Core.Welcomed); Assert.Equal(0, ok.Core.Rejected);
            Assert.True(ok.Core.Entity >= 0);
            Assert.Equal(Proto.MaxNameChars, host.GetSession(okId).Name.Length);
            Assert.Equal(MatchRuleSet.UnitHammer, (int)host.Sim.E[ok.Core.Entity].Unit);
        }

        [Fact]
        public void ClientReadPathFailsLoudlyOnMessagesThatDoNotFitTheProtocol()
        {
            var host = new ArenaHost(MatchRuleSet.Station(), 3);
            var cap = new Capture(); int id = host.Connect(cap);
            var hello = new ClientCore(); var buf = new byte[64];
            host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(MatchRuleSet.UnitRifle));
            host.Receive(id, buf, hello.WriteHello(buf, 0, Proto.TierNone, "cap"), 0);
            for (int k = 1; k <= 30; k++) host.Tick(k * 1000.0 / 30);
            byte[] welcome = cap.Messages.Find(m => m[0] == Proto.SWelcome), terrain = cap.Messages.Find(m => m[0] == Proto.STerrain), snapshot = cap.Messages.FindLast(m => m[0] == Proto.SSnapshot);
            Assert.NotNull(welcome); Assert.NotNull(terrain); Assert.NotNull(snapshot);

            var c = new ClientCore();
            c.OnMessage(welcome, welcome.Length, 0);
            foreach (var m in cap.Messages) if (m[0] == Proto.STerrain) c.OnMessage(m, m.Length, 0);   // 空间站的场地大，分成好几条发
            c.OnMessage(snapshot, snapshot.Length, 0);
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
            var small = new ArenaHost(MatchRuleSet.Arena(), 0);   // 实体比下面那一份少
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
            Assert.Contains("no-such-rules", ex.Message); Assert.Contains("station", ex.Message);
        }

        [Fact]
        public void FirstDifferenceSeesEveryFieldIncludingTablesAndZones()
        {
            Assert.Null(MatchRuleSet.FirstDifference(MatchRuleSet.Station(), MatchRuleSet.Station()));
            var a = MatchRuleSet.Station(); a.Gravity += 1f;
            Assert.Contains("Gravity", MatchRuleSet.FirstDifference(a, MatchRuleSet.Station()));
            a = MatchRuleSet.Station(); a.Weapons[MatchRuleSet.WeaponHammer].StaggerSec = 9f;
            Assert.Contains("Weapons[" + MatchRuleSet.WeaponHammer + "].StaggerSec", MatchRuleSet.FirstDifference(a, MatchRuleSet.Station()));
            a = MatchRuleSet.Station(); a.Units[MatchRuleSet.UnitMonster].Radius = 2f;
            Assert.Contains("Units[" + MatchRuleSet.UnitMonster + "].Radius", MatchRuleSet.FirstDifference(a, MatchRuleSet.Station()));
            a = MatchRuleSet.Station(); var z = a.Zones[1]; z.Max = new Vec2(47f, 29f); a.Zones[1] = z;
            Assert.Contains("Zones[1].Max.X", MatchRuleSet.FirstDifference(a, MatchRuleSet.Station()));
            a = MatchRuleSet.Station(); a.TerrainTemplates = new[] { "open" };
            Assert.Contains("TerrainTemplates", MatchRuleSet.FirstDifference(a, MatchRuleSet.Station()));
            a = MatchRuleSet.ZonePvp(); a.Pods.PodUnitDefs = new[] { MatchRuleSet.UnitRobotRanged };
            Assert.Contains("Pods.PodUnitDefs", MatchRuleSet.FirstDifference(a, MatchRuleSet.ZonePvp()));
            a = MatchRuleSet.Station(); a.Hostile = new bool[3, 3];
            Assert.Contains("Hostile", MatchRuleSet.FirstDifference(a, MatchRuleSet.Station()));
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
            var r = MatchRuleSet.Station(); r.Weapons[MatchRuleSet.WeaponRifle].Range = 28f;
            var ex = Assert.Throws<InvalidOperationException>(() => new ArenaHost(r, 0));
            Assert.Contains("Weapons[" + MatchRuleSet.WeaponRifle + "].Range", ex.Message);
            r = MatchRuleSet.Station(); r.Gravity = 10f;
            Assert.Contains("Gravity", Assert.Throws<InvalidOperationException>(() => new ArenaHost(r, 0)).Message);
            // 没有登记名字的规则集同样不开局
            r = MatchRuleSet.Station(); r.Name = "my-arena";
            Assert.Contains("my-arena", Assert.Throws<ArgumentException>(() => new ArenaHost(r, 0)).Message);

            // 客户端收到不认识的规则集名字：报错，不拿默认的规则集顶替
            var host = new ArenaHost(MatchRuleSet.Station(), 0);
            var cap = new Capture(); var buf = new byte[64];
            int id = host.Connect(cap);
            host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(MatchRuleSet.UnitRifle));
            host.Receive(id, buf, new ClientCore().WriteHello(buf, Proto.SideSpectator, Proto.TierNone, "w"), 0);
            byte[] welcome = cap.Messages.Find(m => m[0] == Proto.SWelcome);
            int at = Array.IndexOf(welcome, (byte)'s', 11); // 名字 "station" 的第一个字母
            Assert.Equal("station", System.Text.Encoding.UTF8.GetString(welcome, at, 7));
            welcome[at] = (byte)'x';
            var unknown = Assert.Throws<ArgumentException>(() => new ClientCore().OnMessage(welcome, welcome.Length, 0));
            Assert.Contains("xtation", unknown.Message);
        }
    }
}
