// InnerTests 的第 6 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：ABarrierStopsTrapBoltsFromTheFrontOnly、ABarrierInFrontDoesNotStopSpikesUnderfoot、AShooterOnlyFiresWhenSomeoneIsInRangeAndItsBoltsGoNoFurther、TheGiantMineCoverStopsTrapBolts、ACloakedGuardIsUnseenUntilItAttacksOrAnEyeFindsIt、HiddenPlatformsAreSolidAndAreSeenOnlyByAnEye、ATeammatesStationIsMyRespawnPointTooButMyOwnComesFirst、TrapBoltsWearDownAndDestroyAStation、SpikesAndGuardsDestroyAStationWithinTheirReach、AMovingBarIsBlockedForTheRestOfItsPassOnceItTouchesABarrier……
using System;
using System.Collections.Generic;
using Xunit;
using static StarStaker.Sim.Tests.TestLevels;

namespace StarStaker.Sim.Tests
{
    public partial class InnerTests
    {
        // ARC-R112（用户 2026-12-12 14:49）：“陷阱算攻击”；ARC-R111：屏障“在没有肉鸽范围加成的情况下只能抵挡正面伤害”
        // 射击装置在左边朝右打。人面朝装置放屏障：弹丸被屏障挡下，人不掉护盾，屏障掉护盾，弹丸不再出现在屏障后面；
        // 人背对装置放屏障（屏障在身后的另一边）：照样挨打
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ABarrierStopsTrapBoltsFromTheFrontOnly(bool facing)
        {
            var shooter = new MechPart { Kind = MechKind.Shooter, Pos = new Vec3(10f, 3f, 32f), Weapon = MatchRuleSet.WeaponTrapShooter };
            var bp = Flat(new[] { shooter }); bp.Name = facing ? "bolt-front" : "bolt-back";
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            r.Weapons[MatchRuleSet.WeaponTrapShooter].CooldownSec = 1f;   // 这个测试按 1 秒一发写的（原来装置自己写 1 秒；ARC-R177 之后几秒一发取自武器，默认 3 秒）
            s.Wear(p, Loadout.Parse("weapon:rifle:1-0-0;sec:barrier"));
            Put(s, p, 24f, 2f);
            Use(s, p, facing ? Pi : 0f);
            Assert.Equal(1, s.ObjectCount); Assert.Equal(SecondaryKind.Barrier, s.Objects[0].Kind);
            Assert.Equal(facing ? 24f - r.Growth.Barrier.Ahead : 24f + r.Growth.Barrier.Ahead, s.Objects[0].Pos.X, 2);
            float full = s.E[p].Shield, hp = s.Objects[0].Hp;
            var now = new List<Vec3>();
            bool beyond = false;
            for (int t = 0; t < 30 * 4 && s.ObjectCount == 1; t++)
            {
                Step(s, p, 0f, facing ? Pi : 0f, false);
                Bolts.At(s.Terrain, 0, s.Tick, r, now, null, s.Field);
                foreach (var b in now) if (b.X > 24f - r.Growth.Barrier.Ahead + 0.5f) beyond = true;
            }
            if (facing)
            {
                Assert.Equal(full, s.E[p].Shield);                                   // 一发都没挨
                Assert.True(s.ObjectCount == 0 || s.Objects[0].Hp < hp, "the barrier took no damage from the bolts it stopped");
                Assert.False(beyond, "a bolt was still drawn behind the barrier");
            }
            else
            {
                Assert.True(s.E[p].Shield < full, "the barrier behind the player stopped bolts coming from the other side");
                Assert.True(beyond);
            }
        }

