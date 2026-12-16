// “哪几栋建筑”不再是一个 32 位整数（TPL-R25“建筑数量没有上限”，TPL-R26 留一个玩家实际碰不到的技术顶 250）。
using System;
using StarStaker.Sim.Net;
using StarStaker.Sim;
using Xunit;

namespace P0b.Sim.Tests
{
    public class BuildingSetTests
    {
        [Fact]
        public void ASetHoldsAnyOfTwoHundredAndFiftySixBuildings()
        {
            Assert.True(BuildingSet.None.IsEmpty);
            var s = BuildingSet.None.With(0).With(31).With(32).With(100).With(255);
            foreach (int k in new[] { 0, 31, 32, 100, 255 }) Assert.True(s.Has(k));
            foreach (int k in new[] { 1, 30, 33, 99, 254, 256, -1 }) Assert.False(s.Has(k));
            Assert.False(s.Without(100).Has(100)); Assert.Equal(s, s.Without(100).With(100));
            var all = BuildingSet.First(250);
            Assert.True(all.Has(249)); Assert.False(all.Has(250));
            Assert.Equal(BuildingSet.First(40), all & BuildingSet.First(40));
            Assert.Equal(all, BuildingSet.First(40) | all);
            Assert.Throws<ArgumentOutOfRangeException>(() => BuildingSet.None.With(256));
        }

        // 30 栋以内时并进状态校验值的算法和原来“一个 32 位整数”逐位相同：旧的基线、回放不变
        [Fact]
        public void FoldingASmallSetIntoAHashMatchesTheOldThirtyTwoBitMask()
        {
            foreach (uint mask in new uint[] { 0u, 1u, 255u, 0x2AAAAAAAu, 0x3FFFFFFFu })
            {
                var s = BuildingSet.None;
                for (int k = 0; k < 32; k++) if ((mask & (1u << k)) != 0) s = s.With(k);
                ulong h = 1469598103934665603UL;
                Assert.Equal((h ^ mask) * 1099511628211UL, s.Fold(h));
            }
            Assert.NotEqual(BuildingSet.None.With(3).Fold(7UL), BuildingSet.None.With(3).With(200).Fold(7UL));
        }

        [Fact]
        public void ASetCrossesTheWireWhole()
        {
            foreach (var s in new[] { BuildingSet.None, BuildingSet.First(8), BuildingSet.First(250), BuildingSet.None.With(33).With(190) })
            {
                var w = new W(new byte[64]); w.U8(9); w.Buildings(s);
                var r = new R(w.B, 0, w.N); r.U8();
                Assert.Equal(s, r.Buildings());
            }
            var small = new W(new byte[64]); small.Buildings(BuildingSet.First(8));
            Assert.Equal(5, small.N);   // 30 栋以内：一个字节的字数 + 一个 32 位的字
        }

        // 当场建造能放到 30 栋以上：第 31 栋以后照样挡路、能被打掉、能拆
        [Fact]
        public void AClaimCanHoldMoreThanThirtyBuildings()
        {
            var slot = new ZoneId(0, 4);
            string name = ColonyWorld.ClaimName(slot);
            var p = MatchRuleSet.Create(name).Params; p.Seed = 3; p.DynamicJoin = true; p.CivLevel = ColonyWorld.CivLevelOf(slot); p.Party = 1;
            var s = new Simulation(MatchRuleSet.Create(name, p));
            int a = s.JoinPlayer(-1, MatchRuleSet.UnitRifle); s.Step();
            var have = new int[s.Rules.Materials.Length];
            for (int m = 0; m < have.Length; m++) have[m] = 1000;
            s.SetWarehouse(a, have);
            var src = Blueprints.PveFortWithEnergyAndWorkshop(s.Rules.Pve.Fort);
            BlueprintPart seg = default(BlueprintPart); bool found = false;
            foreach (var part in src.Parts) if (part.Class == PartClass.Wall && !found) { seg = part; found = true; }
            Assert.True(found);
            seg.Pos = new Vec3(0f, seg.Half.Y, 0f); seg.Yaw = 0f; seg.Group = -1;
            var piece = new Blueprint { Name = "one-segment", Parts = new[] { seg } };
            float step = Math.Max(seg.Half.X, seg.Half.Z) * 2f + 3f; var home = s.E[a].M.Pos;
            int placed = 0;
            for (int ring = 1; ring < 12 && placed < 36; ring++)
                for (int gx = -ring; gx <= ring && placed < 36; gx++)
                    for (int gz = -ring; gz <= ring && placed < 36; gz++)
                    {
                        if (Math.Max(Math.Abs(gx), Math.Abs(gz)) != ring) continue;
                        float x = home.X + gx * step, z = home.Z + gz * step;
                        var m = s.E[a].M; m.Pos = new Vec2(x + step * 0.5f, z + step * 0.5f); s.E[a].M = m;
                        if (s.PlaceBuilding(a, piece, x, z, 0, out int[] pay) == null) placed++;
                    }
            Assert.Equal(36, placed);
            Assert.Equal(36, s.Terrain.FortBuildings); Assert.Equal(BuildingSet.First(36), s.Terrain.FortBuildingMask);
            Assert.Equal(s.Rules.Pve.FortHealth / 36f, s.Rules.Units[MatchRuleSet.UnitFortBuilding].MaxShield, 1);
            // 第 35 栋被打掉：只有它没了
            int e = -1, n = 0;
            for (int i = 0; i < s.Count; i++) if (s.E[i].Kind == EntityKind.Structure && s.E[i].Alive && n++ == 34) e = i;
            s.Damage(-1, -1, 0, e, s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 10000000f, 0, 0, -1); s.Step();
            Assert.Equal(BuildingSet.First(36).Without(34), s.Terrain.FortBuildingMask);
            // 客户端收到的场地消息里带着同样的“哪几栋还在”
            var w = new W(new byte[256]); Proto.WriteLandform(ref w, s.Rules, s.Terrain);
            var r = new R(w.B, 0, w.N); r.U8();
            Assert.Equal(s.Terrain.FortBuildingMask, Proto.ReadLandform(ref r).FortBuildings);
        }
    }
}
