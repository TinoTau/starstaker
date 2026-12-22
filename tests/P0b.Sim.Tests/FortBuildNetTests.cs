// 当场建造过联网（对局模版 5b-2，TPL-R15、R21、R24）：客户端发请求，服务器取他自己存的蓝图、从他的仓库扣、把新的一座发给所有人。
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using StarStaker.Sim.Tests;
using Xunit;

namespace P0b.Sim.Tests
{
    public class FortBuildNetTests
    {
        internal const string Me = "guest:aaaaaaaa", Other = "guest:bbbbbbbb", FortId = "00000000000000aa";

        internal sealed class Room
        {
            public ArenaHost Host; public byte[] Buf = new byte[Proto.MaxMessage]; public double Now;
            public List<PveCarry> Left = new List<PveCarry>(); public PveSettlement Settled;
            public void Run(double sec) { int n = (int)Math.Round(sec * Host.Rules.TickHz); for (int k = 0; k < n; k++) { Now += 1000.0 / Host.Rules.TickHz; Host.Tick(Now); } }
            public InnerTests.NetPipe Connect(string key, out int id, bool watch = false)
            {
                var pipe = new InnerTests.NetPipe { Now = Now };
                id = Host.Connect(pipe); Host.SetSessionKey(id, key);
                Host.Receive(id, Buf, pipe.Core.WriteHello(Buf, watch ? Proto.SideSpectator : Host.Rules.Pve.Defenders, Proto.TierNone, "p"), Now);
                return pipe;
            }
        }

        static Room Open(int hide, int core) { return Open(hide, core, new ZoneId(0, 4)); }
        internal static Room Open(int hide, int core, ZoneId slot)
        {
            string name = ColonyWorld.ClaimName(slot);
            var p = MatchRuleSet.Create(name).Params; p.Seed = 3; p.DynamicJoin = true; p.CivLevel = ColonyWorld.CivLevelOf(slot); p.Party = 2; p.LagCompMaxMs = 350f;
            var rules = MatchRuleSet.Create(name, p);
            var room = new Room { Host = new ArenaHost(rules, 0) };
            string fort = FortBuildTests.PlainFort(rules).ToText();
            room.Host.FortSource = (who, id) => who == Me && id == FortId ? fort : null;
            room.Host.WarehouseSource = who => { var have = new int[rules.Materials.Length]; if (who == Me) { have[MatchRuleSet.MatHide] = hide; have[MatchRuleSet.MatCore] = core; } return have; };
            room.Host.ClaimerKey = Me;   // 服务器开占领的那一局时给：登记占领的人按地主算，仓库押到打完（TPL-R75）
            room.Host.PveLeft = c => room.Left.Add(c);
            room.Host.PveSettled = s => room.Settled = s;
            return room;
        }

        /// <summary>存着的那座堡垒里第一栋外墙是第几栋。</summary>
        static int WallIndex(Room room)
        {
            return FortBuildTests.PlainWall(Blueprint.Parse(room.Host.FortSource(Me, FortId)), room.Host.Rules);
        }

