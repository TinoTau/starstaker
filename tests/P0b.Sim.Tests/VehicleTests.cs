// 载具搭建第一段 V1a（ARC-R227、R229）：载具的蓝图、验证、由零件算出的性能。
using System;
using System.Linq;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class VehicleTests
    {
        static readonly VehicleRules R = new VehicleRules();
        static BlueprintPart P(VehicleKind k, float x, float y, float z, float hx, float hy, float hz)
        {
            return new BlueprintPart { Class = PartClass.Vehicle, Vehicle = k, Group = -1, Pos = new Vec3(x, y, z), Half = new Vec3(hx, hy, hz) };
        }

        // BLD-01 四种移动组件；P6 连成一体、有驾驶座、有移动组件、重量与承载相符
        [Fact]
        public void TheFourBuiltInVehiclesAreValidAndEachMovesItsOwnWay()
        {
            var buggy = VehicleSpec.Of(Vehicles.Buggy(), R); var crawler = VehicleSpec.Of(Vehicles.Crawler(), R);
            var walker = VehicleSpec.Of(Vehicles.Walker(), R); var skimmer = VehicleSpec.Of(Vehicles.Skimmer(), R);
            foreach (var v in new[] { buggy, crawler, walker, skimmer }) Assert.True(v.Valid, v.Blueprint.Name + ": " + string.Join("; ", v.Problems));
            Assert.Equal(VehicleKind.Wheel, buggy.Move); Assert.Equal(VehicleKind.Track, crawler.Move); Assert.Equal(VehicleKind.Leg, walker.Move); Assert.Equal(VehicleKind.Hover, skimmer.Move);
            // 轮子最快、步足最慢；步足迈得最高、爬得最陡；只有浮空器过得了水（坡度、水都不管）
            Assert.True(buggy.Speed > skimmer.Speed && skimmer.Speed > crawler.Speed && crawler.Speed > walker.Speed);
            Assert.True(walker.StepHeight > crawler.StepHeight && crawler.StepHeight > buggy.StepHeight);
            Assert.True(walker.MaxSlope > crawler.MaxSlope && crawler.MaxSlope > buggy.MaxSlope);
            Assert.True(skimmer.Hover && skimmer.HoverHeight > 0f); Assert.False(buggy.Hover);
            // 都是小号（最长的一边不超过 4 米）；驾驶座在车身上面；耐久按重量
            foreach (var v in new[] { buggy, crawler, walker, skimmer }) { Assert.Equal(VehicleSize.Small, v.Size); Assert.True(v.Seat.Y > 1f); Assert.True(v.MaxShield > 0f); }
            Assert.True(crawler.Mass > buggy.Mass); Assert.True(crawler.MaxShield > buggy.MaxShield);
            // 载得越重越慢
            Assert.InRange(buggy.Load, 0.01f, 1f);
            Assert.Equal(R.Speed[(int)VehicleKind.Wheel] * (1f - R.LoadSlowdown * buggy.Load), buggy.Speed, 4);
        }

        [Fact]
        public void AVehicleThatBreaksTheBuildingRulesSaysWhy()
        {
            Func<BlueprintPart[], VehicleSpec> spec = parts => VehicleSpec.Of(new Blueprint { Name = "t", Parts = parts }, R);
            var body = P(VehicleKind.Body, 0f, 0.9f, 0f, 1.5f, 0.3f, 1f);
            var seat = P(VehicleKind.Seat, 0f, 1.6f, 0f, 0.4f, 0.4f, 0.4f);
            var wheel = P(VehicleKind.Wheel, -1.1f, 0.4f, -1.2f, 0.4f, 0.4f, 0.2f);
            Assert.Contains(spec(new[] { body, wheel }).Problems, p => p.Contains("driver seat"));
            Assert.Contains(spec(new[] { body, seat }).Problems, p => p.Contains("at least one wheel"));
            Assert.Contains(spec(new[] { body, seat, seat, wheel }).Problems, p => p.Contains("one driver seat only"));
            Assert.Contains(spec(new[] { body, seat, wheel, P(VehicleKind.Wheel, 9f, 0.4f, 9f, 0.4f, 0.4f, 0.2f) }).Problems, p => p.Contains("not all attached"));
            Assert.Contains(spec(new[] { P(VehicleKind.Body, 0f, 1.2f, 0f, 1.5f, 0.6f, 1f), seat, wheel }).Problems, p => p.Contains("too heavy"));   // 一个轮子托不动一大块车身
            Assert.Contains(spec(new[] { P(VehicleKind.Body, 0f, 0.9f, 0f, 9f, 0.3f, 1f), P(VehicleKind.Seat, 0f, 1.6f, 0f, 0.4f, 0.4f, 0.4f), P(VehicleKind.Track, 0f, 0.3f, -1.3f, 9f, 0.3f, 0.3f), P(VehicleKind.Track, 0f, 0.3f, 1.3f, 9f, 0.3f, 0.3f), P(VehicleKind.Track, 0f, 0.3f, 0f, 9f, 0.3f, 0.3f) }).Problems, p => p.Contains("too big"));
            Assert.Contains(VehicleSpec.Of(new Blueprint { Name = "t", Parts = new[] { new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = new Vec3(0f, 1f, 0f), Half = new Vec3(1f, 1f, 1f) } } }, R).Problems, p => p.Contains("vehicle parts only"));
            Assert.Contains(spec(new BlueprintPart[0]).Problems, p => p.Contains("needs parts"));
        }

        // BLD-07：蓝图保存形状布局与配置——载具的零件写进同一种蓝图文本，读回来逐字相同、算出来的性能相同
        [Fact]
        public void AVehicleBlueprintSurvivesTheTextAndRegistersUnderAContentName()
        {
            foreach (var bp in new[] { Vehicles.Buggy(), Vehicles.Crawler(), Vehicles.Walker(), Vehicles.Skimmer() })
            {
                string text = bp.ToText();
                Assert.Contains("seat", text);
                var back = Blueprint.Parse(text);
                Assert.Equal(text, back.ToText());
                Assert.Equal(VehicleSpec.Of(bp, R).Speed, VehicleSpec.Of(back, R).Speed);
            }
            Assert.Contains("part wheel -1", Vehicles.Buggy().ToText());
            string name = Vehicles.Register(Vehicles.Walker(), R);
            Assert.Equal(name, Vehicles.Register(Blueprint.Parse(Vehicles.Walker().ToText()), R));   // 同一份内容同一个名字
            Assert.Equal(Vehicles.Walker().ToText(), Vehicles.Blueprint(name).ToText());
            Assert.Throws<ArgumentException>(() => Vehicles.Register(new Blueprint { Name = "bad", Parts = new[] { P(VehicleKind.Body, 0f, 1f, 0f, 1f, 1f, 1f) } }, R));
            Assert.Throws<ArgumentException>(() => Vehicles.Blueprint("no-such-vehicle"));
            // 车身零件不能混进堡垒的设施种类；外墙、设施的文本照旧
            Assert.Throws<FormatException>(() => Blueprint.Parse("blueprint t 1\npart wagon -1 0 1 0 1 1 1 0 0 0\n"));
        }

        // ARC-R232：哪个移动组件贴地就按哪一种走，在干活的要让人看得见在动；浮空器优先。ARC-R234：装了几种移动组件，驾驶舱里就组合几种仪表盘
        [Fact]
        public void TheMoverTouchingTheGroundDecidesHowTheVehicleMovesAndHoverWins()
        {
            Func<BlueprintPart[], VehicleSpec> spec = parts => VehicleSpec.Of(new Blueprint { Name = "t", Parts = parts }, R);
            var body = P(VehicleKind.Body, 0f, 1.2f, 0f, 1.5f, 0.3f, 1f);
            var seat = P(VehicleKind.Seat, 0f, 1.9f, 0f, 0.4f, 0.4f, 0.4f);
            // 四个轮子贴地，车头两条腿悬着（底面高 0.3 米）：按轮子走，只有轮子在干活、只有轮子托重
            Func<float, BlueprintPart[]> mixed = legBottom => new[] { body, seat,
                P(VehicleKind.Wheel, -1.1f, 0.5f, -1.2f, 0.5f, 0.5f, 0.2f), P(VehicleKind.Wheel, 1.1f, 0.5f, -1.2f, 0.5f, 0.5f, 0.2f),
                P(VehicleKind.Wheel, -1.1f, 0.5f, 1.2f, 0.5f, 0.5f, 0.2f), P(VehicleKind.Wheel, 1.1f, 0.5f, 1.2f, 0.5f, 0.5f, 0.2f),
                P(VehicleKind.Leg, 1.3f, legBottom + 0.45f, -0.5f, 0.2f, 0.45f, 0.2f), P(VehicleKind.Leg, 1.3f, legBottom + 0.45f, 0.5f, 0.2f, 0.45f, 0.2f) };
            var rolling = spec(mixed(0.3f));
            Assert.True(rolling.Valid, string.Join("; ", rolling.Problems));
            Assert.Equal(VehicleKind.Wheel, rolling.Move);
            Assert.Equal(new[] { false, false, true, true, true, true, false, false }, rolling.Contact);
            Assert.Equal(new[] { VehicleKind.Wheel, VehicleKind.Leg }, rolling.Dash.ToArray());
            // 腿伸到比轮子还低：按腿走，轮子不转
            var walking = spec(mixed(-0.2f));
            Assert.Equal(VehicleKind.Leg, walking.Move);
            Assert.Equal(new[] { false, false, false, false, false, false, true, true }, walking.Contact);
            // 腿和轮子一样低（ARC-R236）：按慢的那一种（步足）走，轮子不算在干活
            var both = spec(mixed(0f));
            Assert.Equal(VehicleKind.Leg, both.Move);
            Assert.True(R.Speed[(int)VehicleKind.Leg] < R.Speed[(int)VehicleKind.Wheel]);
            Assert.Equal(new[] { false, false, false, false, false, false, true, true }, both.Contact);
            // 再加一个浮空器，不管它装在哪儿：浮空，只有浮空器在干活
            var parts = mixed(0.3f).ToList(); parts.Add(P(VehicleKind.Hover, 0f, 0.8f, 0f, 0.5f, 0.1f, 0.5f));
            var floating = spec(parts.ToArray());
            Assert.Equal(VehicleKind.Hover, floating.Move); Assert.True(floating.Hover);
            Assert.Equal(new[] { false, false, false, false, false, false, false, false, true }, floating.Contact);
            Assert.Equal(new[] { VehicleKind.Wheel, VehicleKind.Leg, VehicleKind.Hover }, floating.Dash.ToArray());
            Assert.Contains(floating.Problems, p => p.Contains("too heavy"));   // 一个浮空器托不起整辆车：只有在干活的托重
        }
    }
}
