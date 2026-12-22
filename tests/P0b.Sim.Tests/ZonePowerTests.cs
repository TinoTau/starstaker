// 产区的供电计划（STN-R67 第 3 步“供电分配”：每座设施一行、能关、排断电先后；STN-R83“指挥室传送门能源各算各的”）。做法见 ZonePower.cs、FortPower.cs。
using System;
using System.Linq;
using Xunit;
using static StarStaker.Sim.Tests.FortPieces;

namespace StarStaker.Sim.Tests
{
    public class ZonePowerTests
    {
        static readonly MatchRuleSet R = MatchRuleSet.Create("pve-zone");
        static readonly Terrain Ground = ZoneFort.Ground(R);

        /// <summary>落在产区里的一座：一段墙、一座能源设施、两座机器人车间、两间指挥室。</summary>
        internal static ZoneState Zone()
        {
            var e = new VehicleEditor(true) { Name = "powered" };
            e.PlaceOnGround(Piece("wall 8 m"), 0f, -10f, 0f, 0f, 0f);
            e.PlaceOnGround(Piece("energy facility"), 0f, 0f, 0f, 0f, 0f);
            e.PlaceOnGround(Piece("robot workshop"), 10f, 0f, 0f, 0f, 0f);
            e.PlaceOnGround(Piece("robot workshop"), 10f, 12f, 0f, 0f, 0f);
            e.PlaceOnGround(Piece("command room"), -10f, 8f, 0f, 0f, 0f);
            e.PlaceOnGround(Piece("command room"), -10f, -4f, 0f, 0f, 0f);
            Vec2 s = Terrain.LandformSpawn(R.Landform, R.ArenaSize, R.TerrainSeed, R.Land);
            var placed = ZoneFort.Place(new Blueprint { Name = "none", Parts = new BlueprintPart[0] }, e.ToBlueprint(), (float)Math.Round(s.X), (float)Math.Round(s.Z) + 30f, 0, true, R, Ground);
            Assert.True(placed.Result != null && placed.Valid, string.Join("; ", placed.Problems));
            return new ZoneState { Landform = R.Landform, Seed = R.TerrainSeed, Materials = new int[R.Materials.Length], RepairOwed = new float[R.Materials.Length], Layout = placed.Result, Slot = new ZoneId(ColonyWorld.PlanetIndex("Enceladus"), 57) };
        }