        [Fact]
        public void AClientBuysABuildingAndEveryoneGetsTheNewFortress()
        {
            var room = Open(30, 0);
            var a = room.Connect(Me, out int ida); var b = room.Connect(Other, out int idb);
            room.Run(0.3);
            int e = a.Core.Entity; Assert.True(e >= 0); Assert.True(b.Core.Entity >= 0);
            var sim = room.Host.Sim;
            Assert.Equal(30, a.Core.BuildFunds[MatchRuleSet.MatHide]); Assert.Equal(0, b.Core.BuildFunds[MatchRuleSet.MatHide]);
            int cost = PartCost.Sum(BuildPiece.Of(Blueprint.Parse(room.Host.FortSource(Me, FortId)), WallIndex(room)).Parts, room.Host.Rules)[MatchRuleSet.MatHide];
            Assert.InRange(cost, 1, 29);
            int wall = WallIndex(room);
            var piece = BuildPiece.Of(Blueprint.Parse(room.Host.FortSource(Me, FortId)), wall);
            var at = FortBuildTests.Spot(sim, e, piece);
            // 别人存的堡垒用不了
            room.Host.Receive(idb, room.Buf, b.Core.WriteBuildPlace(room.Buf, FortId, wall, at.X, at.Z, 0), room.Now);
            Assert.Equal(1, b.Core.BuildSeq); Assert.False(b.Core.BuildOk); Assert.Contains("not one of your saved fortresses", b.Core.BuildReason);
            Assert.Null(a.Core.FortLayout);
            // 自己的：放下了，两个客户端的场地都换成新的一座，和服务器的一样
            room.Host.Receive(ida, room.Buf, a.Core.WriteBuildPlace(room.Buf, FortId, wall, at.X, at.Z, 0), room.Now);
            Assert.Equal(1, a.Core.BuildSeq); Assert.True(a.Core.BuildOk, a.Core.BuildReason); Assert.Equal(Proto.BuildPlace, a.Core.BuildAction);
            foreach (var c in new[] { a.Core, b.Core })
            {
                Assert.Equal(1, c.FortLayoutSeq);
                Assert.Equal(sim.FortLayout.ToText(), c.FortLayout.ToText());
                Assert.True(c.Terrain.HasFort); Assert.Equal(1, c.Terrain.FortBuildings);
                Assert.Equal(sim.Terrain.Fort.Solids.Items.Length, c.Terrain.Fort.Solids.Items.Length);
                Assert.Equal(sim.Terrain.Fort.Units[0].Min.X, c.Terrain.Fort.Units[0].Min.X); Assert.Equal(sim.Terrain.Fort.Units[0].Min.Y, c.Terrain.Fort.Units[0].Min.Y);
                Assert.Equal(sim.Rules.Units[MatchRuleSet.UnitFortBuilding].MaxShield, c.Rules.Units[MatchRuleSet.UnitFortBuilding].MaxShield);
            }
            room.Run(0.2);
            Assert.Equal(30 - cost, a.Core.BuildFunds[MatchRuleSet.MatHide]);   // 花掉这一栋外墙的价钱，新的数发给了他
            // 中途连进来的人（这里是只看不打的）也拿到这一座
            var late = room.Connect("guest:cccccccc", out int idc, true);   // 开打以后不能再入场，只能看
            room.Run(0.2);
            Assert.Equal(sim.FortLayout.ToText(), late.Core.FortLayout.ToText()); Assert.Equal(1, late.Core.Terrain.FortBuildings);
            // 拆掉：都没有了，素材退回来
            room.Host.Receive(ida, room.Buf, a.Core.WriteBuildRemove(room.Buf, 0), room.Now);
            Assert.True(a.Core.BuildOk, a.Core.BuildReason); Assert.Equal(Proto.BuildRemove, a.Core.BuildAction);
            room.Run(0.2);
            foreach (var c in new[] { a.Core, b.Core, late.Core }) { Assert.Null(c.FortLayout); Assert.False(c.Terrain.HasFort); Assert.Equal(0, c.Terrain.FortBuildings); }
            Assert.Equal(30, a.Core.BuildFunds[MatchRuleSet.MatHide]);
            // 没有的一栋、不存在的动作
            room.Host.Receive(ida, room.Buf, a.Core.WriteBuildPlace(room.Buf, FortId, 200, at.X, at.Z, 0), room.Now);
            Assert.False(a.Core.BuildOk); Assert.Contains("there is no number 200", a.Core.BuildReason);
        }

        // 摆机器人过联网（5e，TPL-R32、R33）：客户端发请求，服务器从他的仓库扣，5 秒后机器人出现在两个客户端的快照里
        // 审查第三节：存着的蓝图读不了（格式后来改了等），当场建造回一句放不了，房间照样跑（原来异常关掉整个房间）
        [Fact]
        public void AFortressThatCannotBeReadIsRefusedWithoutClosingTheRoom()
        {
            var room = Open(30, 0);
            room.Host.FortSource = (who, id) => who == Me ? "this is not a blueprint" : null;
            var a = room.Connect(Me, out int ida);
            room.Run(0.3);
            var me = room.Host.Sim.E[a.Core.Entity].M.Pos;
            room.Host.Receive(ida, room.Buf, a.Core.WriteBuildPlace(room.Buf, FortId, 0, me.X + 8f, me.Z, 0), room.Now);
            room.Run(0.2);
            Assert.False(a.Core.BuildOk); Assert.Contains("cannot be read", a.Core.BuildReason);
            Assert.False(room.Host.Sim.Ended);
        }

