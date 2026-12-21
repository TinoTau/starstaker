// 守自己产区的主动 PvE 里也能当场建造（STN-R72“在pve对局中，多个玩家可以快速建造外墙和功能设施来达到防御或者出兵的效果”）：
// 占领局现成的那一套——一栋一栋、各花各的仓库（TPL-R21）、20 秒建成、站定加速；建的归地主，所以只有地主能拆；
// 没有运输船，输赢照旧：建筑全没了算输。游历、柜台远程落下的还没建成就开了对局：带着进度进对局（一成血起步）。
using System;
using System.Linq;
using Xunit;
using FortBuildTests = P0b.Sim.Tests.FortBuildTests;

namespace StarStaker.Sim.Tests
{
    public class PveZoneBuildTests
    {
        static int Piece(string name) { int k = Array.FindIndex(VehicleEditor.FortCatalogue, p => p.Name == name); Assert.True(k >= 0, name); return k; }
        static readonly MatchRuleSet R = MatchRuleSet.Create("pve-zone");

        /// <summary>地主存在产区上的一座：一段墙、能源设施、机器人车间、指挥室。</summary>
        static Blueprint Standing()
        {
            var e = new VehicleEditor(true) { Name = "standing" };
            e.PlaceOnGround(Piece("wall 8 m"), 0f, -10f, 0f, 0f, 0f);
            e.PlaceOnGround(Piece("energy facility"), 0f, 0f, 0f, 0f, 0f);
            e.PlaceOnGround(Piece("robot workshop"), 10f, 0f, 0f, 0f, 0f);
            e.PlaceOnGround(Piece("command room"), -10f, 8f, 0f, 0f, 0f);
            Vec2 s = Terrain.LandformSpawn(R.Landform, R.ArenaSize, R.TerrainSeed, R.Land);
            var placed = ZoneFort.Place(new Blueprint { Name = "none", Parts = new BlueprintPart[0] }, e.ToBlueprint(), (float)Math.Round(s.X), (float)Math.Round(s.Z) + 30f, 0, true, R, ZoneFort.Ground(R));
            Assert.True(placed.Valid, string.Join("; ", placed.Problems));
            return placed.Result;
        }

        /// <summary>在这座产区上开一局主动 PvE（服务器给自己产区的对局打开当场建造）：地主和一名队友，仓库里每种 100 份。</summary>
        static Simulation Match(Blueprint layout, out int landlord, out int mate)
        {
            var p = R.Params; p.Seed = 5; p.DynamicJoin = true; p.CivLevel = 1; p.Party = 2;
            p.Tuning = new[] { "Pve.Fort.Layout=" + Forts.RegisterZone(layout, ZoneState.Rules(R.Landform, R.TerrainSeed)), "Pve.RematchAfterSec=0", "Pve.Build.Enabled=true" };
            var s = new Simulation(MatchRuleSet.Create("pve-zone", p));
            landlord = s.JoinPlayer(-1, MatchRuleSet.UnitRifle); mate = s.JoinPlayer(-1, MatchRuleSet.UnitRifle); s.Step();
            var have = new int[s.Rules.Materials.Length]; for (int m = 0; m < have.Length; m++) have[m] = 100;
            s.SetWarehouse(landlord, have); s.SetWarehouse(mate, have);
            s.LandlordSlot = s.SlotOf[landlord];
            return s;
        }

        static int Spent(Simulation s, int who) { return 100 * s.Rules.Materials.Length - s.BuildFundsOf(s.SlotOf[who]).Sum(); }

