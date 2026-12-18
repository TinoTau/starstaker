// 代码审查（2026-12-17）后修的“和设计不符”几条（V0.27.6 第七十一节）：建造中不用电、不能接到废墟上、接到建好的上不停工不回血、
// 机器人摆不进屋子、有土著堡垒时玩家的信标默认在船旁、放一栋不让打掉的浮空组件活回来。
using System;
using StarStaker.Sim;
using Xunit;

namespace P0b.Sim.Tests
{
    public class ReviewFixTests
    {
        static Simulation Claim(out int a) { return FortBuildTests.Claim(out a); }
        static readonly Blueprint Stub = Blueprint.Parse("blueprint stub 1\npart wall -1 0 3 0 4 3 1 0 0 0\n");

        static Blueprint PieceOf(Simulation s, FacilityKind kind)
        {
            var bp = FortBuildTests.PlainFort(s.Rules); var baked = Bake.Run(bp, new Vec3(0f, 0f, 0f));
            for (int u = 0; u < baked.Units.Length; u++) if (baked.Units[u].Kind == kind && baked.Units[u].Class == PartClass.Facility) return BuildPiece.Of(bp, u);
            throw new InvalidOperationException("the test fortress has no " + kind);
        }
        static void Wait(Simulation s, float sec) { for (int k = 0; k < (int)(sec * s.Rules.TickHz); k++) s.Step(); }
        static int Entity(Simulation s, int b) { var c = s.Terrain.FortBuildingCorner(b, 0f); for (int e = 0; e < s.Count; e++) if (s.E[e].Kind == EntityKind.Structure && s.E[e].M.Pos.X == c.X && s.E[e].M.Pos.Z == c.Z) return e; return -1; }

        // 审查 D5：还在建的设施不用电（第二十七节第 2 条“建成前不工作：不供电、不用电”）
        [Fact]
        public void ABuildingStillUnderConstructionDrawsNoPower()
        {
            var s = Claim(out int a);
            var energy = PieceOf(s, FacilityKind.Energy); var at = FortBuildTests.Spot(s, a, energy);
            Assert.Null(s.PlaceBuilding(a, energy, at.X, at.Z, 0, out int[] pay));
            Wait(s, s.Rules.Pve.Build.Seconds + 1f);
            Assert.True(s.PowerSupply > 0f); Assert.Equal(0f, s.PowerDemand);
            var shop = PieceOf(s, FacilityKind.Workshop); var at2 = FortBuildTests.Spot(s, a, shop, 12f);
            Assert.Null(s.PlaceBuilding(a, shop, at2.X, at2.Z, 0, out pay));
            Wait(s, 1f);
            Assert.Equal(0f, s.PowerDemand);   // 车间还在建：不占电
            Wait(s, s.Rules.Pve.Build.Seconds);
            Assert.True(s.PowerDemand > 0f);   // 建好了：占电
        }