        [Fact]
        public void AClientPlacesARobot()
        {
            var room = Open(30, 0);
            room.Host.WarehouseSource = who => { var have = new int[room.Host.Rules.Materials.Length]; if (who == Me) { have[MatchRuleSet.MatHide] = 30; have[MatchRuleSet.MatCore] = 2; } return have; };
            var a = room.Connect(Me, out int ida); var b = room.Connect(Other, out int idb);
            room.Run(0.3);
            var sim = room.Host.Sim; var me = sim.E[a.Core.Entity].M.Pos;
            int ranged = Array.IndexOf(room.Host.Rules.Pods.PodUnitDefs, MatchRuleSet.UnitRobotRanged);
            // 仓库里没有素材的人摆不了
            room.Host.Receive(idb, room.Buf, b.Core.WriteBuildRobot(room.Buf, ranged, me.X + 5f, me.Z), room.Now);
            Assert.False(b.Core.BuildOk); Assert.Contains("not enough native-hide", b.Core.BuildReason);   // 另一个人的仓库是空的
            room.Host.Receive(ida, room.Buf, a.Core.WriteBuildRobot(room.Buf, ranged, me.X + 5f, me.Z), room.Now);
            Assert.True(a.Core.BuildOk, a.Core.BuildReason); Assert.Equal(Proto.BuildRobot, a.Core.BuildAction);
            room.Run(0.2);
            Assert.Equal(28, a.Core.BuildFunds[MatchRuleSet.MatHide]); Assert.Equal(1, a.Core.BuildFunds[MatchRuleSet.MatCore]);
            room.Run(5.2);
            int robots = 0; for (int i = 0; i < sim.Count; i++) if (sim.E[i].Kind == EntityKind.Robot && sim.E[i].Alive) robots++;
            Assert.Equal(1, robots);
            room.Host.Receive(ida, room.Buf, a.Core.WriteBuildRobot(room.Buf, 9, me.X + 5f, me.Z), room.Now);
            Assert.False(a.Core.BuildOk); Assert.Contains("no robot number 9", a.Core.BuildReason);
        }

        // 打完时花掉的从仓库扣（PveCarry.Spent）；没打完就走的人，背包照样带走，花的等打完时一起结（都走了没打完就不结，ARC-R332）
        [Fact]
        public void WhatWasSpentOnBuildingIsSettledWhenTheMatchEnds()
        {
            var room = Open(30, 0);
            var a = room.Connect(Me, out int ida); var b = room.Connect(Other, out int idb);
            room.Run(0.3);
            var sim = room.Host.Sim; int e = a.Core.Entity;
            int wall = WallIndex(room);
            var at = FortBuildTests.Spot(sim, e, BuildPiece.Of(Blueprint.Parse(room.Host.FortSource(Me, FortId)), wall));
            room.Host.Receive(ida, room.Buf, a.Core.WriteBuildPlace(room.Buf, FortId, wall, at.X, at.Z, 0), room.Now);
            Assert.True(a.Core.BuildOk, a.Core.BuildReason);
            // 放的人没打完就走了：带走背包，花的不在这时扣
            room.Host.Disconnect(ida); room.Run(0.2);
            Assert.Single(room.Left); Assert.Equal(Me, room.Left[0].Player); Assert.Null(room.Left[0].Spent);
            // 另一个人打到结束（船被打掉）：结算里有走掉的那个人花的那一栋外墙的价钱
            sim.Damage(-1, -1, 0, sim.PveShipEntity, sim.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 10000000f, 0, 0, -1);
            room.Run(0.2);
            Assert.NotNull(room.Settled); Assert.False(room.Settled.DefendersWon);
            PveCarry mine = null, theirs = null;
            foreach (var c in room.Settled.Carried) { if (c.Player == Me) mine = c; if (c.Player == Other) theirs = c; }
            Assert.NotNull(mine); Assert.Equal(PartCost.Sum(BuildPiece.Of(Blueprint.Parse(room.Host.FortSource(Me, FortId)), wall).Parts, room.Host.Rules)[MatchRuleSet.MatHide], mine.Spent[MatchRuleSet.MatHide]);
            Assert.NotNull(theirs); Assert.Equal(0, theirs.Spent[MatchRuleSet.MatHide]);
        }

