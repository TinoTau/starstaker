// 进攻占领有土著堡垒的无主产区第三步：土著（TPL-R55、R57 第 4 至 6 条；V0.27.6 第六十五、六十六节）；土著不找无敌的人；测试开关“直接渗透成功”（用户 2026-12-17 23:31）。
using System;
using StarStaker.Sim;
using Xunit;

namespace P0b.Sim.Tests
{
    public class NativeGarrisonTests
    {
        static ZoneId FirstNative() { return ColonyWorld.FirstNative(); }

        internal static Simulation Claim(out int player, params string[] tuning) { return Claim(1, out player, tuning); }

        static Simulation Claim(int party, out int player, params string[] tuning)
        {
            var slot = FirstNative();
            string name = ColonyWorld.ClaimName(slot);
            var p = MatchRuleSet.Create(name).Params; p.Seed = 3; p.DynamicJoin = true; p.CivLevel = ColonyWorld.CivLevelOf(slot); p.Party = party; p.Tuning = tuning;
            var s = new Simulation(MatchRuleSet.Create(name, p));
            player = s.JoinPlayer(-1, MatchRuleSet.UnitRifle); s.Step();
            return s;
        }

        static void Wait(Simulation s, float sec) { for (int k = 0; k < (int)(sec * s.Rules.TickHz); k++) s.Step(); }

        static int Command(Simulation s)
        {
            for (int b = 0; b < s.Terrain.FortBuildings; b++) { var u = s.Terrain.Fort.Units[b]; if (s.Terrain.FortBuildingIsNative(b) && u.Class == PartClass.Facility && u.Kind == FacilityKind.Command) return b; }
            return -1;
        }

        static Vec2 Centre(BuildingUnit u) { return new Vec2((u.Min.X + u.Max.X) * 0.5f, (u.Min.Z + u.Max.Z) * 0.5f); }

        // 开战时驻军上岗：四级 12、五级 20（4 人份，含一只首领；人少打折，见下一条），守在土著堡垒那一片；首领在指挥室旁；都是守岗位的（Posted）；
        // 没有一只放进设施的屋子里（屋子只有玩家本人进得去，放进去的出不来、也挨不着打）
        [Fact]
        public void TheGarrisonStandsInTheNativeFortressWithItsChiefByTheCommandRoom()
        {
            var s = Claim(out int a);
            int civ = s.Rules.Pve.CivLevel; Assert.True(civ >= 4);
            Assert.Equal((int)Math.Round(s.Rules.Pve.GarrisonByCiv[civ] * s.Rules.Pve.SpawnMul(1)) - 1, s.GarrisonCount);
            for (int k = 0; k < s.GarrisonCount; k++)
            {
                var e = s.E[s.GarrisonFirst + k];
                Assert.True(e.Alive); Assert.True(e.Posted); Assert.Equal(s.Rules.WildFaction, e.Faction);
                Assert.False(s.Terrain.FortRoomKeepsOut(Terrain.MainRoom, e.M.Pos, s.Rules.SpawnClearRadius));
            }
            int boss = s.BossAt(0); Assert.True(boss >= 0); Assert.True(s.E[boss].Alive); Assert.True(s.E[boss].Posted);
            Assert.True(s.Rules.Pve.IsBoss(s.E[boss].Unit));
            Assert.False(s.Terrain.FortRoomKeepsOut(Terrain.MainRoom, s.E[boss].M.Pos, s.Rules.SpawnClearRadius));
            Assert.True(Vec2.DistSq(s.E[boss].M.Pos, Centre(s.Terrain.Fort.Units[Command(s)])) < 20f * 20f);
            Assert.Equal(0, s.MonstersAlive);   // 驻军不占派兵的名额
        }

        // TPL-R68“按照单人难度来调整游戏难度”：驻军随人数打折，和派来的兵同一个比例；五级文明 1 到 4 人是 8、12、16、20 只（含首领），首领每局一只
        [Theory]
        [InlineData(1, 7)]
        [InlineData(2, 11)]
        [InlineData(3, 15)]
        [InlineData(4, 19)]
        public void TheGarrisonShrinksWithTheParty(int party, int besidesChief)
        {
            var s = Claim(party, out int a);
            Assert.Equal(5, s.Rules.Pve.CivLevel);
            Assert.Equal(besidesChief, s.GarrisonCount);
            Assert.Equal(1, s.BossCount);
        }

        // 调数能改一列数里的一个（Pve.GarrisonByCiv.5=1：五级文明只剩首领）；只改这一局，下一局照旧；下标出界、写的不是数都报错
        [Fact]
        public void OneNumberOfAListCanBeTuned()
        {
            Assert.Equal(0, Claim(out int a, "Pve.GarrisonByCiv.5=1").GarrisonCount);
            Assert.Equal(7, Claim(out int b).GarrisonCount);
            Assert.Throws<ArgumentException>(() => Claim(out int c, "Pve.GarrisonByCiv.9=1"));
            Assert.Throws<ArgumentException>(() => Claim(out int d, "Pve.GarrisonByCiv.5=many"));
        }

