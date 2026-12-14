// 空中堡垒的演示场景（ARC-R434）：远程土著打浮空平台的底，把外墙打破，整组坠落，上面的设施落到地面。
using System;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class AirFortSceneTests
    {
        static Simulation Scene(out int me)
        {
            var r = MatchRuleSet.Create(AirFortScene.RuleSet, new MatchParams { Seed = 5, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true });
            var s = new Simulation(r);
            me = s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle);
            return s;
        }

        // 场景里的堡垒是一座合规的空中堡垒：平台（四块板一栋外墙）和上面三座设施是一个浮空组，能源设施和指挥室在地面；玩家出生在地面的指挥室里
        [Fact]
        public void TheSceneIsAValidAirFortressWithThreeFacilitiesOnAFloatingPlatform()
        {
            var bp = AirFortScene.Fort();
            var spec = FortSpec.Of(bp, MatchRuleSet.Create("pve-zone"), null);
            Assert.True(spec.Valid, string.Join("; ", spec.Problems.ToArray()));
            Assert.Equal(2, spec.Floats); Assert.Equal(1, spec.FloatGroups); Assert.Equal(9, spec.FloatingParts);   // 四块板、两件浮空组件、三座设施
            int me; var s = Scene(out me); var t = s.Terrain;
            for (int k = 0; k < 6; k++) s.Step();
            Assert.Equal(6, t.FortBuildings);                                               // 平台一栋、五座设施
            Assert.Equal(6f, t.FortLift[0]);                                               // 场景里定在 6 米（ARC-R439），不是默认的 12 米
            Assert.True(s.Sheltered(me)); Assert.True(s.E[me].M.Y < t.FieldHeight(s.E[me].M.Pos.X, s.E[me].M.Pos.Z) + 1f);   // 在地面的指挥室里
            Assert.Equal(s.Rules.Pve.NativeShooter, s.Rules.Pve.NativeGrunt);              // 地面小怪全是远程的
        }

        // 不用玩家动手：远程土著站在地面上打平台的底，一分半钟以内把这栋外墙打破，整组落到地面；上面的三座设施还在、落在原来的位置上
        [Fact]
        public void RangedNativesBreakThePlatformFromBelowAndTheWholeGroupFalls()
        {
            int me; var s = Scene(out me); var t = s.Terrain; int hz = s.Rules.TickHz;
            for (int k = 0; k < 6; k++) s.Step();
            int platform = t.Fort.UnitOfSolid[2];
            float[] restY = new float[t.Fort.Rest.Length];
            for (int i = 0; i < restY.Length; i++) restY[i] = t.Fort.Rest[i].Centre.Y;
            int brokeAt = -1, landedAt = -1;
            for (int k = 0; k < 120 * hz && landedAt < 0; k++)
            {
                s.Step();
                if (brokeAt < 0 && !t.FortBuildingAlive(platform)) brokeAt = s.Tick;
                if (brokeAt >= 0 && t.FortLift[0] == 0f) landedAt = s.Tick;
            }
            Assert.True(brokeAt >= 0, "the platform still has " + s.E[s.FortBuildingEntity(platform)].Shield.ToString("0") + " health left after 120 s (t=" + s.Tick / hz + ")");
            Assert.True(landedAt >= 0);
            Assert.InRange(brokeAt / (float)hz, 20f, 90f);                                  // 看得到来打、也不用等太久
            Assert.InRange((landedAt - brokeAt) / (float)hz, 0.3f, 3f);                     // 从 6 米落下来
            for (int i = 8; i <= 10; i++)
            {
                Assert.True(t.FortBuildingAlive(t.Fort.UnitOfSolid[i]));                     // 三座设施还在（ARC-R402）
                Assert.Equal(restY[i], t.Fort.Solids.Items[i].Centre.Y, 3);
            }
            Assert.True(s.E[me].Alive);
        }
    }
}
