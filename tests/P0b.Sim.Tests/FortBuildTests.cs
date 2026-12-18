// 对局里当场建造（对局模版 5b-1，TPL-R15、R16、R24）：占领无主产区时兑换一栋放在空地上。
using System;
using StarStaker.Sim;
using Xunit;

namespace P0b.Sim.Tests
{
    public class FortBuildTests
    {
        internal static Simulation Claim(out int player)
        {
            var slot = new ZoneId(0, 4);
            string name = ColonyWorld.ClaimName(slot);
            var p = MatchRuleSet.Create(name).Params; p.Seed = 3; p.DynamicJoin = true; p.CivLevel = ColonyWorld.CivLevelOf(slot); p.Party = 1;
            var s = new Simulation(MatchRuleSet.Create(name, p));
            player = s.JoinPlayer(-1, MatchRuleSet.UnitRifle); s.Step();
            var have = new int[s.Rules.Materials.Length];
            for (int m = 0; m < have.Length; m++) have[m] = 100;
            s.SetWarehouse(player, have);   // 仓库里每种 100 份：这些测试看的不是钱
            return s;
        }

        internal static Blueprint Source(Simulation s) { return PlainFort(s.Rules); }
        /// <summary>测试用的“玩家存的堡垒”：四栋外墙加四座设施，墙上不带攻击组件（攻击组件按造车的价目表另收素材，这些测试不看它）。</summary>
        internal static Blueprint PlainFort(MatchRuleSet rules)
        {
            var full = Blueprints.PveFortWithEnergyAndWorkshop(rules.Pve.Fort); var keep = new System.Collections.Generic.List<BlueprintPart>();
            foreach (var part in full.Parts) if (part.Class != PartClass.Vehicle) keep.Add(part);
            return new Blueprint { Name = "plain", Parts = keep.ToArray() };
        }
        internal static Blueprint Piece(Simulation s, bool wall)
        {
            var bp = Source(s);
            if (wall) return BuildPiece.Of(bp, PlainWall(bp, s.Rules));
            var baked = Bake.Run(bp, new Vec3(0f, 0f, 0f));
            for (int u = 0; u < baked.Units.Length; u++) if (baked.Units[u].Kind == FacilityKind.Energy) return BuildPiece.Of(bp, u);
            throw new InvalidOperationException("the test fortress has no energy facility");
        }

        /// <summary>蓝图里一栋只有外墙段的外墙（只收普通素材；带着攻击组件的那几栋还收别的）是第几栋。</summary>
        internal static int PlainWall(Blueprint bp, MatchRuleSet rules)
        {
            int n = BuildPiece.Count(bp);
            for (int u = 0; u < n; u++)
            {
                var one = BuildPiece.Of(bp, u); bool plain = true;
                foreach (var part in one.Parts) if (part.Class != PartClass.Wall) plain = false;
                if (plain) return u;
            }
            throw new InvalidOperationException("the test fortress has no building made of wall pieces only");
        }

        /// <summary>玩家附近一处放得下的空地（往外一圈圈找）。</summary>
        internal static Vec2 Spot(Simulation s, int by, Blueprint piece, float from = 10f)
        {
            var at = s.E[by].M.Pos;
            for (float r = from; r <= 19f; r += 1f)
                for (int k = 0; k < 16; k++)
                {
                    float a = k * (float)Math.PI / 8f; var p = new Vec2(at.X + r * (float)Math.Cos(a), at.Z + r * (float)Math.Sin(a));
                    if (s.CanPlaceBuilding(by, piece, p.X, p.Z, 0, out int[] pay) == null) return p;
                }
            throw new InvalidOperationException("no free spot near the player: " + s.CanPlaceBuilding(by, piece, at.X + 12f, at.Z, 0, out int[] why));
        }