        // 驻军不刷新；派来的兵里不出首领：过了首领登场的点还是那一只、阶段不变
        [Fact]
        public void NoChiefIsSentAndTheGarrisonIsNotRefilled()
        {
            var s = Claim(out int a);
            s.Rules.Pve.MatchSec = 3f; s.Rules.Pve.BossLastSec = 2f;   // 照原来的节奏，1 秒就该出首领
            Wait(s, 2f);
            Assert.Equal(PvePhase.Swarm, s.Phase); Assert.Equal(1, s.BossCount);
            int g = s.GarrisonFirst;
            s.Damage(-1, -1, 0, g, s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 1e9f, 0, 0, -1);
            Wait(s, 2f);
            Assert.False(s.E[g].Alive);
        }

        // 首领守在指挥室旁：船不在它够得着的地方就待在岗位上；船落到跟前（外墙边上），它就来打船（TPL-R57 第 6 条）
        [Fact]
        public void TheChiefAttacksTheShipWhenItLandsWithinReach()
        {
            var s = Claim(out int a);
            int boss = s.BossAt(0), ship = s.PveShipEntity;
            var post = s.E[boss].M.Pos;
            s.E[a].M.Pos = s.E[ship].M.Pos;   // 人在船边（无敌：土著不找他）
            Wait(s, 3f);
            Assert.True(Vec2.DistSq(s.E[boss].M.Pos, post) < 3f * 3f);
            Assert.NotEqual(ship, s.E[boss].Target);
            var near = post + new Vec2(12f, 0f);
            s.E[ship].M.Pos = near; s.E[a].M.Pos = near;
            Wait(s, 3f);
            Assert.Equal(ship, s.E[boss].Target);
        }

        // 土著不把此刻无敌的人当目标（安全区里入场、复活后的那段时间）；无敌没了就照常
        [Fact]
        public void NativesDoNotTargetSomeoneWhoCannotBeHurt()
        {
            var s = FortBuildTests.Claim(out int a);
            var me = s.E[a].M.Pos;
            Assert.True(s.E[a].M.SafeLeft > 0);
            Assert.Equal(-1, s.NearestHostile(s.E[a].M.Room, me, 0.5f, s.Rules.WildFaction, -1));   // 不看视野：只量距离，0.5 米以内只有他自己
            s.E[a].M.SafeLeft = 0;
            Assert.Equal(a, s.NearestHostile(s.E[a].M.Room, me, 0.5f, s.Rules.WildFaction, -1));
        }

        // 测试开关“直接渗透成功”：站在土著建筑的入口 EnterSec 秒，那一栋就算被渗透了；指挥室、玩家自己建的没有入口
        [Fact]
        public void TheInstantInfiltrationSwitchInfiltratesANativeBuildingAtItsEntrance()
        {
            var s = Claim(out int a, "Infiltration.InstantForTest=true");
            int command = Command(s), wall = -1;
            for (int b = 0; b < s.Terrain.FortBuildings && wall < 0; b++) if (b != command && s.EntranceOpen(b)) wall = b;
            Assert.True(wall >= 0);
            Assert.False(s.EntranceOpen(command));
            s.E[a].M.Pos = s.FortEntrance[wall];
            Wait(s, s.Rules.Infiltration.EnterSec + 0.5f);
            Assert.NotEqual(BuildingDown.None, s.FortDown[wall] & BuildingDown.Infiltrated);
            Assert.False(s.IsAway(a));   // 没进内部世界
        }

        // 第四步：土著的建筑挂了内置测试关——外墙横版、设施箱庭（哪一关见 NativeLevelTests，STN-R149），指挥室不挂；玩家建的没有入口。
        // 开关关着：站满 5 秒进那一栋的内部世界（身体留在外面），在里面按了停止按钮出来，那一栋就被渗透了（ARC-R07、R12）
        [Fact]
        public void NativeBuildingsCarryTheTestLevelsAndClearingOneInfiltratesIt()
        {
            var s = Claim(out int a);
            var t = s.Terrain; int command = Command(s), wall = -1;
            for (int b = 0; b < t.FortBuildings; b++)
            {
                var u = t.Fort.Units[b];
                if (b == command) { Assert.Null(u.InnerLevel); Assert.False(s.EntranceOpen(b)); continue; }
                Assert.Contains(u.InnerLevel, NativeLevels.BuiltIn(u.Class == PartClass.Wall));
                Assert.True(s.EntranceOpen(b));
                if (u.Class == PartClass.Wall && wall < 0) wall = b;
            }
            Assert.True(wall >= 0);
            s.E[a].M.Pos = s.FortEntrance[wall];
            Wait(s, s.Rules.Infiltration.EnterSec + 0.5f);
            Assert.True(s.IsAway(a));
            Assert.Equal(BuildingDown.None, s.FortDown[wall] & BuildingDown.Infiltrated);
            s.ReturnFromInner(a, true);
            Assert.NotEqual(BuildingDown.None, s.FortDown[wall] & BuildingDown.Infiltrated);
            Assert.False(s.EntranceOpen(wall));   // 渗透过的这一局不再开（ARC-R12）
        }
    }
}
