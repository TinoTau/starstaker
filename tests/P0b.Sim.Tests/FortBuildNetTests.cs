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
        const string Me = "guest:aaaaaaaa", Other = "guest:bbbbbbbb", FortId = "00000000000000aa";

        sealed class Room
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

        static Room Open(int hide, int core)
        {
            var slot = new ZoneId(0, 4);
            string name = ColonyWorld.ClaimName(slot);
            var p = MatchRuleSet.Create(name).Params; p.Seed = 3; p.DynamicJoin = true; p.CivLevel = ColonyWorld.CivLevelOf(slot); p.Party = 2; p.LagCompMaxMs = 350f;
            var rules = MatchRuleSet.Create(name, p);
            var room = new Room { Host = new ArenaHost(rules, 0) };
            string fort = FortBuildTests.PlainFort(rules).ToText();
            room.Host.FortSource = (who, id) => who == Me && id == FortId ? fort : null;
            room.Host.WarehouseSource = who => { var have = new int[rules.Materials.Length]; if (who == Me) { have[MatchRuleSet.MatHide] = hide; have[MatchRuleSet.MatCore] = core; } return have; };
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
    }
}