        static float Full(Simulation s) { return s.Rules.Units[MatchRuleSet.UnitFortBuilding].MaxShield; }
        static int First(Simulation s) { for (int e = 0; e < s.Count; e++) if (s.E[e].Kind == EntityKind.Structure && s.E[e].Alive) return e; return -1; }

        // 放下一栋：从一成血开始，20 秒涨满；建成前挡路但不工作
        [Fact]
        public void ABuildingBoughtDuringAClaimStartsAtATenthAndFinishesInTwentySeconds()
        {
            var s = Claim(out int a);
            Assert.False(s.Terrain.HasFort); Assert.Null(s.FortLayout);
            var piece = Piece(s, false); var at = Spot(s, a, piece);
            int version = s.Terrain.Version;
            Assert.Null(s.PlaceBuilding(a, piece, at.X, at.Z, 0, out int[] pay));
            int paid = 0; foreach (int c in pay) { Assert.True(c >= 0); paid += c; }
            Assert.True(paid > 0);
            Assert.True(s.Terrain.HasFort); Assert.Equal(1, s.Terrain.FortBuildings); Assert.NotEqual(version, s.Terrain.Version);
            Assert.Equal(FacilityKind.Energy, s.Terrain.Fort.Units[0].Kind);
            int e = First(s);
            Assert.True(e >= 0);
            Assert.Equal(s.Rules.Pve.FortHealth, Full(s), 1);   // 只有一栋：整座堡垒的血都在它身上（ARC-R44）
            Assert.Equal(Full(s) * 0.1f, s.E[e].Shield, 0);
            Assert.True(s.UnderConstruction(0)); Assert.True((s.FortDown[0] & BuildingDown.Constructing) != 0);
            Assert.Equal(0f, s.PowerSupply);   // 能源设施还没建成：不供电
            // 挡路：它占的地方走不进去
            var u = s.Terrain.Fort.Units[0];
            Assert.True(s.Terrain.Fort.Solids.BlocksBody((u.Min.X + u.Max.X) * 0.5f, u.Min.Z + 0.2f, 0.3f, u.Min.Y + 0.1f, 1.8f));
            for (int t = 0; t < s.Rules.TickHz * 10; t++) s.Step();
            Assert.InRange(s.E[e].Shield, Full(s) * 0.5f, Full(s) * 0.6f);   // 10 秒：一成 + 九成的一半
            Assert.True(s.UnderConstruction(0));
            for (int t = 0; t < s.Rules.TickHz * 10 + 2; t++) s.Step();
            Assert.Equal(Full(s), s.E[e].Shield, 0);
            Assert.False(s.UnderConstruction(0)); Assert.Equal(BuildingDown.None, s.FortDown[0]);
            Assert.True(s.PowerSupply > 0f);
            Assert.False(s.Ended);
        }

        // 建造中挨打直接扣血；扣到 0 这一栋就没了，但占领没有因此失败（输赢看运输船）
        [Fact]
        public void DamageDuringConstructionComesStraightOffAndCanKillTheBuilding()
        {
            var s = Claim(out int a);
            var piece = Piece(s, true); var at = Spot(s, a, piece);
            Assert.Null(s.PlaceBuilding(a, piece, at.X, at.Z, 0, out int[] pay));
            int e = First(s); var env = s.Rules.Weapons[MatchRuleSet.WeaponEnvironment];
            float before = s.E[e].Shield;
            s.Damage(-1, -1, 0, e, env, 100f, 0, 0, -1);
            Assert.Equal(before - 100f, s.E[e].Shield, 0);
            s.Damage(-1, -1, 0, e, env, 1000000f, 0, 0, -1); s.Step();
            Assert.False(s.E[e].Alive); Assert.True(s.Terrain.FortBuildingMask.IsEmpty);
            for (int t = 0; t < s.Rules.TickHz * 25; t++) s.Step();
            Assert.False(s.E[e].Alive);   // 没了就是没了，不会自己建回来
            Assert.False(s.Ended);
        }