        // 屏障只挡正面：脚下的尖刺照样扎人（ARC-R111）；尖刺的伤害走的也是“一击会不会被挡”这一条（ARC-R112）
        [Fact]
        public void ABarrierInFrontDoesNotStopSpikesUnderfoot()
        {
            var spikes = new MechPart { Kind = MechKind.Hazard, Pos = new Vec3(20f, 2.2f, 32f), Half = new Vec3(1f, 0.2f, 1.5f), Weapon = MatchRuleSet.WeaponTrapSpikes, PeriodSec = 1f, Track = new SolidTrack { A = new Vec3(20f, 2.2f, 32f), B = new Vec3(20f, 2.2f, 32f) } };
            var bp = Flat(new[] { spikes }); bp.Name = "spikes-barrier";
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            s.Wear(p, Loadout.Parse("weapon:rifle:1-0-0;sec:barrier"));
            float full = s.E[p].Shield;
            Put(s, p, 20f, 2f);
            Use(s, p, 0f);
            Idle(s, p, 0.5);
            Assert.Equal(1, s.ObjectCount);
            Assert.True(s.E[p].Shield < full, "spikes underfoot were stopped by a barrier that stands in front");
        }

        // ARC-R174、R175（用户 2026-12-13 05:02、05:04）：“发射装置给一个攻击范围就好”“范围里没人就停止开火”——弹丸最多也飞到范围为止
        [Fact]
        public void AShooterOnlyFiresWhenSomeoneIsInRangeAndItsBoltsGoNoFurther()
        {
            var shooter = new MechPart { Kind = MechKind.Shooter, Pos = new Vec3(10f, 3f, 32f), Weapon = MatchRuleSet.WeaponTrapShooter };
            MatchRuleSet r; int p;
            var s = Play(Flat(new[] { shooter }), out r, out p);
            r.Weapons[MatchRuleSet.WeaponTrapShooter].CooldownSec = 1f;   // 这个测试按 1 秒一发写的（原来装置自己写 1 秒；ARC-R177 之后几秒一发取自武器，默认 3 秒）
            float range = r.Weapons[MatchRuleSet.WeaponTrapShooter].Range;
            var now = new List<Vec3>();
            // 人在范围外：一发也不开
            Put(s, p, 10f + range + 3f, 2f); float full = s.E[p].Shield;
            for (int t = 0; t < 3 * r.TickHz; t++) { Step(s, p, 0f, 0f, false); Bolts.At(s.Terrain, 0, s.Tick, r, now, null); Assert.Empty(now); }
            foreach (float a in s.Terrain.ShotsOf(0)) Assert.True(float.IsNaN(a));
            Assert.Equal(full, s.E[p].Shield);
            // 走进范围：开火、挨打；弹丸飞到范围为止，不再往前
            Put(s, p, 10f + range - 2f, 2f);
            float far = 0f;
            for (int t = 0; t < 4 * r.TickHz; t++) { Step(s, p, 0f, 0f, false); Bolts.At(s.Terrain, 0, s.Tick, r, now, null); foreach (var b in now) far = Math.Max(far, b.X); }
            Assert.True(s.E[p].Shield < full, "the shooter never fired at the player in range");
            Assert.InRange(far, 10f + range - 1f, 10f + range + 1e-3f);
        }

        // 物理掩体也挡陷阱：巨大化的三角雷立在弹道上，后面的人不挨打（它打不坏）
        [Fact]
        public void TheGiantMineCoverStopsTrapBolts()
        {
            var shooter = new MechPart { Kind = MechKind.Shooter, Pos = new Vec3(10f, 3f, 32f), Weapon = MatchRuleSet.WeaponTrapShooter };
            var bp = Flat(new[] { shooter }); bp.Name = "bolt-cover";
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            r.Weapons[MatchRuleSet.WeaponTrapShooter].Range = 25f;   // 这里测的是挡不挡：人站在装置 20 米外，攻击范围放到够得着（武器的攻击范围，ARC-R174、R177；默认 15 米）
            s.Wear(p, Loadout.Parse(MineA2));
            Put(s, p, 30f, 2f);
            Use(s, p, Pi); Idle(s, p, 0.2);                                          // 朝装置那边扔：落在 21 米处
            Assert.Equal(30f - r.Growth.Mine.ThrowDist, s.Objects[0].Pos.X, 2);
            float full = s.E[p].Shield;
            Idle(s, p, 5);
            Assert.Equal(full, s.E[p].Shield);
            Idle(s, p, r.Growth.SetNumbers.GiantSec);                                // 掩体没了：挨打
            Assert.True(s.E[p].Shield < full);
        }

