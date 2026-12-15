// 首领改设定的测试（ARC-R456 起）的前一半：两个单位与体型、先打玩家、机器人追踪范围、读条与打断、巨大化、腿部倒地、锯齿断尾。后一半在 PveMatchTests.Giant2.cs。
using System;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using Xunit;

namespace StarStaker.Sim.Tests
{
    // 首领分两段（ARC-R458 起）：没巨大化的只比小怪大一倍、没有部位、先打玩家；巨大化以后才是方块体。机器人有追踪范围（ARC-R469）。
    public sealed partial class PveMatchTests
    {
        // ARC-R459、R464：精英和没巨大化的首领是小怪的两倍大；没巨大化的首领没有方块体、没有部位；方块体和部位在巨大化以后的那个单位上
        [Fact]
        public void EliteAndTheChiefBeforeItGrowsAreTwiceAGruntAndOnlyTheGrownChiefHasBlocksAndParts()
        {
            var r = MatchRuleSet.Create("pve-zone");
            float grunt = r.Units[r.Pve.NativeGrunt].Radius;
            Assert.Equal(grunt * 2f, r.Units[r.Pve.NativeElite].Radius);
            Assert.Equal(grunt * 2f, r.Units[r.Pve.NativeBoss].Radius);
            Assert.Null(r.Units[r.Pve.NativeBoss].Body); Assert.Empty(r.Units[r.Pve.NativeBoss].Parts);
            Assert.NotNull(r.Units[r.Pve.NativeBossGiant].Body); Assert.Equal(7, r.Units[r.Pve.NativeBossGiant].Parts.Length);
            Assert.True(r.Pve.IsBoss(r.Pve.NativeBoss) && r.Pve.IsBoss(r.Pve.NativeBossGiant) && !r.Pve.IsBoss(r.Pve.NativeElite));
            Assert.True(r.Units[r.Pve.NativeBoss].Immovable && r.Units[r.Pve.NativeBossGiant].Immovable);
            // 对局里登场的是没巨大化的那一只：没有部位的状态，打它只扣血
            Log log;
            var s = Start(Quiet(Pve(Landform.Desert, 1)), out log, Sword);
            int boss = s.BossEntity, p = s.SlotEntity[0];
            Assert.Equal(r.Pve.NativeBoss, s.E[boss].Unit);
            Assert.Null(s.Parts[boss]);
            Boss(s, s.Terrain.FortCentre.X + 80f, s.Terrain.FortCentre.Z, true);
            float before = s.E[boss].Shield;
            s.Damage(p, 0, 0, boss, r.Weapons[MatchRuleSet.WeaponSword], 100f, 0, 0, -1);
            Assert.Equal(before - 100f, s.E[boss].Shield, 1);
        }

        // ARC-R468：首领的仇恨以玩家为先，不是外墙——视野里有玩家就追玩家（哪怕机器人就在身边）；看不到玩家才去拆墙；墙都没了才打机器人
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TheChiefGoesForPlayersFirstThenTheWalls(bool grown)
        {
            var r = Quiet(Pve(Landform.Desert, 1));
            if (grown) Giant(r);
            Log log;
            var s = Start(r, out log);
            int p = s.SlotEntity[0], boss = s.BossEntity;
            var c = s.Terrain.FortCentre;
            float out_ = s.Terrain.FortHalf + 25f;
            Put(s, p, c.X + out_ + 22f, c.Z); s.E[p].M.SafeLeft = 0; s.E[p].Shield = 1e6f;
            int robot = Robot(s, 0, c.X + out_ + 5f, c.Z + 4f);
            Boss(s, c.X + out_, c.Z, false);
            Run(s, 0.5);
            Assert.Equal(p, s.E[boss].Target);
            // 玩家往远处走，首领跟着走——离堡垒越来越远（这样才带得走）
            float d0 = (s.E[boss].M.Pos - c).Len;
            Put(s, p, c.X + out_ + 35f, c.Z);
            Run(s, 4);
            Assert.Equal(p, s.E[boss].Target);
            Assert.True((s.E[boss].M.Pos - c).Len > d0 + 3f, "the chief did not follow the player away from the fortress");
            // 玩家不在视野里：不理会身边的机器人，回头朝堡垒去
            Put(s, p, c.X, c.Z + 300f);
            Run(s, 0.5);
            float d1 = (s.E[boss].M.Pos - c).Len;
            Run(s, 4);
            Assert.NotEqual(p, s.E[boss].Target); Assert.NotEqual(robot, s.E[boss].Target);
            Assert.True((s.E[boss].M.Pos - c).Len < d1 - 3f, "the chief did not head back for the fortress");
        }

