// 编辑器的堡垒模式（ARC-R299）、能放什么（R301）、限制（R302）、建房时选堡垒（R303）。
// 与载具编辑器同一个编辑器（VehicleEditor）：这里把搭一座堡垒、验证、登记、开一局 PvE 的整个过程跑一遍。
using System;
using Xunit;
using static StarStaker.Sim.Tests.FortPieces;

namespace StarStaker.Sim.Tests
{
    public class FortEditorTests
    {
        static Vec3 V(float x, float y, float z) { return new Vec3(x, y, z); }
        static readonly MatchRuleSet Rules = MatchRuleSet.Create("pve-zone");

        /// <summary>一座最小的堡垒：一段 8 米的墙，墙顶一门激光炮、一个转动关节；墙后面一座能源设施。</summary>
        internal static VehicleEditor SmallFort()
        {
            var e = new VehicleEditor(true) { Name = "small fort" };
            int wall = e.PlaceOnGround(Piece("wall 8 m"), 0f, -10f, 0f, 0f, 0f);
            e.PlaceOnGround(Piece("energy facility"), 0f, 0f, 0f, 0f, 0f);
            Vec3 hit, n;
            Assert.Equal(wall, e.Ray(V(1f, 20f, -10f), V(0f, -1f, 0f), out hit, out n));
            e.Attach(Piece("laser cannon"), wall, n, hit, 0f, 0f, 0f);
            Assert.Equal(wall, e.Ray(V(-2f, 20f, -10f), V(0f, -1f, 0f), out hit, out n));
            e.Attach(Piece("hinge (door, turns 90)"), wall, n, hit, 0f, 0f, 0f);
            e.PlaceOnGround(Piece("command room"), -10f, 8f, 0f, 0f, 0f);   // 指挥室（ARC-R352 堡垒必须有）：放在最后，前面零件的序号不变
            return e;
        }

        [Fact]
        public void TheFortressModeIsTheSameEditorWithItsOwnPartsAndBuildingsMayGoOnTheGroundAnyTime()
        {
            var e = new VehicleEditor(true);
            Assert.True(e.Fortress); Assert.Equal("my-fortress", e.Name);
            Assert.Same(VehicleEditor.FortCatalogue, e.Pieces);
            Assert.False(new VehicleEditor().Fortress); Assert.Same(VehicleEditor.Catalogue, new VehicleEditor().Pieces);
            // ARC-R301：外墙段、功能设施、攻击组件、门和机关；没有移动组件、驾驶座、车身
            foreach (var p in VehicleEditor.FortCatalogue)
                Assert.True(p.Class != PartClass.Vehicle || Bake.IsAttachment(new BlueprintPart { Class = PartClass.Vehicle, Vehicle = p.Kind }), p.Name);
            Assert.Contains(VehicleEditor.FortCatalogue, p => p.Class == PartClass.Facility && p.Facility == FacilityKind.Energy);
            Assert.Contains(VehicleEditor.FortCatalogue, p => p.Class == PartClass.Facility && p.Facility == FacilityKind.Workshop);
            Assert.Contains(VehicleEditor.FortCatalogue, p => p.Kind == VehicleKind.Hinge);
            // 外墙段、设施每一件都能直接放在地上；攻击组件、机构不行（要粘在建筑上）
            e.PlaceOnGround(Piece("wall 4 m"), 5f, 5f, 0f, 0f, 0f);
            Assert.True(e.GroundPiece(Piece("wall 8 m"))); Assert.True(e.GroundPiece(Piece("robot workshop")));
            Assert.False(e.GroundPiece(Piece("cannon"))); Assert.False(e.GroundPiece(Piece("slider (moves 1 m)")));
            // 载具模式照旧：只有第一件放在地上
            var car = new VehicleEditor();
            Assert.True(car.GroundPiece(0)); car.PlaceOnGround(0, 0f, 0f, 0f, 0f, 0f); Assert.False(car.GroundPiece(0));
        }

        [Fact]
        public void AFortressKeepsItsPositionsAroundTheCentreAndReadsBackAsAFortress()
        {
            var e = SmallFort();
            var bp = e.ToBlueprint();
            // 不挪原点：编辑器里的原点就是堡垒的中心（载具会挪到车底中心）
            for (int i = 0; i < bp.Parts.Length; i++) Assert.Equal(e.Parts[i].Pos.Z, bp.Parts[i].Pos.Z);
            Assert.Equal(PartClass.Wall, bp.Parts[0].Class); Assert.Equal(FacilityKind.Energy, bp.Parts[1].Kind); Assert.Equal(PartClass.Facility, bp.Parts[1].Class);
            Assert.Equal(VehicleKind.Laser, bp.Parts[2].Vehicle);
            var back = VehicleEditor.FromBlueprint(Blueprint.Parse(bp.ToText()));
            Assert.True(back.Fortress);
            Assert.Equal(bp.ToText(), back.ToBlueprint().ToText());
            Assert.False(VehicleEditor.FromBlueprint(Vehicles.Buggy()).Fortress);
        }

