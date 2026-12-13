// 载具编辑器（V1c；ARC-R226 同一个编辑器、R228 三轴可转、粘表面、R248 零件固定尺寸、R249 存在蓝图里）：
// 界面只把鼠标、键盘翻译成这里的操作，所以搭一辆车的整个过程都能在这里跑。
using System;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class VehicleEditorTests
    {
        static int Piece(string name) { return Array.FindIndex(VehicleEditor.Catalogue, p => p.Name == name); }
        static Vec3 V(float x, float y, float z) { return new Vec3(x, y, z); }

        [Fact]
        public void BuildingACarOutOfFixedSizePartsByClickingFacesGivesAValidWheeledVehicle()
        {
            var e = new VehicleEditor { Name = "my car" };
            int plate = e.PlaceOnGround(Piece("body plate 2x0.5x2"), 0.1f, -0.1f, 0f, 0f, 0f);
            Assert.Equal(0f, e.Parts[plate].Pos.X); Assert.Equal(0.25f, e.Parts[plate].Pos.Y);   // 吸到格子上，底面在地面上
            // 从正上方往下点板子的顶面：粘一个驾驶座
            Vec3 hit, n;
            Assert.Equal(plate, e.Ray(V(0f, 10f, 0f), V(0f, -1f, 0f), out hit, out n));
            Assert.Equal(1f, n.Y, 4); Assert.Equal(0.5f, hit.Y, 4);
            int seat = e.Attach(Piece("driver seat"), plate, n, hit, 0f, 0f, 0f);
            Assert.Equal(0.5f + 0.4f, e.Parts[seat].Pos.Y, 4);                                    // 正好坐在板子上面
            // 从两侧点板子的侧面：四个角各粘一个轮子（固定尺寸，不能拉）
            foreach (float x in new[] { -0.75f, 0.75f })
                foreach (float side in new[] { -1f, 1f })
                {
                    Assert.Equal(plate, e.Ray(V(x, 0.25f, side * 10f), V(0f, 0f, -side), out hit, out n));
                    Assert.Equal(side, n.Z, 4);
                    int w = e.Attach(Piece("wheel"), plate, n, hit, 0f, 0f, 0f);
                    Assert.Equal(side * (1f + 0.2f), e.Parts[w].Pos.Z, 4);
                    Assert.Equal(VehicleEditor.Catalogue[Piece("wheel")].Half.X, e.Parts[w].Half.X);
                }
            var bp = e.ToBlueprint();
            Assert.Equal("my_car", bp.Name);
            var spec = VehicleSpec.Of(bp, new VehicleRules());
            Assert.True(spec.Valid, string.Join("; ", spec.Problems));
            Assert.Equal(VehicleKind.Wheel, spec.Move);
            float lowest = float.MaxValue; foreach (var p in bp.Parts) lowest = Math.Min(lowest, p.Pos.Y - VehicleEditor.Extent(p, V(0f, 1f, 0f)));
            Assert.Equal(0f, lowest, 4);                                                           // 蓝图里车底在地面上
            // 存成文本再读回来编辑：逐字相同；编号由内容算出来
            string text = bp.ToText();
            var back = VehicleEditor.FromBlueprint(Blueprint.Parse(text)).ToBlueprint();
            Assert.Equal(text, back.ToText());
            Assert.Equal(bp.ContentId(), back.ContentId());
            Assert.Equal(16, bp.ContentId().Length);
            // 试开：登记的名字就是试验场规则集的后半截，规则集里多停这一辆
            string reg = Vehicles.Register(bp, new VehicleRules());
            Assert.Equal(Vehicles.RegisteredPrefix + bp.ContentId(), reg);
            var r = MatchRuleSet.Create(MatchRuleSet.VehicleYardPrefix + reg);
            int builtIn = MatchRuleSet.Create("vehicle-yard").Yard.Units.Length;
            Assert.Equal(builtIn + 1, r.Yard.Units.Length);
            Assert.Equal(text, r.Units[r.Yard.Units[builtIn]].Vehicle.ToText());
            var s = new Simulation(MatchRuleSet.Create(MatchRuleSet.VehicleYardPrefix + reg, r.Params));
            int parked = 0; for (int i = 0; i < s.Count; i++) if (s.E[i].IsCar) parked++;
            Assert.Equal(builtIn + 1, parked);
        }

        // 轮子点在侧面的不同高度上：底面都对齐到车最低的那一点，四个都贴地、都托重（Claude 先定，ARC-R232、R237）
        [Fact]
        public void WheelsClickedAtDifferentHeightsAllEndUpOnTheGround()
        {
            var e = new VehicleEditor();
            int plate = e.PlaceOnGround(Piece("body plate 2x0.5x2"), 0f, 0f, 0f, 0f, 0f);
            Vec3 hit, n;
            e.Ray(V(0f, 10f, 0f), V(0f, -1f, 0f), out hit, out n); e.Attach(Piece("driver seat"), plate, n, hit, 0f, 0f, 0f);
            float[] heights = { 0.05f, 0.45f, 0.3f, 0.1f };
            int k = 0;
            foreach (float x in new[] { -0.75f, 0.75f })
                foreach (float side in new[] { -1f, 1f })
                {
                    Assert.Equal(plate, e.Ray(V(x, heights[k++], side * 10f), V(0f, 0f, -side), out hit, out n));
                    int w = e.Attach(Piece("wheel"), plate, n, hit, 0f, 0f, 0f);
                    Assert.Equal(0.4f, e.Parts[w].Pos.Y, 4);                                          // 底面在地面上（和板子的底一样高）
                }
            var spec = e.Spec(new VehicleRules());
            Assert.True(spec.Valid, string.Join("; ", spec.Problems));
            int touching = 0; foreach (bool c in spec.Contact) if (c) touching++;
            Assert.Equal(4, touching);
        }

        // ARC-R228：三个轴都能转，一下 45 度，细调 5 度；转过的零件贴面时按转过之后的大小算
        [Fact]
        public void PartsTurnOnThreeAxesAndAttachByTheirTurnedSize()
        {
            var e = new VehicleEditor();
            int b = e.PlaceOnGround(Piece("body block 1x1x1"), 0f, 0f, 0f, 0f, 0f);
            int leg = e.PlaceOnGround(Piece("leg"), 3f, 0f, 0f, 0f, 0f);
            e.Rotate(leg, 2, false, false); e.Rotate(leg, 2, false, false);                     // 滚转两下：躺平（90 度）
            Assert.Equal(90f, e.Parts[leg].Roll);
            e.Rotate(leg, 0, true, true);                                                        // 偏航反着细调一下
            Assert.Equal(-VehicleEditor.FineStep, e.Parts[leg].Yaw);
            e.Rotate(leg, 1, false, false);
            Assert.Equal(VehicleEditor.RotateStep, e.Parts[leg].Pitch);
            for (int k = 0; k < 8; k++) e.Rotate(leg, 1, false, false);                          // 转一整圈回到同一个角度
            Assert.Equal(VehicleEditor.RotateStep, e.Parts[leg].Pitch, 3);
            // 躺平的腿粘在方块的 +x 面上：沿 x 伸出去的是它的长边（0.7）
            var flat = e.Attached(Piece("leg"), b, V(1f, 0f, 0f), V(0.5f, 0.5f, 0f), 0f, 0f, 90f);
            Assert.Equal(0.5f + 0.7f, flat.Pos.X, 3);
            var upright = e.Attached(Piece("leg"), b, V(1f, 0f, 0f), V(0.5f, 0.5f, 0f), 0f, 0f, 0f);
            Assert.Equal(0.5f + 0.2f, upright.Pos.X, 3);
            e.Remove(leg);
            Assert.Single(e.Parts);
            // 射线没碰到东西
            Vec3 hit, n;
            Assert.Equal(-1, e.Ray(V(10f, 10f, 10f), V(0f, 1f, 0f), out hit, out n));
        }
    }
}
