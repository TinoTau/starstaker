// InnerTests 的第 7 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：BarriersAndCoverHaveAHeightAndAttacksAboveItPass、ABarrierProtectsOnlyThePlayersBehindItFromAMovingBar、TheGravityMinePullsAGuardOffItsPost、EveryKindOfGuardHoldsItsPostAttacksWithinItsLeashAndGoesHome、TheStopButtonIsCoveredWhileAGuardIsInsideItsZone、AHomingGuardRunsThroughAPlayerStandingInItsWay、APatrollingGuardWalksItsRouteAndItsLeashIsMeasuredFromTheRoute、InAnUpsideDownGravityZoneYouFallUpStandOnTheCeilingAndJumpDownwards、TheClientPredictsUpsideDownGravity、AMagnetStripHoldsAMeleePlayerUnderTheCeilingAndLetsGoOnJump……
using System;
using System.Collections.Generic;
using Xunit;
using static StarStaker.Sim.Tests.TestLevels;

namespace StarStaker.Sim.Tests
{
    public partial class InnerTests
    {
        // ARC-R116（用户 2026-12-12 15:43）：“屏障和掩体的判断为什么等于无限高？这肯定是不对的”
        // 内部世界里屏障、掩体有高度：比它高的地方飞过去的弹丸不挡（照样打到后面够得着的人）；高度以内的照样挡
        [Fact]
        public void BarriersAndCoverHaveAHeightAndAttacksAboveItPass()
        {
            var inner = MatchRuleSet.Create("inner-side-test");
            Assert.True(inner.Growth.Barrier.Height > 0f && inner.Growth.Barrier.Height == inner.Growth.Barrier.Height);
            Assert.True(ObjectShape.HeightReaches(2f, 4.5f, 3f, 3f));                // 在高度以内
            Assert.False(ObjectShape.HeightReaches(2f, 4.5f, 4.6f, 5f));             // 整段在顶面之上
            Assert.False(ObjectShape.HeightReaches(2f, 4.5f, 0.5f, 1.9f));           // 整段在它脚下
            Assert.True(ObjectShape.HeightReaches(2f, 4.5f, 5f, 3f));                // 从上面斜着下来、穿过它的高度
            Assert.True(ObjectShape.HeightReaches(2f, 0f, 100f, 100f));              // 没有顶面的（外面的场地）：一律挡
            // 掩体顶面在 3 米（地板 2 米 + 1 米）。装置在 3.5 米高：弹丸从掩体上面过去，后面站着的人（头到 3.8 米）照样挨打
            var shooter = new MechPart { Kind = MechKind.Shooter, Pos = new Vec3(10f, 3.5f, 32f), Weapon = MatchRuleSet.WeaponTrapShooter };
            var bp = Flat(new[] { shooter }); bp.Name = "bolt-over-cover";
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            r.Weapons[MatchRuleSet.WeaponTrapShooter].CooldownSec = 1f;   // 这个测试按 1 秒一发写的（原来装置自己写 1 秒；ARC-R177 之后几秒一发取自武器，默认 3 秒）
            r.Weapons[MatchRuleSet.WeaponTrapShooter].Range = 25f;   // 这里测的是挡不挡：人站在装置 20 米外，攻击范围放到够得着（武器的攻击范围，ARC-R174、R177；默认 15 米）
            Assert.True(2f + r.Growth.SetNumbers.CoverTopHeight < 3.5f - r.ProjectileHitPad);
            s.Wear(p, Loadout.Parse(MineA2));
            Put(s, p, 30f, 2f);
            Use(s, p, Pi); Idle(s, p, 0.2);
            Assert.Equal(1, s.ObjectCount);
            float full = s.E[p].Shield;
            Idle(s, p, 4);
            Assert.True(s.E[p].Shield < full, "bolts flying above the cover's top were stopped by it");
            // 屏障顶面在 4.5 米。装置换到 5 米高的关卡：弹丸从屏障上面过去，屏障不掉护盾，画面上屏障后面还有弹丸
            var high = new MechPart { Kind = MechKind.Shooter, Pos = new Vec3(10f, 5f, 32f), Weapon = MatchRuleSet.WeaponTrapShooter };
            var bp2 = Flat(new[] { high }); bp2.Name = "bolt-over-barrier";
            var s2 = PlayLevel(bp2, out r, out p);
            r.Weapons[MatchRuleSet.WeaponTrapShooter].CooldownSec = 1f;   // 同上：按 1 秒一发写的
            Assert.True(2f + r.Growth.Barrier.Height < 5f);
            s2.Wear(p, Loadout.Parse("weapon:rifle:1-0-0;sec:barrier"));
            Put(s2, p, 24f, 2f);
            Use(s2, p, Pi);
            float hp = s2.Objects[0].Hp; var now = new List<Vec3>(); bool beyond = false;
            for (int t = 0; t < 30 * 4 && s2.ObjectCount == 1; t++)
            {
                Step(s2, p, 0f, Pi, false);
                Bolts.At(s2.Terrain, 0, s2.Tick, r, now, null, s2.Field);
                foreach (var b in now) if (b.X > 23f) beyond = true;
            }
            Assert.True(beyond, "bolts above the barrier's top were stopped by it");
            Assert.True(s2.ObjectCount == 1 && s2.Objects[0].Hp == hp, "the barrier took damage from bolts that flew over it");
        }