        // ARC-R469：没有玩家指令的 PvE 机器人只打离信标“堡垒半边长 + RobotLeashOutside”以内的目标；范围外的更近也不理，范围里的照打；玩家下过指令的不受这条限制
        [Fact]
        public void RobotsWithoutAPlayerOrderDoNotChaseBeyondTheirLeash()
        {
            var r = Quiet(Pve(Landform.Desert, 1));
            Log log;
            var s = Start(r, out log);
            int p = s.SlotEntity[0];
            Vec2 b = s.Beacon[r.Pve.Defenders];
            float leash = r.Pve.Fort.HalfSize + r.Pve.RobotLeashOutside;
            Assert.Equal(30f, r.Pve.RobotLeashOutside);
            Put(s, p, b.X + leash, b.Z + 6f); s.E[p].Shield = 1e6f;   // 玩家站在边上看着（机器人打的是己方看得见的）
            int robot = s.Pods[0].First;
            Put(s, robot, b.X + leash - 4f, b.Z); s.E[robot].Order = RobotOrderKind.Move; s.E[robot].OrderPos = s.E[robot].M.Pos; s.E[robot].PlayerOrdered = false;
            int far = Native(s, r.Pve.NativeGrunt, b.X + leash + 3f, b.Z, true); s.E[far].Shield = 1e6f;      // 离机器人 7 米，在范围外 3 米
            Run(s, 1.5);
            Assert.Equal(-1, s.E[robot].Target);
            Assert.Equal(1e6f, s.E[far].Shield);
            int near = Native(s, r.Pve.NativeGrunt, b.X + leash - 14f, b.Z, true); s.E[near].Shield = 1e6f;   // 离机器人 10 米（比 far 远），在范围里
            Run(s, 1.5);
            Assert.Equal(near, s.E[robot].Target);
            // 指挥 AI 找敌人用的是同一个函数：范围外的不算
            s.E[near].Alive = false; s.E[near].Deployed = false;
            Assert.Equal(-1, new WorldView(s, r.Pve.Defenders).NearestHostileFor(robot, 60f));
            // 玩家亲自下过指令的：照打
            s.E[robot].PlayerOrdered = true; s.E[robot].Target = -1;
            Run(s, 1.5);
            Assert.Equal(far, s.E[robot].Target);
        }

        /// <summary>首领登场以后的一局：首领按住不动，玩家拿剑。返回首领。</summary>
        static Simulation GrowFight(int party, out Log log, out int boss)
        {
            var r = Quiet(Pve(Landform.Desert, 1, 1, party));
            var s = Start(r, out log, Array.ConvertAll(new int[party], _ => Sword));
            boss = Boss(s, s.Terrain.FortCentre.X + 80f, s.Terrain.FortCentre.Z, true);
            return s;
        }

        /// <summary>玩家一下一下把首领打到濒死线（每一下都足够打死；伤害管线里别的环节会改数，所以打到开始读条为止）。</summary>
        static void ToTheBrink(Simulation s, int p, int boss)
        {
            var sword = s.Rules.Weapons[MatchRuleSet.WeaponSword];
            for (int k = 0; k < 10 && !s.Growing(boss); k++) { Assert.True(s.E[boss].Alive, "the blow killed the chief instead of starting the cast"); s.Damage(p, 0, 0, boss, sword, s.MaxShieldOf(boss), 0, 0, -1); }
            Assert.True(s.Growing(boss)); Assert.True(s.E[boss].Alive);
        }

