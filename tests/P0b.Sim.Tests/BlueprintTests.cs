// 蓝图与定型（统一架构 A2，ARC-01、ARC-03、ARC-R02、R06、R15）。
using System;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class BlueprintTests
    {
        static BlueprintPart Part(PartClass c, float x, float y, float z, float hx, float hy, float hz, float yaw = 0f, int group = -1)
        {
            return new BlueprintPart { Class = c, Group = group, Pos = new Vec3(x, y, z), Half = new Vec3(hx, hy, hz), Yaw = yaw };
        }

        // BLD-18“独立建筑指连成一体的一组零件”；ARC-R15“就算粘在一起也是两个入口，这时算是两个独立建筑重叠摆放”
        [Fact]
        public void PartsGluedTogetherAreOneBuildingButAWallAndAFacilityStayTwoEvenWhenGlued()
        {
            var bp = new Blueprint { Name = "t", Parts = new[]
            {
                Part(PartClass.Wall, 0f, 1f, 0f, 2f, 1f, 0.5f),                 // 0：一段墙
                Part(PartClass.Wall, 3.2f, 1f, -0.8f, 2f, 1f, 0.5f, 45f),       // 1：斜着接在它的一头（碰在一起）
                Part(PartClass.Wall, 20f, 1f, 0f, 2f, 1f, 0.5f),                // 2：远处另一段墙
                Part(PartClass.Facility, 0f, 1f, 1.5f, 1f, 1f, 1f),             // 3：贴着第 0 段墙的一座设施
                Part(PartClass.Facility, 0f, 3f, 1.5f, 1f, 1f, 1f),             // 4：摞在它上面的另一座设施
                Part(PartClass.Facility, 30f, 1f, 0f, 1f, 1f, 1f, 0f, 7),       // 5、6：一座由两块零件拼成的设施（同一个分组）
                Part(PartClass.Facility, 32f, 1f, 0f, 1f, 1f, 1f, 0f, 7),
            } };
            var baked = Bake.Run(bp, new Vec3(100f, 5f, 100f));
            Assert.Equal(7, baked.Solids.Items.Length);
            // ARC-R39：“功能设施每个都是独立一栋”——摞在一起的两座设施是两栋；用分组写成一组的两块零件是一栋
            Assert.Equal(5, baked.Units.Length);
            Assert.Equal(new[] { 0, 0, 1, 2, 3, 4, 4 }, baked.UnitOfSolid);
            Assert.Equal(PartClass.Wall, baked.Units[0].Class); Assert.Equal(PartClass.Wall, baked.Units[1].Class); Assert.Equal(PartClass.Facility, baked.Units[2].Class);
            Assert.Equal(new[] { 3 }, baked.Units[2].Solids); Assert.Equal(new[] { 5, 6 }, baked.Units[4].Solids);
            // 摆到了 origin：上面那座设施的顶在 5 + 4
            Assert.Equal(9f, baked.Units[3].Max.Y, 4); Assert.Equal(5f, baked.Units[2].Min.Y, 4);
            float y; Assert.True(baked.Solids.GroundBelow(100f, 101.5f, 50f, out y)); Assert.Equal(9f, y, 4);
            // 斜着的那段墙是按它自己的角度挡人的（ARC-R01）
            Assert.True(baked.Solids.Items[1].AxisX.Z != 0f);
            // 差一点没碰上（隔 0.5 米）就是两栋
            bp.Parts[1].Pos = new Vec3(6f, 1f, 3.5f);
            Assert.Equal(6, Bake.Run(bp, new Vec3(0f, 0f, 0f)).Units.Length);
            Assert.Throws<ArgumentException>(() => Bake.Run(new Blueprint { Name = "empty" }, new Vec3(0f, 0f, 0f)));
        }

        [Fact]
        public void ABlueprintSavedAsTextReadsBackIdenticalAndBakesTheSame()
        {
            var bp = new Blueprint { Name = "keep", Version = 7, Parts = new[]
            {
                new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = new Vec3(1.25f, 0.1f, -3.7f), Half = new Vec3(2f, 1.5f, 0.333f), Yaw = 37.5f, Pitch = -12f, Roll = 4.25f },
                new BlueprintPart { Class = PartClass.Facility, Group = 3, Pos = new Vec3(-8f, 2f, 9.001f), Half = new Vec3(1f, 2f, 1f) },
            } };
            string text = bp.ToText();
            var back = Blueprint.Parse(text);
            Assert.Equal("keep", back.Name); Assert.Equal(7, back.Version); Assert.Equal(2, back.Parts.Length);
            Assert.Equal(text, back.ToText());
            for (int i = 0; i < 2; i++)
            {
                Assert.Equal(BitConverter.SingleToInt32Bits(bp.Parts[i].Half.Z), BitConverter.SingleToInt32Bits(back.Parts[i].Half.Z));
                Assert.Equal(BitConverter.SingleToInt32Bits(bp.Parts[i].Yaw), BitConverter.SingleToInt32Bits(back.Parts[i].Yaw));
                Assert.Equal(bp.Parts[i].Group, back.Parts[i].Group); Assert.Equal(bp.Parts[i].Class, back.Parts[i].Class);
            }
            var a = Bake.Run(bp, new Vec3(0f, 0f, 0f)); var b = Bake.Run(back, new Vec3(0f, 0f, 0f));
            Assert.Equal(BitConverter.SingleToInt32Bits(a.Solids.Items[0].AxisX.Y), BitConverter.SingleToInt32Bits(b.Solids.Items[0].AxisX.Y));
            Assert.Throws<FormatException>(() => Blueprint.Parse("part wall -1 0 0 0 1 1 1 0 0 0\n"));
            Assert.Throws<FormatException>(() => Blueprint.Parse("blueprint x 1\npart roof -1 0 0 0 1 1 1 0 0 0\n"));
            Assert.Throws<FormatException>(() => Blueprint.Parse("blueprint x 1\npart wall -1 0 0\n"));
        }

        // ARC-R298（用户 2026-12-13）：载具的攻击组件做成堡垒零件。Claude 先定的做法：一件攻击组件算它粘着的那一栋（零件次序最靠前的那块外墙或功能设施），
        // 碰着两栋也不把两栋连成一栋；没粘着任何建筑就报错；这一栋是哪一类按它里面的建筑零件，不按攻击组件
        [Fact]
        public void AFortWeaponBelongsToTheFirstBuildingItTouchesAndAFloatingOneIsRefused()
        {
            var bp = new Blueprint { Name = "arms", Parts = new[] {
                Part(PartClass.Wall, 0f, 1f, 0f, 2f, 1f, 0.5f),                 // 0：一段墙
                Part(PartClass.Facility, 0f, 1f, 3f, 1f, 1f, 1f),               // 1：离它 1.5 米的一座设施（不碰）
                new BlueprintPart { Class = PartClass.Vehicle, Vehicle = VehicleKind.Laser, Group = -1, Pos = new Vec3(0f, 2.2f, 0f), Half = new Vec3(0.3f, 0.2f, 0.2f) },   // 2：墙顶上一门激光炮
                new BlueprintPart { Class = PartClass.Vehicle, Vehicle = VehicleKind.Cannon, Group = -1, Pos = new Vec3(0f, 1f, 1.5f), Half = new Vec3(0.5f, 0.25f, 1f) },  // 3：夹在墙和设施中间、两边都碰着的火炮
            } };
            var baked = Bake.Run(bp, new Vec3(0f, 0f, 0f));
            Assert.Equal(2, baked.Units.Length);                              // 火炮碰着两栋，也没把墙和设施连成一栋
            Assert.Equal(new[] { 0, 1, 0, 0 }, baked.UnitOfSolid);           // 两件都算墙那一栋：墙在零件次序里排在设施前面
            Assert.Equal(PartClass.Wall, baked.Units[0].Class); Assert.Equal(PartClass.Facility, baked.Units[1].Class);
            Assert.True(Bake.IsAttachment(baked.Parts[2]) && Bake.IsAttachment(baked.Parts[3]) && !Bake.IsAttachment(baked.Parts[0]));
            // 悬在半空、什么都不碰的攻击组件不行
            bp.Parts[2].Pos = new Vec3(0f, 6f, 0f);
            Assert.Throws<ArgumentException>(() => Bake.Run(bp, new Vec3(0f, 0f, 0f)));
            // 载具的蓝图（全是载具零件）照旧：攻击组件按载具的粘法连在车身上
            var car = new Blueprint { Name = "car", Parts = new[] {
                new BlueprintPart { Class = PartClass.Vehicle, Vehicle = VehicleKind.Body, Group = -1, Pos = new Vec3(0f, 1f, 0f), Half = new Vec3(1f, 0.5f, 1f) },
                new BlueprintPart { Class = PartClass.Vehicle, Vehicle = VehicleKind.Laser, Group = -1, Pos = new Vec3(0f, 1.7f, 0f), Half = new Vec3(0.3f, 0.2f, 0.2f) },
            } };
            Assert.Single(Bake.Run(car, new Vec3(0f, 0f, 0f)).Units);
        }

        // 用户 2026-12-12 06:57：现有 PvE 堡垒里放“一座能源设施 + 一座机器人车间”。外墙与只有方墙时一模一样；设施各自一栋（ARC-R39）
        [Fact]
        public void ThePlayedPveFortIsTheWallsPlusOneEnergyFacilityAndOneWorkshop()
        {
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 5, DynamicJoin = true, CivLevel = 1, Party = 1 });
            var t = new Simulation(r).Terrain; var f = r.Pve.Fort;
            var walls = Bake.Run(Blueprints.PveFort(f), new Vec3(t.FortCentre.X, t.FortBase, t.FortCentre.Z));
            Assert.Equal(8, t.FortBuildings); Assert.Equal(28, t.Fort.Solids.Items.Length);   // 八段墙、每栋外墙墙角上四件攻击组件（ARC-R298，原来是 10：没有攻击组件）、四座设施（ARC-R352 加了指挥室，ARC-R385 加了载具车间；原来是 7 栋 27 块）
            for (int b = 0; b < 4; b++)
            {
                Assert.Equal(PartClass.Wall, t.Fort.Units[b].Class); Assert.Equal(FacilityKind.None, t.Fort.Units[b].Kind);
                Assert.Equal(walls.Units[b].Min.X, t.Fort.Units[b].Min.X); Assert.Equal(walls.Units[b].Max.Z, t.Fort.Units[b].Max.Z);
            }
            Assert.Equal(PartClass.Facility, t.Fort.Units[4].Class); Assert.Equal(FacilityKind.Energy, t.Fort.Units[4].Kind);
            Assert.Equal(PartClass.Facility, t.Fort.Units[5].Class); Assert.Equal(FacilityKind.Workshop, t.Fort.Units[5].Kind);
            // 能源设施在西南，车间在东北；都在墙里面，都不压着四个门到正中的直路
            Assert.True(t.Fort.Units[4].Max.X < t.FortCentre.X - f.GateHalfWidth && t.Fort.Units[4].Max.Z < t.FortCentre.Z - f.GateHalfWidth);
            Assert.True(t.Fort.Units[5].Min.X > t.FortCentre.X + f.GateHalfWidth && t.Fort.Units[5].Min.Z > t.FortCentre.Z + f.GateHalfWidth);
            Assert.True(t.Fort.Units[5].Max.X < t.FortCentre.X + f.HalfSize - f.WallThickness);
            // 指挥室（ARC-R352）在西北，同样在墙里面、不压着门到正中的直路
            Assert.Equal(PartClass.Facility, t.Fort.Units[6].Class); Assert.Equal(FacilityKind.Command, t.Fort.Units[6].Kind);
            Assert.True(t.Fort.Units[6].Max.X < t.FortCentre.X - f.GateHalfWidth && t.Fort.Units[6].Min.Z > t.FortCentre.Z + f.GateHalfWidth);
            Assert.True(t.Fort.Units[6].Min.X > t.FortCentre.X - f.HalfSize + f.WallThickness);
            // 载具车间（ARC-R385）在东南，同样在墙里面、不压着门到正中的直路
            Assert.Equal(PartClass.Facility, t.Fort.Units[7].Class); Assert.Equal(FacilityKind.VehicleWorkshop, t.Fort.Units[7].Kind);
            Assert.True(t.Fort.Units[7].Min.X > t.FortCentre.X + f.GateHalfWidth && t.Fort.Units[7].Max.Z < t.FortCentre.Z - f.GateHalfWidth);
            Assert.True(t.Fort.Units[7].Max.X < t.FortCentre.X + f.HalfSize - f.WallThickness);
            // 种类存进蓝图的文本，读回来还在
            var back = Blueprint.Parse(Blueprints.Fort(f).ToText());
            Assert.Equal(FacilityKind.Energy, back.Parts[24].Kind); Assert.Equal(FacilityKind.Workshop, back.Parts[25].Kind); Assert.Equal(FacilityKind.Command, back.Parts[26].Kind); Assert.Equal(FacilityKind.VehicleWorkshop, back.Parts[27].Kind);   // 排在八段墙和十六件攻击组件之后（ARC-R298，原来是 8、9） Assert.Equal(PartClass.Wall, back.Parts[0].Class);
            Assert.Equal(Blueprints.Fort(f).ToText(), back.ToText());
        }

        // ARC-R203、R211（用户 2026-12-13）：建筑挂内部关卡，闯入方式由建造者给每栋选；ARC-R14：外墙挂横版、功能设施挂箱庭
        [Fact]
        public void EveryBuildingOfThePveFortHasAnInnerLevelOfTheRightKindAndItSurvivesTheText()
        {
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 5, DynamicJoin = true, CivLevel = 1, Party = 1 });
            var t = new Simulation(r).Terrain;
            for (int b = 0; b < 4; b++) Assert.Equal("side-test", t.Fort.Units[b].InnerLevel);
            Assert.Equal("box-test", t.Fort.Units[4].InnerLevel); Assert.Equal("box-test", t.Fort.Units[5].InnerLevel);
            Assert.Equal(InnerEntry.HiddenDoor, t.Fort.Units[4].InnerEntry); Assert.Equal(InnerEntry.Blast, t.Fort.Units[5].InnerEntry);
            Assert.Equal(InnerEntry.WallPanel, t.Fort.Units[0].InnerEntry);
            Bake.CheckInnerLevels(t.Fort, SolidLevels.Blueprint);   // 对得上：不报错
            var text = Blueprints.Fort(r.Pve.Fort).ToText();
            Assert.Contains("inner 24 door box-test", text); Assert.Contains("inner 25 blast box-test", text);   // 两座设施排在八段墙和十六件攻击组件之后（ARC-R298，原来是 8、9） Assert.Contains("inner 0 panel side-test", text);
            var back = Blueprint.Parse(text);
            Assert.Equal(text, back.ToText());
            var baked = Bake.Run(back, new Vec3(0f, 0f, 0f));
            Assert.Null(t.Fort.Units[6].InnerLevel);   // 指挥室不挂内部关卡（ARC-R354）
            for (int b = 0; b < 7; b++) { Assert.Equal(t.Fort.Units[b].InnerLevel, baked.Units[b].InnerLevel); Assert.Equal(t.Fort.Units[b].InnerEntry, baked.Units[b].InnerEntry); }
        }

        [Fact]
        public void AnInnerLevelThatDoesNotFitItsBuildingIsRefused()
        {
            Func<BuildingLevel[], Blueprint> bp = inner => new Blueprint
            {
                Name = "t", Parts = new[] { Part(PartClass.Wall, 0f, 1f, 0f, 2f, 1f, 0.5f), Part(PartClass.Wall, 2.5f, 1f, 0f, 0.5f, 1f, 2f), Part(PartClass.Facility, 10f, 1f, 10f, 2f, 1f, 2f) },
                Inner = inner,
            };
            // 外墙挂箱庭、设施挂横版：查的时候报错（ARC-R14）
            Assert.Throws<ArgumentException>(() => Bake.CheckInnerLevels(Bake.Run(bp(new[] { new BuildingLevel { Part = 0, Entry = InnerEntry.HiddenDoor, Level = "box-test" } }), new Vec3(0f, 0f, 0f)), SolidLevels.Blueprint));
            Assert.Throws<ArgumentException>(() => Bake.CheckInnerLevels(Bake.Run(bp(new[] { new BuildingLevel { Part = 2, Entry = InnerEntry.HiddenDoor, Level = "side-test" } }), new Vec3(0f, 0f, 0f)), SolidLevels.Blueprint));
            // 不认识的关卡：报错
            Assert.Throws<ArgumentException>(() => Bake.CheckInnerLevels(Bake.Run(bp(new[] { new BuildingLevel { Part = 2, Entry = InnerEntry.HiddenDoor, Level = "no-such-level" } }), new Vec3(0f, 0f, 0f)), SolidLevels.Blueprint));
            // 一栋只挂一张：两块粘在一起的外墙是同一栋，两条都指它就报错
            Assert.Throws<ArgumentException>(() => Bake.Run(bp(new[] { new BuildingLevel { Part = 0, Entry = InnerEntry.HiddenDoor, Level = "side-test" }, new BuildingLevel { Part = 1, Entry = InnerEntry.Blast, Level = "side-test" } }), new Vec3(0f, 0f, 0f)));
            // 指到不存在的零件、关卡名带空格、用传送装置进建筑：报错
            Assert.Throws<ArgumentException>(() => Bake.Run(bp(new[] { new BuildingLevel { Part = 3, Entry = InnerEntry.HiddenDoor, Level = "side-test" } }), new Vec3(0f, 0f, 0f)));
            Assert.Throws<ArgumentException>(() => Bake.Run(bp(new[] { new BuildingLevel { Part = 0, Entry = InnerEntry.HiddenDoor, Level = "side test" } }), new Vec3(0f, 0f, 0f)));
            Assert.Throws<ArgumentException>(() => Bake.Run(bp(new[] { new BuildingLevel { Part = 0, Entry = InnerEntry.Teleporter, Level = "side-test" } }), new Vec3(0f, 0f, 0f)));
            Assert.Throws<FormatException>(() => Blueprint.Parse("blueprint t 1\npart wall -1 0 1 0 2 1 0.5 0 0 0\ninner 0 hammer side-test\n"));
            // 对的那几种：两栋外墙之一挂横版、设施挂箱庭，不报错；没挂的那栋是 null
            var ok = Bake.Run(bp(new[] { new BuildingLevel { Part = 1, Entry = InnerEntry.WallPanel, Level = "side-test" }, new BuildingLevel { Part = 2, Entry = InnerEntry.Blast, Level = "box-test" } }), new Vec3(0f, 0f, 0f));
            Bake.CheckInnerLevels(ok, SolidLevels.Blueprint);
            Assert.Equal(2, ok.Units.Length); Assert.Equal("side-test", ok.Units[0].InnerLevel);
            var none = Bake.Run(bp(new BuildingLevel[0]), new Vec3(0f, 0f, 0f));
            Assert.Null(none.Units[0].InnerLevel);
        }

        // ARC-R39（用户 2026-12-12 00:22）：“围墙只要连在一起就算一栋”——PvE 堡垒的围墙被四个门断成四个拐角，所以是四栋外墙。
        // 围墙现在就是这份蓝图定型出来的方块体（原来写在格子里的那条路已经删掉）：墙占的地方按 FortRules 的尺寸逐点核对
        [Fact]
        public void ThePveFortIsTheBuiltInBlueprintFourWallBuildingsWithAGateInEachSide()
        {
            // 这里查的是那圈方墙本身（布局 walls）；现有玩法的堡垒在它里面多两座设施，见下一个测试
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 5, DynamicJoin = true, CivLevel = 1, Party = 1, Tuning = new[] { "Pve.Fort.Layout=walls" } });
            var s = new Simulation(r); var t = s.Terrain; var f = r.Pve.Fort;
            Assert.True(t.HasFort);
            Assert.Equal(4, t.FortBuildings); Assert.Equal(24, t.Fort.Solids.Items.Length);   // 八段墙加十六件攻击组件（ARC-R298，原来是 8）
            foreach (var u in t.Fort.Units)
            {
                Assert.Equal(PartClass.Wall, u.Class); Assert.Equal(6, u.Solids.Length);   // 两段墙加墙角上的四件攻击组件：攻击组件算它粘着的那一栋（ARC-R298，原来是 2）
                // 每一栋是一个拐角：整栋都在中心的同一侧（东或西、南或北），不跨过门
                Assert.True(u.Min.X >= t.FortCentre.X || u.Max.X <= t.FortCentre.X); Assert.True(u.Min.Z >= t.FortCentre.Z || u.Max.Z <= t.FortCentre.Z);
            }
            var rng = new Rng(9); int walls = 0, open = 0;
            float span = f.HalfSize + 6f;
            for (int k = 0; k < 20000; k++)
            {
                float dx = rng.Range(-span, span), dz = rng.Range(-span, span), y = t.FortBase + rng.Range(0.05f, f.WallHeight - 0.05f);
                float ax = Math.Abs(dx), az = Math.Abs(dz);
                bool ring = ax < f.HalfSize && az < f.HalfSize && (ax >= f.HalfSize - f.WallThickness || az >= f.HalfSize - f.WallThickness);
                bool corner = ax >= f.HalfSize - f.WallThickness && az >= f.HalfSize - f.WallThickness;
                bool gate = !corner && (ax < f.GateHalfWidth || az < f.GateHalfWidth);
                bool want = ring && !gate;
                Assert.True(want == t.Solids.Contains(new Vec3(t.FortCentre.X + dx, y, t.FortCentre.Z + dz)), "at " + dx + "," + dz + " from the centre the rules say " + (want ? "wall" : "open") + " and the terrain says the opposite");
                if (want) walls++; else open++;
            }
            Assert.True(walls > 1000 && open > 1000, walls + " wall samples, " + open + " open samples");
            // 墙顶以上没有墙；不再有写在格子里的墙
            Assert.False(t.Solids.Contains(new Vec3(t.FortCentre.X + f.HalfSize - 1f, t.FortBase + f.WallHeight + 0.1f, t.FortCentre.Z + 10f)));
            Assert.Equal(0, t.Kind((int)(t.FortCentre.X + f.HalfSize - 1f), (int)(t.FortCentre.Z + 10f)));
        }

        // ARC-R40、R41、R44（用户 2026-12-12 00:22）：“建筑单位被打到75% 50% 25%不同程度露出内部结构……0%时完全被摧毁，也就是一个地基废墟”
        // “围墙血量也是按堡垒用生命值除以总建筑数量来平均分配的，也就是说玩家在产区里的建筑越多，每个围墙的血量就越低”
        [Fact]
        public void ABuildingsHealthIsAnEvenShareOfTheFortsAndItsDamageShowsInFourStages()
        {
            Assert.Equal(20000f, BuildingHealth.PerBuilding(80000f, 4));
            Assert.Equal(8000f, BuildingHealth.PerBuilding(80000f, 10));
            Assert.Throws<ArgumentException>(() => BuildingHealth.PerBuilding(80000f, 0));
            Assert.Equal(0, BuildingHealth.Stage(1f)); Assert.Equal(0, BuildingHealth.Stage(0.76f));
            Assert.Equal(1, BuildingHealth.Stage(0.75f)); Assert.Equal(1, BuildingHealth.Stage(0.51f));
            Assert.Equal(2, BuildingHealth.Stage(0.5f)); Assert.Equal(2, BuildingHealth.Stage(0.26f));
            Assert.Equal(3, BuildingHealth.Stage(0.25f)); Assert.Equal(3, BuildingHealth.Stage(0.001f));
            Assert.Equal(4, BuildingHealth.Stage(0f));
        }
    }
}