        // ARC-R117（用户 2026-12-12 15:43）：“屏障只能保护屏障之后的人，而不是任何一边的人”
        // 横杆从右往左扫（回程）。屏障立在 22 米。甲在 24 米（和来的横杆同一边）：照样挨打；乙在 19 米（屏障后面）：这一趟不挨打
        [Fact]
        public void ABarrierProtectsOnlyThePlayersBehindItFromAMovingBar()
        {
            var bar = new MechPart { Kind = MechKind.Hazard, Pos = new Vec3(14f, 2.6f, 32f), Half = new Vec3(0.5f, 0.2f, 1.5f), Weapon = MatchRuleSet.WeaponTrapBar, PeriodSec = 8f, Track = new SolidTrack { A = new Vec3(14f, 2.6f, 32f), B = new Vec3(30f, 2.6f, 32f) } };
            var bp = Flat(new[] { bar }); bp.Name = "bar-sides";
            MatchRuleSet r; int a;
            var s = PlayLevel(bp, out r, out a);
            int b = s.JoinPlayer(0, MatchRuleSet.UnitRifle);
            s.Wear(a, Loadout.Parse("weapon:rifle:1-0-0;sec:barrier"));
            int period = (int)Math.Round(8f * r.TickHz);
            Put(s, a, 24f, 2f); Put(s, b, 19f, 2f);
            // 等横杆走到右头（30 米），回程开始时甲朝左放屏障（立在 22 米）
            while (s.Tick % period != period / 2) { Step(s, a, 0f, Pi, false); Put(s, b, 19f, 2f); }
            Put(s, a, 24f, 2f); Put(s, b, 19f, 2f);
            Use(s, a, Pi);
            Assert.Equal(1, s.ObjectCount); Assert.Equal(22f, s.Objects[0].Pos.X, 2);
            float fa = s.E[a].Shield, fb = s.E[b].Shield;
            for (int t = 0; t < period / 2 - 2; t++) { Send(s, b, InputCmd.From(new Vec2(0f, 0f), 0f, 0)); Step(s, a, 0f, Pi, false); }
            Assert.True(s.E[a].Shield < fa - 30f, "the player on the bar's side of the barrier was protected");
            Assert.True(s.E[b].Shield >= fb, "the player behind the barrier was hit");
        }

        // 引力雷真的能把守卫吸出去：B 套 2 件的雷放在守卫追踪距离的边上，守卫被拉过去；雷没了它回岗位
        [Fact]
        public void TheGravityMinePullsAGuardOffItsPost()
        {
            var bp = Flat(new MechPart[0]); bp.Name = "guard-pull";
            bp.Guards = new[] { new LevelGuard { Pos = new Vec3(40f, 2f, 32f) } };
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            int g = GuardOf(s, 0);
            s.Wear(p, Loadout.Parse("helmet:A:speed2+shield3:mine-B;armor:A:shield4+regen1:mine-B;weapon:rifle:1-0-0;sec:mine"));
            Assert.Equal(Trait.MineStealth, s.SecTraits[s.SlotOf[p]]);
            Put(s, p, 40f - 3f - r.Growth.Mine.ThrowDist, 2f);                        // 雷落在守卫左边 3 米
            Use(s, p, 0f);
            Put(s, p, 6f, 2f);
            float min = 40f;
            for (int t = 0; t < 30 * 4 && s.ObjectCount > 0; t++) { Step(s, p, 0f, 0f, false); min = Math.Min(min, s.E[g].M.Pos.X); }
            Assert.True(min < 40f - 0.5f, "the gravity mine did not pull the guard: nearest it got to the mine is x=" + min);
        }