        /// <summary>守这个产区的一局 PvE（安静的：不刷怪），带着供电计划；energy：每座能源设施发多少电（负数是不改）。</summary>
        static Simulation Match(ZoneState z, string plan, float energy = -1f)
        {
            var sets = new System.Collections.Generic.List<string> { "Pve.Fort.Layout=" + Forts.RegisterZone(z.Layout, ZoneState.Rules(z.Landform, z.Seed)) };
            if (plan.Length > 0) sets.Add("Pve.Fort.PowerPlan=" + plan);
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = z.Landform, TerrainSeed = z.Seed, CivLevel = 1, Party = 1, DynamicJoin = true, Tuning = sets.ToArray() });
            r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.Animals.FirstSec = 1e6f; r.Pods.ProduceEverySec = 1e6f; r.Pve.EliteEverySec = 5e4f; r.Pve.HurricaneEverySec = 1e6f;
            if (energy >= 0f) r.Pve.Fort.EnergyOutput = energy;
            var s = new Simulation(r);
            Assert.True(s.JoinPlayer(0, MatchRuleSet.UnitRifle) >= 0);
            for (int k = 0; k < 4; k++) s.Step();
            return s;
        }

        internal static PowerRow Row(PowerRow[] rows, FacilityKind kind, int which = 0) { return rows.Where(x => x.Class == PartClass.Facility && x.Kind == kind).OrderBy(x => x.Building).ElementAt(which); }
        static bool Has(Simulation s, int b, BuildingDown flag) { return (s.FortDown[b] & flag) != 0; }

        // 每座发电或用电的建筑一行；两间指挥室各是各的一行（STN-R83）；没有计划时行的先后就是原来的断电先后（级别、编号），面板上的发电用电和堡垒检查的一样
        [Fact]
        public void EveryPowerUserIsARowAndWithoutAPlanTheOrderIsTheOldOne()
        {
            var z = Zone(); var rows = ZonePower.Rows(z.Layout, "", R);
            Assert.Single(rows.Where(x => x.Kind == FacilityKind.Energy)); Assert.Equal(R.Pve.Fort.EnergyOutput, Row(rows, FacilityKind.Energy).Makes);
            Assert.Equal(2, rows.Count(x => x.Kind == FacilityKind.Workshop)); Assert.Equal(2, rows.Count(x => x.Portals));
            Assert.All(rows, x => { Assert.Equal(0, x.Rank); Assert.False(x.Off); });
            for (int k = 1; k < rows.Length; k++) Assert.True(rows[k - 1].Level < rows[k].Level || (rows[k - 1].Level == rows[k].Level && rows[k - 1].Building < rows[k].Building));
            Assert.NotEqual(Row(rows, FacilityKind.Command, 0).Z, Row(rows, FacilityKind.Command, 1).Z);
            float supply, demand; ZonePower.Totals(z.Layout, "", R, out supply, out demand);
            var spec = FortSpec.Of(z.Layout, R, null, true);
            Assert.Equal(spec.Supply, supply); Assert.Equal(spec.Demand, demand);
            Assert.Equal("", ZonePower.ToPlan(rows));
        }

        // 写法读回来一样；存之前规整：对不上任何一栋的条目丢掉、先后重新编成 1、2……；写错的报错
        [Fact]
        public void ThePlanSurvivesItsTextAndIsCleanedAgainstTheFortress()
        {
            var z = Zone(); var rows = ZonePower.Rows(z.Layout, "", R);
            var w0 = Row(rows, FacilityKind.Workshop, 0); var w1 = Row(rows, FacilityKind.Workshop, 1);
            w1.Rank = 5; w0.Rank = 9; w0.Off = true;
            string plan = ZonePower.ToPlan(rows);
            Assert.Equal(plan, ZonePower.ToText(ZonePower.Parse(plan)));
            var back = ZonePower.Rows(z.Layout, plan, R);
            Assert.Equal(w1.Building, back[0].Building); Assert.Equal(1, back[0].Rank); Assert.False(back[0].Off);
            Assert.Equal(w0.Building, back[1].Building); Assert.Equal(2, back[1].Rank); Assert.True(back[1].Off);
            Assert.All(back.Skip(2), x => Assert.Equal(0, x.Rank));
            Assert.Equal(plan, ZonePower.Clean(z.Layout, plan + ",1:2:3:1", R));   // 那个位置上没有建筑：丢掉
            Assert.Throws<FormatException>(() => ZonePower.Clean(z.Layout, "1:2:3", R));
            Assert.Throws<FormatException>(() => ZonePower.Clean(z.Layout, "1:2:3:2", R));
            // 存在产区的写法里：有计划才多一个词，读回来一样；没有计划的和原来一个字不差
            string without = z.ToText();
            z.Power = plan;
            var read = ZoneState.Parse(z.ToText());
            Assert.Equal(plan, read.Power); Assert.Equal(z.ToText(), read.ToText());
            read.Power = ""; Assert.Equal(without, read.ToText());
            // 面板上的发电用电：关着的不算
            float supply, demand; ZonePower.Totals(z.Layout, plan, R, out supply, out demand);
            Assert.Equal(ZoneSummary.Of(z, R).Demand, demand); Assert.Equal(FortSpec.Of(z.Layout, R, null, true).Demand - w0.Uses, demand);
        }

        // “能关”：关着的那一栋不工作、不用电；关了能源设施就不发电，用电的都断电。没有计划的一局和以前一样（都有电）
        [Fact]
        public void ASwitchedOffBuildingDrawsNothingAndASwitchedOffEnergyFacilityMakesNothing()
        {
            var z = Zone(); var rows = ZonePower.Rows(z.Layout, "", R);
            var s0 = Match(z, "");
            Assert.All(Enumerable.Range(0, s0.FortDown.Length), b => Assert.Equal(BuildingDown.None, s0.FortDown[b]));
            var w = Row(rows, FacilityKind.Workshop, 1); w.Off = true;
            var s = Match(z, ZonePower.ToPlan(rows));
            Assert.Equal(BuildingDown.SwitchedOff | BuildingDown.Unpowered, s.FortDown[w.Building]); Assert.False(s.FortBuildingWorking(w.Building));
            Assert.Equal(s0.PowerDemand - w.Uses, s.PowerDemand); Assert.Equal(s0.PowerSupply, s.PowerSupply);
            Assert.True(s.FortBuildingWorking(Row(rows, FacilityKind.Workshop, 0).Building));
            w.Off = false; var e = Row(rows, FacilityKind.Energy); e.Off = true;
            var dark = Match(z, ZonePower.ToPlan(rows));
            Assert.Equal(0f, dark.PowerSupply); Assert.True(Has(dark, e.Building, BuildingDown.SwitchedOff));
            Assert.True(Has(dark, Row(rows, FacilityKind.Workshop, 0).Building, BuildingDown.Unpowered)); Assert.False(Has(dark, Row(rows, FacilityKind.Workshop, 0).Building, BuildingDown.SwitchedOff));
        }

        // 对局开着时地主改了供电计划（STN-R118.2“当场生效，只不过是一个电力系统重启的过程”）：发 PowerRestart，重启的这几秒守方的建筑都断电，
        // 之后照新计划（新计划里关着的那一座关着，别的有电）；写错的计划什么都不变
        [Fact]
        public void ChangingThePlanDuringAMatchRestartsThePowerThenUsesTheNewPlan()
        {
            var z = Zone(); var rows = ZonePower.Rows(z.Layout, "", R);
            var s = Match(z, ""); var log = new EventLog(); s.Events = log;
            var w0 = Row(rows, FacilityKind.Workshop, 0); var w1 = Row(rows, FacilityKind.Workshop, 1);
            Assert.True(s.FortBuildingWorking(w0.Building)); Assert.True(s.FortBuildingWorking(w1.Building)); Assert.False(s.PowerRestarting);
            Assert.Throws<FormatException>(() => s.RestartPower("not a plan"));
            Assert.False(s.PowerRestarting); Assert.Equal(0, log.CountByType[(int)MatchEventType.PowerRestart]); Assert.True(s.FortBuildingWorking(w0.Building));
            w1.Off = true;
            s.RestartPower(ZonePower.ToPlan(rows));
            Assert.True(s.PowerRestarting); Assert.Equal(1, log.CountByType[(int)MatchEventType.PowerRestart]);
            s.Step();
            Assert.True(Has(s, w0.Building, BuildingDown.Unpowered)); Assert.False(s.FortBuildingWorking(w0.Building));   // 重启中：没有浮空组件的都断电
            int ticks = (int)Math.Ceiling(R.Pve.Fort.PowerRestartSec * R.TickHz);
            for (int k = 0; k < ticks + 1; k++) s.Step();
            Assert.False(s.PowerRestarting);
            Assert.True(s.FortBuildingWorking(w0.Building));                                                   // 重启完：照新计划供电
            Assert.Equal(BuildingDown.SwitchedOff | BuildingDown.Unpowered, s.FortDown[w1.Building]);         // 新计划里关着的那一座
        }

        // “排断电先后”：电只够一座车间时，没排过的照编号——第 0 座有电、第 1 座断电；把第 1 座排到最前，就换成它有电、第 0 座断电
        [Fact]
        public void TheLandlordsOrderDecidesWhoLosesPowerFirst()
        {
            var z = Zone(); var rows = ZonePower.Rows(z.Layout, "", R);
            var w0 = Row(rows, FacilityKind.Workshop, 0); var w1 = Row(rows, FacilityKind.Workshop, 1);
            float total = rows.Sum(x => x.Uses), energy = total - w1.Uses * 0.5f;   // 够别的全部加一座车间，不够两座
            var plain = Match(z, "", energy);
            Assert.Equal(total, plain.PowerDemand);
            Assert.True(plain.FortBuildingWorking(w0.Building)); Assert.True(Has(plain, w1.Building, BuildingDown.Unpowered));
            w1.Rank = 1;
            var planned = Match(z, ZonePower.ToPlan(rows), energy);
            Assert.Equal(total, planned.PowerDemand);
            Assert.True(planned.FortBuildingWorking(w1.Building)); Assert.True(Has(planned, w0.Building, BuildingDown.Unpowered));
            Assert.False(Has(planned, w0.Building, BuildingDown.SwitchedOff));
        }
    }
}