        // ARC-R302（用户 2026-12-14）：“必须有一座能源设施,耗电不能超过发电,先不限制”
        [Fact]
        public void AFortressNeedsAnEnergyFacilityAndMustNotNeedMorePowerThanItMakes()
        {
            var e = SmallFort();
            var s = e.FortSpec(Rules);
            Assert.True(s.Valid, string.Join("; ", s.Problems));
            // 墙一栋（激光炮、关节都算它的）、能源设施一栋、指挥室一栋（ARC-R352）
            Assert.Equal(3, s.Buildings); Assert.Equal(1, s.Walls); Assert.Equal(2, s.Facilities); Assert.Equal(1, s.Energy); Assert.Equal(1, s.Commands);
            Assert.Equal(Rules.Pve.Fort.EnergyOutput, s.Supply);
            Assert.Equal(Rules.Vehicles.Power[(int)VehicleKind.Laser] + Rules.Vehicles.Power[(int)VehicleKind.Hinge], s.Demand);   // 门和机关也耗电（与载具“会动的机关都耗电”一样，Claude 先定）
            // 没有能源设施：不行
            var noEnergy = SmallFort(); noEnergy.Remove(1);
            Assert.Contains(noEnergy.FortSpec(Rules).Problems, p => p.Contains("energy facility"));
            // 耗电超过发电：不行（把发电调小来试，不在测试里堆几十门炮）
            var weak = MatchRuleSet.Create("pve-zone"); weak.Pve.Fort.EnergyOutput = 1f;
            var w = e.FortSpec(weak);
            Assert.False(w.Valid); Assert.Contains(w.Problems, p => p.Contains("power"));
        }

        [Fact]
        public void FortressPartsMustBeFortressPartsAttachedAndWhatLimitsAFortressIsItsNumberOfParts()
        {
            // 载具的零件（轮子）放不上堡垒
            var bp = SmallFort().ToBlueprint();
            var parts = new System.Collections.Generic.List<BlueprintPart>(bp.Parts);
            parts.Add(new BlueprintPart { Class = PartClass.Vehicle, Vehicle = VehicleKind.Wheel, Group = -1, Pos = V(0f, 4.4f, -10f), Half = V(0.4f, 0.4f, 0.2f) });
            Assert.Contains(FortSpec.Of(new Blueprint { Name = "x", Parts = parts.ToArray() }, Rules).Problems, p => p.Contains("wheel"));
            // 悬空的激光炮：不行（Bake 报的那一条）
            parts = new System.Collections.Generic.List<BlueprintPart>(bp.Parts);
            var laser = parts[2]; laser.Pos = V(laser.Pos.X, laser.Pos.Y + 5f, laser.Pos.Z); parts[2] = laser;
            Assert.Contains(FortSpec.Of(new Blueprint { Name = "x", Parts = parts.ToArray() }, Rules).Problems, p => p.Contains("not attached"));
            // 搭出原来的 48 米地块：行（STN-R126.1“让玩家搭出更大的堡垒，只要给单个堡垒限定部件数量上限就可以了”；原来断言不行）
            var e = SmallFort();
            e.PlaceOnGround(Piece("wall 4 m"), Rules.Pve.Fort.HalfSize + 3f, 0f, 0f, 0f, 0f);
            Assert.DoesNotContain(e.FortSpec(Rules).Problems, p => p.Contains("too far"));
            // 地图上装不下的那么远：不行
            e.PlaceOnGround(Piece("wall 4 m"), FortSpec.MaxHalf, 0f, 0f, 0f, 0f);
            Assert.Contains(e.FortSpec(Rules).Problems, p => p.Contains("too far from the fortress centre"));
            // 件数：正好 MaxParts 件行，多一件不行
            e = SmallFort();
            for (int k = e.Parts.Count; k < FortSpec.MaxParts; k++) e.PlaceOnGround(Piece("wall 8 m"), -80f + k % 20 * 8f, 20f + k / 20 * 4f, 0f, 0f, 0f);
            Assert.DoesNotContain(e.FortSpec(Rules).Problems, p => p.Contains("holds at most"));
            e.PlaceOnGround(Piece("wall 8 m"), 0f, -40f, 0f, 0f, 0f);
            Assert.Contains(e.FortSpec(Rules).Problems, p => p.Contains("one fortress holds at most " + FortSpec.MaxParts));
            // 空的：不行
            Assert.False(new VehicleEditor(true).FortSpec(Rules).Valid);
        }