        // ------------------------------------------------------------------ 守卫可以是六种单位；归位的守卫穿过玩家（ARC-R108、R118、R119 的收尾）

        // 蓝图里的守卫可以是机器人（近战、远程）、土著（近战、射手）、精英、首领：文本往返不变、编辑器里各有一件；
        // 每一种都站在岗位上、人进了追踪距离就打、人走了就回岗位
        [Theory]
        [InlineData(GuardKind.Melee, "melee")]
        [InlineData(GuardKind.Ranged, "ranged")]
        [InlineData(GuardKind.Native, "native")]
        [InlineData(GuardKind.NativeShooter, "native-shooter")]
        [InlineData(GuardKind.Elite, "elite")]
        [InlineData(GuardKind.Boss, "boss")]
        public void EveryKindOfGuardHoldsItsPostAttacksWithinItsLeashAndGoesHome(GuardKind kind, string word)
        {
            var bp = Flat(new MechPart[0]); bp.Name = "guard-" + word;
            bp.Guards = new[] { new LevelGuard { Pos = new Vec3(40f, 2f, 32f), Kind = kind } };
            string text = bp.ToText();
            Assert.Contains("guard 40,2,32 " + word, text);
            Assert.Equal(text, LevelBlueprint.Parse(text).ToText());
            var ed = LevelEditor.FromBlueprint(LevelBlueprint.Parse(text));
            var item = ed.Items.Find(x => x.Kind == EditKind.Guard);
            Assert.Equal(kind, item.Guard); Assert.True(item.Piece >= 0); Assert.Equal(kind, LevelEditor.Catalogue[item.Piece].Guard);
            Assert.Equal(text, ed.ToBlueprint().ToText());
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            int g = GuardOf(s, 0);
            Assert.Equal(GuardKinds.Unit(kind), s.E[g].Unit); Assert.True(s.E[g].Posted);
            // 人在起点：它不动
            float full = s.E[p].Shield;
            Idle(s, p, 2);
            Assert.Equal(40f, s.E[g].M.Pos.X, 1); Assert.Equal(full, s.E[p].Shield);
            // 人进了追踪距离：挨打
            Put(s, p, 40f - r.Inner.GuardLeash + 3f, 2f);
            for (int t = 0; t < 30 * 10 && s.E[p].Shield >= full; t++) Step(s, p, 0f, 0f, false);
            Assert.True(s.E[p].Shield < full, "the " + word + " guard never attacked a player inside its leash");
            // 人回起点：它回岗位，人不再挨打
            Put(s, p, 6f, 2f); Idle(s, p, 6);
            Assert.InRange(s.E[g].M.Pos.X, 40f - r.RobotArriveDist - 0.01f, 40f + r.RobotArriveDist + 0.01f);
            float after = s.E[p].Shield; Idle(s, p, 2); Assert.True(s.E[p].Shield >= after);
        }