        // ARC-R461、R472、R474、R475：血量到 10% 开始读条 5 秒——这一下打不死它；读条期间堡垒、机器人、玩家的攻击都不扣血；
        // 没被打断就巨大化：换成有方块体和部位的那个单位、血量回满、剩余时间补足到 8 分钟；之后超时是首领逃跑、玩家胜利
        [Fact]
        public void AtATenthOfItsHealthTheChiefReadsACastAndGrowsUnlessInterrupted()
        {
            Log log; int boss;
            var s = GrowFight(1, out log, out boss);
            var r = s.Rules; int p = s.SlotEntity[0];
            var sword = r.Weapons[MatchRuleSet.WeaponSword];
            float max = s.MaxShieldOf(boss);
            Assert.Equal(0.1f, r.Pve.Boss.GrowAt); Assert.Equal(5f, r.Pve.Boss.GrowCastSec); Assert.Equal(480f, r.Pve.Boss.GrowMatchSec);
            s.Damage(p, 0, 0, boss, sword, max * 0.3f, 0, 0, -1);
            Assert.False(s.Growing(boss)); Assert.True(s.E[boss].Shield > max * 0.1f);   // 还没到 10%
            ToTheBrink(s, p, boss);                                            // 每一下都足够打死：停在 10%，开始读条
            Assert.Equal(max * 0.1f, s.E[boss].Shield, 1);
            Assert.Equal(4, s.E[boss].GrowNeed);
            // 机器人和堡垒的攻击：不扣血、不算次数
            int robot = s.Pods[0].First;
            s.Damage(robot, 0, 0, boss, r.Weapons[MatchRuleSet.WeaponClaw], 500f, 0, 0, -1);
            s.Damage(s.FortBuildingEntity(0), 0, 0, boss, r.Weapons[MatchRuleSet.WeaponVehicleCannon], 500f, 0, 0, -1);
            Assert.Equal(max * 0.1f, s.E[boss].Shield, 1); Assert.Equal(0, s.E[boss].GrowHits);
            // 玩家打一下：不扣血，算一次
            s.Damage(p, 0, 0, boss, sword, 500f, 0, 0, -1);
            Assert.Equal(max * 0.1f, s.E[boss].Shield, 1); Assert.Equal(1, s.E[boss].GrowHits);
            // 读条期间它不动、不出手
            Put(s, p, s.E[boss].M.Pos.X - 2f, s.E[boss].M.Pos.Z); s.E[p].Shield = 300f; s.E[boss].M.StaggerLeft = 0;
            Vec2 at = s.E[boss].M.Pos;
            Run(s, 2.5);
            Assert.InRange(s.Grow01(boss), 0.45f, 0.6f);
            Assert.Equal(at.X, s.E[boss].M.Pos.X); Assert.Equal(300f, s.E[p].Shield);
            Put(s, p, at.X - 60f, at.Z);
            int leftBefore = s.MatchTicksLeft;
            Run(s, 2.6);
            // 巨大化
            Assert.False(s.Growing(boss));
            Assert.Equal(r.Pve.NativeBossGiant, s.E[boss].Unit);
            Assert.NotNull(s.Parts[boss]); Assert.Equal(7, s.Parts[boss].Length);
            Assert.Equal(s.MaxShieldOf(boss), s.E[boss].Shield, 1); Assert.Equal(max, s.MaxShieldOf(boss), 1);
            Assert.InRange(s.MatchTicksLeft, s.Ticks(480f) - 5, Math.Max(s.Ticks(480f), leftBefore));
            bool grew = false; foreach (var e in log.All) if (e.Type == MatchEventType.BossGrow && e.A == boss && e.B == 1) grew = true;
            Assert.True(grew);
            // 巨大化以后的首领再到 10% 不会再读条
            s.E[boss].M.StaggerLeft = 1000000;
            s.Damage(p, 0, 0, boss, sword, max * 0.95f, 0, 0, -1);
            Assert.False(s.Growing(boss));
            // 超时：首领逃跑，玩家胜利；堡垒不挨撤退的那一下
            float wall = s.E[s.FortBuildingEntity(0)].Shield;
            s.MatchTick = s.MatchTotalTicks - 1;
            Run(s, 0.2);
            Assert.True(s.Ended); Assert.Equal(PvePhase.TimeUp, s.Phase);
            Assert.Equal(wall, s.E[s.FortBuildingEntity(0)].Shield);
        }