        // 每加一栋，全部建筑的血量上限按新的栋数平摊；老建筑按原来的百分比带过去
        [Fact]
        public void AddingABuildingSharesTheFortressHealthAndKeepsEachBuildingsPercentage()
        {
            var s = Claim(out int a);
            var wall = Piece(s, true); var at = Spot(s, a, wall);
            Assert.Null(s.PlaceBuilding(a, wall, at.X, at.Z, 0, out int[] pay));
            for (int t = 0; t < s.Rules.TickHz * 21; t++) s.Step();
            float one = Full(s); int e = First(s);
            s.Damage(-1, -1, 0, e, s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], one * 0.25f, 0, 0, -1);
            float frac = s.E[e].Shield / one;
            var energy = Piece(s, false); var at2 = Spot(s, a, energy);
            Assert.Null(s.PlaceBuilding(a, energy, at2.X, at2.Z, 0, out pay));
            Assert.Equal(2, s.Terrain.FortBuildings);
            Assert.Equal(one / 2f, Full(s), 1);
            int walls = 0, facilities = 0;
            for (int k = 0; k < 2; k++)
            {
                int b = -1, n = 0;
                for (int i = 0; i < s.Count; i++) if (s.E[i].Kind == EntityKind.Structure && s.E[i].Alive && n++ == k) b = i;
                if (s.Terrain.Fort.Units[k].Kind == FacilityKind.None) { walls++; Assert.Equal(frac, s.E[b].Shield / Full(s), 2); Assert.False(s.UnderConstruction(k)); }
                else { facilities++; Assert.Equal(0.1f, s.E[b].Shield / Full(s), 2); Assert.True(s.UnderConstruction(k)); }
            }
            Assert.Equal(1, walls); Assert.Equal(1, facilities);
        }