        // ARC-R110（用户 2026-12-12 14:49）：“增加隐形守卫和平台，不需要隐形开关”
        // 隐形的守卫：玩家一方看不见它；它出手时短暂显形；放一只眼在旁边，就一直看得见
        [Fact]
        public void ACloakedGuardIsUnseenUntilItAttacksOrAnEyeFindsIt()
        {
            var bp = Flat(new MechPart[0]);
            bp.Name = "cloaked";
            bp.Guards = new[] { new LevelGuard { Pos = new Vec3(30f, 2f, 32f), Cloaked = true } };
            string text = bp.ToText();
            Assert.Contains("guard 30,2,32 melee cloaked", text);
            Assert.Equal(text, LevelBlueprint.Parse(text).ToText());
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            int g = GuardOf(s, 0), f = s.E[p].Faction;
            Put(s, p, 20f, 2f); Idle(s, p, 1);                                       // 在它的追踪距离之外，离它 10 米
            Assert.True(s.HasStatus(g, StatusKind.Cloak));
            Assert.False(s.Vis[f][g], "the cloaked guard is visible");
            // 走进它的追踪距离：它过来打人，出手的时候显形一下
            Put(s, p, 25f, 2f);
            float full = s.E[p].Shield; bool shown = false;
            for (int t = 0; t < 30 * 6 && s.E[p].Shield >= full; t++) Step(s, p, 0f, 0f, false);
            Assert.True(s.E[p].Shield < full, "the cloaked guard never attacked");
            for (int t = 0; t < 10; t++) { Step(s, p, 0f, 0f, false); shown |= s.Vis[f][g]; }
            Assert.True(shown, "the cloaked guard did not show itself when it attacked");
            // 离开、等它重新隐形；然后带着眼回来：看得见
            Put(s, p, 6f, 2f); Idle(s, p, 8);
            Assert.False(s.Vis[f][g]);
            s.Wear(p, Loadout.Parse("weapon:rifle:1-0-0;sec:eye"));
            Put(s, p, 30f - r.Inner.GuardLeash - 1f - r.Growth.Eye.ThrowDist + 4f, 2f);   // 站在追踪距离之外一点，把眼往它那边扔
            Use(s, p, 0f);
            Idle(s, p, 1);
            Assert.True(Vec2.DistSq(s.Objects[0].Pos, s.E[g].M.Pos) < s.Objects[0].Radius * s.Objects[0].Radius, "the eye landed too far from the guard to test anything");
            Assert.True(s.Vis[f][g], "an eye next to the cloaked guard does not reveal it");
        }