        // ARC-R477 至 R479：1、2、3、4 个玩家要打 4、6、8、10 次；每次命中算一次，同一个人两次之间至少隔 0.25 秒；
        // 打断以后这一局不再变身，无敌解除，照小首领打死
        [Theory]
        [InlineData(1, 4)]
        [InlineData(2, 6)]
        [InlineData(3, 8)]
        [InlineData(4, 10)]
        public void PlayersInterruptTheCastWithEnoughHitsAndThenTheChiefDiesSmall(int party, int need)
        {
            Log log; int boss;
            var s = GrowFight(party, out log, out boss);
            var r = s.Rules; int p = s.SlotEntity[0];
            var sword = r.Weapons[MatchRuleSet.WeaponSword];
            float max = s.MaxShieldOf(boss);
            ToTheBrink(s, p, boss);
            Assert.Equal(need, s.E[boss].GrowNeed); Assert.Equal(need, s.GrowHitsNeeded);
            // 同一个 tick 里连打三下只算一次
            for (int k = 0; k < 3; k++) s.Damage(p, 0, 0, boss, sword, 10f, 0, 0, -1);
            Assert.Equal(1, s.E[boss].GrowHits);
            // 另一个人同时打：各算各的
            if (party > 1) { s.Damage(s.SlotEntity[1], 0, 0, boss, sword, 10f, 0, 0, -1); Assert.Equal(2, s.E[boss].GrowHits); }
            int guard = 0;
            while (s.Growing(boss) && guard++ < 40)
            {
                Run(s, r.Pve.Boss.GrowHitGapSec + 0.04);
                int before = s.E[boss].GrowHits;
                s.Damage(p, 0, 0, boss, sword, 10f, 0, 0, -1);
                if (s.Growing(boss)) Assert.Equal(before + 1, s.E[boss].GrowHits);
            }
            Assert.False(s.Growing(boss));
            Assert.Equal(r.Pve.NativeBoss, s.E[boss].Unit);                    // 没变
            Assert.Equal(max * 0.1f, s.E[boss].Shield, 1);
            bool cut = false; foreach (var e in log.All) if (e.Type == MatchEventType.BossGrow && e.A == boss && e.B == 2) cut = true;
            Assert.True(cut);
            // 之后照常扣血、不再读条，打死就赢
            s.Damage(p, 0, 0, boss, sword, 100f, 0, 0, -1);
            Assert.Equal(max * 0.1f - 100f, s.E[boss].Shield, 1); Assert.False(s.Growing(boss));
            Run(s, 6);
            Assert.Equal(r.Pve.NativeBoss, s.E[boss].Unit);
            s.Damage(p, 0, 0, boss, sword, max, 0, 0, -1);
            Run(s, 0.1);
            Assert.True(s.Ended); Assert.Equal(PvePhase.Won, s.Phase);
        }

        // ARC-R476：读条走了几成、挨了几次、要几次随每张快照发给客户端（画头顶的读条）
        [Fact]
        public void TheCastAndItsHitCountGoOutWithEverySnapshot()
        {
            Log log; int boss;
            var s = GrowFight(2, out log, out boss);
            var r = s.Rules; int p = s.SlotEntity[0];
            ToTheBrink(s, p, boss);
            s.Damage(p, 0, 0, boss, r.Weapons[MatchRuleSet.WeaponSword], 10f, 0, 0, -1);
            Run(s, 2.5);
            var buf = new byte[Proto.MaxMessage];
            var w = new W(buf);
            Proto.WriteSnapshot(ref w, s, p, 0, null);
            var rd = new R(buf, 0, w.N);
            Assert.Equal(Proto.SSnapshot, rd.U8());
            Proto.ReadSnapshotHeader(ref rd, false, false, r.HasFortress);
            for (int kind = 0; kind < Proto.KindCount; kind++) { int n = rd.U16(); for (int k = 0; k < n; k++) { int id; Proto.ReadEntity(ref rd, r.ArenaSize, (EntityKind)kind, out id); } }
            int pn = rd.U16(); for (int k = 0; k < pn; k++) Proto.ReadProjectile(ref rd, r.ArenaSize);
            Assert.Equal(0, rd.U16());
            var pve = new PveView();
            Proto.ReadPve(ref rd, r.ArenaSize, 0, ref pve);
            Assert.Equal(1, pve.Grows); Assert.Equal(boss, pve.GrowId[0]);
            Assert.Equal(1, pve.GrowHits[0]); Assert.Equal(6, pve.GrowNeed[0]);
            Assert.InRange(pve.Grow01[0], 0.45f, 0.6f);
            Assert.Equal(0, pve.Bosses);                                       // 还没有方块体
        }