        // TPL-R04、R37：占领的那一局打完时，结算里带着当场建的那一座和每块零件的血（占领成功时服务器把它存进这一号产区）；
        // 存下来的这一座以后按这一号的地貌和种子、带着损伤再搭出来，能游历——哪怕它还缺能源和指挥室
        [Fact]
        public void WhatWasBuiltIsHandedOverWhenTheClaimEndsAndCanBeStoodUpAgain()
        {
            var room = Open(30, 0);
            var a = room.Connect(Me, out int ida); room.Connect(Other, out int idb);
            room.Run(0.3);
            var sim = room.Host.Sim; int e = a.Core.Entity;
            int wall = WallIndex(room);
            var at = FortBuildTests.Spot(sim, e, BuildPiece.Of(Blueprint.Parse(room.Host.FortSource(Me, FortId)), wall));
            room.Host.Receive(ida, room.Buf, a.Core.WriteBuildPlace(room.Buf, FortId, wall, at.X, at.Z, 0), room.Now);
            Assert.True(a.Core.BuildOk, a.Core.BuildReason);
            room.Run(1.0);   // 还在建：血量是当时涨到的数
            sim.Damage(-1, -1, 0, sim.PveShipEntity, sim.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 10000000f, 0, 0, -1);
            room.Run(0.2);
            var done = room.Settled;
            Assert.NotNull(done); Assert.Equal(sim.FortLayout.ToText(), done.BuiltLayout);
            var built = Blueprint.Parse(done.BuiltLayout);
            Assert.Equal(built.Parts.Length, done.BuiltPartHealth.Length);
            foreach (float h in done.BuiltPartHealth) Assert.True(h >= 0.1f && h <= 0.3f, "built part health " + h + " full " + sim.Rules.Units[MatchRuleSet.UnitFortBuilding].MaxShield);
            // 再搭出来：这一号的地貌、种子，立着存下来的那一座，带着损伤
            var ground = ZoneState.Rules(sim.Rules.Landform, sim.Rules.TerrainSeed);
            Assert.Throws<ArgumentException>(() => Forts.RegisterZone(built, ground));   // 还缺能源和指挥室：开对局不行（ARC-R360）
            string id = Forts.RegisterZone(built, ground, true);                          // 游历可以
            var p = new MatchParams { Seed = 1, Landform = sim.Rules.Landform, TerrainSeed = sim.Rules.TerrainSeed, DynamicJoin = true,
                Tuning = new[] { "Pve.Fort.StartHealth=" + ZoneRepair.ListText(ZoneRepair.PerBuilding(built, done.BuiltPartHealth)), "Pve.Fort.Layout=" + id } };
            var visit = new Simulation(MatchRuleSet.Create("zone-visit", p));
            int me = visit.JoinPlayer(-1, MatchRuleSet.UnitRifle);
            for (int k = 0; k < 60; k++) visit.Step();
            Assert.True(visit.E[me].Alive); Assert.True(visit.Terrain.HasFort); Assert.Equal(1, visit.Terrain.FortBuildings);
            Assert.True(visit.Terrain.FortBuildingAlive(0));   // 没被打成废墟的照样立着（游历里没有对局，损伤只用来分废墟和画面）
            // 没建东西的占领：结算里没有堡垒
            var empty = Open(30, 0); empty.Connect(Me, out int idc); empty.Connect(Other, out int idd); empty.Run(0.3);
            empty.Host.Sim.Damage(-1, -1, 0, empty.Host.Sim.PveShipEntity, empty.Host.Sim.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 10000000f, 0, 0, -1);
            empty.Run(0.2);
            Assert.NotNull(empty.Settled); Assert.Null(empty.Settled.BuiltLayout);
        }