        // 隐形的平台：照样挡路、照样能站；蓝图里记着它是隐形的（文本往返不变、编辑器里往返不变）；眼照到它才算看得见（画面问的是这一个函数）
        [Fact]
        public void HiddenPlatformsAreSolidAndAreSeenOnlyByAnEye()
        {
            var ed = new LevelEditor { Name = "hidden-ed" };
            ed.Place(Piece("floor 8x2"), 10f, 3f); ed.Place(Piece("floor 8x2"), 26f, 3f);      // 中间 14 到 22 米是空的
            ed.Place(Piece("START"), 7f, 5f); ed.Place(Piece("GOAL"), 29f, 5f);
            var a = ed.Place(Piece("ledge 3x0.5 (hidden)"), 15.5f, 3.75f); var b = ed.Place(Piece("ledge 3x0.5 (hidden)"), 18.5f, 3.75f); var c = ed.Place(Piece("ledge 3x0.5"), 20.5f, 3.75f);
            ed.Move(c.Id, 21.5f, 3.75f);
            Assert.True(a.Hidden && b.Hidden && !c.Hidden);
            Assert.Empty(ed.Problems());
            var bp = ed.ToBlueprint();
            Assert.Equal(2, bp.HiddenSolids.Length);
            string text = bp.ToText();
            Assert.Contains("hidden " + bp.HiddenSolids[0], text);
            Assert.Equal(text, LevelBlueprint.Parse(text).ToText());
            var again = LevelEditor.FromBlueprint(LevelBlueprint.Parse(text));
            Assert.Equal(text, again.ToBlueprint().ToText());
            Assert.Equal(2, again.Items.FindAll(x => x.Hidden).Count);
            Assert.All(again.Items.FindAll(x => x.Hidden), x => Assert.Equal(Piece("ledge 3x0.5 (hidden)"), x.Piece));
            // 序号不对的：不合格
            var bad = LevelBlueprint.Parse(text); bad.HiddenSolids = new[] { 99 };
            Assert.Contains(bad.Validate(), x => x.Contains("hidden solid 99 does not exist"));
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            var course = s.Terrain.Course;
            Assert.Equal(bp.Solids.Length, course.HiddenSolid.Length);
            for (int k = 0; k < bp.Solids.Length; k++) Assert.Equal(Array.IndexOf(bp.HiddenSolids, k) >= 0, course.HiddenSolid[k]);
            // 走过去：隐形的平台托得住人，一路走到终点那边的地板
            for (int t = 0; t < 30 * 8 && s.E[p].M.Pos.X < 24f; t++) Step(s, p, 1f, 0f, false);
            Assert.True(s.E[p].M.Pos.X >= 24f, "fell through a hidden platform at x=" + s.E[p].M.Pos.X + " y=" + s.E[p].M.Y);
            Assert.Equal(0, s.InnerFails[s.SlotOf[p]]);
            // 眼照不照得到：按方块体的外包范围到眼的最近距离
            var solid = s.Terrain.Solids.Items[bp.HiddenSolids[0]];
            Assert.True(HiddenSolids.SeenBy(in solid, new Vec3(solid.Max.X + 2f, solid.Max.Y, 32f), 2.01f));
            Assert.False(HiddenSolids.SeenBy(in solid, new Vec3(solid.Max.X + 2f, solid.Max.Y, 32f), 1.9f));
            Assert.True(HiddenSolids.SeenBy(in solid, solid.Centre, 0.01f));
            // 画面每帧问的那一个函数：没有眼，隐形的两块都看不见、别的都看得见；己方的一只眼照到第一块，就只剩另一块看不见；敌方的眼不算
            var eye = new StarStaker.Sim.Net.ObjectView { Kind = SecondaryKind.Eye, Faction = s.E[p].Faction, Pos = new Vec2(solid.Centre.X, 32f), Y = solid.Max.Y, Lift = 1f, Radius = 1.2f };
            var none = HiddenSolids.Unseen(course, s.Terrain.Solids, null, 0, r, s.E[p].Faction, null);
            for (int k = 0; k < none.Length; k++) Assert.Equal(course.HiddenSolid[k], none[k]);
            var some = HiddenSolids.Unseen(course, s.Terrain.Solids, new[] { eye }, 1, r, s.E[p].Faction, none);
            Assert.False(some[bp.HiddenSolids[0]]); Assert.True(some[bp.HiddenSolids[1]]);
            eye.Faction = r.WildFaction;
            Assert.True(HiddenSolids.Unseen(course, s.Terrain.Solids, new[] { eye }, 1, r, s.E[p].Faction, none)[bp.HiddenSolids[0]]);
        }

        // ------------------------------------------------------------------ 能量站对队友生效并会被消灭、横杆碰到屏障就算被挡、守卫的缓冲距离（ARC-R113 至 R115）

