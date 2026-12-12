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
            Assert.Equal(Footing.Stand, wide.FootingBelow(0f, 0f, r, 20f, maxSlope, null, out y, out slide)); Assert.Equal(4f, y, 3);
            Assert.Equal(Footing.None, wide.FootingBelow(30f, 0f, r, 20f, maxSlope, null, out y, out slide));
            var narrow = new SolidSet(new[] { Solid.Aligned(new Vec3(0f, 2f, 0f), new Vec3(5f, 2f, 0.3f)) });
            Assert.Equal(Footing.Slide, narrow.FootingBelow(0f, 0.1f, r, 20f, maxSlope, null, out y, out slide));
            Assert.True(Math.Abs(slide.X) < 0.01f && Math.Abs(Math.Abs(slide.Z) - 1f) < 0.01f, "slides along " + slide.X + "," + slide.Z + " instead of off one side of the wall");
            // 站在宽顶面的边上、半个身子悬空：朝悬空的那一边滑
            var block = new SolidSet(new[] { Solid.Aligned(new Vec3(0f, 1f, 0f), new Vec3(3f, 1f, 3f)) });
            Assert.Equal(Footing.Stand, block.FootingBelow(2.4f, 0f, r, 20f, maxSlope, null, out y, out slide));
            Assert.Equal(Footing.Slide, block.FootingBelow(2.8f, 0f, r, 20f, maxSlope, null, out y, out slide));
            Assert.True(slide.X > 0.99f, "slides towards " + slide.X + "," + slide.Z);
            // 两块并排拼成的顶面当作一片：站在接缝上站得住
            var pair = new SolidSet(new[] { Solid.Aligned(new Vec3(-1f, 1f, 0f), new Vec3(1f, 1f, 2f)), Solid.Aligned(new Vec3(1f, 1f, 0f), new Vec3(1f, 1f, 2f)) });
            Assert.Equal(Footing.Stand, pair.FootingBelow(0f, 0f, r, 20f, maxSlope, null, out y, out slide));
            // 斜着的板：30 度站得住，60 度站不住、顺着坡往下滑（这块板沿 +x 升高，所以朝 -x 滑）
            var gentle = new SolidSet(new[] { Solid.Turned(new Vec3(0f, 3f, 0f), new Vec3(4f, 0.2f, 2f), 0f, 0f, 30f) });
            var steep = new SolidSet(new[] { Solid.Turned(new Vec3(0f, 3f, 0f), new Vec3(4f, 0.2f, 2f), 0f, 0f, 60f) });
            Assert.Equal(Footing.Stand, gentle.FootingBelow(0f, 0f, r, 20f, maxSlope, null, out y, out slide));
            Assert.Equal(Footing.Slide, steep.FootingBelow(0f, 0f, r, 20f, maxSlope, null, out y, out slide));
            Assert.True(slide.X < -0.99f, "slides towards " + slide.X + "," + slide.Z);
        }

        // ---- 接进模拟（统一架构 A1）：测试场 solid-yard ----
        static uint seq = 1;
        static Simulation Yard(out int p)
        {
            var s = new Simulation(MatchRuleSet.Create("solid-yard", new MatchParams { Seed = 3, DynamicJoin = true }));
            Assert.NotNull(s.Terrain.Solids);
            p = s.JoinPlayer(0, MatchRuleSet.UnitRifle);
            s.Step();
            s.E[p].M.SafeLeft = 0;
            return s;
        }
        static void Put(Simulation s, int p, float x, float z, float y) { s.E[p].M.Pos = new Vec2(x, z); s.E[p].M.Y = y; s.E[p].M.PeakY = y; s.E[p].M.VelY = 0f; s.E[p].M.Vel = new Vec2(0f, 0f); }
        static void Walk(Simulation s, int p, Vec2 dir, double seconds)
        {
            for (int k = 0; k < (int)(seconds * s.Rules.TickHz); k++) { s.SubmitInput(p, InputCmd.From(dir, 0f, 0, 0f), seq++, 0, -1f); s.Step(); }
        }

        [Fact]
        public void APlayerIsStoppedByATurnedWallAtItsFaceAndWalksPastItsEnd()
        {
            int p; var s = Yard(out p); var wall = s.Terrain.Solids.Items[0]; float r = s.Rules.Units[MatchRuleSet.UnitRifle].Radius;
            // 正对着墙面走过去：停在离墙面一个身位的地方（半厚 1.5 加半径），没有穿过去
            Vec3 n = wall.AxisZ; Vec2 n2 = new Vec2(n.X, n.Z);
            Vec2 start = new Vec2(wall.Centre.X, wall.Centre.Z) + n2 * 6f;
            Put(s, p, start.X, start.Z, 0f);
            Walk(s, p, n2 * -1f, 4.0);
            Vec2 off = s.E[p].M.Pos - new Vec2(wall.Centre.X, wall.Centre.Z);
            float dist = off.X * n2.X + off.Z * n2.Z;
            Assert.True(dist >= 1.5f + r - 0.02f && dist < 1.5f + r + 0.35f, "stopped " + dist + " m from the wall's centre plane (face at 1.5, radius " + r + ")");
            // 斜着顶上去（朝 +z 走，墙面是斜的）：不卡死，沿着墙面滑过去；始终没有穿进墙里（2026-12-11 在 Unity 里看到的是直接停住）
            start = new Vec2(wall.Centre.X, wall.Centre.Z) - n2 * 3f;
            Put(s, p, start.X, start.Z, 0f);
            Vec2 tangent = new Vec2(wall.AxisX.X, wall.AxisX.Z);
            float along0 = start.X * tangent.X + start.Z * tangent.Z, deepest = float.MaxValue;
            for (int k = 0; k < 45; k++)
            {
                Walk(s, p, new Vec2(0f, 1f), 1.0 / s.Rules.TickHz);
                Vec2 rel = s.E[p].M.Pos - new Vec2(wall.Centre.X, wall.Centre.Z);
                float alongNow = Math.Abs(rel.X * tangent.X + rel.Z * tangent.Z);
                if (alongNow < 5f) deepest = Math.Min(deepest, -(rel.X * n2.X + rel.Z * n2.Z));   // 还在墙面的范围里时，离墙的中面有多远
            }
            float slid = Math.Abs(s.E[p].M.Pos.X * tangent.X + s.E[p].M.Pos.Z * tangent.Z - along0);
            Assert.True(slid > 2f, "slid only " + slid + " m along the wall");
            Assert.True(deepest >= 1.5f + r - 0.02f, "got " + deepest + " m from the wall's centre plane: inside the wall (face at 1.5, radius " + r + ")");
            // 从墙的一端外面走：过得去
            Vec2 along = new Vec2(wall.AxisX.X, wall.AxisX.Z);
            Vec2 side = new Vec2(wall.Centre.X, wall.Centre.Z) + along * (5f + r + 0.6f) + n2 * 6f;
            Put(s, p, side.X, side.Z, 0f);
            Walk(s, p, n2 * -1f, 4.0);
            off = s.E[p].M.Pos - new Vec2(wall.Centre.X, wall.Centre.Z);
            Assert.True(off.X * n2.X + off.Z * n2.Z < -3f, "did not get past the end of the wall");
        }

        // ARC-R20、R21、R22：外墙的顶上容得下一个单位就能站（高台）；容不下就从一边滑落
        [Fact]
        public void APlayerStaysOnAWideWallTopAndSlidesOffANarrowOne()
        {
            int p; var s = Yard(out p);
            var wide = s.Terrain.Solids.Items[0]; var narrow = s.Terrain.Solids.Items[1];
            Put(s, p, wide.Centre.X, wide.Centre.Z, 6f);
            Walk(s, p, new Vec2(0f, 0f), 2.0);
            Assert.Equal(3f, s.E[p].M.Y, 2);
            Assert.True(Vec2.DistSq(s.E[p].M.Pos, new Vec2(wide.Centre.X, wide.Centre.Z)) < 0.01f, "moved while standing on the wide top");
            Put(s, p, narrow.Centre.X, narrow.Centre.Z, 6f);
            Walk(s, p, new Vec2(0f, 0f), 3.0);
            Assert.Equal(0f, s.E[p].M.Y, 2);
            Vec2 off = s.E[p].M.Pos - new Vec2(narrow.Centre.X, narrow.Centre.Z);
            float across = Math.Abs(off.X * narrow.AxisZ.X + off.Z * narrow.AxisZ.Z), alongWall = Math.Abs(off.X * narrow.AxisX.X + off.Z * narrow.AxisX.Z);
            Assert.True(across > 0.25f + 0.3f && alongWall < 1f, "ended " + across + " m to the side and " + alongWall + " m along the wall");
        }

        // ARC-R17：斜着的零件站得住就站（坡道走得上去），站不住就滑落（陡板）
        [Fact]
        public void APlayerWalksUpAGentleRampOntoTheDeckAndSlidesDownASteepSlab()
        {
            int p; var s = Yard(out p);
            var ramp = s.Terrain.Solids.Items[2]; var deck = s.Terrain.Solids.Items[3]; var slab = s.Terrain.Solids.Items[4];
            Put(s, p, ramp.Min.X - 1f, ramp.Centre.Z, 0f);
            Walk(s, p, new Vec2(1f, 0f), 2.0);
            Assert.True(s.E[p].M.Pos.X > deck.Min.X + 0.5f && s.E[p].M.Pos.X < deck.Max.X - 0.5f, "did not reach the deck: x " + s.E[p].M.Pos.X + ", y " + s.E[p].M.Y);
            Assert.Equal(deck.Max.Y, s.E[p].M.Y, 1);
            // 陡板：放在板面上方，落下去之后滑到地上，停在板的低的一侧外面
            Put(s, p, slab.Centre.X, slab.Centre.Z, 5f);
            Walk(s, p, new Vec2(0f, 0f), 4.0);
            Assert.Equal(0f, s.E[p].M.Y, 2);
            Assert.True(s.E[p].M.Pos.X < slab.Centre.X - 0.5f, "did not slide down the low side: x " + s.E[p].M.Pos.X + " (slab centre " + slab.Centre.X + ")");
            // 从低的一侧朝陡板走：上不去
            Put(s, p, slab.Min.X - 1.5f, slab.Centre.Z, 0f);
            Walk(s, p, new Vec2(1f, 0f), 3.0);
            Assert.True(s.E[p].M.Y < 0.6f && s.E[p].M.Pos.X < slab.Centre.X, "climbed the steep slab: x " + s.E[p].M.Pos.X + ", y " + s.E[p].M.Y);
        }

        [Fact]
        public void SolidsBlockSightShotsHeadroomAndPathing()
        {
            int p; var s = Yard(out p); var t = s.Terrain;
            var wall = t.Solids.Items[0]; var plate = t.Solids.Items[7];
            Vec2 c = new Vec2(wall.Centre.X, wall.Centre.Z), n2 = new Vec2(wall.AxisZ.X, wall.AxisZ.Z);
            // 视线：隔着墙看不见；从墙顶以上看得见
            Assert.False(t.Los(0, c + n2 * 5f, 1f, c - n2 * 5f, 1f));
            Assert.True(t.Los(0, c + n2 * 5f, 4f, c - n2 * 5f, 4f));
            Assert.False(t.Los(0, c + n2 * 5f, c - n2 * 5f));
            // 弹道：墙里面的点算挡住，墙外面不算
            Assert.True(t.BlocksAt(0, c, 1f)); Assert.False(t.BlocksAt(0, c + n2 * 3f, 1f)); Assert.False(t.BlocksAt(0, c, 3.5f));
            // 寻路：墙占着的格子不能走，旁边的能走
            Assert.False(t.NavOpen((int)(c.X / t.NavCell), (int)(c.Z / t.NavCell)));
            Vec2 clear = c + n2 * 5f;
            Assert.True(t.NavOpen((int)(clear.X / t.NavCell), (int)(clear.Z / t.NavCell)));
            Assert.True(t.CircleBlocked(0, c.X, c.Z, 0.5f)); Assert.False(t.CircleBlocked(0, clear.X, clear.Z, 0.5f));
            // 头顶：悬空的板底下走得过去；在它底下起跳，头顶到板底为止
            Put(s, p, plate.Centre.X - 5f, plate.Centre.Z, 0f);
            Walk(s, p, new Vec2(1f, 0f), 1.2);
            Assert.True(Math.Abs(s.E[p].M.Pos.X - plate.Centre.X) < 2.5f, "is not under the plate: x " + s.E[p].M.Pos.X);
            float highest = 0f;
            for (int k = 0; k < 60; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(0f, 0f), 0f, InputCmd.Jump, 0f), seq++, 0, -1f); s.Step(); highest = Math.Max(highest, s.E[p].M.Y); }
            Assert.True(highest <= plate.Min.Y - s.Rules.BodyHeight + 0.01f, "the head went " + (highest + s.Rules.BodyHeight) + " m high through a plate whose underside is at " + plate.Min.Y);
            // 没有方块体的玩法不受影响
            Assert.Null(new Simulation(MatchRuleSet.Create("public-arena")).Terrain.Solids);
        }

        // 粗筛只影响快慢：分格之后的回答与逐个去问每一块的回答相同
        [Fact]
        public void TheGridOverASetOfSolidsGivesTheSameAnswersAsAskingEverySolid()
        {
            var rng = new Rng(77);
            var items = new Solid[60];
            for (int i = 0; i < items.Length; i++)
                items[i] = Solid.Turned(new Vec3(rng.Range(-30f, 90f), rng.Range(0f, 6f), rng.Range(-30f, 90f)), new Vec3(rng.Range(0.3f, 6f), rng.Range(0.2f, 3f), rng.Range(0.3f, 6f)), rng.Range(0f, 360f), rng.Range(-40f, 40f), rng.Range(-40f, 40f));
            var set = new SolidSet(items);
            for (int k = 0; k < 6000; k++)
            {
                float x = rng.Range(-40f, 100f), z = rng.Range(-40f, 100f), y = rng.Range(-2f, 10f), r = rng.Range(0.3f, 1.5f);
                bool blocked = false, inside = false, any = false; float top = 0f;
                for (int i = 0; i < items.Length; i++)
                {
                    blocked |= items[i].BlocksBody(x, z, r, y, 1.8f);
                    inside |= items[i].DistSq(new Vec3(x, y, z)) == 0f;
                    float ti; if (items[i].TopBelow(x, z, 20f, out ti) && (!any || ti > top)) { top = ti; any = true; }
                }
                Assert.Equal(blocked, set.BlocksBody(x, z, r, y, 1.8f));
                Assert.Equal(inside, set.Contains(new Vec3(x, y, z)));
                float got; Assert.Equal(any, set.GroundBelow(x, z, 20f, out got)); if (any) Assert.Equal(top, got);
                // 射线
                Vec3 from = new Vec3(x, y, z), dir = new Vec3(rng.Range(-1f, 1f), rng.Range(-0.3f, 0.3f), rng.Range(-1f, 1f));
                int want = -1; float best = 40f;
                for (int i = 0; i < items.Length; i++) { float ti; if (items[i].Ray(from, dir, best, out ti) && (want < 0 || ti < best)) { best = ti; want = i; } }
                float tg; Assert.Equal(want, set.Ray(from, dir, 40f, out tg)); if (want >= 0) Assert.Equal(best, tg);
            }
            float none; Assert.False(new SolidSet(new Solid[0]).GroundBelow(0f, 0f, 9f, out none)); Assert.False(new SolidSet(new Solid[0]).BlocksBody(0f, 0f, 1f, 0f, 2f));
        }

        // ARC-R27、R34：载具是会动的一组方块体；移动平台与它共用。整组带着位置与朝向，判断还是同一套
        [Fact]
        public void AGroupOfSolidsAnswersTheSameQuestionsWhereverItIsMovedAndTurnedTo()
        {
            // 一辆“车”：一个底盘加一座偏在一边的塔，用它自己的坐标写
            var hull = new SolidSet(new[] { Solid.Aligned(new Vec3(0f, 0.5f, 0f), new Vec3(3f, 0.5f, 1.5f)), Solid.Aligned(new Vec3(2f, 1.75f, 0f), new Vec3(0.5f, 0.75f, 0.5f)) });
            var car = new SolidGroup(hull, new SolidPose(new Vec3(50f, 2f, 40f), 90f));
            // 转了 90 度、抬高 2 米之后：自己坐标里的 (2, _, 0) 这座塔到了世界里的哪里，由 ToWorld 给出；那里的顶面高度是 2 + 2.5
            Vec3 tower = car.ToWorld(new Vec3(2f, 0f, 0f)); float y; Vec2 slide;
            Assert.True(Math.Abs(tower.X - 50f) < 1e-3f && Math.Abs(Math.Abs(tower.Z - 40f) - 2f) < 1e-3f, "the tower is at " + tower.X + "," + tower.Z);
            Assert.True(car.GroundBelow(tower.X, tower.Z, 20f, out y)); Assert.Equal(4.5f, y, 3);
            Vec3 deck = car.ToWorld(new Vec3(-1.5f, 0f, 0f));
            Assert.True(car.GroundBelow(deck.X, deck.Z, 20f, out y)); Assert.Equal(3f, y, 3);
            Assert.False(car.GroundBelow(50f + 2.5f, 40f, 20f, out y));     // 转过之后车身的宽只有 1.5：旁边 2.5 米处没有车
            // 来回换算不走样
            Vec3 back = car.ToLocal(car.ToWorld(new Vec3(1.2f, 0.7f, -0.9f)));
            Assert.True(Math.Abs(back.X - 1.2f) < 1e-4f && Math.Abs(back.Y - 0.7f) < 1e-4f && Math.Abs(back.Z + 0.9f) < 1e-4f);
            // 身体：贴着塔被挡，站在底盘的空处不被挡；底盘上站得住，塔顶容不下一个 0.5 半径的身体
            Assert.True(car.BlocksBody(tower.X, tower.Z, 0.4f, 3.2f, 1.8f));
            Assert.False(car.BlocksBody(deck.X, deck.Z, 0.4f, 3.01f, 1.8f));
            Assert.Equal(Footing.Stand, car.FootingBelow(deck.X, deck.Z, 0.5f, 20f, 1f, out y, out slide));
            Assert.Equal(Footing.Slide, car.FootingBelow(tower.X, tower.Z, 0.6f, 20f, 1f, out y, out slide));
            // 射线：朝塔平射，打在塔上（第 1 块）
            float t; Vec3 from = tower + new Vec3(6f, 2.2f, 0f);
            Assert.Equal(1, car.Ray(new Vec3(from.X, 4f, from.Z), new Vec3(-1f, 0f, 0f), 20f, out t)); Assert.Equal(5.5f, t, 3);
            // 车开走、转了向：站在底盘上的人被带着走，仍然在底盘的同一处
            var before = car.Pose;
            car.Pose = new SolidPose(new Vec3(58f, 2f, 43f), 135f);
            Vec3 rider = car.Carried(new Vec3(deck.X, 3f, deck.Z), before), same = car.ToLocal(rider);
            Assert.True(Math.Abs(same.X + 1.5f) < 1e-3f && Math.Abs(same.Z) < 1e-3f && Math.Abs(rider.Y - 3f) < 1e-4f, "the rider ended at " + same.X + "," + same.Z + " on the hull");
            Assert.Equal(Footing.Stand, car.FootingBelow(rider.X, rider.Z, 0.5f, 20f, 1f, out y, out slide));
        }

        // 机器人、怪物与玩家同一条规则：站不住就滑落
        [Fact]
        public void AMonsterDroppedOnANarrowWallTopSlidesOffLikeAPlayer()
        {
            var s = new Simulation(MatchRuleSet.Create("solid-yard", new MatchParams { Seed = 3, DynamicJoin = true, Monsters = 1 }));
            var narrow = s.Terrain.Solids.Items[1];
            int m = -1;
            for (int i = 0; i < s.Count && m < 0; i++) if (s.E[i].Alive && s.E[i].Kind == EntityKind.Monster) m = i;
            Assert.True(m >= 0, "the yard has no monster");
            s.E[m].M.Pos = new Vec2(narrow.Centre.X, narrow.Centre.Z);
            s.E[m].M.Y = narrow.Max.Y;
            for (int k = 0; k < 90; k++) s.Step();
            Vec2 off = s.E[m].M.Pos - new Vec2(narrow.Centre.X, narrow.Centre.Z);
            float across = Math.Abs(off.X * narrow.AxisZ.X + off.Z * narrow.AxisZ.Z);
            Assert.True(s.E[m].M.Y < 0.05f && across > 0.25f + 0.3f, "the monster is at height " + s.E[m].M.Y + ", " + across + " m from the wall's centre line");
        }

        // 会动的方块体接进模拟（IWA-06、ARC-R34）：站在上面的人被带着走
        [Fact]
        public void APlayerStandingOnAMovingPlateARisingLiftOrATurntableIsCarriedWithIt()
        {
            int p; var s = Yard(out p); var t = s.Terrain;
            Assert.Equal(3, t.Movers.Length);
            float full = s.E[p].Shield;
            // 平移的板：站在板的正中不动，4 秒之后还在板的正中、板已经走远了
            var plate = t.Movers[0].Group;
            Put(s, p, plate.Pose.Pos.X, plate.Pose.Pos.Z, plate.Pose.Pos.Y);
            float x0 = plate.Pose.Pos.X;
            Walk(s, p, new Vec2(0f, 0f), 3.0);
            Vec3 l = plate.ToLocal(new Vec3(s.E[p].M.Pos.X, s.E[p].M.Y, s.E[p].M.Pos.Z));
            Assert.True(Math.Abs(l.X) < 0.02f && Math.Abs(l.Z) < 0.02f && Math.Abs(l.Y) < 0.02f, "ended at " + l.X + "," + l.Y + "," + l.Z + " on the plate");
            Assert.True(Math.Abs(plate.Pose.Pos.X - x0) > 3f, "the plate did not move");
            // 升降机：从底下站上去，升到顶时人在平台的高度，没有受坠落伤害
            var lift = t.Movers[1].Group; var track = t.Movers[1].Track;
            Put(s, p, lift.Pose.Pos.X, lift.Pose.Pos.Z, lift.Pose.Pos.Y);
            float highest = 0f;
            for (int k = 0; k < track.PeriodTicks; k++) { Walk(s, p, new Vec2(0f, 0f), 1.0 / s.Rules.TickHz); highest = Math.Max(highest, s.E[p].M.Y); Assert.True(Math.Abs(s.E[p].M.Y - lift.Pose.Pos.Y) < 0.03f, "left the lift's surface at tick " + k); }
            Assert.Equal(track.B.Y, highest, 1);
            Assert.Equal(full, s.E[p].Shield);
            // 转盘：站在离中心 1 米的地方，转了一阵之后还在盘上的同一处
            var disc = t.Movers[2].Group;
            Vec3 start = disc.ToWorld(new Vec3(1f, 0f, 0.5f));
            Put(s, p, start.X, start.Z, start.Y);
            float yaw0 = disc.Pose.YawDeg;
            Walk(s, p, new Vec2(0f, 0f), 2.0);
            l = disc.ToLocal(new Vec3(s.E[p].M.Pos.X, s.E[p].M.Y, s.E[p].M.Pos.Z));
            Assert.True(Math.Abs(l.X - 1f) < 0.03f && Math.Abs(l.Z - 0.5f) < 0.03f, "ended at " + l.X + "," + l.Z + " on the turntable");
            Assert.True(Math.Abs(disc.Pose.YawDeg - yaw0 - 60f) < 0.5f, "the turntable turned " + (disc.Pose.YawDeg - yaw0) + " degrees");
            // 从板上走下来：不再被带着走
            Put(s, p, plate.Pose.Pos.X, plate.Pose.Pos.Z, plate.Pose.Pos.Y);
            Walk(s, p, new Vec2(0f, 1f), 1.5);
            Vec2 off = s.E[p].M.Pos; Walk(s, p, new Vec2(0f, 0f), 1.0);
            Assert.True(Vec2.DistSq(off, s.E[p].M.Pos) < 1e-4f && s.E[p].M.Y < 0.01f, "still moving after stepping off the plate");
        }

        sealed class Pipe : StarStaker.Sim.Net.IOutbox
        {
            public StarStaker.Sim.Net.ClientCore Core = new StarStaker.Sim.Net.ClientCore(); public double Now;
            public void Send(byte[] data, int len) { Core.OnMessage(data, len, Now); }
        }

        // 客户端预测：站在会动的板上时，预测用的是每条输入在服务器上被执行的那个 tick 的板的位置，所以不靠校正
        [Fact]
        public void TheClientPredictsWalkingAnInnerSideScrollerWithoutBeingCorrected()
        {
            // 横版的内部关卡（统一架构 A4；ARC-R60）：客户端拿到同一份关卡、同一条“锁在平面上”的规则，自己预测走路与起跳，服务器不用把它拉回来
            var rules = MatchRuleSet.Create("inner-side-test", new MatchParams { Seed = 3, DynamicJoin = true, LagCompMaxMs = 350f });
            var host = new StarStaker.Sim.Net.ArenaHost(rules, 0);
            var pipe = new Pipe(); var buf = new byte[1024];
            int id = host.Connect(pipe);
            var core = pipe.Core;
            host.Receive(id, buf, core.WriteHello(buf, 0, StarStaker.Sim.Net.Proto.TierNone, "p"), 0);
            double now = 0;
            Action<int, Vec2> run = (ticks, move) =>
            {
                for (int k = 0; k < ticks; k++)
                {
                    now += 1000.0 / rules.TickHz; pipe.Now = now;
                    int n = core.Tick(now, move, 0f, 0, buf);
                    if (n > 0) host.Receive(id, buf, n, now);
                    host.Tick(now);
                }
            };
            run(5, new Vec2(0f, 0f));
            if (core.Entity < 0) { host.Receive(id, buf, core.WriteJoin(buf, StarStaker.Sim.Net.Proto.SideAuto), now); }
            run(30, new Vec2(0f, 0f));
            Assert.True(core.Entity >= 0, "the client did not enter the inner level");
            Assert.NotNull(core.Terrain.Course); Assert.True(core.Terrain.Course.Side);
            int e = core.Entity; var c = host.Sim.Terrain.Course;
            Assert.Equal(c.Start.Y, host.Sim.E[e].M.Y, 2); Assert.Equal(c.Start.Y, core.Predicted.Y, 2);     // 两边都站在起点的地板上
            int corrections = core.M.Corrections;
            // 在起点的地板上来回走，夹着往纵深方向的输入：客户端与服务器都不离开平面，也不需要校正
            for (int k = 0; k < 8; k++) run(12, new Vec2((k & 1) == 0 ? 1f : -1f, (k & 2) == 0 ? 1f : -1f));
            Assert.Equal(corrections, core.M.Corrections);
            Assert.Equal(c.PlaneZ, host.Sim.E[e].M.Pos.Z); Assert.Equal(c.PlaneZ, core.Predicted.Pos.Z);
            Assert.Equal(host.Sim.E[e].M.Pos.X, core.Predicted.Pos.X, 1);
        }

        [Fact]
        public void TheClientPredictsRidingAMovingPlateWithoutBeingCorrected()
        {
            var rules = MatchRuleSet.Create("solid-yard", new MatchParams { Seed = 3, DynamicJoin = true, LagCompMaxMs = 350f });
            var host = new StarStaker.Sim.Net.ArenaHost(rules, 0);
            var pipe = new Pipe(); var buf = new byte[1024];
            int id = host.Connect(pipe);
            var core = pipe.Core;
            host.Receive(id, buf, core.WriteHello(buf, 0, StarStaker.Sim.Net.Proto.TierNone, "p"), 0);
            double now = 0;
            Action<int, Vec2> run = (ticks, move) =>
            {
                for (int k = 0; k < ticks; k++)
                {
                    now += 1000.0 / rules.TickHz; pipe.Now = now;
                    int n = core.Tick(now, move, 0f, 0, buf);
                    if (n > 0) host.Receive(id, buf, n, now);
                    host.Tick(now);
                }
            };
            run(5, new Vec2(0f, 0f));
            if (core.Entity < 0) { host.Receive(id, buf, core.WriteJoin(buf, StarStaker.Sim.Net.Proto.SideAuto), now); }
            run(30, new Vec2(0f, 0f));
            Assert.True(core.Entity >= 0, "the client did not enter the yard");
            Assert.Equal(3, core.Terrain.Movers.Length);
            // 把服务器上的这个人放到平移的板上（客户端会被校正一次），之后站着不动 5 秒、再在板上来回走 3 秒
            var plate = host.Sim.Terrain.Movers[0].Group; int e = core.Entity;
            host.Sim.E[e].M.Pos = new Vec2(plate.Pose.Pos.X, plate.Pose.Pos.Z); host.Sim.E[e].M.Y = plate.Pose.Pos.Y; host.Sim.E[e].M.PeakY = plate.Pose.Pos.Y; host.Sim.E[e].M.SafeLeft = 0;
            run(30, new Vec2(0f, 0f));
            int corrections = core.M.Corrections;
            float x0 = host.Sim.E[e].M.Pos.X;
            float farthest = 0f;
            for (int k = 0; k < 15; k++) { run(10, new Vec2(0f, 0f)); farthest = Math.Max(farthest, Math.Abs(host.Sim.E[e].M.Pos.X - x0)); }
            for (int k = 0; k < 6; k++) { run(15, new Vec2(0f, (k & 1) == 0 ? 1f : -1f)); farthest = Math.Max(farthest, Math.Abs(host.Sim.E[e].M.Pos.X - x0)); }
            Assert.True(farthest > 3f, "the plate carried the player only " + farthest + " m on the server");
            Assert.True(Math.Abs(host.Sim.E[e].M.Y - plate.Pose.Pos.Y) < 0.03f, "the player fell off the plate on the server");
            Assert.Equal(corrections, core.M.Corrections);
            Assert.True(Vec2.DistSq(core.Predicted.Pos, host.Sim.E[e].M.Pos) < 0.5f * 0.5f, "the client thinks it is " + Math.Sqrt(Vec2.DistSq(core.Predicted.Pos, host.Sim.E[e].M.Pos)) + " m from where the server has it");
        }
    }
}