        // 第五步（TPL-R04、R55、R64）：有土著堡垒的占领局拿下以后，土著的（打毁的成废墟、渗透的照原样）和玩家当场建的合成一座存下来；
        // 再立起来时整座都归玩家（存下的产区没有“土著的零件”这一说），开得了对局
        [Fact]
        public void TakingANativeFortressHandsOverOneFortressAndItCanBeStoodUpAgain()
        {
            ZoneId slot = ColonyWorld.FirstNative();
            var room = Open(30, 0, slot);
            var a = room.Connect(Me, out int ida); room.Connect(Other, out int idb);
            room.Run(0.3);
            var sim = room.Host.Sim;
            int natives = sim.Terrain.FortBuildings; Assert.True(sim.Rules.Pve.Fort.NativeParts > 0);
            PlaceWall(room, a, ida);
            Assert.Equal(natives + 1, sim.Terrain.FortBuildings);
            int kept = -1;
            for (int b = 0; b < natives; b++)
            {
                var u = sim.Terrain.Fort.Units[b];
                if (kept < 0 && u.Class == PartClass.Wall) { sim.InfiltrateFortBuilding(b); kept = b; }
                else sim.Damage(-1, -1, 0, sim.FortBuildingEntity(b), sim.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 1e9f, 0, 0, -1);
            }
            room.Run(0.2);
            var done = room.Settled;
            Assert.NotNull(done); Assert.True(done.DefendersWon); Assert.Equal(sim.FortLayout.ToText(), done.BuiltLayout);
            var keptMin = sim.Terrain.Fort.Units[kept].Min;
            // 再立起来：开对局的那条路（要有能源和指挥室——土著的指挥室打毁了也还在，是废墟）
            var built = Blueprint.Parse(done.BuiltLayout);
            var ground = ZoneState.Rules(sim.Rules.Landform, sim.Rules.TerrainSeed);
            string id = Forts.RegisterZone(built, ground);
            var p = new MatchParams { Seed = 1, Landform = sim.Rules.Landform, TerrainSeed = sim.Rules.TerrainSeed, DynamicJoin = true,
                Tuning = new[] { "Pve.Fort.StartHealth=" + ZoneRepair.ListText(ZoneRepair.PerBuilding(built, done.BuiltPartHealth)), "Pve.Fort.Layout=" + id } };
            var visit = new Simulation(MatchRuleSet.Create("zone-visit", p));
            visit.JoinPlayer(-1, MatchRuleSet.UnitRifle); visit.Step();
            var t = visit.Terrain;
            Assert.Equal(natives + 1, t.FortBuildings);
            int alive = 0;
            for (int b = 0; b < t.FortBuildings; b++)
            {
                Assert.False(t.FortBuildingIsNative(b));   // 整座都归他
                var u = t.Fort.Units[b];
                if (u.Min.X == keptMin.X && u.Min.Y == keptMin.Y && u.Min.Z == keptMin.Z) Assert.True(t.FortBuildingAlive(b));   // 渗透的那一栋照原样立着
                if (t.FortBuildingAlive(b)) alive++;
            }
            Assert.Equal(2, alive);   // 渗透的那一栋、玩家当场建的那一栋；打毁的都是废墟
        }

        internal static int PlaceWall(Room room, InnerTests.NetPipe a, int ida)
        {
            int wall = WallIndex(room);
            var at = FortBuildTests.Spot(room.Host.Sim, a.Core.Entity, BuildPiece.Of(Blueprint.Parse(room.Host.FortSource(Me, FortId)), wall));
            room.Host.Receive(ida, room.Buf, a.Core.WriteBuildPlace(room.Buf, FortId, wall, at.X, at.Z, 0), room.Now);
            room.Run(0.1);
            return PartCost.Sum(BuildPiece.Of(Blueprint.Parse(room.Host.FortSource(Me, FortId)), wall).Parts, room.Host.Rules)[MatchRuleSet.MatHide];
        }