        // ARC-R113（用户 2026-12-12 15:27）：“能量站复活对队友生效”——队友放的站，我失败了也回到那里；我自己也有站时用自己的
        [Fact]
        public void ATeammatesStationIsMyRespawnPointTooButMyOwnComesFirst()
        {
            var bp = Flat(new MechPart[0]); bp.Name = "station-team";
            MatchRuleSet r; int a;
            var s = PlayLevel(bp, out r, out a);
            int b = s.JoinPlayer(0, MatchRuleSet.UnitRifle);
            Assert.True(b >= 0 && b != a);
            s.Wear(a, Loadout.Parse("weapon:rifle:1-0-0;sec:station")); s.Wear(b, Loadout.Parse("weapon:rifle:1-0-0;sec:station"));
            // 乙在 40 米处放一座
            Put(s, b, 40f - r.Growth.Station.Ahead, 2f);
            Use(s, b, 0f);
            Assert.Equal(1, s.ObjectCount); Assert.Equal(b, s.Objects[0].Owner);
            // 甲失败：回到乙的站
            Put(s, a, 20f, 2f); FailOnce(s, a);
            Assert.Equal(40f, s.E[a].M.Pos.X, 1);
            // 甲自己在 30 米处也放一座：甲回自己的；乙还是回乙的
            Put(s, a, 30f - r.Growth.Station.Ahead, 2f);
            Use(s, a, 0f);
            Assert.Equal(2, s.ObjectCount);
            FailOnce(s, a);
            Assert.Equal(30f, s.E[a].M.Pos.X, 1);
            Assert.Equal(40f, s.InnerMark(b).Pos.X, 2);
        }

        // ARC-R113：“有生命值，会被陷阱或者守卫消灭”
        // 站立在弹道上：弹丸打在它身上（不再往后飞），它掉护盾，打空了就没了；之后弹丸照常飞过去
        [Fact]
        public void TrapBoltsWearDownAndDestroyAStation()
        {
            var shooter = new MechPart { Kind = MechKind.Shooter, Pos = new Vec3(10f, 2f + 1.0f, 32f), Weapon = MatchRuleSet.WeaponTrapShooter };
            var bp = Flat(new[] { shooter }); bp.Name = "station-bolts";
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            r.Weapons[MatchRuleSet.WeaponTrapShooter].Range = 25f;   // 这里测的是挡不挡：人站在装置 20 米外，攻击范围放到够得着（武器的攻击范围，ARC-R174、R177；默认 15 米）
            s.Wear(p, Loadout.Parse("weapon:rifle:1-0-0;sec:station"));
            Put(s, p, 20f - r.Growth.Station.Ahead, 2f);
            Use(s, p, 0f);
            Assert.Equal(1, s.ObjectCount);
            float hp = s.Objects[0].Hp, lift = s.Objects[0].Lift;
            Assert.True(hp > 0f);
            Assert.InRange(2f + lift, 3f - r.Growth.ObjectBodyRadius, 3f + r.Growth.ObjectBodyRadius);   // 弹道穿过它的身体（不然这个测试什么也没测）
            Put(s, p, 30f, 2f);                                                      // 人站在站的后面
            float full = s.E[p].Shield;
            var now = new List<Vec3>(); bool beyond = false;
            Idle(s, p, 4);
            Assert.Equal(1, s.ObjectCount);
            Assert.True(s.Objects[0].Hp < hp, "the station took no damage from the bolts");
            Assert.Equal(full, s.E[p].Shield);                                       // 站替人挡着
            Bolts.At(s.Terrain, 0, s.Tick, r, now, null, s.Field);
            foreach (var b in now) if (b.X > 21f) beyond = true;
            Assert.False(beyond, "a bolt is drawn behind the station it hit");
            for (int t = 0; t < 30 * 60 && s.ObjectCount > 0; t++) Step(s, p, 0f, 0f, false);
            Assert.Equal(0, s.ObjectCount);                                          // 打空了：没了
            full = s.E[p].Shield; Idle(s, p, 3);
            Assert.True(s.E[p].Shield < full, "bolts do not fly on after the station is gone");
        }

