// 载具和机器人留在产区上（对局模版 5f-3，TPL-R17、R37、R41）：打完时活着的机器人、没坏的载具记下来；下一局开局就在车间旁边、满血、马上能用；
// 机器人算进名额（车间只补到上限）；没有那种车间时从指挥室算、连指挥室也没有就从出生点算；联网时宿主把载具单位发给后进来的客户端。
using System;
using System.Collections.Generic;
using Xunit;
using StarStaker.Sim.Net;

namespace StarStaker.Sim.Tests
{
    public class ZoneKeepTests
    {
        static MatchRuleSet Pve(params string[] more)
        {
            var tuning = new List<string> { "Pve.SpawnBasePerSec=0", "Pve.SpawnRampPerMin=0", "Pve.EliteEverySec=100000" }; tuning.AddRange(more);
            return MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 5, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = tuning.ToArray() });
        }
        static int RobotsAlive(Simulation s) { int n = 0; for (int i = 0; i < s.Count; i++) if (s.E[i].Kind == EntityKind.Robot && s.E[i].Alive) n++; return n; }
        static Vec2 CentreOf(Simulation s, FacilityKind kind)
        {
            foreach (var b in s.Terrain.Fort.Units) if (b.Kind == kind) return new Vec2((b.Min.X + b.Max.X) * 0.5f, (b.Min.Z + b.Max.Z) * 0.5f);
            throw new InvalidOperationException("no " + kind + " in this fortress");
        }

        // 打完时留下的：活着的机器人（被打掉的不算）、在载具位上没坏的车（组装到一半的也算），车记成没变形的那一种
        [Fact]
        public void AtTheEndTheLivingRobotsAndUnbrokenVehiclesAreKept()
        {
            var r = Pve("Vehicles.BuildCostScale=0"); var s = new Simulation(r);
            int p = Outdoors.Out(s, s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle)); s.Step();
            int shown; Assert.Empty(s.KeptRobotUnits()); Assert.Empty(s.KeptVehicleUnits(out shown)); Assert.Equal(-1, shown);
            var stock = new int[r.Materials.Length]; stock[MatchRuleSet.MatHide] = 50; stock[MatchRuleSet.MatCore] = 50; s.SetWarehouse(p, stock);
            var at = s.E[p].M.Pos;
            Assert.Null(s.PlaceRobot(p, MatchRuleSet.UnitRobotMelee, at.X + 4f, at.Z));
            Assert.Null(s.PlaceRobot(p, MatchRuleSet.UnitRobotRanged, at.X - 4f, at.Z));
            Assert.Null(s.PlaceRobot(p, MatchRuleSet.UnitRobotRanged, at.X, at.Z + 4f));
            Assert.Equal(3, s.KeptRobotUnits().Length);   // 还在路上的也是付过钱的
            for (int t = 0; t < r.TickHz * 6; t++) s.Step();
            int killed = -1; for (int i = 0; i < s.Count && killed < 0; i++) if (s.E[i].Kind == EntityKind.Robot && s.E[i].Alive && s.E[i].Unit == MatchRuleSet.UnitRobotMelee) killed = i;
            s.Damage(-1, -1, 0, killed, r.Weapons[MatchRuleSet.WeaponEnvironment], 1000000f, 0, 0, -1); s.Step();
            Assert.Equal(new[] { MatchRuleSet.UnitRobotRanged, MatchRuleSet.UnitRobotRanged }, s.KeptRobotUnits());
            int unit = r.AddVehicleUnit(Vehicles.Buggy());
            int car = s.BuildVehicle(p, unit);
            Assert.Equal(new[] { unit }, s.KeptVehicleUnits(out shown)); Assert.Equal(0, shown);   // 组装到一半也算；地主没开过哪台，车位上该停的是最后造的这台（TPL-R44）
            s.Damage(-1, -1, 0, car, r.Weapons[MatchRuleSet.WeaponEnvironment], 1000000f, 0, 0, -1); s.Step();
            Assert.Empty(s.KeptVehicleUnits(out shown)); Assert.Equal(-1, shown);   // 打坏了：不留
        }

        // 下一局开局：机器人在机器人车间门口，满血，一个挨一个不叠；机器人算进名额，车间只补到上限（载具走停车场，见 ZoneGarageTests）
        [Fact]
        public void KeptRobotsStartBesideTheirWorkshopAtFullHealthAndCountTowardTheCap()
        {
            var r = Pve("Vehicles.BuildCostScale=0", "Pods.TotalUnits=5"); var s = new Simulation(r);
            s.PlaceKept(new[] { MatchRuleSet.UnitRobotMelee, MatchRuleSet.UnitRobotRanged, MatchRuleSet.UnitRobotRanged });
            Assert.Equal(3, RobotsAlive(s));
            var robotShop = CentreOf(s, FacilityKind.Workshop);
            var robots = new List<int>();
            for (int i = 0; i < s.Count; i++)
                if (s.E[i].Kind == EntityKind.Robot && s.E[i].Alive)
                {
                    robots.Add(i);
                    Assert.Equal(s.MaxShieldOf(i), s.E[i].Shield);   // 满血（TPL-R41）
                    Assert.Equal(r.Pve.Defenders, s.E[i].Faction);
                    Assert.InRange((s.E[i].M.Pos - robotShop).Len, 1f, 16f);   // 在机器人车间旁边
                    Assert.False(s.Terrain.CircleBlocked(Terrain.MainRoom, s.E[i].M.Pos.X, s.E[i].M.Pos.Z, r.Units[s.E[i].Unit].Radius));
                }
            for (int a = 0; a < robots.Count; a++)
                for (int b = a + 1; b < robots.Count; b++) Assert.True((s.E[robots[a]].M.Pos - s.E[robots[b]].M.Pos).Len >= 2f * 0.55f - 1e-3f);   // 不叠在一起
            // 开打以后机器人车间只补到上限 5 台（留下的 3 台占着名额，TPL-R37）
            int p = Outdoors.Out(s, s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle)); s.Step();
            var stock = new int[r.Materials.Length]; stock[MatchRuleSet.MatHide] = 100; stock[MatchRuleSet.MatCore] = 100; s.SetWarehouse(p, stock);
            int q = s.SlotOf[p];
            for (int t = 0; t < r.TickHz * 240 && s.Phase != PvePhase.Won && s.Phase != PvePhase.Lost; t++) s.Step();
            Assert.Equal(5, RobotsAlive(s));
            Assert.Equal(100 - 2 * Simulation.RobotCost(r)[MatchRuleSet.MatHide], s.BuildFundsOf(q)[MatchRuleSet.MatHide]);   // 只造了 2 台，只付了 2 台
        }

        // 没有那种车间：从指挥室算最近的空地；连指挥室也没有：从守方的出生点算（TPL-R41）
        [Fact]
        public void WithoutTheWorkshopTheyGoNextToTheCommandRoomOrElseTheSpawn()
        {
            var r = Pve(); var s = new Simulation(r);
            int robotShop = -1; for (int b = 0; b < s.Terrain.Fort.Units.Length; b++) if (s.Terrain.Fort.Units[b].Kind == FacilityKind.Workshop) robotShop = b;
            s.Damage(-1, -1, 0, s.FortBuildingEntity(robotShop), r.Weapons[MatchRuleSet.WeaponEnvironment], 1e9f, 0, 0, -1); s.Step();
            Assert.False(s.Terrain.FortBuildingAlive(robotShop));
            s.PlaceKept(new[] { MatchRuleSet.UnitRobotMelee });
            var command = CentreOf(s, FacilityKind.Command);
            int robot = -1; for (int i = 0; i < s.Count; i++) if (s.E[i].Kind == EntityKind.Robot && s.E[i].Alive) robot = i;
            Assert.True(robot >= 0);
            Assert.InRange((s.E[robot].M.Pos - command).Len, 1f, 16f);
            // 没有堡垒的产区（空地）：在守方的出生点旁边
            var bare = Pve("Pve.Fort.Layout=none"); var e = new Simulation(bare);
            e.PlaceKept(new[] { MatchRuleSet.UnitRobotRanged, MatchRuleSet.UnitRobotRanged });
            var spawn = bare.Factions[bare.Pve.Defenders].Spawn;
            for (int i = 0; i < e.Count; i++) if (e.E[i].Kind == EntityKind.Robot && e.E[i].Alive) Assert.True((e.E[i].M.Pos - spawn).Len < 6f);
            Assert.Equal(2, RobotsAlive(e));
        }

        // 联网：宿主开局时摆回来（这一局没有的兵种、读不了的蓝图跳过，不让整局开不起来）；后进来的客户端也收到这辆车的单位，编号一样；
        // 打完的结算里带着留下的（兵种的名字、载具的蓝图文字）
        [Fact]
        public void TheHostPutsWhatStayedBackAndSettlesWhatStays()
        {
            var slot = new ZoneId(0, 4);
            string name = ColonyWorld.ClaimName(slot);
            var p = MatchRuleSet.Create(name).Params; p.Seed = 3; p.DynamicJoin = true; p.CivLevel = ColonyWorld.CivLevelOf(slot); p.Party = 1; p.LagCompMaxMs = 350f;
            var r = MatchRuleSet.Create(name, p);
            var host = new ArenaHost(r, 0);
            int baseUnits = r.Units.Length;
            var skipped = host.PlaceKept(new ZoneKeeps { Robots = new[] { "robot-ranged", "no-such-robot" }, Vehicles = new[] { Vehicles.Buggy().ToText(), "not a blueprint" } });
            Assert.Equal(2, skipped.Count);
            var sim = host.Sim;
            Assert.Equal(1, RobotsAlive(sim));
            Assert.Equal(1, sim.GarageUnits().Length); Assert.False(sim.E[sim.VehicleFirst].Alive);   // 占领的产区还没有载具车间：车收在停车场里，没有车位可停（TPL-R44）
            Assert.Equal(baseUnits + 1, r.Units.Length);
            PveSettlement settled = null; host.PveSettled = x => settled = x;
            var buf = new byte[Proto.MaxMessage]; double now = 0;
            var pipe = new InnerTests.NetPipe { Now = now };
            int id = host.Connect(pipe); host.SetSessionKey(id, "guest:aaaaaaaa");
            host.Receive(id, buf, pipe.Core.WriteHello(buf, r.Pve.Defenders, Proto.TierNone, "p"), now);
            Action<double> run = sec => { int n = (int)Math.Round(sec * r.TickHz); for (int k = 0; k < n; k++) { now += 1000.0 / r.TickHz; host.Tick(now); } };
            run(0.3);
            Assert.Equal(r.Units.Length, pipe.Core.Rules.Units.Length);   // 欢迎消息之后收到这辆车的单位
            Assert.Equal(Vehicles.Buggy().ContentId(), pipe.Core.Rules.Units[baseUnits].Vehicle.ContentId());
            Assert.Throws<InvalidOperationException>(() => host.PlaceKept(new ZoneKeeps()));   // 有人进来以后不能再摆
            // 打完（这里是运输船被打掉）：结算里是兵种的名字和蓝图文字
            sim.Damage(-1, -1, 0, sim.PveShipEntity, r.Weapons[MatchRuleSet.WeaponEnvironment], 10000000f, 0, 0, -1);
            run(0.2);
            Assert.NotNull(settled);
            Assert.Equal(new[] { "robot-ranged" }, settled.Kept.Robots);
            Assert.Single(settled.Kept.Vehicles); Assert.Equal(Vehicles.Buggy().ContentId(), Blueprint.Parse(settled.Kept.Vehicles[0]).ContentId());
            Assert.Equal(-1, settled.Kept.Shown);   // 没有说该停哪一台，也没人开过、没人造过
            Assert.Null(settled.Kept.RobotShown);   // 这一局没造、没摆机器人，也没有说模特是哪一种
        }
    }
}