        // ARC-R205（用户 2026-12-13 14:11）：“击败守卫以后按钮的保护罩消失，玩家才能碰到按钮。所有通关按钮只要身体接触就可以了，不需要单独按键”
        // ARC-R206（用户 2026-12-13 14:32）：“在放置终点按钮的附近划一个区域……只要这个区域里有守卫，终点按钮就无法被触发，
        // 玩家把这个区域的守卫消灭，或者把守卫引出区域，都可以触发终点按钮”（取代 R205 后做的“守卫全被击败过一次罩子才消失、之后一直开着”，那个测试改写成这一个）
        [Fact]
        public void TheStopButtonIsCoveredWhileAGuardIsInsideItsZone()
        {
            var bp = Flat(new MechPart[0]); bp.Name = "goalzone";
            bp.HasGoalZone = true; bp.GoalZonePos = new Vec3(52f, 2f, 32f); bp.GoalZoneHalf = new Vec3(8f, 2f, 1.5f);   // 底面中心在地面上（ARC-R207 起写的是底面）
            bp.Guards = new[] { new LevelGuard { Pos = new Vec3(30f, 2f, 32f) }, new LevelGuard { Pos = new Vec3(50f, 2f, 32f) } };   // 一个在区外，一个在区里（按 x 排，编辑器也这么排）
            Assert.Empty(bp.Validate());
            string text = bp.ToText();
            Assert.Contains("goalzone 52,2,32 8,2,1.5", text);
            Assert.Equal(text, LevelBlueprint.Parse(text).ToText());
            var ed = LevelEditor.FromBlueprint(LevelBlueprint.Parse(text));
            Assert.Single(ed.Items.FindAll(x => x.Kind == EditKind.GoalZone));
            Assert.Equal(text, ed.ToBlueprint().ToText());   // 编辑器里也带着
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            int inside = GuardOf(s, 1), outside = GuardOf(s, 0);   // 守卫按 x 排：30 的在前
            Assert.Equal(50f, s.E[inside].M.Pos.X, 1);
            Idle(s, p, 0.1);
            Assert.True(s.InnerCoverUp);
            // 区里有守卫：身体碰到按钮也不算
            Put(s, p, bp.Goal.X, bp.Goal.Y); Idle(s, p, 0.3);
            Assert.True(s.InnerClearedTick < 0);
            // 把区里的守卫引出去（这里直接挪到区外）：罩子没了，站在按钮上的人当场算按下（不用按键）
            Put(s, inside, 40f, 2f); s.Step();
            Assert.False(s.InnerCoverUp);
            Assert.True(s.InnerClearedTick >= 0);
            // 另一局：消灭区里的守卫也行；区外的守卫活着不碍事
            s = PlayLevel(bp, out r, out p); inside = GuardOf(s, 1);
            Put(s, p, bp.Goal.X, bp.Goal.Y); Idle(s, p, 0.2);
            Assert.True(s.InnerCoverUp && s.InnerClearedTick < 0);
            var w = r.Weapons[r.Units[s.E[p].Unit].Weapon];
            for (int k = 0; k < 200 && s.E[inside].Alive; k++) s.Damage(p, 0, inside, w);   // 一下伤害有上限：多打几下
            Assert.False(s.E[inside].Alive);
            s.Step();
            Assert.False(s.InnerCoverUp); Assert.True(s.InnerClearedTick >= 0);
            // 守卫走回区里（或者复活回来）又会罩上：这里把区外那个守卫挪进去
            int other = GuardOf(s, 0);
            Put(s, other, 54f, 2f); s.Step();
            Assert.True(s.InnerCoverUp);
            // 没有终点区的关卡：从来不罩
            Assert.DoesNotContain("goalzone", Levels.SideTest().ToText());
        }

        // 归位的守卫从玩家身上穿过去（2026-12-12 发现：路上站着人，它被挡住、回不了岗位）
        [Fact]
        public void AHomingGuardRunsThroughAPlayerStandingInItsWay()
        {
            var bp = Flat(new MechPart[0]); bp.Name = "guard-through";
            bp.Guards = new[] { new LevelGuard { Pos = new Vec3(40f, 2f, 32f) } };
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            int g = GuardOf(s, 0);
            Put(s, p, 34f, 2f);                                                      // 人站在它回岗位的路上
            s.E[g].M.Pos = new Vec2(40f - r.Inner.GuardLeash - r.Inner.GuardBuffer - 1f, 32f);
            float full = s.E[p].Shield; bool home = false;
            for (int t = 0; t < 30 * 3 && !home; t++) { Step(s, p, 0f, 0f, false); home = t > 0 && !s.E[g].Homing; if (!home) Assert.True(s.E[p].Shield >= full, "the homing guard attacked on its way"); }
            Assert.True(home, "the homing guard was stopped by the player: guard at x=" + s.E[g].M.Pos.X);
            Assert.InRange(s.E[g].M.Pos.X, 40f - r.RobotArriveDist - 0.01f, 40f + r.RobotArriveDist + 0.01f);
            Assert.Equal(34f, s.E[p].M.Pos.X, 1);                                    // 人没有被它推走
        }

