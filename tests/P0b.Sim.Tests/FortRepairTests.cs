// 堡垒的损伤与维修（ARC-R323 至 R331）：打坏多少留多少、开局按存着的、局内己方玩家在附近才修（每秒 4%）、花带进来的仓库素材、局外够多少修多少。
using System;
using System.Linq;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class FortRepairTests
    {
        static Simulation Match(string health, string stock, out int me, params string[] more)
        {
            var tuning = new[] { "Pve.Fort.StartHealth=" + health, "Pve.Fort.RepairStock=" + stock, "Pve.SpawnBasePerSec=0", "Pve.SpawnRampPerMin=0", "Pve.Animals.FirstSec=100000",
                "Pve.EliteEverySec=50000", "Pve.HurricaneEverySec=100000", "Pve.Fort.WeaponsFire=false", "Pods.ProduceEverySec=100000" }.Concat(more).ToArray();
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 3, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, Tuning = tuning });
            var s = new Simulation(r);
            me = Outdoors.Out(s, s.JoinPlayer(0, MatchRuleSet.UnitRifle));
            return s;
        }

        static string Repeat(string v, int n) { return string.Join(",", Enumerable.Repeat(v, n)); }
        static int Buildings { get { return Simulation.FortBuildingCount(MatchRuleSet.Create("pve-zone")); } }
        static string Stock(int each) { return Repeat(each.ToString(), MatchRuleSet.Create("pve-zone").Materials.Length); }

        static void Put(Simulation s, int e, float x, float z)
        {
            s.E[e].Deployed = true; s.E[e].Alive = true;
            s.E[e].M.Pos = new Vec2(x, z); s.E[e].M.Vel = new Vec2(0, 0);
            s.E[e].M.Y = s.Terrain.FieldHeight(x, z); s.E[e].M.PeakY = s.E[e].M.Y; s.E[e].M.VelY = 0f;
        }

        static float[] Price(Simulation s, int k)
        {
            var p = new float[s.Rules.Materials.Length];
            for (int i = 0; i < s.Terrain.Fort.Parts.Length; i++)
                if (s.Terrain.Fort.UnitOfSolid[i] == k) { int m, c; PartCost.Of(s.Terrain.Fort.Parts[i], s.Rules, out m, out c); p[m] += c; }
            return p;
        }

        static float Health(Simulation s, int k) { return s.E[s.FortBuildingEntity(k)].Shield / s.Rules.Units[MatchRuleSet.UnitFortBuilding].MaxShield; }

        [Fact]
        public void ADamagedBuildingStartsAsItWasLeftAndIsRepairedOnlyWhileAFriendlyPlayerIsNear()
        {
            int n = Buildings, me;
            var s = Match(Repeat("0.5", n), Stock(1000), out me);
            for (int k = 0; k < 3; k++) s.Step();   // 开打
            Assert.Equal(0.5f, Health(s, 0), 3);
            // 离得远：不修（ARC-R328 局内不会自动修）
            var u = s.Terrain.Fort.Units[0];
            Put(s, me, u.Max.X + 30f, (u.Min.Z + u.Max.Z) * 0.5f);
            for (int k = 0; k < s.Rules.TickHz; k++) { s.Step(); Put(s, me, u.Max.X + 30f, (u.Min.Z + u.Max.Z) * 0.5f); }
            Assert.Equal(0.5f, Health(s, 0), 3); Assert.Equal(0, s.FortRepairMask & 1);
            // 走到旁边：每秒恢复 4%，头上亮维修标志，花这一栋价钱的同样比例（R325）
            float x = u.Max.X + 1f, z = (u.Min.Z + u.Max.Z) * 0.5f;
            for (int k = 0; k < s.Rules.TickHz; k++) { Put(s, me, x, z); s.Step(); }
            Assert.Equal(0.54f, Health(s, 0), 2);
            Assert.NotEqual(0, s.FortRepairMask & 1);
            // 花的是每栋修回的比例 × 它的价钱（旁边挨着的几栋同样在修）
            var want = new float[s.Rules.Materials.Length];
            for (int k = 0; k < n; k++) { var pk = Price(s, k); float got = Health(s, k) - 0.5f; for (int m = 0; m < want.Length; m++) want[m] += pk[m] * got; }
            for (int m = 0; m < want.Length; m++) Assert.Equal(want[m], s.RepairSpent[m], 2);
            // 远处的建筑没人在旁边：没修
            Assert.Contains(Enumerable.Range(0, n), k => Health(s, k) < 0.501f);
        }

        [Fact]
        public void RepairStopsWhenTheMaterialsBroughtFromTheWarehouseRunOut()
        {
            int n = Buildings, me;
            var probe = Match("", "", out me);
            var price = Price(probe, 0);
            // 只带够修回 2% 的素材（R329：带进来的用完了就不修）
            var stock = price.Select(p => (p * 0.02f).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            var s = Match(Repeat("0.5", n), string.Join(",", stock), out me);
            var u = s.Terrain.Fort.Units[0];
            for (int k = 0; k < 2 * s.Rules.TickHz; k++) { Put(s, me, u.Max.X + 1f, (u.Min.Z + u.Max.Z) * 0.5f); s.Step(); }
            Assert.Equal(0.52f, Health(s, 0), 2);
            Assert.Equal(0, s.FortRepairMask & 1);   // 修不动了：不亮标志
            // 没带素材：一点都不修
            var none = Match(Repeat("0.5", n), "", out me);
            for (int k = 0; k < s.Rules.TickHz; k++) { Put(none, me, u.Max.X + 1f, (u.Min.Z + u.Max.Z) * 0.5f); none.Step(); }
            Assert.Equal(0.5f, Health(none, 0), 3);
        }

        [Fact]
        public void ABuildingLeftInRuinsStartsInRuinsAndAMatchWithOnlyRuinsIsLostAtTimeUp()
        {
            int n = Buildings, me;
            var s = Match("0," + Repeat("1", n - 1), "", out me);
            Assert.Equal(0, s.Terrain.FortBuildingMask & 1);
            Assert.False(s.E[s.FortBuildingEntity(0)].Alive);
            Assert.NotEqual(BuildingDown.None, s.FortDown[0] & BuildingDown.Destroyed);
            Assert.Equal(0, s.FortBuildingsLost);   // 不是这一局毁的
            // 全是废墟：开局不判输，时间到算失败（同 R322 没有堡垒）
            var all = Match(Repeat("0", n), "", out me, "Pve.MatchSec=5", "Pve.BossLastSec=2");
            Assert.False(all.Ended);
            for (int k = 0; k < 10 * all.Rules.TickHz && !all.Ended; k++) all.Step();
            Assert.Equal(PvePhase.Lost, all.Phase);
            Assert.Throws<ArgumentException>(() => Match(Repeat("0.5", n + 1), "", out me));   // 栋数对不上：报错，不猜
        }

        [Fact]
        public void OutsideAMatchEachMaterialRepairsWhatItCanAffordAndChargesByProportion()
        {
            // ARC-R325 按价钱的比例修；R335 缺素材时每种素材各修各的；R333 按比例扣、零头记账
            var rules = MatchRuleSet.Create("pve-zone");
            var bp = Blueprints.Fort(rules.Pve.Fort);
            var health = Enumerable.Repeat(0.5f, bp.Parts.Length).ToArray();
            var need = ZoneRepair.Need(bp, health, rules);
            var full = PartCost.Sum(bp.Parts, rules);
            for (int m = 0; m < need.Length; m++) Assert.Equal(full[m] * 0.5f, need[m], 3);   // 缺一半，花价钱的一半
            // 够：全修好；扣的是整份，零头留在账上，两样加起来正好是花掉的
            var have = Enumerable.Repeat(1000, need.Length).ToArray(); var owed = new float[need.Length];
            var h1 = (float[])health.Clone();
            Assert.True(ZoneRepair.Apply(bp, h1, have, owed, rules));
            Assert.All(h1, v => Assert.Equal(1f, v));
            for (int m = 0; m < need.Length; m++) { Assert.Equal(need[m], 1000 - have[m] + owed[m], 3); Assert.InRange(owed[m], 0f, 0.9999f); }
            // 只有外墙用的那种素材：外墙修好，别的零件一点没动（原来是缺一种就全不修）
            int wallMat = rules.Pve.Fort.CostWallMaterial;
            have = new int[need.Length]; have[wallMat] = 1000; owed = new float[need.Length];
            var h2 = (float[])health.Clone();
            Assert.True(ZoneRepair.Apply(bp, h2, have, owed, rules));
            for (int i = 0; i < h2.Length; i++) { int m, c; PartCost.Of(bp.Parts[i], rules, out m, out c); Assert.Equal(m == wallMat ? 1f : 0.5f, h2[i]); }
            // 某种素材只够一半：用它的零件修回缺口的一半
            have = new int[need.Length]; owed = new float[need.Length];
            have[wallMat] = (int)Math.Floor(need[wallMat] / 2f);
            float share = have[wallMat] / need[wallMat];
            var h3 = (float[])health.Clone();
            Assert.True(ZoneRepair.Apply(bp, h3, have, owed, rules));
            for (int i = 0; i < h3.Length; i++) { int m, c; PartCost.Of(bp.Parts[i], rules, out m, out c); if (m == wallMat) Assert.Equal(0.5f + 0.5f * share, h3[i], 3); }
            Assert.Equal(0, have[wallMat]);
            // 一点都没有：不修（R327）
            var h4 = (float[])health.Clone();
            Assert.False(ZoneRepair.Apply(bp, h4, new int[need.Length], new float[need.Length], rules));
            Assert.All(h4, v => Assert.Equal(0.5f, v));
        }

        [Fact]
        public void TheRepairLedgerTakesAWholeUnitOnlyWhenTheRemainderFillsOne()
        {
            // ARC-R333：局内、局外同一本账
            var have = new[] { 3, 0 }; var owed = new float[2];
            ZoneRepair.Charge(have, owed, new[] { 0.4f, 0.4f });
            Assert.Equal(new[] { 3, 0 }, have); Assert.Equal(0.4f, owed[0], 4);
            ZoneRepair.Charge(have, owed, new[] { 0.7f, 0.7f });
            Assert.Equal(2, have[0]); Assert.Equal(0.1f, owed[0], 4);
            Assert.Equal(0, have[1]); Assert.Equal(1.1f, owed[1], 4);   // 仓库里没有：欠着
        }

        [Fact]
        public void DamagePerBuildingRoundTripsThroughThePartsAndTheZoneText()
        {
            var rules = MatchRuleSet.Create("pve-zone");
            var bp = Blueprints.Fort(rules.Pve.Fort);
            int n = Bake.Run(bp, new Vec3(0f, 0f, 0f)).Units.Length;
            var per = Enumerable.Range(0, n).Select(k => k == 1 ? 0.25f : 1f).ToArray();
            var parts = ZoneRepair.PerPart(bp, per);
            Assert.Equal(per, ZoneRepair.PerBuilding(bp, parts));
            Assert.Null(ZoneRepair.PerBuilding(bp, ZoneRepair.PerPart(bp, Enumerable.Repeat(1f, n).ToArray())));   // 全满：不用传
            var owedNow = new float[rules.Materials.Length]; owedNow[1] = 0.375f;
            var z = new ZoneState { Landform = Landform.Plain, Seed = 5, Materials = new int[rules.Materials.Length], Layout = bp, Health = parts, AutoRepair = true, RepairOwed = owedNow };
            var back = ZoneState.Parse(z.ToText());
            Assert.True(back.AutoRepair); Assert.Equal(parts, back.Health); Assert.Equal(owedNow, back.RepairOwed);
            // 很小的耐久写出去、读回来还是它（不会变成 0 成了废墟）
            var tiny = (float[])parts.Clone(); tiny[0] = 0.00003f; z.Health = tiny;
            Assert.Equal(0.00003f, ZoneState.Parse(z.ToText()).Health[0]);
            z.Health = parts;
            z.Health = null; z.AutoRepair = false;
            back = ZoneState.Parse(z.ToText());
            Assert.False(back.AutoRepair); Assert.Null(back.Health);
        }
    }
}