        // 尖刺上的站挨扎；守卫追踪距离之内的站被它打掉，之外的不去打
        [Fact]
        public void SpikesAndGuardsDestroyAStationWithinTheirReach()
        {
            var spikes = new MechPart { Kind = MechKind.Hazard, Pos = new Vec3(20f, 2.2f, 32f), Half = new Vec3(1f, 0.2f, 1.5f), Weapon = MatchRuleSet.WeaponTrapSpikes, PeriodSec = 1f, Track = new SolidTrack { A = new Vec3(20f, 2.2f, 32f), B = new Vec3(20f, 2.2f, 32f) } };
            var bp = Flat(new[] { spikes }); bp.Name = "station-spikes";
            bp.Guards = new[] { new LevelGuard { Pos = new Vec3(45f, 2f, 32f) } };
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            int g = GuardOf(s, 0);
            s.Wear(p, Loadout.Parse("weapon:rifle:1-0-0;sec:station"));
            // 放在尖刺上
            Put(s, p, 20f - r.Growth.Station.Ahead, 2f);
            Use(s, p, 0f);
            float hp = s.Objects[0].Hp;
            Put(s, p, 6f, 2f); Idle(s, p, 3);
            Assert.True(s.ObjectCount == 0 || s.Objects[0].Hp < hp, "spikes did not hurt the station standing on them");
            for (int t = 0; t < 30 * 30 && s.ObjectCount > 0; t++) Step(s, p, 0f, 0f, false);
            Assert.Equal(0, s.ObjectCount);
            // 守卫的追踪距离之外放一座：守卫不动
            Idle(s, p, r.Growth.Station.ChargeSec + 1);
            Put(s, p, 45f - r.Inner.GuardLeash - 3f - r.Growth.Station.Ahead, 2f);
            Use(s, p, 0f);
            Assert.Equal(1, s.ObjectCount);
            Put(s, p, 6f, 2f); Idle(s, p, 5);
            Assert.Equal(1, s.ObjectCount); Assert.Equal(45f, s.E[g].M.Pos.X, 0);
            // 追踪距离之内放一座：守卫过去把它打掉，然后回岗位
            Idle(s, p, r.Growth.Station.ChargeSec + 1);
            Put(s, p, 45f - r.Inner.GuardLeash + 3f - r.Growth.Station.Ahead, 2f);
            Use(s, p, 0f);
            Assert.Equal(1, s.ObjectCount); Assert.Equal(45f - r.Inner.GuardLeash + 3f, s.Objects[0].Pos.X, 1);
            Put(s, p, 6f, 2f);
            for (int t = 0; t < 30 * 60 && s.ObjectCount > 0; t++) Step(s, p, 0f, 0f, false);
            Assert.Equal(0, s.ObjectCount);
            Idle(s, p, 6);
            Assert.InRange(s.E[g].M.Pos.X, 45f - r.RobotArriveDist - 0.01f, 45f + r.RobotArriveDist + 0.01f);
        }

        // ARC-R114（用户 2026-12-12 15:27）：“横杆碰到屏障就算被挡”
        // 横杆从左往右扫过来。没有屏障：扫到人就扣护盾。人面朝它放了屏障：这一趟它碰到屏障之后一路都不伤人，屏障掉护盾；它折回去、下一趟再来时屏障已经没了，照样伤人
        [Fact]
        public void AMovingBarIsBlockedForTheRestOfItsPassOnceItTouchesABarrier()
        {
            var bar = new MechPart { Kind = MechKind.Hazard, Pos = new Vec3(14f, 2.6f, 32f), Half = new Vec3(0.5f, 0.2f, 1.5f), Weapon = MatchRuleSet.WeaponTrapBar, PeriodSec = 8f, Track = new SolidTrack { A = new Vec3(14f, 2.6f, 32f), B = new Vec3(30f, 2.6f, 32f) } };
            var bp = Flat(new[] { bar }); bp.Name = "bar-barrier";
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            s.Wear(p, Loadout.Parse("weapon:rifle:1-0-0;sec:barrier"));
            int period = (int)Math.Round(8f * r.TickHz);
            // 对照：没有屏障，第一趟（4 秒，从 14 米到 30 米）扫过 24 米处的人
            Put(s, p, 24f, 2f);
            float full = s.E[p].Shield;
            while (s.Tick % period != 0) Step(s, p, 0f, Pi, false);                  // 等到横杆回到左头、新的一趟开始
            float before = s.E[p].Shield;
            for (int t = 0; t < period / 2; t++) Step(s, p, 0f, Pi, false);
            Assert.True(s.E[p].Shield < before - 30f, "the bar never hit the player without a barrier");
            // 回程（从 30 米回到 14 米）先让它过去；下一趟开始时放屏障（立在 22 米处）
            while (s.Tick % period != 0) Step(s, p, 0f, Pi, false);
            Use(s, p, Pi);
            Assert.Equal(1, s.ObjectCount); Assert.Equal(22f, s.Objects[0].Pos.X, 2);
            float hp = s.Objects[0].Hp; before = s.E[p].Shield;
            for (int t = 0; t < period / 2 - 2; t++) Step(s, p, 0f, Pi, false);
            Assert.True(s.E[p].Shield >= before, "the bar hurt the player on the pass on which it touched the barrier");
            Assert.True(s.ObjectCount == 0 || s.Objects[0].Hp < hp, "the barrier took no damage from the bar");
            Assert.True(full > 0f);
        }