        // ARC-R481：弹道的纵向命中范围按各单位自己的身高——3 米高处平飞的一枪打得中 3.6 米高的精英，从 1.8 米高的小怪头顶飞过去
        [Fact]
        public void AShotThreeMetresUpHitsTheTallEliteAndPassesOverAGrunt()
        {
            Log log;
            var s = Start(Quiet(Pve(Landform.Desert, 1)), out log);
            var r = s.Rules;
            Assert.Equal(3.6f, r.HeightOf(r.Units[r.Pve.NativeElite])); Assert.Equal(3.6f, r.HeightOf(r.Units[r.Pve.NativeBoss]));
            Assert.Equal(r.BodyHeight, r.HeightOf(r.Units[r.Pve.NativeGrunt]));
            var shape = s.Terrain.ShapeOf(0);
            float t; int part;
            Vec2 a = new Vec2(0, 0), b = new Vec2(10, 0), at = new Vec2(5, 0);
            Assert.True(HitGeometry.SegmentUnit(r, shape, a, b, 3f, r.Units[r.Pve.NativeElite], 1f, null, at, 0f, 0f, out t, out part));
            Assert.False(HitGeometry.SegmentUnit(r, shape, a, b, 3f, r.Units[r.Pve.NativeGrunt], 1f, null, at, 0f, 0f, out t, out part));
            Assert.True(HitGeometry.SegmentUnit(r, shape, a, b, 1.5f, r.Units[r.Pve.NativeGrunt], 1f, null, at, 0f, 0f, out t, out part));
            Assert.False(HitGeometry.SegmentUnit(r, shape, a, b, 4f, r.Units[r.Pve.NativeElite], 1f, null, at, 0f, 0f, out t, out part));
        }
    
        // ARC-R473：四条腿各有累计，到总血量的 3% 首领倒地 4 秒；之后这条腿的门槛 ×1.5，可以再倒；别的腿各算各的；机器人打的不算
        [Fact]
        public void HittingALegEnoughKnocksTheGrownChiefDownAgainAndAgainWithARisingThreshold()
        {
            Log log; int boss;
            var s = BossFight(out log, out boss, Sword);
            var r = s.Rules; int p = s.SlotEntity[0];
            var sword = r.Weapons[MatchRuleSet.WeaponSword];
            s.E[boss].M.StaggerLeft = 0; r.Units[s.E[boss].Unit].Brain = UnitBrain.Inert;
            float max = s.MaxShieldOf(boss), need = max * MatchRuleSet.PartTripFraction;
            Assert.Equal(0.03f, MatchRuleSet.PartTripFraction); Assert.Equal(4f, r.Pve.Boss.TripSec); Assert.Equal(1.5f, r.Pve.Boss.TripGrow);
            foreach (int leg in new[] { MatchRuleSet.PartHandL, MatchRuleSet.PartHandR, MatchRuleSet.PartFootL, MatchRuleSet.PartFootR }) Assert.Equal(MatchRuleSet.PartTripFraction, r.Units[s.E[boss].Unit].Parts[leg].TripFraction);
            foreach (int other in new[] { MatchRuleSet.PartHead, MatchRuleSet.PartChest, MatchRuleSet.PartTail }) Assert.Equal(0f, r.Units[s.E[boss].Unit].Parts[other].TripFraction);
            int falls = log.Count(MatchEventType.Stagger);
            // 机器人打腿：不算
            s.Damage(s.Pods[0].First, 0, 0, boss, r.Weapons[MatchRuleSet.WeaponClaw], need * 2f, 0, 0, MatchRuleSet.PartFootL);
            Assert.Equal(0f, s.Parts[boss][MatchRuleSet.PartFootL].TripDamage);
            // 差 1 点：不倒
            s.Damage(p, 0, 0, boss, sword, need - 1f, 0, 0, MatchRuleSet.PartFootL);
            Run(s, 0.2);
            Assert.Equal(0, s.E[boss].M.StaggerLeft); Assert.Equal(falls, log.Count(MatchEventType.Stagger));
            // 到了：倒地 4 秒
            s.Damage(p, 0, 0, boss, sword, 1f, 0, 0, MatchRuleSet.PartFootL);
            Run(s, 0.2);
            Assert.True(s.E[boss].M.StaggerLeft > 0); Assert.Equal(falls + 1, log.Count(MatchEventType.Stagger));
            Assert.Equal(1, s.Parts[boss][MatchRuleSet.PartFootL].TripCount); Assert.Equal(0f, s.Parts[boss][MatchRuleSet.PartFootL].TripDamage);
            Assert.Equal(255, s.BossPoseOf(boss).Kind);                      // 倒地的姿势
            Run(s, 3.5); Assert.True(s.E[boss].M.StaggerLeft > 0);
            Run(s, 0.6); Assert.Equal(0, s.E[boss].M.StaggerLeft);
            // 同一条腿第二次要 1.5 倍
            s.Damage(p, 0, 0, boss, sword, need * 1.5f - 1f, 0, 0, MatchRuleSet.PartFootL);
            Run(s, 0.2); Assert.Equal(0, s.E[boss].M.StaggerLeft);
            s.Damage(p, 0, 0, boss, sword, 1f, 0, 0, MatchRuleSet.PartFootL);
            Run(s, 0.2); Assert.True(s.E[boss].M.StaggerLeft > 0);
            Assert.Equal(2, s.Parts[boss][MatchRuleSet.PartFootL].TripCount);
            // 倒着的时候打另一条腿照样累计，但要等它起来以后的下一下才倒
            s.Damage(p, 0, 0, boss, sword, need, 0, 0, MatchRuleSet.PartHandR);
            Assert.Equal(0, s.Parts[boss][MatchRuleSet.PartHandR].TripCount);
            Run(s, 4.5); Assert.Equal(0, s.E[boss].M.StaggerLeft);
            s.Damage(p, 0, 0, boss, sword, 1f, 0, 0, MatchRuleSet.PartHandR);
            Run(s, 0.2); Assert.True(s.E[boss].M.StaggerLeft > 0);
            Assert.Equal(1, s.Parts[boss][MatchRuleSet.PartHandR].TripCount);
        }