        // ------------------------------------------------------------------ 巡逻的守卫、颠倒重力、磁铁（ARC-R90、R94、R98、R100、R122）

        // 巡逻的守卫：没有目标时在岗位和巡逻点之间来回走（平常的速度）；追踪距离从这一段路量；文本与编辑器往返不变
        [Fact]
        public void APatrollingGuardWalksItsRouteAndItsLeashIsMeasuredFromTheRoute()
        {
            var bp = Flat(new MechPart[0]); bp.Name = "patrol";
            bp.Guards = new[] { new LevelGuard { Pos = new Vec3(30f, 2f, 32f), Patrols = true, PatrolTo = new Vec3(44f, 2f, 32f) } };
            string text = bp.ToText();
            Assert.Contains("guard 30,2,32 melee patrol 44,2,32", text);
            Assert.Equal(text, LevelBlueprint.Parse(text).ToText());
            var ed = LevelEditor.FromBlueprint(LevelBlueprint.Parse(text));
            var item = ed.Items.Find(x => x.Kind == EditKind.GuardPatrol);
            Assert.NotNull(item); Assert.Equal(44f, item.PosB.X, 3); Assert.Equal(Piece("guard patrol (melee)"), item.Piece);
            Assert.Equal(text, ed.ToBlueprint().ToText());
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            int g = GuardOf(s, 0);
            // 人在起点（离这段路 24 米）：它来回走，两头都到过，不出这段路，速度是平常的
            float min = 1e9f, max = -1e9f, fastest = 0f, was = s.E[g].M.Pos.X, full = s.E[p].Shield;
            for (int t = 0; t < 30 * 16; t++) { Step(s, p, 0f, 0f, false); float x = s.E[g].M.Pos.X; min = Math.Min(min, x); max = Math.Max(max, x); fastest = Math.Max(fastest, Math.Abs(x - was)); was = x; }
            Assert.InRange(min, 30f - 0.01f, 30f + r.PatrolTurnDist + 0.01f); Assert.InRange(max, 44f - r.PatrolTurnDist - 0.01f, 44f + 0.01f);
            Assert.Equal(r.Units[s.E[g].Unit].Speed / r.TickHz, fastest, 2);
            Assert.Equal(full, s.E[p].Shield);
            // 人站在巡逻点那一头的追踪距离以内（离岗位那个点 20 米，离这段路 6 米）：挨打
            Put(s, p, 44f + r.Inner.GuardLeash - 2f, 2f);
            for (int t = 0; t < 30 * 12 && s.E[p].Shield >= full; t++) Step(s, p, 0f, 0f, false);
            Assert.True(s.E[p].Shield < full, "the patrolling guard ignored a player within its leash of the far end of its route");
            // 起点、检查点离这段路太近：不合格（按路量，不是按岗位那个点量）
            bp.Checkpoints = new[] { new Vec3(44f + r.Inner.GuardLeash - 1f, 2f, 32f) };
            Assert.Contains(bp.Validate(), x => x.Contains("guard 0 can chase players to checkpoint 0"));
        }