        [Fact]
        public void TeammatesBuildFromTheirOwnWarehousesAndOnlyTheLandlordTakesBuildingsDown()
        {
            var s = Match(Standing(), out int landlord, out int mate);
            Assert.True(s.Rules.Pve.Build.Enabled); Assert.False(s.Rules.Pve.Ship);
            Assert.Equal(4, s.Terrain.FortBuildings);
            Assert.NotNull(s.FortLayout);   // 产区立着的那一座就是这一局建造的底子
            // 队友放一段墙：花队友自己的，地主的没动；20 秒建成
            var piece = FortBuildTests.Piece(s, true); var at = FortBuildTests.Spot(s, mate, piece);
            Assert.Null(s.PlaceBuilding(mate, piece, at.X, at.Z, 0, out int[] pay));
            Assert.True(pay.Sum() > 0);
            Assert.Equal(pay.Sum(), Spent(s, mate)); Assert.Equal(0, Spent(s, landlord));
            Assert.Equal(5, s.Terrain.FortBuildings);
            // 当场建出来的那一座登记的名字带着这个产区的地貌和种子：几个产区同时在打的都叫 pve-zone，不带就互相顶掉
            Assert.EndsWith("built:pve-zone:" + s.Rules.Landform.ToString().ToLowerInvariant() + ":" + s.Rules.TerrainSeed, s.Rules.Pve.Fort.Layout);
            Assert.Equal(s.FortLayout.ToText(), Forts.Blueprint(s.Rules.Pve.Fort.Layout).ToText());
            int wall = Enumerable.Range(0, 5).Single(b => s.UnderConstruction(b));
            // 地主的老建筑还是老样子：都是建好的
            Assert.Equal(4, Enumerable.Range(0, 5).Count(b => !s.UnderConstruction(b)));
            // 队友不能拆（建的归地主）：拆自己刚放的也不行，拆地主的老建筑更不行
            Assert.Equal("only the landlord can take buildings down in this zone", s.RemoveBuilding(mate, wall, out int[] none));
            Assert.Equal(5, s.Terrain.FortBuildings); Assert.Equal(pay.Sum(), Spent(s, mate));
            // 地主能拆，退进地主的仓库
            s.E[landlord].M.Pos = s.E[mate].M.Pos;
            Assert.Null(s.RemoveBuilding(landlord, wall, out int[] refund));
            Assert.Equal(4, s.Terrain.FortBuildings);
            Assert.True(refund.Sum() > 0); Assert.Equal(-refund.Sum(), Spent(s, landlord));
        }

        // 没有运输船的对局输赢照旧：建筑全没了算输（占领局带船，建筑全毁不算输——FortBuildTests 里有）
        [Fact]
        public void LosingEveryBuildingStillLosesTheMatch()
        {
            var s = Match(Standing(), out int landlord, out int mate);
            for (int t = 0; t < s.Rules.TickHz * 60 && !s.MatchRunning; t++) s.Step();
            Assert.True(s.MatchRunning, "the match never started");
            var env = s.Rules.Weapons[MatchRuleSet.WeaponEnvironment];
            for (int i = 0; i < s.Count; i++) if (s.E[i].Kind == EntityKind.Structure && s.E[i].Alive) s.Damage(-1, -1, 0, i, env, 10000000f, 0, 0, -1);
            s.Step();
            Assert.True(s.Terrain.FortBuildingMask.IsEmpty);
            Assert.Equal(PvePhase.Lost, s.Phase);
        }

        // 开打时还在建的带着进度进对局：整栋在建的那一栋血按进度算（一成起步），不工作；到时间建成、满血
        [Fact]
        public void WhatWasStillBeingBuiltWhenTheMatchOpensCarriesItsProgressIn()
        {
            var layout = Standing();
            var s = Match(layout, out int landlord, out int mate);
            int hz = s.Rules.TickHz, total = s.Ticks(s.Rules.Pve.Build.Seconds);
            // 第 0 栋（那段墙）的零件还要 10 秒；别的都建好了
            var left = new int[layout.Parts.Length];
            for (int i = 0; i < left.Length; i++) if (s.Terrain.Fort.UnitOfSolid[i] == 0) left[i] = 10 * hz;
            int e = s.FortBuildingEntity(0); float full = s.E[e].Shield;
            s.E[landlord].M.Pos = new Vec2(s.Terrain.Fort.Units[0].Max.X + 30f, s.Terrain.Fort.Units[0].Max.Z + 30f); s.E[mate].M.Pos = s.E[landlord].M.Pos;   // 离得远：不帮着建
            s.ResumeConstruction(left);
            Assert.True(s.UnderConstruction(0)); Assert.False(s.UnderConstruction(1));
            Assert.Equal(10 * hz, s.BuildingBuildLeft(0));
            float start = s.Rules.Pve.Build.StartFraction;
            Assert.Equal(full * (start + (1f - start) * 0.5f), s.E[e].Shield, 0);   // 建到一半：一成加上剩下九成的一半
            Assert.True((s.FortDown[0] & BuildingDown.Constructing) != 0);
            for (int t = 0; t < 10 * hz - 2; t++) s.Step();
            Assert.True(s.UnderConstruction(0));
            for (int t = 0; t < 4; t++) s.Step();
            Assert.False(s.UnderConstruction(0));
            Assert.InRange(s.E[e].Shield, full * 0.98f, full * 1.001f);
            Assert.Throws<ArgumentException>(() => s.ResumeConstruction(new int[1]));
        }
    }
}