        // 能拆，素材全退（TPL-R24）：好的全退，打坏了的按剩下的血退；拆完上限重新平摊
        [Fact]
        public void TakingABuildingDownGivesTheMaterialsBack()
        {
            var s = Claim(out int a);
            var wall = Piece(s, true); var at = Spot(s, a, wall);
            Assert.Null(s.PlaceBuilding(a, wall, at.X, at.Z, 0, out int[] pay));
            // 刚放下（还在建、没挨打）：全退
            Assert.Null(s.RemoveBuilding(a, 0, out int[] back));
            Assert.Equal(pay, back);
            Assert.False(s.Terrain.HasFort); Assert.Null(s.FortLayout); Assert.Equal(-1, First(s));
            // 两栋，拆掉一栋：剩下那一栋拿回整座的血
            var energy = Piece(s, false);
            Assert.Null(s.PlaceBuilding(a, wall, at.X, at.Z, 0, out pay));
            var at2 = Spot(s, a, energy);
            Assert.Null(s.PlaceBuilding(a, energy, at2.X, at2.Z, 0, out int[] pay2));
            for (int t = 0; t < s.Rules.TickHz * 21; t++) s.Step();
            int w = s.Terrain.Fort.Units[0].Kind == FacilityKind.None ? 0 : 1;
            Assert.Null(s.RemoveBuilding(a, 1 - w, out back));
            Assert.Equal(pay2, back);
            Assert.Equal(1, s.Terrain.FortBuildings); Assert.Equal(s.Rules.Pve.FortHealth, Full(s), 1);
            int e = First(s);
            Assert.Equal(Full(s), s.E[e].Shield, 0);
            // 打掉一半再拆：退一半（这里一段墙一份，退不出半份：0）
            s.Damage(-1, -1, 0, e, s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], Full(s) * 0.5f, 0, 0, -1);
            Assert.Null(s.RemoveBuilding(a, 0, out back));
            int paid = 0, got = 0; foreach (int c in pay) paid += c; foreach (int c in back) got += c;
            Assert.Equal(paid / 2, got);
        }

        // 放不了的情况都说得出原因；别的对局里不能建
        [Fact]
        public void PlacementsThatCannotBeAreRefusedWithAReason()
        {
            var s = Claim(out int a);
            var wall = Piece(s, true); var here = s.E[a].M.Pos;
            Assert.Contains("too far", s.PlaceBuilding(a, wall, here.X + 40f, here.Z, 0, out int[] pay));
            float snap = s.Rules.Pve.Fort.PlaceSnap;   // 落点吸附到格子上；人站到这一栋第一块零件会落的地方再试
            var grid = new Vec2((float)Math.Round(here.X / snap) * snap, (float)Math.Round(here.Z / snap) * snap);
            var m = s.E[a].M; var keep = m; m.Pos = new Vec2(grid.X + wall.Parts[0].Pos.X, grid.Z + wall.Parts[0].Pos.Z); s.E[a].M = m;
            Assert.Equal("someone or something is in the way", s.PlaceBuilding(a, wall, grid.X, grid.Z, 0, out pay));
            s.E[a].M = keep;
            var ship = s.E[s.PveShipEntity].M.Pos;
            Assert.Equal("someone or something is in the way", s.PlaceBuilding(a, wall, ship.X - wall.Parts[0].Pos.X, ship.Z - wall.Parts[0].Pos.Z, 0, out pay));   // 压着运输船
            var at = Spot(s, a, wall);
            Assert.Null(s.PlaceBuilding(a, wall, at.X, at.Z, 0, out pay));
            Assert.Contains("it overlaps a building that is already there", s.PlaceBuilding(a, wall, at.X, at.Z, 0, out pay));       // 压着刚放的那一栋（审查第四节：原来只断言 NotNull，不看原因）
            Assert.Equal(1, s.Terrain.FortBuildings);
            Assert.Contains("no such building", s.RemoveBuilding(a, 5, out pay));
            // 拆的距离是 20 米（TPL-R31，和放的一样）：离这一栋的边超过 20 米拆不了，20 米以内能拆
            float range = s.Rules.Pve.Build.Reach; var u = s.Terrain.Fort.Units[0];
            Assert.Equal(20f, range);
            var back = s.E[a].M; var far = back; far.Pos = new Vec2(u.Max.X + range + 1f, (u.Min.Z + u.Max.Z) * 0.5f); s.E[a].M = far;
            Assert.Contains("too far: stand within 20 m of that building", s.RemoveBuilding(a, 0, out pay));
            far.Pos = new Vec2(u.Max.X + range - 1f, (u.Min.Z + u.Max.Z) * 0.5f); s.E[a].M = far;
            Assert.Null(s.RemoveBuilding(a, 0, out pay));
            s.E[a].M = back;
            var other = new Simulation(MatchRuleSet.Create("pve-zone"));
            Assert.False(other.Rules.Pve.Build.Enabled);
            Assert.Contains("does not allow building", other.PlaceBuilding(0, wall, 0f, 0f, 0, out pay));
            Assert.Throws<InvalidOperationException>(() => other.ApplyFortLayout(null, new float[0], new int[0]));
        }

        // 客户端照同一份蓝图、同一份血量、同一份进度重新定型：和服务器逐位相同
        [Fact]
        public void TwoSimulationsGivenTheSameLayoutEndUpIdentical()
        {
            var s = Claim(out int a); var c = Claim(out int a2);
            var wall = Piece(s, true); var at = Spot(s, a, wall);
            Assert.Null(s.PlaceBuilding(a, wall, at.X, at.Z, 0, out int[] pay));
            c.ApplyFortLayout(s.FortLayout, s.FortPartHealth(), s.FortPartBuildLeft());
            Assert.Equal(s.StateHash(), c.StateHash());
            for (int t = 0; t < s.Rules.TickHz * 22; t++) { s.Step(); c.Step(); }
            Assert.Equal(s.StateHash(), c.StateHash());
            Assert.Equal(s.Terrain.Fort.Solids.Items.Length, c.Terrain.Fort.Solids.Items.Length);
        }

        // 建了东西以后整局照常跑：土著来了会打建筑；自己建的全没了不算输，船被打掉才算输（TPL-R16）
        [Fact]
        public void AClaimWithBuildingsRunsOnAndIsStillLostOnlyWithTheShip()
        {
            var s = Claim(out int a);
            var wall = Piece(s, true); var at = Spot(s, a, wall);
            Assert.Null(s.PlaceBuilding(a, wall, at.X, at.Z, 0, out int[] pay));
            var energy = Piece(s, false); var at2 = Spot(s, a, energy);
            Assert.Null(s.PlaceBuilding(a, energy, at2.X, at2.Z, 0, out pay));
            float least = float.MaxValue;
            s.E[s.PveShipEntity].Shield = 1e9f;   // 这五分钟只看土著拆建筑，船不能先被打掉
            for (int t = 0; t < s.Rules.TickHz * 300 && !s.Ended; t++)
            {
                s.Step();
                if (t > s.Rules.TickHz * 25) for (int i = 0; i < s.Count; i++) if (s.E[i].Kind == EntityKind.Structure && s.E[i].Alive) least = Math.Min(least, s.E[i].Shield / Full(s));
            }
            Assert.True(least < 1f, "no native hurt a building in five minutes");
            Assert.False(s.Ended);   // 船顶得住（上面给了很厚的血）：后半段每次都跑到（审查第四节：原来船先被打掉时静默跳过）
            s.E[s.PveShipEntity].Shield = s.Rules.Units[s.E[s.PveShipEntity].Unit].MaxShield;
            var env = s.Rules.Weapons[MatchRuleSet.WeaponEnvironment];
            for (int i = 0; i < s.Count; i++) if (s.E[i].Kind == EntityKind.Structure && s.E[i].Alive) s.Damage(-1, -1, 0, i, env, 10000000f, 0, 0, -1);
            s.Step();
            Assert.True(s.Terrain.FortBuildingMask.IsEmpty); Assert.True(s.MatchRunning);
            s.Damage(-1, -1, 0, s.PveShipEntity, env, 10000000f, 0, 0, -1); s.Step();
            Assert.Equal(PvePhase.Lost, s.Phase);
        }

        // 兑换从自己的仓库扣（TPL-R21）：能花的 = 进场时仓库里的 + 这一局投进船里的 − 已经花掉的；不够放不了；拆了退给拆的人
        [Fact]
        public void BuildingIsPaidFromThePlayersOwnWarehouseAndWhatTheyPutInTheShip()
        {
            var s = Claim(out int a); int q = s.SlotOf[a];
            var wall = Piece(s, true); var energy = Piece(s, false);
            var free = Spot(s, a, wall);   // 趁仓库里有东西先找好一处放得下的地方
            s.SetWarehouse(a, new int[s.Rules.Materials.Length]);   // 空仓库
            int hide = MatchRuleSet.MatHide, core = MatchRuleSet.MatCore;
            string first = s.CanPlaceBuilding(a, wall, free.X, free.Z, 0, out int[] pay); Assert.True(first != null && first.Contains("not enough native-hide"), "got: " + first + " pay " + (pay == null ? "null" : string.Join(",", pay)));
            // 捡到的素材在船边按交互键投进去（TPL-R20）：投进去的就能花
            int wallCost = PartCost.Sum(wall.Parts, s.Rules)[hide], energyCost = PartCost.Sum(energy.Parts, s.Rules)[core], bag = wallCost + 2;
            s.MaterialsOf[q][hide] = bag; s.MaterialsOf[q][core] = energyCost;
            Assert.Equal(0, s.BuildFundsOf(q)[hide]);   // 还在背包里的不算
            s.SubmitInteract(a); s.Step();
            Assert.Equal(bag, s.BuildFundsOf(q)[hide]); Assert.Equal(energyCost, s.BuildFundsOf(q)[core]);
            var at = Spot(s, a, wall);
            Assert.Null(s.PlaceBuilding(a, wall, at.X, at.Z, 0, out pay));
            int cost = pay[hide];
            Assert.Equal(wallCost, cost);
            Assert.Equal(bag - cost, s.BuildFundsOf(q)[hide]); Assert.Equal(cost, s.BuildSpentOf[q][hide]);
            var at2 = Spot(s, a, energy);
            Assert.Null(s.PlaceBuilding(a, energy, at2.X, at2.Z, 0, out pay));
            Assert.Equal(energyCost, pay[core]); Assert.Equal(0, s.BuildFundsOf(q)[core]);
            // 高级素材花完了：再放一座设施放不了，场上还是两栋
            bool refused = false; var me = s.E[a].M.Pos;
            for (float r = 10f; r <= 19f; r += 1f)
                for (int k = 0; k < 16; k++)
                {
                    string why = s.CanPlaceBuilding(a, energy, me.X + r * (float)Math.Cos(k * Math.PI / 8), me.Z + r * (float)Math.Sin(k * Math.PI / 8), 0, out pay);
                    Assert.NotNull(why);
                    if (why.Contains("not enough native-core")) refused = true;
                }
            Assert.True(refused);
            Assert.Equal(2, s.Terrain.FortBuildings);
            // 拆掉设施：2 份高级素材退回来
            int e = s.Terrain.Fort.Units[0].Kind == FacilityKind.Energy ? 0 : 1;
            Assert.Null(s.RemoveBuilding(a, e, out int[] back));
            Assert.Equal(energyCost, s.BuildFundsOf(q)[core]); Assert.Equal(0, s.BuildSpentOf[q][core]);
            // 带出对局的还是背包里的加投进船里的（花掉的另记，打完时由服务器从仓库扣）
            Assert.Equal(bag, s.TakeHomeMaterials(q)[hide]);
        }

        // 价目（TPL-R25、R28）：外墙、门、外墙上的攻击组件收普通素材；设施、活动机关收高级素材；堡垒的零件都不收首领部位材料。造车的表没动
        [Fact]
        public void FortressPartsCostCommonOrAdvancedMaterialsOnly()
        {
            var rules = MatchRuleSet.Create("pve-zone"); int hide = MatchRuleSet.MatHide, core = MatchRuleSet.MatCore;
            var fort = Blueprints.PveFortWithEnergyAndWorkshop(rules.Pve.Fort);
            // 默认堡垒的一栋外墙：蓝图里是 2 件墙（各 1 份）+ 1 门炮（2 份）+ 3 支激光（各 2 份）＝ 10 份普通素材。按件算，不看每件多长（TPL-R31）
            var corner = PartCost.Sum(BuildPiece.Of(fort, 0).Parts, rules);
            for (int m = 0; m < corner.Length; m++) Assert.Equal(m == hide ? 10 : 0, corner[m]);
            int wm, wn;
            PartCost.Of(new BlueprintPart { Class = PartClass.Wall, Half = new Vec3(3f, 3f, 1f) }, rules, out wm, out wn); Assert.Equal(hide, wm); Assert.Equal(1, wn);
            PartCost.Of(new BlueprintPart { Class = PartClass.Wall, Half = new Vec3(12f, 3f, 1f) }, rules, out wm, out wn); Assert.Equal(1, wn);
            PartCost.Of(new BlueprintPart { Class = PartClass.Facility, Kind = FacilityKind.Energy, Half = new Vec3(3f, 2f, 3f) }, rules, out wm, out wn); Assert.Equal(core, wm); Assert.Equal(2, wn);
            var whole = PartCost.Sum(fort.Parts, rules);
            for (int m = 0; m < whole.Length; m++) Assert.True(whole[m] == 0 || m == hide || m == core, rules.Materials[m] + " is asked for");
            int mat, n;
            foreach (var k in new[] { VehicleKind.Hinge, VehicleKind.Slider, VehicleKind.Swing })
            {
                PartCost.Of(new BlueprintPart { Class = PartClass.Vehicle, Vehicle = k }, rules, out mat, out n);
                Assert.Equal(core, mat); Assert.Equal(rules.Vehicles.CostCount[(int)k], n);
            }
            PartCost.Of(new BlueprintPart { Class = PartClass.Door }, rules, out mat, out n); Assert.Equal(hide, mat);
            // 同一门炮装在载具上：也是普通素材（TPL-R32：载具收普通素材，外加一根稀有素材做的操纵杆）
            PartCost.Of(new BlueprintPart { Class = PartClass.Vehicle, Vehicle = VehicleKind.Cannon }, rules, out mat, out n, true);
            Assert.Equal(hide, mat);
        }

        // 5d 载具（TPL-R31、R32）：占领无主产区时，当场建了能源设施和载具车间以后，兑换一辆存好的载具——从自己的仓库扣普通素材和一根操纵杆（稀有素材），5 秒后能开
        [Fact]
        public void AVehicleIsExchangedAtAWorkshopBuiltDuringTheClaimAndPaidFromTheWarehouse()
        {
            var s = Claim(out int a); int q = s.SlotOf[a]; var bp = Source(s);
            int hide = MatchRuleSet.MatHide, heart = MatchRuleSet.MatHeart;
            int unit = s.Rules.AddVehicleUnit(Vehicles.Buggy());
            var cost = s.Rules.VehicleCost(Vehicles.Buggy());
            Assert.Equal(1, cost[heart]); Assert.True(cost[hide] > 0);
            // 还没有车间：造不了
            Assert.False(s.MayBuildVehicles(a)); Assert.Equal(-1, s.BuildVehicle(a, unit));
            var baked = Bake.Run(bp, new Vec3(0f, 0f, 0f));
            foreach (var kind in new[] { FacilityKind.Energy, FacilityKind.VehicleWorkshop })
                for (int u = 0; u < baked.Units.Length; u++)
                    if (baked.Units[u].Kind == kind) { var piece = BuildPiece.Of(bp, u); var at = Spot(s, a, piece); Assert.Null(s.PlaceBuilding(a, piece, at.X, at.Z, 0, out int[] pay)); }
            Assert.Equal(2, s.Terrain.FortBuildings);
            Assert.False(s.MayBuildVehicles(a));   // 车间还在建：不工作
            for (int t = 0; t < s.Rules.TickHz * 21; t++) s.Step();
            Assert.True(s.MayBuildVehicles(a));
            // 仓库里没有稀有素材：操纵杆做不出来，造不了，什么都没扣
            var have = new int[s.Rules.Materials.Length]; have[hide] = 50;
            s.SetWarehouse(a, have);
            Assert.Equal(-1, s.BuildVehicle(a, unit)); Assert.Equal(50, s.BuildFundsOf(q)[hide]);
            have[heart] = 2; s.SetWarehouse(a, have);
            int car = s.BuildVehicle(a, unit);
            Assert.True(car >= s.VehicleFirst);
            Assert.Equal(50 - cost[hide], s.BuildFundsOf(q)[hide]); Assert.Equal(1, s.BuildFundsOf(q)[heart]);
            Assert.Equal(cost[hide], s.BuildSpentOf[q][hide]);   // 记在建造的账上，打完时从仓库扣
            Assert.Equal(s.Tick + s.Rules.TickHz * 5, s.E[car].ReadyTick);   // 5 秒后能开
        }

        // 从存好的蓝图里取一栋：每栋单独成一份，零件一块不多一块不少
        [Fact]
        public void BuildPieceTakesOneBuildingOutOfASavedBlueprint()
        {
            var s = Claim(out int a); var bp = Source(s);
            int n = BuildPiece.Count(bp);
            Assert.True(n > 1);
            int parts = 0;
            for (int k = 0; k < n; k++) { var one = BuildPiece.Of(bp, k); Assert.Equal(1, BuildPiece.Count(one)); parts += one.Parts.Length; }
            Assert.Equal(bp.Parts.Length, parts);
            Assert.Throws<ArgumentException>(() => BuildPiece.Of(bp, n));
        }

        // 审查 S5：浮空组件最多 32 件（“被打掉的”是 32 位的位掩码）。多了要当成蓝图的问题拦下来，不能放下去再让模拟抛异常
        [Fact]
        public void MoreThanThirtyTwoFloatComponentsIsAProblemNotACrash()
        {
            var rules = MatchRuleSet.Create("pve-zone");
            var parts = new System.Collections.Generic.List<BlueprintPart> { new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = new Vec3(0f, 3f, 0f), Half = new Vec3(40f, 3f, 1f) } };
            for (int k = 0; k < 33; k++) parts.Add(new BlueprintPart { Class = PartClass.Vehicle, Vehicle = VehicleKind.Hover, Group = -1, Pos = new Vec3(-38.5f + 2.4f * k, 6.25f, 0f), Half = new Vec3(0.5f, 0.25f, 0.5f) });
            var problems = FortSpec.Of(new Blueprint { Name = "floats", Parts = parts.ToArray() }, rules).Problems;
            Assert.Contains("33 float components; a fortress holds at most 32", problems);
            parts.RemoveAt(parts.Count - 1);
            Assert.DoesNotContain(FortSpec.Of(new Blueprint { Name = "floats", Parts = parts.ToArray() }, rules).Problems, x => x.Contains("float components; a fortress holds"));
        }

        // 审查 S6：占领空地时建过的东西都成了废墟，土著回头去打船，不在废墟那里干站着（第二十七节第 8 条；TPL-R57 第 5 条最后打船）
        [Fact]
        public void WhenEverythingBuiltIsInRuinsTheNativesGoBackToTheShip()
        {
            var s = Claim(out int a);
            var piece = Piece(s, true);
            // 离船远一点放一段墙：人先走到离船 45 米处，在脚边放
            var ship0 = s.E[s.PveShipEntity].M.Pos; s.E[a].M.Pos = new Vec2(ship0.X + 45f, ship0.Z); s.Step();
            var at = Spot(s, a, piece, 3f);
            Assert.Null(s.PlaceBuilding(a, piece, at.X, at.Z, 0, out int[] pay));
            for (int k = 0; k < s.Rules.TickHz; k++) s.Step();
            int w = First(s); Assert.True(w >= 0);
            s.Damage(-1, -1, 0, w, s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 1e9f, 0, 0, -1);
            s.Step();
            Assert.True(s.Terrain.HasFort); Assert.True(s.Terrain.FortSiegeMask.IsEmpty);   // 只剩废墟
            s.E[a].M.Pos = new Vec2(5f, 5f);   // 人挪到角上，土著没有人可打
            var ship = s.E[s.PveShipEntity].M.Pos; var ruin = s.Terrain.FortCentre;
            for (int k = 0; k < 120 * s.Rules.TickHz; k++) { s.Step(); s.E[a].M.Pos = new Vec2(5f, 5f); if (s.Ended) break; }
            int nearShip = 0, nearRuin = 0;
            for (int e = 0; e < s.Count; e++)
            {
                if (!s.E[e].Alive || !s.E[e].Deployed || s.E[e].Faction != s.Rules.WildFaction || s.E[e].Kind != EntityKind.Monster) continue;
                if (Vec2.DistSq(s.E[e].M.Pos, ship) < 20f * 20f) nearShip++;
                if (Vec2.DistSq(s.E[e].M.Pos, ruin) < 15f * 15f) nearRuin++;   // 废墟离船 45 米：围在废墟这里的就是“干站着”的
            }
            Assert.True(nearShip > 10 * Math.Max(1, nearRuin), nearShip + " natives within 20 m of the ship, " + nearRuin + " within 15 m of the ruins");
        }
    }
}