        // ARC-R90 的第二种（用户 2026-12-12：重力“两种都要”）：颠倒重力的范围里人往上掉、顶着天花板站住、能沿着天花板走；
        // 在天花板上起跳是朝下蹬、再被拉回去；走出范围就照常掉下来。客户端预测一路不被校正
        [Fact]
        public void InAnUpsideDownGravityZoneYouFallUpStandOnTheCeilingAndJumpDownwards()
        {
            var zone = new MechPart { Kind = MechKind.Gravity, Pos = new Vec3(20f, 5f, 32f), Half = new Vec3(4f, 4f, 1.5f), Power = -1f };
            var bp = Flat(new[] { zone }); bp.Name = "upside-down";
            var solids = new List<BlueprintPart>(bp.Solids); solids.Add(Box(14f, 28f, 8f, 8.5f)); bp.Solids = solids.ToArray();     // 天花板：板底在 8 米
            Assert.Empty(bp.Validate());
            Assert.Equal(bp.ToText(), LevelBlueprint.Parse(bp.ToText()).ToText());
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            float ceil = 8f - r.BodyHeight;                                          // 顶着板底时脚的高度
            // 范围外面：站着不动
            Put(s, p, 10f, 2f); Idle(s, p, 1);
            Assert.Equal(2f, s.E[p].M.Y, 3);
            // 走进范围：被托起来，掉到天花板上站住
            Put(s, p, 18f, 2f);
            for (int t = 0; t < 90 && Math.Abs(s.E[p].M.Y - ceil) > 1e-3f; t++) Step(s, p, 0f, 0f, false);
            Assert.Equal(ceil, s.E[p].M.Y, 3);
            Idle(s, p, 0.5); Assert.Equal(ceil, s.E[p].M.Y, 3);
            // 沿着天花板走
            float x0 = s.E[p].M.Pos.X;
            for (int t = 0; t < 15; t++) Step(s, p, 1f, 0f, false);
            Assert.True(s.E[p].M.Pos.X > x0 + 2f); Assert.Equal(ceil, s.E[p].M.Y, 3);
            // 起跳：朝下蹬出去一个跳跃的高度，再回到天花板
            float low = ceil; Step(s, p, 0f, 0f, true);
            for (int t = 0; t < 90; t++) { Step(s, p, 0f, 0f, false); low = Math.Min(low, s.E[p].M.Y); if (t > 5 && Math.Abs(s.E[p].M.Y - ceil) < 1e-3f) break; }
            Assert.InRange(ceil - low, r.JumpHeight - 0.15f, r.JumpHeight + 0.15f);
            Assert.Equal(ceil, s.E[p].M.Y, 3);
            // 走出范围（24 米以外）：掉回地面
            for (int t = 0; t < 120 && s.E[p].M.Pos.X < 26f; t++) Step(s, p, 1f, 0f, false);
            Idle(s, p, 2);
            Assert.Equal(2f, s.E[p].M.Y, 3);
            // 编辑器里有这一件
            Assert.Equal(-1f, LevelEditor.Catalogue[Piece("gravity (upside down)")].Power);
        }

        [Fact]
        public void TheClientPredictsUpsideDownGravity()
        {
            var ed = new LevelEditor { Name = "upside-net" };
            ed.Place(Piece("floor 8x2"), 10f, 3f); ed.Place(Piece("floor 8x2"), 18f, 3f);
            ed.Place(Piece("ledge 3x0.5"), 12f, 9f); ed.Place(Piece("ledge 3x0.5"), 15f, 9f);       // 天花板
            ed.Place(Piece("START"), 7f, 5f); ed.Place(Piece("GOAL"), 21f, 5f);
            ed.Place(Piece("gravity (upside down)"), 13f, 7f);
            Assert.Empty(ed.Problems());
            var lp = new LocalPlayer(ed.ToBlueprint());
            var sim = lp.Sim; int e = lp.Core.Entity;
            int corrections = lp.Core.M.Corrections;
            lp.Run(40, 1f, 0);                                                       // 走进范围，被托到天花板
            lp.Run(20, 0f, 0);
            Assert.True(sim.E[e].M.Y > 5f, "never rose: y=" + sim.E[e].M.Y);
            lp.Run(1, 0f, InputCmd.Jump); lp.Run(30, 0f, 0);                         // 朝下蹬一次
            lp.Run(40, -1f, 0);                                                      // 走出去，掉回地面
            Assert.Equal(sim.E[e].M.Y, lp.Core.Predicted.Y, 2);
            Assert.Equal(corrections, lp.Core.M.Corrections);
        }