        // TPL-R60“贴上废墟不许，贴上好的可以合成一栋”（合成一栋后原来那部分不停工、血不跟着变，只有新加的零件在建）
        [Fact]
        public void NothingCanBeGluedToARuinButGluingToAStandingWallKeepsItWorkingAndItsHealth()
        {
            var s = Claim(out int a); s.Rules.Pve.Fort.PlaceSnap = 0f;
            var p = s.E[a].M.Pos; float x = p.X + 8f, z = p.Z;
            Assert.Null(s.PlaceBuilding(a, Stub, x, z, 0, out int[] pay));
            Wait(s, s.Rules.Pve.Build.Seconds + 1f);
            Assert.Equal(1, s.Terrain.FortBuildings); Assert.False(s.UnderConstruction(0));
            int e = Entity(s, 0); float full = s.FortBuildingFull(0);
            s.Damage(-1, -1, 0, e, s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], full * 0.3f, 0, 0, -1);
            float before = s.E[e].Shield;
            // 接一段在它右边：合成一栋，还是工作的，血不变
            Assert.Null(s.PlaceBuilding(a, Stub, x + 8f, z, 0, out pay));
            Assert.Equal(1, s.Terrain.FortBuildings);
            Assert.False(s.UnderConstruction(0));
            Assert.Equal(before, s.E[Entity(s, 0)].Shield, 0);
            Wait(s, s.Rules.Pve.Build.Seconds + 1f);
            Assert.Equal(before, s.E[Entity(s, 0)].Shield, 0);   // 建完了也不回血（不能靠接零件回血）
            // 打成废墟以后，往上接：不行
            s.Damage(-1, -1, 0, Entity(s, 0), s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 1e9f, 0, 0, -1);
            s.Step();
            Assert.False(s.Terrain.FortBuildingAlive(0));
            s.E[a].M.Pos = new Vec2(x, z + 6f);   // 人让开（接下来放在原来站的地方附近）
            Assert.Equal("it touches a ruin: ruins cannot be built onto", s.PlaceBuilding(a, Stub, x - 8f, z, 0, out pay));
            Assert.Null(s.PlaceBuilding(a, Stub, x - 9f, z, 0, out pay));   // 离开一米就行
        }

        // 审查 D8：机器人摆不进设施的屋子（屋子只有玩家本人进得去）
        [Fact]
        public void ARobotCannotBePlacedInsideAFacility()
        {
            var s = Claim(out int a);
            var energy = PieceOf(s, FacilityKind.Energy); var at = FortBuildTests.Spot(s, a, energy);
            Assert.Null(s.PlaceBuilding(a, energy, at.X, at.Z, 0, out int[] pay));
            Wait(s, s.Rules.Pve.Build.Seconds + 1f);
            int room = s.Terrain.FortRoomOfPart[0]; Assert.True(room >= 0);
            var c = s.Terrain.FortRooms[room].Box.Centre;
            Assert.Equal("robots cannot be placed inside a building", s.PlaceRobot(a, MatchRuleSet.UnitRobotMelee, c.X, c.Z));
        }

        // Unity 里看到的（12-17 晚）：虚影指到设施屋里时不提示，点了才被服务器拒。客户端虚影和服务器用同一个 CheckRobot：屋里的落点它就该拒，屋外的不拒
        [Fact]
        public void TheRobotGhostCheckRefusesInsideAFacilityToo()
        {
            var s = Claim(out int a);
            var energy = PieceOf(s, FacilityKind.Energy); var at = FortBuildTests.Spot(s, a, energy);
            Assert.Null(s.PlaceBuilding(a, energy, at.X, at.Z, 0, out int[] pay));
            Wait(s, s.Rules.Pve.Build.Seconds + 1f);
            var c = s.Terrain.FortRooms[s.Terrain.FortRoomOfPart[0]].Box.Centre;
            int[] funds = s.BuildFundsOf(s.SlotOf[a]);
            var me = s.E[a].M.Pos;
            Assert.Equal("robots cannot be placed inside a building", Simulation.CheckRobot(s.Rules, s.Terrain, MatchRuleSet.UnitRobotMelee, c.X, c.Z, me, funds));
            Assert.Null(Simulation.CheckRobot(s.Rules, s.Terrain, MatchRuleSet.UnitRobotMelee, me.X, me.Z, me, funds));   // 自己脚下（屋外）照样行
        }

        // 审查 D12（TPL-R58）：有土著堡垒的占领局，玩家的运兵舱信标默认在自己的船旁，不在土著堡垒旁
        [Fact]
        public void InANativeClaimThePlayersDefaultBeaconIsByTheirShip()
        {
            var s = NativeClaimTests.Claim(out int a);
            var b = s.Beacon[s.Rules.Pve.Defenders]; var ship = s.Terrain.ShipLanding;
            Assert.Equal(ship.X, b.X); Assert.Equal(ship.Z, b.Z);
        }
    }
}