        // ARC-R115（用户 2026-12-12 15:27）：“引力雷把守卫吸出追踪距离后守卫还是会慢慢走回去，也就是有一个缓冲距离，如果再超过这个缓冲距离就直接归位”
        // ARC-R119（用户 2026-12-12 15:43）改了画面：“归位的过渡画面应该是快速跑回去，脱离追踪范围的画面也是这样”——不是一下子回到岗位，是跑回去，比平常快
        // （原来这里核对的是“超过缓冲距离下一个 tick 就在岗位上”，被 R119 取代）
        [Fact]
        public void AGuardOutsideItsLeashRunsBackFastAndPastTheBufferItIgnoresPlayersUntilHome()
        {
            var bp = Flat(new MechPart[0]); bp.Name = "guard-buffer";
            bp.Guards = new[] { new LevelGuard { Pos = new Vec3(40f, 2f, 32f) } };
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            int g = GuardOf(s, 0);
            float leash = r.Inner.GuardLeash, buffer = r.Inner.GuardBuffer, step = r.Units[s.E[g].Unit].Speed / r.TickHz;
            Assert.True(buffer > 0f && r.Inner.GuardReturnSpeedMul > 1f);
            // 追踪距离之外、缓冲距离之内（人就站在它旁边）：它不打人，跑回去——每个 tick 走的是平常的 GuardReturnSpeedMul 倍，不是一下子回去
            Put(s, p, 40f - leash - buffer * 0.5f - 1f, 2f);
            s.E[g].M.Pos = new Vec2(40f - leash - buffer * 0.5f, 32f);
            float full = s.E[p].Shield, was = s.E[g].M.Pos.X;
            Step(s, p, 0f, 0f, false); Step(s, p, 0f, 0f, false);
            float x1 = s.E[g].M.Pos.X; Step(s, p, 0f, 0f, false); float x2 = s.E[g].M.Pos.X;
            Assert.Equal(step * r.Inner.GuardReturnSpeedMul, x2 - x1, 2);
            Assert.Equal(full, s.E[p].Shield);
            Assert.False(s.E[g].Homing);
            // 回到追踪距离以内：有人在追踪距离里，它马上恢复正常（过来打）
            Put(s, p, 40f - leash + 2f, 2f);
            for (int t = 0; t < 30 * 6 && s.E[p].Shield >= full; t++) Step(s, p, 0f, 0f, false);
            Assert.True(s.E[p].Shield < full, "the guard did not go back to fighting once it was inside its leash again");
            // 弄到缓冲距离之外：归位——一路跑回岗位，追踪距离里有人也不理；到了岗位才恢复
            Put(s, p, 40f + 4f, 2f);                                                 // 人在岗位的另一边、追踪距离以内（不挡它的路）
            s.E[g].M.Pos = new Vec2(40f - leash - buffer - 1f, 32f);
            Step(s, p, 0f, 0f, false);
            Assert.True(s.E[g].Homing);
            Assert.True(s.E[g].M.Pos.X < 40f - leash, "the guard jumped home instead of running");   // 没有一下子回去
            full = s.E[p].Shield;
            bool home = false;
            for (int t = 0; t < 30 * 5 && !home; t++) { Step(s, p, 0f, 0f, false); home = !s.E[g].Homing; if (!home) Assert.True(s.E[p].Shield >= full, "the homing guard attacked a player on its way"); }
            Assert.True(home);
            Assert.InRange(s.E[g].M.Pos.X, 40f - r.RobotArriveDist - 0.01f, 40f + r.RobotArriveDist + 0.01f);
        }