        // ARC-R94、R98、R100：磁性表面只吸带近战武器的人。贴在天花板下面的一条：带剑的人跳起来够到就被吸住、不掉下来，能沿着它走过缺口；
        // 按跳跃弹开（朝下）；带枪的人不被吸
        [Fact]
        public void AMagnetStripHoldsAMeleePlayerUnderTheCeilingAndLetsGoOnJump()
        {
            // 地板 4 到 60 米；磁条在 5 米高，从 16 米到 30 米（人站在地上够不着，跳起来够得着）
            var strip = new MechPart { Kind = MechKind.Magnet, Pos = new Vec3(16f, 5f, 32f), Track = new SolidTrack { A = new Vec3(16f, 5f, 32f), B = new Vec3(30f, 5f, 32f) } };
            var bp = Flat(new[] { strip }); bp.Name = "magnet";
            Assert.Empty(bp.Validate());
            Assert.Equal(bp.ToText(), LevelBlueprint.Parse(bp.ToText()).ToText());
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p, MatchRuleSet.UnitSword);
            float held = 5f - r.BodyHeight - 0.02f;                                  // 吸住时脚的高度：头顶离磁条 2 厘米
            Assert.True(2f + r.BodyHeight * 0.5f < 5f - r.Inner.MagnetReach - r.BodyHeight * 0.5f, "the strip is within reach from the floor: the test would prove nothing");
            // 站在下面不跳：够不着
            Put(s, p, 18f, 2f); Idle(s, p, 1);
            Assert.Equal(2f, s.E[p].M.Y, 3);
            // 跳一下，松开跳跃键：被吸住
            Step(s, p, 0f, 0f, true);
            for (int t = 0; t < 30 && Math.Abs(s.E[p].M.Y - held) > 1e-3f; t++) Step(s, p, 0f, 0f, false);
            Assert.Equal(held, s.E[p].M.Y, 3);
            Idle(s, p, 1); Assert.Equal(held, s.E[p].M.Y, 3);                        // 不掉下来
            // 沿着它走
            for (int t = 0; t < 30; t++) Step(s, p, 1f, 0f, false);
            Assert.True(s.E[p].M.Pos.X > 22f); Assert.Equal(held, s.E[p].M.Y, 3);
            // 轻点一下跳跃：朝下弹开，不被吸回去，落回地面
            Step(s, p, 0f, 0f, true);
            Assert.True(s.E[p].M.VelY < 0f || s.E[p].M.Y < held);
            Idle(s, p, 1.5);
            Assert.Equal(2f, s.E[p].M.Y, 3);
            // 带枪的人：跳起来也不被吸
            var s2 = PlayLevel(bp, out r, out p, MatchRuleSet.UnitRifle);
            Put(s2, p, 18f, 2f); Step(s2, p, 0f, 0f, true);
            for (int t = 0; t < 60; t++) Step(s2, p, 0f, 0f, false);
            Assert.Equal(2f, s2.E[p].M.Y, 3);
        }

