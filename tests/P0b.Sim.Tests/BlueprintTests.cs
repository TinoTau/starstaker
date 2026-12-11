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

        // 用户 2026-12-12 06:57：现有 PvE 堡垒里放“一座能源设施 + 一座机器人车间”。外墙与只有方墙时一模一样；设施各自一栋（ARC-R39）
        [Fact]
        public void ThePlayedPveFortIsTheWallsPlusOneEnergyFacilityAndOneWorkshop()
        {
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 5, DynamicJoin = true, CivLevel = 1, Party = 1 });
            var t = new Simulation(r).Terrain; var f = r.Pve.Fort;
            var walls = Bake.Run(Blueprints.PveFort(f), new Vec3(t.FortCentre.X, t.FortBase, t.FortCentre.Z));
            Assert.Equal(6, t.FortBuildings); Assert.Equal(10, t.Fort.Solids.Items.Length);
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
            // 种类存进蓝图的文本，读回来还在
            var back = Blueprint.Parse(Blueprints.Fort(f).ToText());
            Assert.Equal(FacilityKind.Energy, back.Parts[8].Kind); Assert.Equal(FacilityKind.Workshop, back.Parts[9].Kind); Assert.Equal(PartClass.Wall, back.Parts[0].Class);
            Assert.Equal(Blueprints.Fort(f).ToText(), back.ToText());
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
            Assert.Equal(4, t.FortBuildings); Assert.Equal(8, t.Fort.Solids.Items.Length);
            foreach (var u in t.Fort.Units)
            {
                Assert.Equal(PartClass.Wall, u.Class); Assert.Equal(2, u.Solids.Length);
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