        static PveCarry SettledFor(Room room, string key) { foreach (var c in room.Settled.Carried) if (c.Player == key) return c; return null; }

        // 审查 S2：退出再进同一局，带进来的仓库要减掉早先花的（打完才从服务器扣），不能又是满的
        [Fact]
        public void RejoiningTheSameMatchBringsTheWarehouseLessWhatWasAlreadySpent()
        {
            var room = Open(30, 0);
            var a = room.Connect(Me, out int ida); // 只有自己：人没到齐，还没开打，进出自由（审查里说的就是这个空档）
            room.Run(0.3);
            int cost = PlaceWall(room, a, ida);
            Assert.True(a.Core.BuildOk, a.Core.BuildReason);
            room.Host.Disconnect(ida); room.Run(0.2);
            var again = room.Connect(Me, out int ida2); room.Run(0.3);
            Assert.True(again.Core.Entity >= 0);
            Assert.Equal(30 - cost, room.Host.Sim.BuildFundsOf(room.Host.Sim.SlotOf[again.Core.Entity])[MatchRuleSet.MatHide]);
        }

        // 审查 S1：客户端发“离开”（不断开连接）和断开走同一条路——这一局花的照样记下，打完时扣
        [Fact]
        public void LeavingByMessageStillChargesWhatWasSpent()
        {
            var room = Open(30, 0);
            var a = room.Connect(Me, out int ida); room.Connect(Other, out int idb);
            room.Run(0.3);
            int cost = PlaceWall(room, a, ida);
            Assert.True(a.Core.BuildOk, a.Core.BuildReason);
            room.Buf[0] = Proto.CLeave; room.Host.Receive(ida, room.Buf, 1, room.Now); room.Run(0.2);
            Assert.Single(room.Left); Assert.Equal(Me, room.Left[0].Player);
            var sim = room.Host.Sim;
            sim.Damage(-1, -1, 0, sim.PveShipEntity, sim.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 10000000f, 0, 0, -1);
            room.Run(0.2);
            Assert.NotNull(room.Settled);
            Assert.Equal(cost, SettledFor(room, Me).Spent[MatchRuleSet.MatHide]);
        }

        // 审查 S3：没打完就走时背包里的已经带走了；再进同一个席位，打完时不会再带一次
        [Fact]
        public void WhatWasCarriedOutOnLeavingIsNotCarriedOutAgainAfterRejoining()
        {
            var room = Open(30, 0);
            var a = room.Connect(Me, out int ida); // 先只有自己（还没开打）
            room.Run(0.3);
            var sim = room.Host.Sim; int q = sim.SlotOf[a.Core.Entity];
            sim.MaterialsOf[q][MatchRuleSet.MatHide] = 7; sim.CoinsOf[q] = 40;
            room.Host.Disconnect(ida); room.Run(0.2);
            Assert.Equal(7, room.Left[0].Materials[MatchRuleSet.MatHide]); Assert.Equal(40, room.Left[0].Coins);
            var again = room.Connect(Me, out int ida2); room.Run(0.3);
            Assert.True(again.Core.Entity >= 0); Assert.Equal(q, sim.SlotOf[again.Core.Entity]);
            room.Connect(Other, out int idb); room.Run(0.3);   // 人齐了，开打
            sim.Damage(-1, -1, 0, sim.PveShipEntity, sim.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 10000000f, 0, 0, -1);
            room.Run(0.2);
            var mine = SettledFor(room, Me);
            Assert.Equal(0, mine.Materials[MatchRuleSet.MatHide]); Assert.Equal(0, mine.Coins);
        }

        // TPL-R59“进局时冻结仓库”：带进对局的仓库押着，走的时候没有等着打完再扣的账就放开；花过的等打完结算再放开
        [Fact]
        public void TheWarehouseIsHeldWhileInTheMatchAndReleasedWhenNothingIsLeftToSettle()
        {
            var room = Open(30, 0); var released = new List<string>();
            room.Host.WarehouseRelease = k => released.Add(k);
            var a = room.Connect(Me, out int ida); var b = room.Connect(Other, out int idb);
            room.Run(0.3);
            PlaceWall(room, a, ida);
            Assert.True(a.Core.BuildOk, a.Core.BuildReason);
            room.Host.Disconnect(idb); room.Run(0.2);
            Assert.Equal(new[] { Other }, released.ToArray());   // 什么都没花：走了就放开
            room.Host.Disconnect(ida); room.Run(0.2);
            Assert.Equal(new[] { Other }, released.ToArray());   // 花过：等结算（这里都走了没打完，房间关掉时放开）
            room.Host.ReleaseWarehouses();
            Assert.Equal(new[] { Other, Me }, released.ToArray());
        }

