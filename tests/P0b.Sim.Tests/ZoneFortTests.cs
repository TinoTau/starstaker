// 把堡垒落到产区（ARC-R314 至 R318）：价钱、贴地、整座换掉与加建的多退少补、重合拆除、产区的规矩、对局里按原样放。
using System;
using System.Linq;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class ZoneFortTests
    {
        static int Piece(string name) { int k = Array.FindIndex(VehicleEditor.FortCatalogue, p => p.Name == name); Assert.True(k >= 0, name); return k; }
        static Vec3 V(float x, float y, float z) { return new Vec3(x, y, z); }
        static readonly MatchRuleSet R = MatchRuleSet.Create("pve-zone");   // 平原，种子 1：有山丘
        static readonly Terrain Ground = ZoneFort.Ground(R);

        /// <summary>一段 8 米的墙（墙顶一门激光炮）和一座能源设施。</summary>
        static Blueprint WallAndEnergy()
        {
            var e = new VehicleEditor(true) { Name = "wall and energy" };
            int wall = e.PlaceOnGround(Piece("wall 8 m"), 0f, -10f, 0f, 0f, 0f);
            e.PlaceOnGround(Piece("energy facility"), 0f, 0f, 0f, 0f, 0f);
            Vec3 hit, n;
            Assert.Equal(wall, e.Ray(V(1f, 20f, -10f), V(0f, -1f, 0f), out hit, out n));
            e.Attach(Piece("laser cannon"), wall, n, hit, 0f, 0f, 0f);
            e.PlaceOnGround(Piece("command room"), -10f, 8f, 0f, 0f, 0f);   // 指挥室（ARC-R352 堡垒必须有）：放在最后，前面零件的序号不变
            return e.ToBlueprint();
        }

        /// <summary>出生点旁边一块不碰进攻方落点的地方。</summary>
        static Vec2 Site(float dx, float dz)
        {
            Vec2 s = Terrain.LandformSpawn(R.Landform, R.ArenaSize, R.TerrainSeed, R.Land);
            return new Vec2((float)Math.Round(s.X) + dx, (float)Math.Round(s.Z) + dz);
        }

        static int[] Expected(params BlueprintPart[] parts)
        {
            var sum = new int[R.Materials.Length];
            foreach (var p in parts)
            {
                int m, c;
                if (p.Class == PartClass.Wall) { m = R.Pve.Fort.CostWallMaterial; c = R.Pve.Fort.CostWallCount; }
                else if (p.Class == PartClass.Door) { m = R.Pve.Fort.CostDoorMaterial; c = R.Pve.Fort.CostDoorCount; }
                else if (p.Class == PartClass.Facility) { m = R.Pve.Fort.CostFacilityMaterial[(int)p.Kind]; c = R.Pve.Fort.CostFacilityCount[(int)p.Kind]; }
                else { m = VehicleSpec.IsArm(p.Vehicle) ? R.Pve.Fort.CostArmMaterial : Blueprint.IsMechanismKind(p.Vehicle) ? R.Pve.Fort.CostMechanismMaterial : R.Vehicles.CostMaterial[(int)p.Vehicle]; c = R.Vehicles.CostCount[(int)p.Vehicle]; }   // TPL-R28：堡垒上的攻击组件收普通素材、活动机关收高级素材，份数照造车的表
                sum[m] += c;
            }
            return sum;
        }

        [Fact]
        public void EachPartCostsOneMaterialAndAttackComponentsOnAFortressCostTheCommonOne()
        {
            var bp = WallAndEnergy();
            Assert.Equal(Expected(bp.Parts), PartCost.Sum(bp.Parts, R));
            // 激光炮与造车是同一张价目（ARC-R315 照载具的做法，不另记一份）
            int m, c; PartCost.Of(bp.Parts[2], R, out m, out c);
            Assert.Equal(R.Pve.Fort.CostArmMaterial, m); Assert.Equal(MatchRuleSet.MatHide, m); Assert.Equal(R.Vehicles.CostCount[(int)VehicleKind.Laser], c);   // TPL-R28：原来断言的是造车的表里激光收的那种
        }

        [Fact]
        public void APlacedFortressIsTurnedMovedAndEachBuildingSitsOnTheLowestGroundUnderIt()
        {
            var bp = WallAndEnergy(); var at = Site(60f, 0f);
            var p = ZoneFort.Place(null, bp, at.X + 0.3f, at.Z - 0.2f, 1, true, R, Ground);
            Assert.True(p.Valid, string.Join("; ", p.Problems));
            Assert.Equal(4, p.Added); Assert.Equal(0, p.Removed);   // 墙、能源设施、激光炮、指挥室（ARC-R352，原来是 3）
            Assert.Equal(Expected(bp.Parts), p.Pay);   // 空地上落：全价
            // 转 90 度：编辑器里 (0, -10) 的墙到了 (at.X - 10, at.Z)；位置吸附到 1 米
            var wall = p.Result.Parts[0];
            Assert.Equal(at.X - 10f, wall.Pos.X, 3); Assert.Equal(at.Z, wall.Pos.Z, 3); Assert.Equal(90f, wall.Yaw);
            // 每栋各自贴地（R316）：墙底在它脚下最低的地面，设施底在它脚下最低的地面——地形没有整平，两处高度不同
            var baked = Bake.Run(p.Result, V(0f, 0f, 0f));
            foreach (var u in baked.Units)
                Assert.Equal(ZoneFort.LowestGround(Ground, u.Min.X, u.Min.Z, u.Max.X, u.Max.Z), u.Min.Y, 3);
            Assert.NotEqual(baked.Units[0].Min.Y, baked.Units[1].Min.Y);
            // 激光炮跟着它那一栋抬高，还粘在墙顶
            Assert.True(baked.Solids.Items[2].Touches(baked.Solids.Items[0], Bake.GlueTolerance));
        }

        [Fact]
        public void ReplacingTheWholeFortressPaysOnlyTheDifference()
        {
            var a = WallAndEnergy(); var at = Site(60f, 0f);
            var first = ZoneFort.Place(null, a, at.X, at.Z, 0, true, R, Ground).Result;
            // 同一座落在同一个地方：拆的与放的一样，一份都不花（R317“只算消耗的素材量”）
            var same = ZoneFort.Place(first, a, at.X, at.Z, 0, true, R, Ground);
            Assert.True(same.Valid); Assert.All(same.Pay, v => Assert.Equal(0, v)); Assert.Equal(4, same.Removed);
            // 换成内置的那一座：付新的、退旧的（多退少补）
            var big = Blueprints.Fort(R.Pve.Fort);
            var swap = ZoneFort.Place(first, big, at.X, at.Z, 0, true, R, Ground);
            Assert.True(swap.Valid, string.Join("; ", swap.Problems));
            var want = Expected(big.Parts); var back = Expected(a.Parts);
            for (int m = 0; m < want.Length; m++) Assert.Equal(want[m] - back[m], swap.Pay[m]);
            Assert.Equal(big.Parts.Length, swap.Result.Parts.Length);
        }

        [Fact]
        public void ASmallFortressBuiltInsideRemovesOnlyThePartsItOverlapsAndRefundsThem()
        {
            Vec2 s0 = Site(0f, 0f);
            var start = ZoneFort.Place(new Blueprint { Name = "zone" }, Blueprints.Fort(R.Pve.Fort), s0.X, s0.Z, 0, true, R, Ground).Result;   // 先在空产区里落内置的那一座
            var baked = Bake.Run(start, V(0f, 0f, 0f));
            // 内置那一座的第一块零件（一段墙）中心上放一段 4 米的墙，再在旁边空地上放一座能源设施
            var e = new VehicleEditor(true) { Name = "patch" };
            e.PlaceOnGround(Piece("wall 4 m"), 0f, 0f, 0f, 0f, 0f);
            e.PlaceOnGround(Piece("energy facility"), 30f, 30f, 0f, 0f, 0f);
            var patch = e.ToBlueprint();
            var c = baked.Solids.Items[0].Centre;
            var p = ZoneFort.Place(start, patch, c.X, c.Z, 0, false, R, Ground);
            Assert.True(p.Valid, string.Join("; ", p.Problems));
            Assert.True(p.Removed >= 1 && p.Removed < start.Parts.Length, "removed " + p.Removed);
            Assert.Equal(start.Parts.Length - p.Removed + 2, p.Result.Parts.Length);
            // 价钱 = 新放的 − 拆掉的
            var gone = start.Parts.Where(q => !p.Result.Parts.Take(start.Parts.Length - p.Removed).Contains(q)).ToArray();
            Assert.True(p.Removed == gone.Length, "removed " + p.Removed + " gone " + gone.Length + " of " + start.Parts.Length);
            var add = Expected(patch.Parts); var back = Expected(gone);
            for (int m = 0; m < add.Length; m++) Assert.Equal(add[m] - back[m], p.Pay[m]);
            // 没碰到的零件原样留着（顺序也不变）
            int k = 0;
            foreach (var q in start.Parts) if (k < start.Parts.Length - p.Removed && q.Equals(p.Result.Parts[k])) k++;
            Assert.Equal(start.Parts.Length - p.Removed, k);
        }

        [Fact]
        public void AnAttackComponentWhoseWallWasRemovedGoesTooAndIsRefunded()
        {
            var a = WallAndEnergy(); var at = Site(60f, 0f);
            var first = ZoneFort.Place(null, a, at.X, at.Z, 0, true, R, Ground).Result;
            // 在墙的一端嵌一根 2 米的柱子：墙被拆，墙顶的激光炮没碰到柱子，但没东西粘了，也拆掉
            var e = new VehicleEditor(true) { Name = "post" };
            e.PlaceOnGround(Piece("wall post 2 m"), 0f, 0f, 0f, 0f, 0f);
            var wall = first.Parts[0];
            var p = ZoneFort.Place(first, e.ToBlueprint(), wall.Pos.X - 3f, wall.Pos.Z, 0, false, R, Ground);
            Assert.Equal(2, p.Removed);
            Assert.DoesNotContain(p.Result.Parts, q => q.Class == PartClass.Vehicle);
            var back = Expected(first.Parts[0], first.Parts[2]); var add = Expected(e.ToBlueprint().Parts);
            for (int m = 0; m < add.Length; m++) Assert.Equal(add[m] - back[m], p.Pay[m]);
        }

        [Fact]
        public void RemovingADamagedPartRefundsOnlyWhatIsLeftOfItAndKeptPartsKeepTheirDamage()
        {
            var a = WallAndEnergy(); var at = Site(60f, 0f);
            var first = ZoneFort.Place(null, a, at.X, at.Z, 0, true, R, Ground).Result;
            var health = new[] { 0.5f, 1f, 0.5f, 1f };   // 墙和墙上的激光炮打掉一半（第四件是指挥室，ARC-R352）
            var e = new VehicleEditor(true) { Name = "post" };
            e.PlaceOnGround(Piece("wall post 2 m"), 0f, 0f, 0f, 0f, 0f);
            var p = ZoneFort.Place(first, e.ToBlueprint(), first.Parts[0].Pos.X - 3f, first.Parts[0].Pos.Z, 0, false, R, Ground, health);
            Assert.Equal(2, p.Removed);
            // 退：价钱 × 剩下的耐久，向下取整（Claude 先定）
            var back = new float[R.Materials.Length];
            foreach (int i in new[] { 0, 2 }) { int m, c; PartCost.Of(first.Parts[i], R, out m, out c); back[m] += c * 0.5f; }
            var add = Expected(e.ToBlueprint().Parts);
            for (int m = 0; m < add.Length; m++) Assert.Equal(add[m] - (int)Math.Floor(back[m] + 1e-4f), p.Pay[m]);
            // 留下的能源设施原来是第 1 块、指挥室原来是第 3 块（ARC-R352），新放的柱子是新的
            Assert.Equal(new[] { 1, 3, -1 }, p.OldIndex);
        }

        [Fact]
        public void AFortressWhoseCentreIsABuildingSpawnsPlayersBesideIt()
        {
            var e = new VehicleEditor(true) { Name = "one block" };
            e.PlaceOnGround(Piece("energy facility"), 0f, 0f, 0f, 0f, 0f);
            var at = Site(60f, 0f);
            var placed = ZoneFort.Place(null, e.ToBlueprint(), at.X, at.Z, 0, true, R, Ground).Result;
            var baked = Bake.Run(placed, V(0f, 0f, 0f));
            Vec2 sp = ZoneFort.SpawnPoint(baked, ZoneFort.SpawnClear);
            var b = baked.Solids.Items[0];
            Assert.False(sp.X > b.Min.X - 1f && sp.X < b.Max.X + 1f && sp.Z > b.Min.Z - 1f && sp.Z < b.Max.Z + 1f);
            Assert.True(Math.Abs(sp.X - at.X) < 8f && Math.Abs(sp.Z - at.Z) < 8f);   // 就在旁边
        }

        [Fact]
        public void UploadedBlueprintsMustUseCataloguePiecesAndFiniteNumbers()
        {
            // 代码审查 A1、A5：ARC-R248 零件使用固定尺寸
            var ok = WallAndEnergy();
            Assert.Empty(VehicleEditor.UploadProblems(ok, true, R));
            var big = Blueprint.Parse(ok.ToText()); big.Parts[0].Half = V(40f, 3f, 1f);   // 目录里没有 80 米的墙
            Assert.Contains(VehicleEditor.UploadProblems(big, true, R), p => p.Contains("catalogue"));
            var car = new VehicleEditor(false);
            Assert.Contains(VehicleEditor.UploadProblems(Vehicles.Buggy(), false, R), p => p.Contains("catalogue"));   // 内置的小车不是用目录搭的
            string text = ok.ToText();
            Assert.Throws<FormatException>(() => Blueprint.Parse(text.Replace(" 3 ", " NaN ")));
            Assert.Throws<FormatException>(() => Blueprint.Parse(text.Replace(" 3 ", " Infinity ")));
            Assert.Throws<FormatException>(() => FloatText.Parse("1e999", "x"));
            Assert.Equal(1.5f, FloatText.Parse("1.5", "x"));
        }

        [Fact]
        public void TheWholeZoneIsBuildableExceptTheAttackersLandingGroundAndTheEdge()
        {
            var a = WallAndEnergy();
            float x0, z0, x1, z1; ZoneFort.LandingPatch(R, out x0, out z0, out x1, out z1);
            var onLanding = ZoneFort.Place(null, a, (x0 + x1) * 0.5f, (z0 + z1) * 0.5f, 0, true, R, Ground);
            Assert.Contains(onLanding.Problems, s => s.Contains("landing ground"));
            var atEdge = ZoneFort.Place(null, a, 4f, R.ArenaSize * 0.5f, 0, true, R, Ground);
            Assert.Contains(atEdge.Problems, s => s.Contains("outside the zone"));
            // 离出生点很远的地方也行（不再限于 48 米的地块）
            Vec2 s0 = Terrain.LandformSpawn(R.Landform, R.ArenaSize, R.TerrainSeed, R.Land);
            float fx = s0.X < R.ArenaSize * 0.5f ? s0.X + 200f : s0.X - 200f;
            var far = ZoneFort.Place(null, a, fx, s0.Z, 0, true, R, Ground);
            Assert.True(far.Valid, string.Join("; ", far.Problems));
        }

        [Fact]
        public void AnOldBuildingKeepsItsInnerLevelWhileSomeOfItStands()
        {
            var e = new VehicleEditor(true) { Name = "levelled" };
            int w1 = e.PlaceOnGround(Piece("wall 8 m"), 0f, -10f, 0f, 0f, 0f);
            Vec3 hit, n;
            Assert.Equal(w1, e.Ray(V(4.5f, 1f, -10f), V(-1f, 0f, 0f), out hit, out n));
            e.Attach(Piece("wall 8 m"), w1, n, hit, 0f, 0f, 0f);   // 接在右端：两段连成一栋
            e.PlaceOnGround(Piece("energy facility"), 0f, 6f, 0f, 0f, 0f);
            e.PlaceOnGround(Piece("command room"), -10f, 6f, 0f, 0f, 0f);   // ARC-R352 堡垒必须有指挥室
            var bp = e.ToBlueprint();
            bp.Inner = new[] { new BuildingLevel { Part = 0, Entry = InnerEntry.WallPanel, Level = "side-test" } };
            var at = Site(60f, 0f);
            var first = ZoneFort.Place(null, bp, at.X, at.Z, 0, true, R, Ground);
            Assert.True(first.Valid, string.Join("; ", first.Problems));
            // 拆掉挂关卡的那一段（第 0 块）：关卡跟着同一栋剩下的那段走
            var post = new VehicleEditor(true) { Name = "post" };
            post.PlaceOnGround(Piece("wall post 2 m"), 0f, 0f, 0f, 0f, 0f);
            var w = first.Result.Parts[0];
            var p = ZoneFort.Place(first.Result, post.ToBlueprint(), w.Pos.X, w.Pos.Z, 0, false, R, Ground);
            Assert.True(p.Valid, string.Join("; ", p.Problems));
            Assert.Single(p.Result.Inner);
            Assert.Equal("side-test", p.Result.Inner[0].Level);
            Assert.Equal(PartClass.Wall, p.Result.Parts[p.Result.Inner[0].Part].Class);
        }

        // 占下来的那一座还缺指挥室、能源（占领时一栋一栋当场建的，TPL-R25）：局外“加建”放一座合规的蓝图（自带能源和指挥室）就补上了，落完的那一座能开对局（ARC-R360）
        [Fact]
        public void AClaimedFortressMissingItsCommandRoomIsCompletedByBuildingInside()
        {
            var e = new VehicleEditor(true) { Name = "walls only" };
            e.PlaceOnGround(Piece("wall 8 m"), 0f, 0f, 0f, 0f, 0f);
            var walls = ZoneFort.Place(new Blueprint { Name = "zone" }, e.ToBlueprint(), Site(-60f, 0f).X, Site(-60f, 0f).Z, 0, false, R, Ground);
            Assert.False(walls.Valid);   // 只有一段墙：局外摆不成这样（缺能源、指挥室）……
            Assert.Contains(FortSpec.NeedsCommandRoom, walls.Spec.Missing);
            Assert.Equal(walls.Spec.Problems.Count, walls.Spec.Missing.Count);   // ……只差“还缺东西”那几条：占领时当场建出来的就是这样（存进产区、游历得了）
            Assert.Throws<ArgumentException>(() => Forts.RegisterZone(walls.Result, R));   // 开对局不行
            var done = ZoneFort.Place(walls.Result, WallAndEnergy(), Site(60f, 0f).X, Site(60f, 0f).Z, 0, false, R, Ground);
            Assert.True(done.Valid, string.Join("; ", done.Problems));
            Assert.Equal(0, done.Removed); Assert.Equal(walls.Result.Parts.Length + WallAndEnergy().Parts.Length, done.Result.Parts.Length);   // 原来那段墙还在
            Assert.Equal(Expected(WallAndEnergy().Parts), done.Pay);   // 只付新放的
            Forts.RegisterZone(done.Result, R);   // 补齐了：能开对局
            // 单独一个指挥室的蓝图存不了（编辑器里存的蓝图要合规，缺能源），所以补的时候用自带能源和指挥室的那种
            var lone = new VehicleEditor(true) { Name = "command only" };
            lone.PlaceOnGround(Piece("command room"), 0f, 0f, 0f, 0f, 0f);
            Assert.False(lone.FortSpec(R).Valid);
        }

        [Fact]
        public void ANewZoneHasNoFortressItsFirstOneIsPaidInFullAndAMatchThereIsLostAtTimeUp()
        {
            // ARC-R320：新产区里没有初始堡垒，打怪攒够素材再建；空产区写出来、读回来还是空的
            var empty = new Blueprint { Name = "zone" };
            var back = Blueprint.Parse(empty.ToText());
            Assert.Empty(back.Parts);
            var first = ZoneFort.Place(back, WallAndEnergy(), Site(60f, 0f).X, Site(60f, 0f).Z, 0, false, R, Ground);
            Assert.True(first.Valid, string.Join("; ", first.Problems)); Assert.Equal(0, first.Removed);
            Assert.Equal(Expected(WallAndEnergy().Parts), first.Pay);
            // 没有堡垒的 PvE：土著照样来；时间到算失败（ARC-R322），地上没捡的消失
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 3, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true,
                Tuning = new[] { "Pve.Fort.Layout=" + Forts.None, "Pve.MatchSec=20", "Pve.BossLastSec=5", "Pve.Animals.FirstSec=1000", "Pve.HurricaneEverySec=1000" } });
            Assert.Equal(0, Simulation.FortBuildingCount(r));
            var s = new Simulation(r);
            Assert.False(s.Terrain.HasFort); Assert.Equal(0, s.Terrain.FortBuildings);
            Vec2 spawn = Terrain.LandformSpawn(r.Landform, r.ArenaSize, r.TerrainSeed, r.Land);
            Assert.Equal(spawn.X, s.Terrain.FortCentre.X); Assert.Equal(spawn.X, r.Factions[0].Spawn.X);
            int me = s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle);
            s.Pickups[s.PickupCount++] = new Pickup { Pos = new Vec2(s.E[me].M.Pos.X + 40f, s.E[me].M.Pos.Z), Dim = (byte)(Pickup.MaterialBase + MatchRuleSet.MatCore), Count = 4, DieTick = int.MaxValue };
            for (int k = 0; k < 30 * r.TickHz && !s.Ended; k++) s.Step();
            Assert.True(s.Ended); Assert.Equal(PvePhase.Lost, s.Phase);
            Assert.Equal(0, s.LandlordMaterials[MatchRuleSet.MatCore]);
        }

        [Fact]
        public void InAZoneNobodyOwnsTheUnpickedLootVanishesEvenWhenTheDefendersWin()
        {
            // ARC-R319：“没捡的归产区地主，产区不属于任何玩家的话没捡的就消失”
            foreach (bool owned in new[] { true, false })
            {
                var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 3, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true,
                    Tuning = new[] { "Pve.HasLandlord=" + (owned ? "true" : "false"), "Pve.MatchSec=20", "Pve.BossLastSec=5", "Pve.Animals.FirstSec=1000", "Pve.SpawnBasePerSec=0", "Pve.SpawnRampPerMin=0", "Pve.EliteEverySec=1000", "Pve.HurricaneEverySec=1000" } });
                var s = new Simulation(r);
                int me = s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle);
                s.Pickups[s.PickupCount++] = new Pickup { Pos = new Vec2(s.E[me].M.Pos.X + 25f, s.E[me].M.Pos.Z), Dim = (byte)(Pickup.MaterialBase + MatchRuleSet.MatCore), Count = 5, DieTick = int.MaxValue };
                for (int k = 0; k < 30 * r.TickHz && !s.Ended; k++) s.Step();
                Assert.True(s.Ended); Assert.Equal(PvePhase.TimeUp, s.Phase);
                Assert.Equal(owned ? 5 : 0, s.LandlordMaterials[MatchRuleSet.MatCore]);
                Assert.Equal(owned ? 0 : 5, s.LootVanished);
            }
        }

        [Fact]
        public void TheMatchPutsTheZoneFortressWhereItStandsWithoutFlatteningAndPlayersStartAtIt()
        {
            var a = WallAndEnergy(); var at = Site(80f, 40f);
            var placed = ZoneFort.Place(null, a, at.X, at.Z, 0, true, R, Ground).Result;
            string name = Forts.RegisterZone(placed, R);
            Assert.StartsWith(Forts.ZonePrefix, name);
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 3, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, Tuning = new[] { "Pve.Fort.Layout=" + name } });
            var s = new Simulation(r);
            var t = s.Terrain;
            Assert.True(t.HasFort); Assert.Equal(placed.Parts.Length, t.Fort.Parts.Length);
            for (int i = 0; i < placed.Parts.Length; i++) { Assert.Equal(placed.Parts[i].Pos.X, t.Fort.Solids.Items[i].Centre.X, 3); Assert.Equal(placed.Parts[i].Pos.Y, t.Fort.Solids.Items[i].Centre.Y, 3); }
            Vec2 c; float half; ZoneFort.Extent(t.Fort, out c, out half);
            Assert.Equal(c.X, t.FortCentre.X, 3); Assert.Equal(half, t.FortHalf, 3);
            // 出生点：外包范围的正中心压着零件时挪到最近的空地（代码审查 B3）
            Vec2 sp = r.Factions[0].Spawn;
            Assert.Equal(ZoneFort.SpawnPoint(t.Fort, ZoneFort.SpawnClear).X, sp.X, 3); Assert.Equal(ZoneFort.SpawnPoint(t.Fort, ZoneFort.SpawnClear).Z, sp.Z, 3);
            foreach (var b in t.Fort.Solids.Items) Assert.False(sp.X > b.Min.X - 1f && sp.X < b.Max.X + 1f && sp.Z > b.Min.Z - 1f && sp.Z < b.Max.Z + 1f);
            // 每栋建筑的实体在它自己的墙脚（代码审查 B2）
            for (int k = 0; k < t.FortBuildings; k++) Assert.Equal(t.Fort.Units[k].Min.Y, s.E[s.FortBuildingEntity(k)].M.Y);
            // 没有整平：离开零件的地方高度场与只有地貌时一样
            for (int k = 0; k < 20; k++) { float x = c.X - 30f + k * 3f, z = c.Z + 30f; Assert.Equal(Ground.FieldHeight(x, z), t.FieldHeight(x, z)); }
            // 落在进攻方落点上的登记不了（登记时按产区的规矩查）
            float lx0, lz0, lx1, lz1; ZoneFort.LandingPatch(R, out lx0, out lz0, out lx1, out lz1);
            var bad = ZoneFort.Place(null, a, (lx0 + lx1) * 0.5f, (lz0 + lz1) * 0.5f, 0, true, R, Ground).Result;
            Assert.Throws<ArgumentException>(() => Forts.RegisterZone(bad, R));
        }
    }
}