        // ARC-R118（用户 2026-12-12 15:43）：“引力雷对敌人的吸引应是具有一定范围的，小怪精英守卫被拉得最远，首领守卫拉得近”
        // 引力只在雷的引力范围里起作用；小怪守卫最多被拉到离岗位 GuardPullFar，首领守卫（挤不动的单位）也拉得动，但最多 GuardPullNear
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AGravityMinePullsAGuardOnlySoFarAndABossLess(bool boss)
        {
            var bp = Flat(new MechPart[0]); bp.Name = boss ? "pull-boss" : "pull-mob";
            bp.Guards = new[] { new LevelGuard { Pos = new Vec3(40f, 2f, 32f), Kind = boss ? GuardKind.Boss : GuardKind.Melee } };
            MatchRuleSet r = MatchRuleSet.Create("inner-level:" + SolidLevels.Register(bp), new MatchParams { Seed = 1, DynamicJoin = true });
            r.Inner.GuardPullFar = 2f; r.Inner.GuardPullNear = 0.8f;                 // 这个测试里把上限调小，一颗雷的时间里就拉得到头
            r.Growth.SetNumbers.GravityPull = 4f; r.Growth.Mine.FuseSec = 8f; r.Growth.Mine.FuseMinSec = 8f;
            Assert.True(new InnerRules().GuardPullFar > new InnerRules().GuardPullNear);   // 默认值：小怪、精英比首领拉得远
            Assert.True(r.Units[MatchRuleSet.UnitNativeBoss].Immovable && !r.Units[MatchRuleSet.UnitNativeElite].Immovable && !r.Units[MatchRuleSet.UnitRobotMelee].Immovable);   // “首领”就是挤不动的那一类单位
            var s = new Simulation(r);
            int p = s.JoinPlayer(0, MatchRuleSet.UnitRifle), g = GuardOf(s, 0);
            Assert.Equal(boss ? MatchRuleSet.UnitNativeBoss : MatchRuleSet.UnitRobotMelee, s.E[g].Unit);
            s.Wear(p, Loadout.Parse("helmet:A:speed2+shield3:mine-B;armor:A:shield4+regen1:mine-B;weapon:rifle:1-0-0;sec:mine"));
            float reach = r.Weapons[MatchRuleSet.WeaponTriMine].BlastRadius * r.Growth.SetNumbers.GravityRadiusMul;
            // 雷落在引力范围刚好够不着守卫的地方：守卫不动
            Put(s, p, 40f - reach - 1.5f - r.Growth.Mine.ThrowDist, 2f);
            Use(s, p, 0f);
            Put(s, p, 6f, 2f);
            Idle(s, p, 2);
            Assert.Equal(40f, s.E[g].M.Pos.X, 2);
            // 再放一颗在范围里：被拉过去，但离岗位不超过上限
            Idle(s, p, r.Growth.Mine.ChargeSec + 9);
            Assert.Equal(0, s.ObjectCount);
            Put(s, p, 40f - reach + 1f - r.Growth.Mine.ThrowDist, 2f);
            Use(s, p, 0f);
            Put(s, p, 6f, 2f);
            float limit = boss ? r.Inner.GuardPullNear : r.Inner.GuardPullFar, min = 40f;
            for (int t = 0; t < 30 * 6 && s.ObjectCount > 0; t++) { Step(s, p, 0f, 0f, false); min = Math.Min(min, s.E[g].M.Pos.X); }
            Assert.InRange(40f - min, limit - 0.3f, limit + 0.01f);
        }
    }
}