        [Fact]
        public void TheSettlementReleasesEveryWarehouseHeldByTheMatch()
        {
            var room = Open(30, 0); var released = new List<string>();
            room.Host.WarehouseRelease = k => released.Add(k);
            var a = room.Connect(Me, out int ida); room.Connect(Other, out int idb);
            room.Run(0.3);
            PlaceWall(room, a, ida);
            var sim = room.Host.Sim;
            sim.Damage(-1, -1, 0, sim.PveShipEntity, sim.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 10000000f, 0, 0, -1);
            room.Run(0.2);
            Assert.NotNull(room.Settled);
            released.Sort(StringComparer.Ordinal);
            Assert.Equal(new[] { Me, Other }, released.ToArray());
        }

        // 审查第三节“当场建造请求没限频”：同一个人两次请求隔得太近，后一次回“太快了”、不去查库；隔够了照常
        [Fact]
        public void BuildRequestsComingTooFastAreTurnedAway()
        {
            var room = Open(30, 0);
            var a = room.Connect(Me, out int ida); room.Connect(Other, out int idb);
            room.Run(0.3);
            int asked = 0; var source = room.Host.FortSource; room.Host.FortSource = (who, id) => { asked++; return source(who, id); };
            int wall = WallIndex(room);
            var at = FortBuildTests.Spot(room.Host.Sim, a.Core.Entity, BuildPiece.Of(Blueprint.Parse(source(Me, FortId)), wall));
            asked = 0;
            room.Host.Receive(ida, room.Buf, a.Core.WriteBuildPlace(room.Buf, FortId, wall, at.X, at.Z, 0), room.Now);
            Assert.True(a.Core.BuildOk, a.Core.BuildReason); Assert.Equal(1, asked);
            room.Host.Receive(ida, room.Buf, a.Core.WriteBuildRemove(room.Buf, 0), room.Now);   // 同一刻再来一次
            Assert.False(a.Core.BuildOk); Assert.Contains("too many build requests", a.Core.BuildReason); Assert.Equal(1, asked);
            Assert.Equal(1, room.Host.Sim.Terrain.FortBuildings);   // 没拆
            room.Run(0.1);
            room.Host.Receive(ida, room.Buf, a.Core.WriteBuildRemove(room.Buf, 0), room.Now);
            Assert.True(a.Core.BuildOk, a.Core.BuildReason);
        }

        // 审查第三节“每放一栋往静态登记表存一份整座布局，最多 4096 份”：一局里放几栋都登记在同一个名字下，顶掉上一座；服务器和客户端是同一个名字
        [Fact]
        public void EachPlacementReplacesTheMatchsOneRegisteredLayout()
        {
            var room = Open(60, 0, new ZoneId(0, 5));   // 用一号别的测试都不用的产区：登记名里只有哪一号，几个测试类并行时会互相顶掉（r613 整套跑时遇到）
            var a = room.Connect(Me, out int ida); room.Connect(Other, out int idb);
            room.Run(0.3);
            PlaceWall(room, a, ida);
            string first = room.Host.Rules.Pve.Fort.Layout;
            PlaceWall(room, a, ida);
            string second = room.Host.Rules.Pve.Fort.Layout;
            Assert.Equal(2, room.Host.Sim.Terrain.FortBuildings);
            Assert.Equal(first, second);
            Assert.Equal(room.Host.Sim.FortLayout.ToText(), Forts.Blueprint(second).ToText());   // 登记着的是此刻的那一座
            Assert.Equal(second, a.Core.Rules.Pve.Fort.Layout);
        }
    }
}
