// InnerTests 的第 8 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：ASeesawSinksUnderWhoeverStandsOnItAndLiftsTheOtherEnd、ASeesawWithOnePlayerOnEachEndStaysWhereItIs、TheClientPredictsRidingASeesaw、CarOf、Drop、LandingOnTheCarsRoofGetsYouInAndDownPlusJumpGetsYouOut、ADestroyedCarEjectsItsDriverAndIsGone、TheCarShootsAndCrushesAndAParkedCarIsWornDownByGuardsAndTraps、TheShowcaseLevelIsValidAndHasEveryMechanismItPromises、TheShowcaseLevelCanBeWalkedThroughAtItsGates……
using System;
using System.Collections.Generic;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public partial class InnerTests
    {
        // 跷跷板：站上哪一头，哪一头往下走、另一头往上走，走到头为止；走下来它停在原地；站到另一头就反过来。
        // 人跟着板走（不悬空、不陷进去）。文本与编辑器往返不变
        [Fact]
        public void ASeesawSinksUnderWhoeverStandsOnItAndLiftsTheOtherEnd()
        {
            var ed = SeesawLevel("seesaw");
            Assert.Empty(ed.Problems());
            var bp = ed.ToBlueprint();
            Assert.Equal(2, bp.Movers.Length);
            var see = Array.Find(bp.Mech, m => m.Kind == MechKind.Seesaw);
            Assert.NotNull(see); Assert.NotEqual(see.Mover, see.Mover2);
            string text = bp.ToText();
            Assert.Contains("mover2=" + see.Mover2, text);
            Assert.Equal(text, LevelBlueprint.Parse(text).ToText());
            Assert.Equal(text, LevelEditor.FromBlueprint(LevelBlueprint.Parse(text)).ToBlueprint().ToText());
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            var t = s.Terrain; float travel = LevelEditor.SeesawTravel;
            Func<int, float> topOf = m => t.Movers[m].Group.Pose.Pos.Y;                // 板的原点在它的顶面
            int left = t.Movers[see.Mover].Group.Pose.Pos.X < t.Movers[see.Mover2].Group.Pose.Pos.X ? see.Mover : see.Mover2, right = left == see.Mover ? see.Mover2 : see.Mover;
            // 没人：两头平着，都在 4 米
            Idle(s, p, 1);
            Assert.Equal(4f, topOf(left), 3); Assert.Equal(4f, topOf(right), 3);
            // 站上左边：左边降到底、右边升到顶；人一直踩在板上
            Put(s, p, 15.5f, 4f);
            for (int k = 0; k < 30 * 3; k++) { Step(s, p, 0f, 0f, false); Assert.InRange(s.E[p].M.Y - topOf(left), -0.05f, 0.05f); }
            Assert.Equal(4f - travel, topOf(left), 2); Assert.Equal(4f + travel, topOf(right), 2);
            Assert.Equal(4f - travel, s.E[p].M.Y, 2);
            // 走下来（放回地板上）：它停在原地
            Put(s, p, 8f, 4f); Idle(s, p, 2);
            Assert.Equal(4f - travel, topOf(left), 2); Assert.Equal(4f + travel, topOf(right), 2);
            // 站上右边（现在在高处）：右边降、左边升，走到另一头
            Put(s, p, 20.5f, 4f + travel);
            for (int k = 0; k < 30 * 4; k++) { Step(s, p, 0f, 0f, false); Assert.InRange(s.E[p].M.Y - topOf(right), -0.05f, 0.05f); }
            Assert.Equal(4f - travel, topOf(right), 2); Assert.Equal(4f + travel, topOf(left), 2);
            // 两头的高度加起来始终是 8 米（一头降多少，另一头升多少）
            Assert.Equal(8f, topOf(left) + topOf(right), 2);
        }

        // 两个人各站一头：一样重，不动
        [Fact]
        public void ASeesawWithOnePlayerOnEachEndStaysWhereItIs()
        {
            var bp = SeesawLevel("seesaw-two").ToBlueprint();
            MatchRuleSet r; int a;
            var s = PlayLevel(bp, out r, out a);
            int b = s.JoinPlayer(0, MatchRuleSet.UnitRifle);
            Put(s, a, 15.5f, 4f); Put(s, b, 20.5f, 4f);
            for (int k = 0; k < 60; k++) { Send(s, b, InputCmd.From(new Vec2(0f, 0f), 0f, 0)); Step(s, a, 0f, 0f, false); }
            Assert.Equal(4f, s.E[a].M.Y, 2); Assert.Equal(4f, s.E[b].M.Y, 2);
        }

        // 客户端预测：站上跷跷板被它带着往下走，一路不被校正
        [Fact]
        public void TheClientPredictsRidingASeesaw()
        {
            var lp = new LocalPlayer(SeesawLevel("seesaw-net").ToBlueprint());
            var sim = lp.Sim; int e = lp.Core.Entity;
            lp.Run(45, 1f, 0);                                                       // 从起点走上左边那块板（14 到 17 米）
            Assert.InRange(sim.E[e].M.Pos.X, 14.2f, 16.8f);
            int corrections = lp.Core.M.Corrections;
            lp.Run(60, 0f, 0);                                                       // 站着：板带着人降到底
            Assert.Equal(4f - LevelEditor.SeesawTravel, sim.E[e].M.Y, 1);
            Assert.Equal(sim.E[e].M.Y, lp.Core.Predicted.Y, 2);
            Assert.Equal(corrections, lp.Core.M.Corrections);
        }

        // ------------------------------------------------------------------ 占位小车（ARC-R95、R99）

        static int CarOf(Simulation s) { for (int i = 0; i < s.Count; i++) if (s.E[i].IsCar) return i; return -1; }

        void Drop(Simulation s, int p, float x, float fromY) { Put(s, p, x, fromY); for (int t = 0; t < 60 && !s.IsDriving(p) && s.E[p].M.Y > 2.001f; t++) Step(s, p, 0f, 0f, false); }

        // ARC-R95：“跳到载具头上就能坐进去开始驾驶，也可以按住下+跳跃离开载具”；ARC-R99：占位的小车。
        // 从旁边走进去不算；从上面落到车顶上就坐进去——人换成车这个单位，护盾是车的血量，不会自己回；
        // 按住下 + 跳跃：下车，车带着剩下的血量停在原地，人换回自己原来的单位和护盾；文本与编辑器往返不变
        [Fact]
        public void LandingOnTheCarsRoofGetsYouInAndDownPlusJumpGetsYouOut()
        {
            var bp = Flat(new MechPart[0]); bp.Name = "car";
            bp.Cars = new[] { new Vec3(20f, 2f, 32f) };
            string text = bp.ToText();
            Assert.Contains("car 20,2,32", text);
            Assert.Equal(text, LevelBlueprint.Parse(text).ToText());
            Assert.Equal(text, LevelEditor.FromBlueprint(LevelBlueprint.Parse(text)).ToBlueprint().ToText());
            Assert.True(Piece("car (placeholder)") >= 0);
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p, MatchRuleSet.UnitSword);
            int car = CarOf(s);
            Assert.True(car >= 0 && s.E[car].Alive); Assert.Equal(MatchRuleSet.UnitCar, s.E[car].Unit);
            Assert.Equal(20f, s.E[car].M.Pos.X, 3); Assert.Equal(2f, s.E[car].M.Y, 3);
            float carFull = r.Units[MatchRuleSet.UnitCar].MaxShield, own = s.E[p].Shield;
            Assert.Equal(carFull, s.E[car].Shield);
            // 从旁边走过去、穿过它：不算上车（自己一方的东西不挡路）
            Put(s, p, 17f, 2f);
            for (int t = 0; t < 40; t++) Step(s, p, 1f, 0f, false);
            Assert.False(s.IsDriving(p)); Assert.True(s.E[p].M.Pos.X > 21f);
            // 从上面落到车顶上：坐进去
            s.E[p].Shield = own - 50f;                                               // 记号：下车之后护盾应该还是这个数
            Drop(s, p, 20f, 2f + r.Inner.CarTopHeight + 1.5f);
            Assert.True(s.IsDriving(p), "landing on the roof did not put the player in the car");
            Assert.Equal(MatchRuleSet.UnitCar, s.E[p].Unit); Assert.Equal(carFull, s.E[p].Shield);
            Assert.False(s.E[car].Alive);                                            // 停着的那辆从场上取下了
            // 开着走：比人快；护盾（车的血量）不会自己回
            s.E[p].Shield = carFull - 100f;
            float x0 = s.E[p].M.Pos.X;
            for (int t = 0; t < 30; t++) Step(s, p, 1f, 0f, false);
            Assert.Equal(r.Units[MatchRuleSet.UnitCar].Speed, s.E[p].M.Pos.X - x0, 0);
            Idle(s, p, 5);
            Assert.Equal(carFull - 100f, s.E[p].Shield);
            // 开着车不能换装
            Assert.NotEqual(WearResult.Ok, s.TryWear(p, Loadout.Parse("weapon:rifle:1-0-0"), out string why)); Assert.Contains("vehicle", why);
            // 光按跳跃不下车；按住下 + 跳跃：下车
            Step(s, p, 0f, 0f, true); Idle(s, p, 1);
            Assert.True(s.IsDriving(p));
            float at = s.E[p].M.Pos.X;
            Step(s, p, 0f, -1f, true); Step(s, p, 0f, -1f, true);
            Assert.False(s.IsDriving(p));
            Assert.Equal(MatchRuleSet.UnitSword, s.E[p].Unit); Assert.InRange(s.E[p].Shield, own - 50f, own - 50f + 3f);   // 自己的护盾：上车前那一刻的数（落下来的那一小会儿回了一点）
            Assert.True(s.E[car].Alive); Assert.Equal(at, s.E[car].M.Pos.X, 1); Assert.Equal(carFull - 100f, s.E[car].Shield);
            // 跳出来落下去不会马上又坐回去；过了间隔再从上面落下来才行
            Idle(s, p, 0.6);
            Assert.False(s.IsDriving(p));
            Idle(s, p, r.Inner.CarReenterSec);
            Drop(s, p, s.E[car].M.Pos.X, 2f + r.Inner.CarTopHeight + 1.5f);
            Assert.True(s.IsDriving(p));
            Assert.Equal(carFull - 100f, s.E[p].Shield);                             // 车的血量接着上次的
        }

        // 车有血量，会被打坏（ARC-R95）：开着的时候血量打空——车没了，人被弹出来、不算失败、护盾是自己原来的；
        // 连车带人掉出关卡——车没了，人按掉下去算一次失败
        [Fact]
        public void ADestroyedCarEjectsItsDriverAndIsGone()
        {
            var bp = Flat(new MechPart[0]); bp.Name = "car-wreck";
            bp.Cars = new[] { new Vec3(20f, 2f, 32f), new Vec3(30f, 2f, 32f) };
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            float own = s.E[p].Shield;
            Drop(s, p, 20f, 2f + r.Inner.CarTopHeight + 1.5f);
            Assert.True(s.IsDriving(p));
            int fails = s.InnerFails[s.SlotOf[p]];
            s.Damage(-1, -1, 0, p, r.Weapons[MatchRuleSet.WeaponEnvironment], 1e6f, 0, 0, -1);
            Assert.False(s.IsDriving(p)); Assert.True(s.E[p].Alive);
            Assert.Equal(MatchRuleSet.UnitRifle, s.E[p].Unit); Assert.Equal(own, s.E[p].Shield);
            Assert.Equal(fails, s.InnerFails[s.SlotOf[p]]);
            int alive = 0; for (int i = 0; i < s.Count; i++) if (s.E[i].IsCar && s.E[i].Alive) alive++;
            Assert.Equal(1, alive);                                                  // 坏的那辆没了，另一辆还在
            // 第二辆：开出地板边缘掉下去
            Idle(s, p, r.Inner.CarReenterSec);
            Drop(s, p, 30f, 2f + r.Inner.CarTopHeight + 1.5f);
            Assert.True(s.IsDriving(p));
            Put(s, p, 2f, 1f);
            for (int t = 0; t < 30 * 20 && (s.InnerFails[s.SlotOf[p]] == fails || !s.E[p].Alive); t++) Step(s, p, 0f, 0f, false);
            Assert.Equal(fails + 1, s.InnerFails[s.SlotOf[p]]);
            Assert.False(s.IsDriving(p)); Assert.Equal(MatchRuleSet.UnitRifle, s.E[p].Unit);
            alive = 0; for (int i = 0; i < s.Count; i++) if (s.E[i].IsCar && s.E[i].Alive) alive++;
            Assert.Equal(0, alive);
        }

        // 车有攻击能力和碾压能力（ARC-R95）：开着车开火打得到守卫；开着车撞上守卫，守卫掉护盾。
        // 停着的车会被守卫和陷阱打坏
        [Fact]
        public void TheCarShootsAndCrushesAndAParkedCarIsWornDownByGuardsAndTraps()
        {
            var shooter = new MechPart { Kind = MechKind.Shooter, Pos = new Vec3(10f, 2.6f, 32f), Weapon = MatchRuleSet.WeaponTrapShooter };
            var bp = Flat(new[] { shooter }); bp.Name = "car-fight";
            bp.Cars = new[] { new Vec3(14f, 2f, 32f) };
            bp.Guards = new[] { new LevelGuard { Pos = new Vec3(40f, 2f, 32f) } };
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            int car = CarOf(s), g = GuardOf(s, 0);
            float carFull = s.E[car].Shield;
            // 停在弹道上的车：被射击装置打掉血
            Idle(s, p, 4);
            Assert.True(s.E[car].Shield < carFull, "the parked car took no damage from the shooter");
            // 坐进去，开到守卫追踪距离之外一点，开火：守卫掉护盾
            Drop(s, p, 14f, 2f + r.Inner.CarTopHeight + 1.5f);
            Assert.True(s.IsDriving(p));
            Put(s, p, 40f - r.Inner.GuardLeash - 2f, 2f);
            float gFull = s.E[g].Shield;
            for (int t = 0; t < 30 * 4 && s.E[g].Shield >= gFull; t++) Attack(s, p, 0f);
            Assert.True(s.E[g].Shield < gFull, "the car's gun never hurt the guard");
            // 开着车一直往守卫身上顶：碾压，每隔 CarCrushSec 扣它一次
            float before = s.E[g].Shield; int hits = 0;
            for (int t = 0; t < 30 * 3 && s.E[g].Alive; t++) { float was = s.E[g].Shield; Step(s, p, 1f, 0f, false); if (was - s.E[g].Shield >= r.Inner.CarCrushDamage - 0.5f) hits++; }
            Assert.True(hits >= 2 || !s.E[g].Alive, "driving into the guard did not crush it: shield " + before + " -> " + s.E[g].Shield + ", crush hits " + hits);
            // 下车走开：守卫（还活着的话换一个关卡测）——停着的车在守卫追踪距离里，被守卫打掉血
            var bp2 = Flat(new MechPart[0]); bp2.Name = "car-guarded";
            bp2.Cars = new[] { new Vec3(36f, 2f, 32f) };
            bp2.Guards = new[] { new LevelGuard { Pos = new Vec3(40f, 2f, 32f) } };
            var s2 = PlayLevel(bp2, out r, out p);
            int car2 = CarOf(s2);
            float full2 = s2.E[car2].Shield;
            Idle(s2, p, 8);
            Assert.True(s2.E[car2].Shield < full2, "the guard ignored a parked car inside its leash");
        }

        // ------------------------------------------------------------------ 机关一览（用户 2026-12-12 16:57：试手感用的关卡）

        // 这张关卡摆得合格、文本与编辑器往返不变、开得起来；里面有说好的那些机关
        [Fact]
        public void TheShowcaseLevelIsValidAndHasEveryMechanismItPromises()
        {
            var bp = Levels.Showcase();
            Assert.Empty(bp.Validate());
            string text = bp.ToText();
            Assert.Equal(text, LevelBlueprint.Parse(text).ToText());
            Assert.Equal(text, LevelEditor.FromBlueprint(LevelBlueprint.Parse(text)).ToBlueprint().ToText());
            Assert.Equal(text, SolidLevels.Blueprint("showcase").ToText());
            foreach (var kind in new[] { MechKind.Plate, MechKind.Door, MechKind.Bounce, MechKind.Gravity, MechKind.Wind, MechKind.Rail, MechKind.Swing, MechKind.Seesaw, MechKind.Magnet, MechKind.MagnetSwitch, MechKind.Hazard, MechKind.Shooter, MechKind.Teleport })
                Assert.Contains(bp.Mech, m => m.Kind == kind);
            Assert.Contains(bp.Mech, m => m.Kind == MechKind.Gravity && m.Power < 0f); Assert.Contains(bp.Mech, m => m.Kind == MechKind.Gravity && m.Power > 0f);
            Assert.Equal(1, bp.Cars.Length); Assert.Equal(2, bp.Guards.Length); Assert.Equal(3, bp.HiddenSolids.Length); Assert.Equal(5, bp.Checkpoints.Length);
            Assert.Contains(bp.Guards, g => g.Patrols); Assert.Contains(bp.Guards, g => g.Cloaked);
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p, MatchRuleSet.UnitSword);
            Assert.Equal(7f, s.E[p].M.Pos.X, 1); Assert.Equal(4f, s.E[p].M.Y, 2);
            // 射击装置朝左打；弹丸被 119 米的方块挡住，飞不到 108 米的检查点
            var sh = Array.Find(bp.Mech, m => m.Kind == MechKind.Shooter);
            Assert.Equal(180f, Math.Abs(sh.Turn.Z), 1);
            // 人站在攻击范围以内（ARC-R174、R175：范围里没人它不开火）、方块的这一边：弹丸被方块挡住，打不到人
            var cp = Array.Find(bp.Checkpoints, c => Math.Abs(c.X - 108f) < 0.5f);
            Assert.True(sh.Pos.X - 109f < r.Weapons[MatchRuleSet.WeaponTrapShooter].Range);
            Put(s, p, 109f, cp.Y); float full = s.E[p].Shield;   // 检查点与尖刺（112 米）之间
            var bolts = new List<Vec3>(); Idle(s, p, 6);
            Bolts.At(s.Terrain, Array.FindIndex(s.Terrain.Mech, m => m.Kind == MechKind.Shooter), s.Tick, r, bolts, null);
            Assert.NotEmpty(bolts);
            foreach (var b in bolts) Assert.InRange(b.X, 119.4f, 123.1f);
            Assert.Equal(full, s.E[p].Shield);
            Put(s, p, 7f, 4f); Idle(s, p, 1);
            Idle(s, p, 3);                                                           // 开局站着不会掉下去、不会挨打
            Assert.Equal(0, s.InnerFails[s.SlotOf[p]]);
        }

        // 沿路走一遍关键的几处，确认试手感的时候不会卡死：踩板开门走过去；磁性开关开第二扇门；隐形的平台托得住人；传送装置把人送到终点跟前
        [Fact]
        public void TheShowcaseLevelCanBeWalkedThroughAtItsGates()
        {
            MatchRuleSet r; int p;
            var s = PlayLevel(Levels.Showcase(), out r, out p, MatchRuleSet.UnitSword);
            // 门关着：走不过去；踩过板再走：过去了
            for (int t = 0; t < 30 * 4 && s.E[p].M.Pos.X < 22f; t++) Step(s, p, 1f, 0f, false);
            Assert.True(s.E[p].M.Pos.X > 21f, "stuck at the first door: x=" + s.E[p].M.Pos.X);
            // 磁性开关和第二扇门都在 104 米：带剑的人走过去门是开的
            Put(s, p, 101f, 4f);
            for (int t = 0; t < 30 * 3 && s.E[p].M.Pos.X < 108f; t++) Step(s, p, 1f, 0f, false);
            Assert.True(s.E[p].M.Pos.X >= 108f, "stuck at the magnet door: x=" + s.E[p].M.Pos.X);
            // 隐形的平台（166 至 174 米的缺口）：走得过去，没有掉下去
            int fails = s.InnerFails[s.SlotOf[p]];
            Put(s, p, 162f, 4f);
            for (int t = 0; t < 30 * 4 && s.E[p].M.Pos.X < 175.5f; t++) Step(s, p, 1f, 0f, false);
            Assert.True(s.E[p].M.Pos.X >= 175.5f); Assert.Equal(fails, s.InnerFails[s.SlotOf[p]]);
            // 走上传送装置：到了 183 米那一头；再走到终点：通关
            for (int t = 0; t < 30 * 2 && s.E[p].M.Pos.X < 182f; t++) Step(s, p, 1f, 0f, false);
            Assert.True(s.E[p].M.Pos.X >= 182f, "the teleporter did not carry the player: x=" + s.E[p].M.Pos.X);
            for (int t = 0; t < 30 * 3 && s.InnerClearedTick < 0; t++) Step(s, p, 1f, 0f, false);
            Assert.True(s.InnerClearedTick >= 0, "never reached the goal: x=" + s.E[p].M.Pos.X);
        }

        // 一个只会“按住右、走不动了就跳”的人，从起点出发能一路过到第四个检查点（125 米，车和守卫之前）：
        // 路上的机关没有一样会把人卡死（挨打、失败了回检查点接着走都算正常）
        [Fact]
        public void TheShowcaseLevelDoesNotTrapAPlayerWhoJustWalksRightAndJumps()
        {
            MatchRuleSet r; int p;
            var s = PlayLevel(Levels.Showcase(), out r, out p, MatchRuleSet.UnitSword);
            int q = s.SlotOf[p]; float lastX = s.E[p].M.Pos.X, best = lastX; int stuck = 0; string where = "";
            for (int t = 0; t < 30 * 240 && s.InnerCheckpoint < 3; t++)
            {
                float x = s.E[p].M.Pos.X;
                stuck = Math.Abs(x - lastX) < 0.01f ? stuck + 1 : 0; lastX = x;
                if (x > best) best = x;
                Step(s, p, 1f, 0f, stuck > 3 && (t / 10) % 2 == 0);                 // 走不动了：隔一会儿跳一下
                if (t % 900 == 0) where += " t" + (t / 30) + "s:x" + x.ToString("0") + "/cp" + s.InnerCheckpoint + "/fails" + s.InnerFails[q];
            }
            Assert.True(s.InnerCheckpoint >= 3, "got no further than x=" + best + " (checkpoint " + s.InnerCheckpoint + ", fails " + s.InnerFails[q] + "):" + where);
        }

        static int Piece(string name) { for (int k = 0; k < LevelEditor.Catalogue.Length; k++) if (LevelEditor.Catalogue[k].Name == name) return k; throw new ArgumentException(name); }

        /// <summary>用编辑器的操作从零搭一关：两块地板、起点终点、一块踩着才开的板、一扇门、一只箱子。鼠标都放得不太准，靠吸附对齐。</summary>
        static LevelEditor BuildSmallLevel(out EditItem plate, out EditItem door, out EditItem crate)
        {
            var ed = new LevelEditor { Name = "built" };
            var f1 = ed.Place(Piece("floor 8x2"), 10f, 3f);
            var f2 = ed.Place(Piece("floor 8x2"), 18.2f, 3.15f);          // 差 0.2 米、高 0.15 米：吸到第一块的右边，顶面对齐
            var f3 = ed.Place(Piece("floor 8x2"), 25.9f, 2.9f);
            ed.Place(Piece("START"), 7.5f, 5.1f);                         // 中心放在地板上方 0.2 米：脚吸到地板顶面
            ed.Place(Piece("GOAL"), 28f, 4.8f);
            crate = ed.Place(Piece("crate"), 10.5f, 4.6f);
            plate = ed.Place(Piece("plate (hold)"), 14f, 4.2f);
            door = ed.Place(Piece("door"), 20f, 5.9f);
            return ed;
        }

        // 放置与吸附（ARC-R79 固定尺寸的预制件；BLD-03 不放格子、贴着表面对准；IW-028 吸附）、连线（ARC-R80）、检查
        [Fact]
        public void TheEditorPlacesPrefabPiecesSnapsThemTogetherAndWiresThemByDragging()
        {
            EditItem plate, door, crate;
            var ed = BuildSmallLevel(out plate, out door, out crate);
            var f1 = ed.Items[0]; var f2 = ed.Items[1]; var f3 = ed.Items[2];
            Assert.Equal(4f, f1.HalfX); Assert.Equal(1f, f1.HalfY);                                  // 尺寸是目录定的
            Assert.Equal(18f, f2.Pos.X, 4); Assert.Equal(3f, f2.Pos.Y, 4); Assert.Equal(26f, f3.Pos.X, 4); Assert.Equal(3f, f3.Pos.Y, 4);
            Assert.Equal(4f, plate.Pos.Y, 4); Assert.Equal(4f, door.Pos.Y, 4); Assert.Equal(4f, crate.Pos.Y, 4);   // 底边吸到地板顶面
            Assert.Equal(14f, plate.Pos.X, 4);                                                      // 没有可吸的边：就在鼠标的位置，不进格子
            // 离得远就不吸
            var far = ed.Place(Piece("block 1x1"), 40.37f, 9.21f);
            Assert.Equal(40.37f, far.Pos.X, 4); Assert.Equal(9.21f, far.Pos.Y, 4);
            ed.Remove(far.Id);
            // 门还没有线：检查说它没读任何东西
            Assert.Contains("reads no other part", string.Join(" | ", ed.Problems().ToArray()));
            // 连线：从触发的拖到被控制的。反过来、连成环、钥匙连平台都连不上，各有一句原因
            Assert.Contains("gives no on/off", ed.Connect(door.Id, plate.Id));
            Assert.Contains("not controlled by anything", ed.Connect(plate.Id, crate.Id));
            Assert.Null(ed.Connect(plate.Id, door.Id));
            Assert.Null(ed.Connect(plate.Id, door.Id));                                             // 连第二遍：还是一条
            Assert.Single(door.Inputs);
            var r1 = ed.Place(Piece("relay"), 12f, 8f); var r2 = ed.Place(Piece("relay"), 13f, 8f);
            Assert.Null(ed.Connect(r1.Id, r2.Id));
            Assert.Contains("loop", ed.Connect(r2.Id, r1.Id));
            var key = ed.Place(Piece("key"), 12f, 6f); var plat = ed.Place(Piece("platform"), 30f, 9f);
            Assert.Contains("only opens doors", ed.Connect(key.Id, plat.Id));
            ed.Remove(key.Id); ed.Remove(plat.Id); ed.Remove(r2.Id);
            // 删掉被读的东西：线一起断
            Assert.Null(ed.Connect(r1.Id, door.Id)); Assert.Equal(2, door.Inputs.Count);
            ed.Remove(r1.Id); Assert.Single(door.Inputs);
            // 起点只有一个：再放一次是挪过去
            int n = ed.Items.Count;
            ed.Place(Piece("START"), 8f, 5.1f);
            Assert.Equal(n, ed.Items.Count);
            Assert.Empty(ed.Problems());
            // 变成蓝图：机关的次序自动排好（门读的板排在门前面），哪怕门是先放的
            var ed2 = new LevelEditor();
            ed2.Place(Piece("floor 8x2"), 10f, 3f);
            var d2 = ed2.Place(Piece("door"), 12f, 5.75f); var p2 = ed2.Place(Piece("plate (stays)"), 9f, 4.07f);
            Assert.Null(ed2.Connect(p2.Id, d2.Id));
            var bp2 = ed2.ToBlueprint();
            Assert.Equal(MechKind.Plate, bp2.Mech[0].Kind); Assert.True(bp2.Mech[0].Latch); Assert.Equal(MechKind.Door, bp2.Mech[1].Kind); Assert.Equal(new[] { 0 }, bp2.Mech[1].Inputs);
            Assert.Contains("needs a start", string.Join(" | ", ed2.Problems().ToArray()));
            // 转：镜子有两个角度，各转各的
            var mi = ed2.Place(Piece("mirror"), 10f, 9f);
            Assert.Equal(45f, mi.Roll); Assert.Equal(-45f, mi.RollOn);
            ed2.Rotate(mi.Id); ed2.Rotate(mi.Id, true);
            Assert.Equal(90f, mi.Roll); Assert.Equal(0f, mi.RollOn);
        }

        // 编辑器只有一种存法：关卡蓝图。内置的两张测试关打开再变回蓝图，仍然合规矩、仍然能通关
        [Fact]
        public void TheEditorOpensABlueprintAndGivesBackALevelThatStillClears()
        {
            var side = LevelEditor.FromBlueprint(Levels.SideTest());
            Assert.Empty(side.Problems());
            var bp = side.ToBlueprint();
            Assert.Equal(Levels.SideTest().Solids.Length, bp.Solids.Length); Assert.Equal(Levels.SideTest().Mech.Length, bp.Mech.Length); Assert.Equal(Levels.SideTest().Movers.Length, bp.Movers.Length);
            MatchRuleSet r; int p;
            var s = Play(bp, out r, out p, MatchRuleSet.UnitSword);
            Assert.True(RunRight(s, p, bp.Goal.X + 5f, 120) >= 0 && s.InnerClearedTick >= 0, "side test from the editor not cleared; at x=" + s.E[p].M.Pos.X);
            var puzzle = LevelEditor.FromBlueprint(Levels.PuzzleTest());
            Assert.Empty(puzzle.Problems());
            var pb = puzzle.ToBlueprint();
            s = Play(pb, out r, out p, MatchRuleSet.UnitSword);
            Assert.True(ClearPuzzle(s, p, 60), "puzzle test from the editor not cleared; at x=" + s.E[p].M.Pos.X);
            // 再打开一遍、再变回去：文本逐字相同（来回不走样）
            Assert.Equal(pb.ToText(), LevelEditor.FromBlueprint(pb).ToBlueprint().ToText());
            Assert.Equal(bp.ToText(), LevelEditor.FromBlueprint(bp).ToBlueprint().ToText());
        }

        // ARC-R71：“必须让玩家搭建完以后自己通关一遍才能保存为蓝图进行使用或分享”。搭好 → 本机试玩通关 → 录像核对通过才给传；之后再改一点，原来的录像就不算
        [Fact]
        public void ALevelBuiltInTheEditorIsSavedOnlyAfterItsAuthorClearsIt()
        {
            EditItem plate, door, crate;
            var ed = BuildSmallLevel(out plate, out door, out crate);
            Assert.Null(ed.Connect(plate.Id, door.Id));
            Assert.Empty(ed.Problems());
            string why;
            Assert.Null(LevelUpload.Of(ed.ToBlueprint(), null, out why)); Assert.Contains("no recording", why);
            // 试玩：把箱子推到板上，跳过箱子，穿过门，走到终点
            var lp = new LocalPlayer(ed.ToBlueprint());
            var sim = lp.Sim; int e = lp.Core.Entity; int cm = -1, pk = -1;
            for (int k = 0; k < sim.Terrain.Mech.Length; k++) { if (sim.Terrain.Mech[k].Kind == MechKind.Crate) cm = sim.Terrain.Mech[k].Mover; if (sim.Terrain.Mech[k].Kind == MechKind.Plate) pk = k; }
            for (int t = 0; t < 600 && sim.Terrain.FreePos[cm].X < 13.9f; t++) lp.Run(1, 1f, 0);
            Assert.Equal(1, sim.MechState[pk]);
            for (int t = 0; t < 1200 && !lp.Match.Cleared; t++)
            {
                bool wall = sim.Terrain.Ground(0, sim.E[e].M.Pos.X + 0.85f, 32f, 0.2f, sim.E[e].M.Y + 1.15f) > sim.E[e].M.Y + 0.3f;
                lp.Run(1, 1f, wall ? InputCmd.Jump : (byte)0);
            }
            Assert.True(lp.Match.Cleared, "not cleared; at x=" + sim.E[e].M.Pos.X);
            var proof = lp.Match.Proof();
            string sent = LevelUpload.Of(ed.ToBlueprint(), proof, out why); Assert.True(sent != null, why);
            // 传上去的那一份拆开读回来：还是那一关、那份录像，核对通过
            LevelProof got; var back = LevelUpload.Check(sent, out got, out why); Assert.True(back != null, why);
            Assert.Equal(ed.ToBlueprint().ToText(), back.ToText()); Assert.Equal(proof.ToText(), got.ToText());
            // 通关之后挪了一下门：原来的录像不算，传不了
            ed.Move(door.Id, 21f, 5.75f);
            Assert.Null(LevelUpload.Of(ed.ToBlueprint(), proof, out why)); Assert.Contains("different version", why);
        }

        internal sealed class NetPipe : StarStaker.Sim.Net.IOutbox
        {
            public readonly StarStaker.Sim.Net.ClientCore Core = new StarStaker.Sim.Net.ClientCore();
            public double Now;
            public void Send(byte[] data, int len) { Core.OnMessage(data, len, Now); }
        }
    }
}