        // ARC-R303（用户 2026-12-14：“建房时可以选”）：登记一座玩家的堡垒，规则集用 Pve.Fort.Layout = fort:编号 选它，对局里就是这一座
        [Fact]
        public void ARegisteredFortressIsWhatThePveMatchBuildsWhenTheRuleSetPicksIt()
        {
            var e = SmallFort(); e.Name = "match fort";
            var bp = e.ToBlueprint();
            string name = Forts.Register(bp, Rules);
            Assert.Equal(Forts.RegisteredPrefix + bp.ContentId(), name);
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 3, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, Tuning = new[] { "Pve.Fort.Layout=" + name } });
            var s = new Simulation(r);
            var t = s.Terrain;
            Assert.Equal(3, t.FortBuildings);
            Assert.Equal(PartClass.Wall, t.Fort.Units[0].Class); Assert.Equal(FacilityKind.Energy, t.Fort.Units[1].Kind); Assert.Equal(FacilityKind.Command, t.Fort.Units[2].Kind);
            Assert.Equal(bp.Parts.Length, t.Fort.Solids.Items.Length);
            // 墙在中心的南边 10 米（编辑器里摆在哪个方位，对局里就在堡垒中心的哪个方位）
            float cz = (t.Fort.Units[0].Min.Z + t.Fort.Units[0].Max.Z) * 0.5f;
            Assert.Equal(t.FortCentre.Z - 10f, cz, 1);
            Assert.Equal(Simulation.FortBuildingCount(r), t.FortBuildings);
            s.Step(); s.Step();
            Assert.Equal(e.FortSpec(Rules).Supply, s.PowerSupply); Assert.Equal(e.FortSpec(Rules).Demand, s.PowerDemand);
            Assert.True(s.FortBuildingWorking(0) && s.FortBuildingWorking(1));
            // 没登记过的：说清楚要先取回来登记
            var ex = Assert.Throws<ArgumentException>(() => Blueprints.Fort(new FortRules { Layout = Forts.RegisteredPrefix + "0123456789abcdef" }));
            Assert.Contains("not registered", ex.Message);
            // 不合规矩的登记不了
            Assert.Throws<ArgumentException>(() => Forts.Register(new VehicleEditor(true).ToBlueprint(), Rules));
        }

        // ARC-R203、R211（建造者给每栋选关卡和闯入方式）、ARC-R14（外墙挂横版、功能设施挂箱庭）：编辑器堡垒模式里给建筑挂内部关卡
        [Fact]
        public void EachBuildingOfAPlayerFortressCanCarryAnInnerLevelOfTheRightKind()
        {
            var e = SmallFort();   // 0 墙、1 能源设施、2 激光炮（在墙上）、3 关节（在墙上）
            // 选中墙上的激光炮挂关卡：挂的是它粘着的那一栋墙
            e.SetInner(2, InnerEntry.WallPanel, "side-test");
            Assert.Equal(0, e.InnerOf(0)); Assert.Equal(0, e.InnerOf(3)); Assert.Equal(-1, e.InnerOf(1));
            e.SetInner(1, InnerEntry.Blast, "box-test");
            // 同一栋再挂一次是换掉，不是加一条
            e.SetInner(0, InnerEntry.HiddenDoor, "lift-test");
            Assert.Equal(2, e.Inner.Count);
            var spec = e.FortSpec(Rules, SolidLevels.Blueprint);
            Assert.True(spec.Valid, string.Join("; ", spec.Problems)); Assert.Equal(2, spec.WithLevels);
            // 存进蓝图、读回来还在；定型出来的建筑挂着它
            var bp = e.ToBlueprint();
            var back = VehicleEditor.FromBlueprint(Blueprint.Parse(bp.ToText()));
            Assert.Equal(2, back.Inner.Count);
            var baked = Bake.Run(bp, V(0f, 0f, 0f));
            Assert.Equal("lift-test", baked.Units[0].InnerLevel); Assert.Equal(InnerEntry.HiddenDoor, baked.Units[0].InnerEntry);
            Assert.Equal("box-test", baked.Units[1].InnerLevel); Assert.Equal(InnerEntry.Blast, baked.Units[1].InnerEntry);
            // 外墙挂箱庭不行（ARC-R14）；没有这张关卡也不行
            e.SetInner(0, InnerEntry.HiddenDoor, "box-test");
            Assert.Contains(e.FortSpec(Rules, SolidLevels.Blueprint).Problems, p => p.Contains("ARC-R14"));
            e.SetInner(0, InnerEntry.HiddenDoor, "no-such-level");
            Assert.Contains(e.FortSpec(Rules, SolidLevels.Blueprint).Problems, p => p.Contains("not known"));
            // 取下
            e.SetInner(3, InnerEntry.HiddenDoor, null);
            Assert.Equal(-1, e.InnerOf(0)); Assert.Single(e.Inner);
            // 传送装置不是建筑能选的闯入方式（ARC-R202）；名字里不能有空格；载具没有内部关卡
            Assert.Throws<ArgumentException>(() => e.SetInner(0, InnerEntry.Teleporter, "side-test"));
            Assert.Throws<ArgumentException>(() => e.SetInner(0, InnerEntry.HiddenDoor, "two words"));
            Assert.Throws<InvalidOperationException>(() => new VehicleEditor().SetInner(0, InnerEntry.HiddenDoor, "side-test"));
        }

        [Fact]
        public void DeletingPartsKeepsEachInnerLevelOnItsBuildingAndTwoLevelsCannotShareOneBuilding()
        {
            var e = SmallFort();
            Vec3 hit, n;
            // 墙的东头再接一段 4 米墙：还是一栋
            Assert.Equal(0, e.Ray(V(10f, 3f, -10f), V(-1f, 0f, 0f), out hit, out n));
            int more = e.Attach(Piece("wall 4 m"), 0, n, hit, 0f, 0f, 0f);
            e.SetInner(0, InnerEntry.WallPanel, "side-test");   // 用第 0 块（第一段墙）指这一栋
            e.SetInner(1, InnerEntry.Blast, "box-test");
            // 先删掉第一段墙上粘着的激光炮、关节（不然删墙以后它们悬空），编号 2、3；墙 0、设施 1、新墙 more 还在
            e.Remove(3); e.Remove(2); more -= 2;
            // 删掉第 0 块：关卡改指同一栋里还在的那段墙，后面的编号往前挪
            e.Remove(0);
            Assert.Equal(2, e.Inner.Count);
            int wallLevel = e.Inner.FindIndex(b => b.Level == "side-test"), boxLevel = e.Inner.FindIndex(b => b.Level == "box-test");
            Assert.Equal(more - 1, e.Inner[wallLevel].Part); Assert.Equal(0, e.Inner[boxLevel].Part);
            var spec = e.FortSpec(Rules, SolidLevels.Blueprint);
            Assert.True(spec.Valid, string.Join("; ", spec.Problems));
            // 这一栋的最后一段墙也删了：关卡跟着取下
            e.Remove(more - 1);
            Assert.Single(e.Inner); Assert.Equal("box-test", e.Inner[0].Level);
            // 两栋墙各挂一张，后来接成一栋：验证报出来（一栋只能挂一张）
            var f = new VehicleEditor(true);
            f.PlaceOnGround(Piece("energy facility"), 0f, 0f, 0f, 0f, 0f);
            f.PlaceOnGround(Piece("command room"), 0f, 10f, 0f, 0f, 0f);   // ARC-R352 堡垒必须有指挥室
            int a = f.PlaceOnGround(Piece("wall 4 m"), -10f, -10f, 0f, 0f, 0f), b2 = f.PlaceOnGround(Piece("wall 4 m"), -2f, -10f, 0f, 0f, 0f);
            f.SetInner(a, InnerEntry.HiddenDoor, "side-test"); f.SetInner(b2, InnerEntry.HiddenDoor, "lift-test");
            Assert.True(f.FortSpec(Rules, SolidLevels.Blueprint).Valid);
            Assert.Equal(a, f.Ray(V(-4f, 3f, -10f), V(-1f, 0f, 0f), out hit, out n));   // 第一段墙的东头
            f.Attach(Piece("wall 4 m"), a, n, hit, 0f, 0f, 0f);                          // 中间补一段，三段连成一栋
            Assert.Contains(f.FortSpec(Rules, SolidLevels.Blueprint).Problems, p => p.Contains("one building, one level"));
        }

        // 产区闲逛（安保测试，ARC-R13、R216）也能用玩家的堡垒：进它挂的内部关卡
        [Fact]
        public void APlayerFortressWithInnerLevelsOpensItsEntrancesInAZoneVisit()
        {
            var e = SmallFort(); e.Name = "visit fort";
            e.SetInner(0, InnerEntry.WallPanel, "side-test");
            string name = Forts.Register(e.ToBlueprint(), Rules);
            var r = MatchRuleSet.Create("zone-visit", new MatchParams { Seed = 2, TerrainSeed = 1, DynamicJoin = true, Tuning = new[] { "Pve.Fort.Layout=" + name } });
            var s = new Simulation(r);
            var u = s.Terrain.Fort.Units;
            Assert.Equal("side-test", u[0].InnerLevel); Assert.Null(u[1].InnerLevel);
            s.Step();
            Assert.True(Simulation.EntranceOpenFor(r, s.Terrain, 0, s.Terrain.FortBuildingAlive(0), s.FortDown[0]));
            Assert.False(Simulation.EntranceOpenFor(r, s.Terrain, 1, s.Terrain.FortBuildingAlive(1), s.FortDown[1]));   // 没挂关卡：没有入口
        }
    }
}