        // 竖着贴在墙上的磁条：带近战武器的人贴上去不掉，用上下键沿着它爬，爬到头按跳跃跳开
        [Fact]
        public void AMagnetStripOnAWallIsClimbedWithUpAndDown()
        {
            var strip = new MechPart { Kind = MechKind.Magnet, Pos = new Vec3(20f, 2.5f, 32f), Track = new SolidTrack { A = new Vec3(20f, 2.5f, 32f), B = new Vec3(20f, 9f, 32f) } };
            var bp = Flat(new[] { strip }, 20.1f); bp.Name = "magnet-wall";            // 20.1 米处有一堵墙（高到 5.5 米），磁条贴在它左边、比墙还高
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p, MatchRuleSet.UnitSword);
            Put(s, p, 19.2f, 2f); Idle(s, p, 0.3);
            float x = s.E[p].M.Pos.X;
            Assert.Equal(20f - r.Units[s.E[p].Unit].Radius - 0.02f, x, 2);            // 被吸到磁条旁边
            for (int t = 0; t < 60; t++) Step(s, p, 0f, 1f, false);                  // 按上：往上爬
            Assert.True(s.E[p].M.Y > 5f, "did not climb: y=" + s.E[p].M.Y);
            float top = s.E[p].M.Y;
            Idle(s, p, 1); Assert.Equal(top, s.E[p].M.Y, 3);                         // 松手：不掉
            for (int t = 0; t < 15; t++) Step(s, p, 0f, -1f, false);                 // 按下：往下爬
            Assert.True(s.E[p].M.Y < top - 1f);
        }

        // 联动的标签（ARC-R130“连线画法用颜色+数字标签来辨识”）：被读着的触发器按摆放先后从 1 起编号；没被读着的没有编号；断开之后编号收回
        [Fact]
        public void LinkedTriggersAreNumberedInTheOrderTheyWerePlaced()
        {
            var ed = new LevelEditor { Name = "labels" };
            ed.Place(Piece("floor 8x2"), 10f, 3f);
            var loose = ed.Place(Piece("switch"), 6f, 6f);
            var a = ed.Place(Piece("switch"), 8f, 6f);
            var b = ed.Place(Piece("plate (hold)"), 10f, 4f);
            var door1 = ed.Place(Piece("door"), 12f, 6f);
            var door2 = ed.Place(Piece("door"), 14f, 6f);
            Assert.Empty(ed.LinkNumbers());
            Assert.Null(ed.Connect(b.Id, door1.Id)); Assert.Null(ed.Connect(a.Id, door2.Id)); Assert.Null(ed.Connect(b.Id, door2.Id));
            var n = ed.LinkNumbers();
            Assert.Equal(2, n.Count);
            Assert.Equal(1, n[a.Id]); Assert.Equal(2, n[b.Id]);          // 按摆放的先后，不按连线的先后
            Assert.False(n.ContainsKey(loose.Id)); Assert.False(n.ContainsKey(door1.Id));
            ed.Disconnect(a.Id, door2.Id);
            n = ed.LinkNumbers();
            Assert.Equal(1, n.Count); Assert.Equal(1, n[b.Id]);
        }

        // 磁性开关（ARC-R100“磁性开关吸上去就通”）：带近战武器的人在它跟前就通，走开之后再保持一会儿才断（ARC-R127“磁性开关用保持一会儿”）；带枪的人不算
        [Fact]
        public void AMagnetSwitchIsOnWhileAMeleePlayerIsNextToIt()
        {
            var sw = new MechPart { Kind = MechKind.MagnetSwitch, Pos = new Vec3(20f, 3f, 32f), Radius = 1.2f };
            var door = new MechPart { Kind = MechKind.Door, Solid = 1, Inputs = new[] { 0 } };
            var bp = Flat(new[] { sw, door }, 26f); bp.Name = "magnet-switch";
            Assert.Empty(bp.Validate());
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p, MatchRuleSet.UnitSword);
            Put(s, p, 10f, 2f); Idle(s, p, 0.3);
            Assert.Equal(0, s.MechState[0]); Assert.Equal(0, s.MechState[1]);
            Put(s, p, 20f, 2f); Idle(s, p, 0.3);
            Assert.Equal(1, s.MechState[0]); Assert.Equal(1, s.MechState[1]);        // 门开了
            Put(s, p, 10f, 2f); Idle(s, p, r.Inner.MagnetSwitchHoldSec - 0.5);
            Assert.Equal(1, s.MechState[0]); Assert.Equal(1, s.MechState[1]);        // 走开了：还保持着
            Idle(s, p, 0.7);
            Assert.Equal(0, s.MechState[0]); Assert.Equal(0, s.MechState[1]);        // 过了保持的时间：断了，门关上
            var s2 = PlayLevel(bp, out r, out p, MatchRuleSet.UnitRifle);
            Put(s2, p, 20f, 2f); Idle(s2, p, 0.3);
            Assert.Equal(0, s2.MechState[0]);
            // 编辑器里两件磁铁往返不变
            var ed = new LevelEditor { Name = "magnet-ed" };
            ed.Place(Piece("floor 8x2"), 10f, 3f); ed.Place(Piece("START"), 7f, 5f); ed.Place(Piece("GOAL"), 13f, 5f);
            ed.Place(Piece("magnet strip"), 8f, 8f); ed.Place(Piece("magnet switch"), 11f, 6f);
            Assert.Empty(ed.Problems());
            string text = ed.ToBlueprint().ToText();
            Assert.Equal(text, LevelEditor.FromBlueprint(LevelBlueprint.Parse(text)).ToBlueprint().ToText());
        }

        // ------------------------------------------------------------------ 跷跷板（ARC-R86）

        static LevelEditor SeesawLevel(string name)
        {
            var ed = new LevelEditor { Name = name };
            ed.Place(Piece("floor 8x2"), 10f, 3f); ed.Place(Piece("floor 8x2"), 26f, 3f);        // 地板顶面在 4 米；中间 14 到 22 米是空的
            ed.Place(Piece("START"), 7f, 5f); ed.Place(Piece("GOAL"), 29f, 5f);
            var see = ed.Place(Piece("seesaw"), 18f, 3.8f);                                    // 两块板：14 到 17 米、19 到 22 米，平着的时候板顶在 4 米
            ed.Move(see.Id, 18f, 3.8f);
            return ed;
        }
    }
}
