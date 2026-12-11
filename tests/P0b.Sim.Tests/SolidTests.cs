// 方块体的几何（ARC-04、ARC-R01）：任意朝向与轴对齐两种长方体，射线、身体、顶面高度。
using System;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class SolidTests
    {
        [Fact]
        public void AnAlignedSolidIsATurnedSolidWithNoTurnAndARayEntersItWhereExpected()
        {
            var a = Solid.Aligned(new Vec3(10f, 2f, 5f), new Vec3(1f, 2f, 3f));
            var b = Solid.Turned(new Vec3(10f, 2f, 5f), new Vec3(1f, 2f, 3f), 0f, 0f, 0f);
            Assert.Equal(a.AxisX.X, b.AxisX.X); Assert.Equal(a.Min.Z, b.Min.Z); Assert.Equal(2f, a.Min.Z); Assert.Equal(8f, a.Max.Z); Assert.Equal(4f, a.Max.Y);
            float t;
            Assert.True(a.Ray(new Vec3(0f, 1f, 5f), new Vec3(1f, 0f, 0f), 50f, out t)); Assert.Equal(9f, t, 4);
            Assert.False(a.Ray(new Vec3(0f, 1f, 5f), new Vec3(1f, 0f, 0f), 8.9f, out t));           // 够不着
            Assert.False(a.Ray(new Vec3(0f, 4.5f, 5f), new Vec3(1f, 0f, 0f), 50f, out t));          // 从顶上掠过
            Assert.True(a.Ray(new Vec3(10f, 1f, 5f), new Vec3(1f, 0f, 0f), 50f, out t)); Assert.Equal(0f, t);   // 起点在里面
            Assert.Throws<ArgumentException>(() => Solid.Aligned(new Vec3(0f, 0f, 0f), new Vec3(1f, 0f, 1f)));
        }

        // ARC-R01（用户 2026-12-11 22:05）：“建筑外观是自由角度碰撞”
        [Fact]
        public void AWallTurnedFortyFiveDegreesBlocksAlongItsOwnFaceNotAlongTheGrid()
        {
            // 一堵长 10、厚 1、高 4 的墙，绕竖直轴转 45 度，中心在 (20, 2, 20)
            var w = Solid.Turned(new Vec3(20f, 2f, 20f), new Vec3(5f, 2f, 0.5f), 45f, 0f, 0f);
            float s = (float)Math.Sqrt(0.5);
            // 沿墙面的方向离中心 4 米处：身体贴着墙面被挡，离墙面 1.2 米就不挡（半厚 0.5 加半径 0.5）
            Vec3 along = w.AxisX, normal = w.AxisZ;
            Assert.True(Math.Abs(Math.Abs(along.X) - s) < 1e-4f && Math.Abs(Math.Abs(along.Z) - s) < 1e-4f);
            Vec3 on = w.Centre + along * 4f;
            Assert.True(w.BlocksBody(on.X + normal.X * 0.9f, on.Z + normal.Z * 0.9f, 0.5f, 0f, 1.8f));
            Assert.False(w.BlocksBody(on.X + normal.X * 1.2f, on.Z + normal.Z * 1.2f, 0.5f, 0f, 1.8f));
            // 同一个位置如果按轴对齐的外包盒算就会被挡：证明用的是墙自己的朝向
            Vec3 corner = new Vec3(w.Min.X + 0.6f, 0f, w.Min.Z + 0.6f);   // 外包盒里墙没有经过的那个角
            Assert.False(w.BlocksBody(corner.X, corner.Z, 0.5f, 0f, 1.8f));
            // 墙的两端之外不挡；站在墙顶以上不挡
            Vec3 past = w.Centre + along * 5.7f;
            Assert.False(w.BlocksBody(past.X, past.Z, 0.5f, 0f, 1.8f));
            Assert.True(w.BlocksBody(w.Centre.X, w.Centre.Z, 0.5f, 3.5f, 1.8f));
            Assert.False(w.BlocksBody(w.Centre.X, w.Centre.Z, 0.5f, 4.01f, 1.8f));
            // 垂直于墙面射过去：在墙面上进入
            float t;
            Vec3 from = w.Centre + normal * 6f; from.Y = 1f;
            Assert.True(w.Ray(from, normal * -1f, 20f, out t)); Assert.Equal(5.5f, t, 3);
        }

        [Fact]
        public void ASlabTiltedThirtyDegreesIsARampWhoseSurfaceRisesEvenly()
        {
            // 一块 8×0.4×4 的板绕 z 轴滚转 30 度：沿 x 方向升高，每走 1 米升 tan30
            var ramp = Solid.Turned(new Vec3(0f, 3f, 0f), new Vec3(4f, 0.2f, 2f), 0f, 0f, 30f);
            float rise = (float)Math.Tan(Math.PI / 6.0), y0, y1, y2;
            Assert.True(ramp.TopBelow(-2f, 0f, 20f, out y0)); Assert.True(ramp.TopBelow(0f, 0f, 20f, out y1)); Assert.True(ramp.TopBelow(2f, 0f, 20f, out y2));
            Assert.Equal(rise * 2f, y1 - y0, 3); Assert.Equal(rise * 2f, y2 - y1, 3);
            Assert.Equal(3f + 0.2f / (float)Math.Cos(Math.PI / 6.0), y1, 3);
            float none;
            Assert.False(ramp.TopBelow(9f, 0f, 20f, out none));     // 板外面
            Assert.False(ramp.TopBelow(0f, 0f, 1f, out none));      // 从板的下面往下看
            // 这里只是几何：胶囊底部的球在斜面上要比“脚底正下方的板面”高出 r·(1/cos30 − 1) 才不相交。
            // 走路时怎么站在斜面上（脚底跟着板面走、允许多陡）是接进移动的那一步定的，不在这个文件里
            float lift = 0.4f * (1f / (float)Math.Cos(Math.PI / 6.0) - 1f);
            Assert.False(ramp.BlocksBody(0f, 0f, 0.4f, y1 + lift + 0.01f, 1.8f));
            Assert.True(ramp.BlocksBody(0f, 0f, 0.4f, y1 - 0.3f, 1.8f));
        }

        [Fact]
        public void ASetOfSolidsReportsTheNearestHitAndTheHighestGround()
        {
            var set = new SolidSet(new[]
            {
                Solid.Aligned(new Vec3(5f, 1f, 0f), new Vec3(1f, 1f, 1f)),          // 地上一个 2 米高的箱子
                Solid.Aligned(new Vec3(5f, 5f, 0f), new Vec3(2f, 0.25f, 2f)),       // 它上方的一块平台
                Solid.Turned(new Vec3(12f, 1f, 0f), new Vec3(1f, 1f, 1f), 30f, 0f, 0f),
            });
            float t, y;
            Assert.Equal(0, set.Ray(new Vec3(0f, 1f, 0f), new Vec3(1f, 0f, 0f), 30f, out t)); Assert.Equal(4f, t, 4);
            Assert.Equal(1, set.Ray(new Vec3(0f, 5f, 0f), new Vec3(1f, 0f, 0f), 30f, out t)); Assert.Equal(3f, t, 4);
            Assert.Equal(-1, set.Ray(new Vec3(0f, 3f, 0f), new Vec3(1f, 0f, 0f), 30f, out t));     // 从箱子与平台之间穿过去
            Assert.True(set.GroundBelow(5f, 0f, 20f, out y)); Assert.Equal(5.25f, y, 4);            // 从高处看：平台
            Assert.True(set.GroundBelow(5f, 0f, 4f, out y)); Assert.Equal(2f, y, 4);                // 在平台底下：箱子顶
            Assert.False(set.GroundBelow(8.5f, 0f, 20f, out y));
            Assert.True(set.BlocksBody(5f, 0f, 0.4f, 2.5f, 2.6f));      // 站在箱子上、头顶进了平台
            Assert.False(set.BlocksBody(5f, 0f, 0.4f, 2.01f, 1.8f));    // 站在箱子上、平台底下够高
        }

        // ARC-R17、R21、R22（用户 2026-12-11 22:30、22:39）：“站得住就站，站不住就滑落”“多少宽度能容纳一个单位就能站”“落到不能站的顶面上就从一边滑落”
        [Fact]
        public void ABodyStandsWhereTheTopHoldsAllOfItAndSlidesOffNarrowOrSteepTops()
        {
            const float r = 0.5f, maxSlope = 1f;
            float y; Vec2 slide;
            // 一堵顶面 4 米宽的墙：站得住；同样高、只有 0.6 米宽的墙：容不下一个单位，滑向没有东西托着的一边
            var wide = new SolidSet(new[] { Solid.Turned(new Vec3(0f, 2f, 0f), new Vec3(5f, 2f, 2f), 30f, 0f, 0f) });
            Assert.Equal(Footing.Stand, wide.FootingBelow(0f, 0f, r, 20f, maxSlope, out y, out slide)); Assert.Equal(4f, y, 3);
            Assert.Equal(Footing.None, wide.FootingBelow(30f, 0f, r, 20f, maxSlope, out y, out slide));
            var narrow = new SolidSet(new[] { Solid.Aligned(new Vec3(0f, 2f, 0f), new Vec3(5f, 2f, 0.3f)) });
            Assert.Equal(Footing.Slide, narrow.FootingBelow(0f, 0.1f, r, 20f, maxSlope, out y, out slide));
            Assert.True(Math.Abs(slide.X) < 0.01f && Math.Abs(Math.Abs(slide.Z) - 1f) < 0.01f, "slides along " + slide.X + "," + slide.Z + " instead of off one side of the wall");
            // 站在宽顶面的边上、半个身子悬空：朝悬空的那一边滑
            var block = new SolidSet(new[] { Solid.Aligned(new Vec3(0f, 1f, 0f), new Vec3(3f, 1f, 3f)) });
            Assert.Equal(Footing.Stand, block.FootingBelow(2.4f, 0f, r, 20f, maxSlope, out y, out slide));
            Assert.Equal(Footing.Slide, block.FootingBelow(2.8f, 0f, r, 20f, maxSlope, out y, out slide));
            Assert.True(slide.X > 0.99f, "slides towards " + slide.X + "," + slide.Z);
            // 两块并排拼成的顶面当作一片：站在接缝上站得住
            var pair = new SolidSet(new[] { Solid.Aligned(new Vec3(-1f, 1f, 0f), new Vec3(1f, 1f, 2f)), Solid.Aligned(new Vec3(1f, 1f, 0f), new Vec3(1f, 1f, 2f)) });
            Assert.Equal(Footing.Stand, pair.FootingBelow(0f, 0f, r, 20f, maxSlope, out y, out slide));
            // 斜着的板：30 度站得住，60 度站不住、顺着坡往下滑（这块板沿 +x 升高，所以朝 -x 滑）
            var gentle = new SolidSet(new[] { Solid.Turned(new Vec3(0f, 3f, 0f), new Vec3(4f, 0.2f, 2f), 0f, 0f, 30f) });
            var steep = new SolidSet(new[] { Solid.Turned(new Vec3(0f, 3f, 0f), new Vec3(4f, 0.2f, 2f), 0f, 0f, 60f) });
            Assert.Equal(Footing.Stand, gentle.FootingBelow(0f, 0f, r, 20f, maxSlope, out y, out slide));
            Assert.Equal(Footing.Slide, steep.FootingBelow(0f, 0f, r, 20f, maxSlope, out y, out slide));
            Assert.True(slide.X < -0.99f, "slides towards " + slide.X + "," + slide.Z);
        }
    }
}