        // ARC-R466：载具的锯齿算“能断裂”，记到断裂上的量是三倍；堡垒上的东西和机器人的不计入部位
        [Fact]
        public void TheVehicleSawSeversThreeTimesAsFast()
        {
            Log log; int boss;
            var s = BossFight(out log, out boss, Sword);
            var r = s.Rules; int p = s.SlotEntity[0];
            var saw = r.Weapons[MatchRuleSet.WeaponVehicleSaw];
            r.Pve.BrokenPartDamageMul = 1f;   // 打已破坏的部位的加成在这里关掉，只看锯齿的三倍
            Assert.True(saw.Severs); Assert.Equal(3f, saw.SeverMul); Assert.Equal(1f, r.Weapons[MatchRuleSet.WeaponSword].SeverMul);
            s.Damage(p, 0, 0, boss, saw, s.PartBreakAt(boss, MatchRuleSet.PartTail), 0, 0, MatchRuleSet.PartTail);
            Assert.Equal(PartState.Broken, s.Parts[boss][MatchRuleSet.PartTail].Stage);
            float sever = s.PartSeverAt(boss, MatchRuleSet.PartTail);
            s.Damage(p, 0, 0, boss, saw, sever / 3f - 5f, 0, 0, MatchRuleSet.PartTail);
            Assert.Equal(PartState.Broken, s.Parts[boss][MatchRuleSet.PartTail].Stage);
            Assert.Equal(sever - 15f, s.Parts[boss][MatchRuleSet.PartTail].SeverDamage, 1);
            s.Damage(p, 0, 0, boss, saw, 5f, 0, 0, MatchRuleSet.PartTail);
            Assert.Equal(PartState.Severed, s.Parts[boss][MatchRuleSet.PartTail].Stage);
            Assert.Single(log.Of(MatchEventType.PartSevered));
        }

        // ARC-R484、R486：读条被玩家命中一次回退 0.5 秒；代打队友不算玩家——不算次数、不回退、也不算进“几个玩家”
        [Fact]
        public void HitsPushTheCastBackAndStandInsDoNotCount()
        {
            Log log; int boss;
            var s = GrowFight(2, out log, out boss);
            var r = s.Rules; int p = s.SlotEntity[0], bot = s.SlotEntity[1];
            var sword = r.Weapons[MatchRuleSet.WeaponSword];
            s.MarkBot(bot);
            Assert.Equal(4, s.GrowHitsNeeded);                               // 两个人里一个是代打：按 1 个玩家算
            ToTheBrink(s, p, boss);
            Assert.Equal(4, s.E[boss].GrowNeed);
            Run(s, 2.0);
            float before = s.Grow01(boss);
            Assert.InRange(before, 0.39f, 0.41f);
            s.Damage(bot, 0, 0, boss, sword, 10f, 0, 0, -1);                   // 代打打：没用
            Assert.Equal(0, s.E[boss].GrowHits); Assert.Equal(before, s.Grow01(boss));
            Assert.Equal(0.5f, r.Pve.Boss.GrowPushbackSec);
            s.Damage(p, 0, 0, boss, sword, 10f, 0, 0, -1);                     // 玩家打：算一次，读条回退 0.5 秒
            Assert.Equal(1, s.E[boss].GrowHits);
            Assert.Equal(before - 0.1f, s.Grow01(boss), 2);
            Run(s, 3.3);                                                       // 开始读条以后 5.3 秒：回退过 0.5 秒，还没读完
            Assert.True(s.Growing(boss));
            Run(s, 0.4);
            Assert.Equal(r.Pve.NativeBossGiant, s.E[boss].Unit);
        }
    }
}
