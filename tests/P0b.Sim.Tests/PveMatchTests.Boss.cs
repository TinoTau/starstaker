// 首领的方块体与动作模组（BOSS-R01 至 R04；ARC-R452 至 R455，用户 2026-12-15）。
using System;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public partial class PveMatchTests
    {
        static BossBody ChiefBody(Simulation s, int boss) { return s.Rules.Units[s.E[boss].Unit].Body; }

        /// <summary>一场只有首领的对局：首领站在堡垒外 80 米处、朝东、放开手脚（不按住）。</summary>
        static Simulation BossLoose(out Log log, out int boss, params int[] units)
        {
            var s = BossFight(out log, out boss, units);
            s.E[boss].M.StaggerLeft = 0; s.E[boss].Target = -1;
            return s;
        }

        // 身体是一组挂在骨头上的方块；命中体积由方块得出；同一个姿势摆出来的一样
        [Fact]
        public void TheChiefIsBuiltOfBlocksOnBonesAndItsHitVolumesComeFromThem()
        {
            var r = MatchRuleSet.Create("pve-zone");
            var def = r.Units[MatchRuleSet.UnitNativeBossGiant]; var body = def.Body;   // 方块体在巨大化以后的首领身上（ARC-R464）
            Assert.NotNull(body); Assert.Equal(7, def.Parts.Length); Assert.Equal(10, body.Bones.Length); Assert.Equal(4, body.Moves.Length);
            for (int k = 0; k < 7; k++) { Assert.True(body.MainBlock[k] >= 0); Assert.False(body.Blocks[body.MainBlock[k]].Armour); Assert.Equal(k, body.Blocks[body.MainBlock[k]].Part); }
            // 每个部位都有护甲片（破坏以后掉的那几块）；只有尾巴有“尾尖”
            for (int k = 0; k < 7; k++) Assert.Contains(body.Blocks, b => b.Part == k && b.Armour);
            Assert.Single(body.Blocks, b => b.Tip); Assert.Contains(body.Blocks, b => b.Tip && b.Part == MatchRuleSet.PartTail);
            var w = body.Place(new BossPose(), r.TickHz, new BossBody.Work(body));
            Assert.Equal(body.VolumeCount, w.Volumes.Length);
            float headUp = 0f, tailBack = 0f, top = 0f;
            foreach (var v in w.Volumes)
            {
                if (v.Part == MatchRuleSet.PartHead) headUp = Math.Max(headUp, v.Up);
                if (v.Part == MatchRuleSet.PartTail) tailBack = Math.Min(tailBack, v.Forward - v.Radius);
                top = Math.Max(top, v.Up + v.Radius);
            }
            Assert.InRange(headUp, 3.2f, 4.2f); Assert.InRange(top, 4.2f, 5.2f);            // 四脚着地（ARC-R462）：头在 3 米多高、背高 4 米半（原来两脚站立约 9 米高）
            Assert.True(tailBack < -8.5f, "the tail reaches back " + tailBack);              // 尾巴拖在身后 9 米多
            // 站直时方块没有转：中心就是写的那个中心
            for (int i = 0; i < body.Blocks.Length; i++) { Assert.Equal(body.Blocks[i].Centre.X, w.Blocks[i].Centre.X, 4); Assert.Equal(body.Blocks[i].Centre.Y, w.Blocks[i].Centre.Y, 4); Assert.Equal(body.Blocks[i].Centre.Z, w.Blocks[i].Centre.Z, 4); }
            // 招式的时长（ARC-R454：前摇 1 到 1.5 秒、收招 1 到 2 秒）
            foreach (var m in body.Moves) { Assert.InRange(m.WindupSec, 1f, 1.5f); Assert.InRange(m.RecoverSec, 1f, 2f); }
            // 爪击生效时右手扫到身前 5 米多、离地 2 米上下；甩尾生效时尾尖从左边甩到右边
            var claw = body.Moves[BossBodies.MoveClawR]; int wt = BossBody.TicksOf(claw.WindupSec, r.TickHz), at = BossBody.TicksOf(claw.ActiveSec, r.TickHz);
            int first, end; body.VolumesOfBlock(body.MainBlock[MatchRuleSet.PartHandR], out first, out end);
            float reach = 0f, low = 99f;
            for (int t = wt; t < wt + at; t++) { var p = body.Place(new BossPose { Kind = BossBodies.MoveClawR + 1, Ticks = t }, r.TickHz, w).Volumes[first]; reach = Math.Max(reach, p.Forward); low = Math.Min(low, p.Up); }
            Assert.InRange(reach, 4f, 5.5f); Assert.InRange(low, 1.2f, 2.4f);   // 四脚形态的前爪伸到身前 4 米多（ARC-R462；原来两脚站立的手臂是 5 米多）
            var tail = body.Moves[BossBodies.MoveTail]; wt = BossBody.TicksOf(tail.WindupSec, r.TickHz); at = BossBody.TicksOf(tail.ActiveSec, r.TickHz);
            int tip = Array.FindIndex(body.Blocks, b => b.Tip); body.VolumesOfBlock(tip, out first, out end);
            float left = body.Place(new BossPose { Kind = BossBodies.MoveTail + 1, Ticks = wt }, r.TickHz, w).Volumes[first].Side;
            float right = body.Place(new BossPose { Kind = BossBodies.MoveTail + 1, Ticks = wt + at - 1 }, r.TickHz, w).Volumes[first].Side;
            Assert.True(left > 4.5f && right < -4.5f, "tail tip swings from " + left + " to " + right);
            // 走完了回到站直
            var done = body.Place(new BossPose { Kind = BossBodies.MoveTail + 1, Ticks = body.TotalTicks(BossBodies.MoveTail, r.TickHz) }, r.TickHz, w);
            Assert.Equal(body.Blocks[tip].Centre.Z, done.Blocks[tip].Centre.Z, 3);
        }

        // 爪击横扫（ARC-R455）：身前的人——前摇期间不挨打、看得见（姿势在变）；生效时扫到，一招只挨一次；走开了就落空；收招完了隔一会儿才出下一招
        [Fact]
        public void TheClawSweepHasWindupStrikeAndRecoveryAndCanBeWalkedAwayFrom()
        {
            Log log; int boss;
            var s = BossLoose(out log, out boss, Rifle);
            int p = s.SlotEntity[0]; var b = s.E[boss].M.Pos; var body = ChiefBody(s, boss); int hz = s.Rules.TickHz;
            Put(s, p, b.X + 6.5f, b.Z - 1f);                       // 右前方 6.5 米：踩踏够不着（5.2 米），右手的爪击够得着
            s.E[p].Shield = 10000f;
            Run(s, 0.2);
            Assert.Equal(BossBodies.MoveClawR + 1, s.E[boss].BossMove);
            var claw = body.Moves[BossBodies.MoveClawR];
            int started = s.E[boss].BossMoveTick;
            // 前摇：没挨打，首领不动
            Run(s, claw.WindupSec - 0.3);
            Assert.Equal(10000f, s.E[p].Shield); Assert.Equal(0f, s.E[boss].M.Vel.Len);
            Assert.Equal(BossPhase.Windup, PhaseNow(s, boss));
            // 生效：挨一下 60，只一下
            Run(s, 0.3 + claw.ActiveSec + 0.1);
            Assert.Equal(9940f, s.E[p].Shield, 2);
            Assert.Equal(BossPhase.Recover, PhaseNow(s, boss)); Assert.True(s.BossOpen(boss));
            Run(s, claw.RecoverSec - 0.2);
            Assert.Equal(9940f, s.E[p].Shield, 2);
            Assert.Equal(BossBodies.MoveClawR + 1, s.E[boss].BossMove);
            // 收招完：这一招结束，隔 MoveGapSec 才出下一招
            Run(s, 0.2);
            Assert.Equal(0, s.E[boss].BossMove); Assert.False(s.BossOpen(boss));
            Assert.Equal(started + body.TotalTicks(BossBodies.MoveClawR, hz) + s.Ticks(body.MoveGapSec), s.E[boss].BossNextMoveTick);
            Run(s, body.MoveGapSec + 0.1);
            Assert.NotEqual(0, s.E[boss].BossMove);
            // 这一次前摇里走开（到 30 米外）：落空
            Put(s, p, b.X + 30f, b.Z);
            float sh = s.E[p].Shield;
            Run(s, 2);
            Assert.Equal(sh, s.E[p].Shield);
        }

        static BossPhase PhaseNow(Simulation s, int boss)
        {
            float k; if (s.E[boss].BossMove == 0) return BossPhase.None;
            return ChiefBody(s, boss).PhaseOf(s.E[boss].BossMove - 1, s.Tick - s.E[boss].BossMoveTick, s.Rules.TickHz, out k);
        }

        // 闪避的无敌挡得住首领的招式（BOSS-P05：躲避用现有的闪避无敌帧；走的是统一的伤害入口）
        [Fact]
        public void DodgeInvulnerabilityAvoidsTheChiefsStrike()
        {
            Log log; int boss;
            var s = BossLoose(out log, out boss, Rifle);
            int p = s.SlotEntity[0]; var b = s.E[boss].M.Pos; var body = ChiefBody(s, boss);
            Put(s, p, b.X + 6.5f, b.Z - 1f); s.E[p].Shield = 10000f;
            Run(s, 0.2);
            Assert.Equal(BossBodies.MoveClawR + 1, s.E[boss].BossMove);
            Run(s, body.Moves[BossBodies.MoveClawR].WindupSec - 0.25);
            for (int k = 0; k < s.Ticks(1f); k++) { s.E[p].M.InvulnLeft = 5; s.Step(); }   // 生效段里一直在无敌帧里
            Assert.Equal(10000f, s.E[p].Shield);
        }

        // 踩踏（ARC-R455）：贴在脚边、站在地上的人挨震波（60 × 1.3）；这时在空中的（跳起来了）躲得开
        [Fact]
        public void TheStompHitsThoseOnTheGroundNearTheFootAndIsJumpedOver()
        {
            Log log; int boss;
            var s = BossLoose(out log, out boss, Rifle, Rifle);
            int grounded = s.SlotEntity[0], jumper = s.SlotEntity[1]; var b = s.E[boss].M.Pos; var body = ChiefBody(s, boss);
            Put(s, grounded, b.X + 4.2f, b.Z + 1f); Put(s, jumper, b.X + 4.2f, b.Z - 1f);
            s.E[grounded].Shield = 10000f; s.E[jumper].Shield = 10000f;
            Run(s, 0.2);
            Assert.Equal(BossBodies.MoveStomp + 1, s.E[boss].BossMove);
            var stomp = body.Moves[BossBodies.MoveStomp];
            // 抬着脚的那一段（生效段落地之前）谁也不挨打
            Run(s, stomp.WindupSec + stomp.ActiveSec - 0.3);
            Assert.Equal(10000f, s.E[grounded].Shield); Assert.Equal(10000f, s.E[jumper].Shield);
            // 落地的那一下：一个站着，一个在 2 米高的空中
            for (int k = 0; k < s.Ticks(0.4f); k++) { Put(s, jumper, b.X + 4.2f, b.Z - 1f, 2f); s.Step(); }
            Assert.Equal(10000f - 78f, s.E[grounded].Shield, 2);
            Assert.Equal(10000f, s.E[jumper].Shield);
        }

        // 甩尾（ARC-R455）：绕到身后的人不是它的目标也挨甩尾；首领转身慢（每秒 90 度），所以绕得到身后
        [Fact]
        public void TheTailSweepPunishesWhoeverStandsBehindAndTheChiefTurnsSlowly()
        {
            Log log; int boss;
            var s = BossLoose(out log, out boss, Rifle, Sword);
            int far = s.SlotEntity[0], behind = s.SlotEntity[1]; var b = s.E[boss].M.Pos; var body = ChiefBody(s, boss);
            Put(s, far, b.X + 25f, b.Z);                           // 目标在正前方 25 米：没有哪一招够得着
            Put(s, behind, b.X - 6f, b.Z + 1.5f);                  // 另一个人在身后 6 米
            s.E[far].Shield = 10000f; s.E[behind].Shield = 10000f;
            s.E[boss].Target = far;
            s.Step(); s.Step();
            Assert.Equal(BossBodies.MoveTail + 1, s.E[boss].BossMove);
            var tail = body.Moves[BossBodies.MoveTail];
            Run(s, tail.WindupSec - 0.1);
            Assert.Equal(10000f, s.E[behind].Shield);
            Run(s, tail.ActiveSec + 0.2);
            Assert.Equal(10000f - 60f * tail.DamageMul, s.E[behind].Shield, 2);
            Assert.Equal(10000f, s.E[far].Shield);
            // 转身：目标挪到正后方，1 秒只转了 90 度上下
            Put(s, behind, b.X + 10000f, b.Z);
            Run(s, tail.RecoverSec + 0.2);
            s.E[boss].BossNextMoveTick = s.Tick + 100000;           // 只看转身
            float f0 = s.E[boss].M.Facing;
            Put(s, far, s.E[boss].M.Pos.X - 15f * (float)Math.Cos(f0) + 0.5f * (float)Math.Sin(f0), s.E[boss].M.Pos.Z - 15f * (float)Math.Sin(f0) - 0.5f * (float)Math.Cos(f0)); s.E[boss].Target = far;   // 几乎正后方 15 米（在它的索敌范围里）
            Run(s, 1);
            float turned = Math.Abs(s.E[boss].M.Facing - f0) * 180f / 3.14159265f;
            Assert.InRange(turned, body.TurnDegPerSec - 6f, body.TurnDegPerSec + 6f);
        }

        // 隔着墙打不到（r328）：人在堡垒外墙里面，墙外的首领的招式够得着那个位置也不算；绕到没有墙挡着的地方照样挨打
        [Fact]
        public void TheChiefsStrikesDoNotPassThroughWalls()
        {
            Log log; int boss;
            var s = BossLoose(out log, out boss, Rifle);
            int p = s.SlotEntity[0]; var body = ChiefBody(s, boss); var t = s.Terrain;
            // 首领站在堡垒东墙外 4.5 米处、朝西（朝着墙）；人贴在墙里面：离首领不到 7.5 米，在爪击的范围里
            var fc = t.FortCentre; float wallOut = fc.X + t.FortHalf, z = fc.Z + t.FortHalf * 0.6f;
            Put(s, boss, wallOut + 4.5f, z); s.E[boss].M.Facing = 3.14159265f; s.E[boss].Target = p;
            float inside = wallOut - s.Rules.Pve.Fort.WallThickness - 0.7f;
            Put(s, p, inside, z); s.E[p].Shield = 10000f;
            Assert.False(t.Los(Terrain.MainRoom, s.E[boss].M.Pos, s.E[boss].M.Y + s.Rules.Pve.Boss.StrikeFromHeight, s.E[p].M.Pos, s.E[p].M.Y + s.Rules.SightHeight));
            Assert.InRange(s.E[boss].M.Pos.X - inside, 5f, 7.5f);
            s.E[boss].BossMove = (byte)(BossBodies.MoveClawR + 1); s.E[boss].BossMoveTick = s.Tick; s.VolumesOf(boss);   // 直接让它出一招爪击
            Run(s, body.Moves[BossBodies.MoveClawR].TotalSec, () => { s.E[boss].M.Pos = new Vec2(wallOut + 4.5f, z); });
            Assert.Equal(10000f, s.E[p].Shield);
            // 同样的距离、没有墙挡着：挨打
            Put(s, boss, fc.X + 80f, fc.Z); s.E[boss].M.Facing = 3.14159265f;
            Put(s, p, fc.X + 80f - (wallOut + 4.5f - inside), fc.Z);
            s.E[boss].BossMove = (byte)(BossBodies.MoveClawR + 1); s.E[boss].BossMoveTick = s.Tick; s.E[boss].BossNextMoveTick = s.Tick + 100000;
            Run(s, body.Moves[BossBodies.MoveClawR].TotalSec);
            Assert.Equal(10000f - 60f, s.E[p].Shield, 2);
        }

        // 断尾以后甩尾的范围不变（ARC-R453“不变，照归档”；PVE-44 断裂只是视觉效果）
        [Fact]
        public void ASeveredTailStillSweepsAsFar()
        {
            Log log; int boss;
            var s = BossLoose(out log, out boss, Rifle, Sword);
            int far = s.SlotEntity[0], behind = s.SlotEntity[1]; var b = s.E[boss].M.Pos; var body = ChiefBody(s, boss);
            s.Parts[boss][MatchRuleSet.PartTail].Stage = PartState.Severed;
            Put(s, far, b.X + 25f, b.Z);
            Put(s, behind, b.X - 6.6f, b.Z);                       // 正后方 6.6 米：只有尾尖那一截够得着
            s.E[behind].Shield = 10000f; s.E[boss].Target = far;
            Run(s, body.Moves[BossBodies.MoveTail].WindupSec + body.Moves[BossBodies.MoveTail].ActiveSec + 0.3);
            Assert.True(s.E[behind].Shield < 10000f, "the severed tail did not reach");
        }

        // 被打出硬直：招式被打断，首领跪倒——头低到地面上的近战够得着；站直时够不着（BOSS-P04：倒地是所有人的输出窗口）
        [Fact]
        public void AStaggeredChiefKneelsAndItsHeadComesWithinMeleeReach()
        {
            Log log; int boss;
            var s = BossLoose(out log, out boss, Sword);
            int p = s.SlotEntity[0]; var b = s.E[boss].M.Pos; var body = ChiefBody(s, boss);
            s.E[p].Shield = 1e6f;
            // 站直时：站在正前方朝它砍，头上没有累计（头在 8 米高处）
            s.Rules.Units[s.E[boss].Unit].Brain = UnitBrain.Inert;
            Put(s, p, b.X + 5.4f, b.Z);
            Press(s, p, 3.14159265f, InputCmd.Light, 40);
            Assert.Equal(0f, s.Parts[boss][MatchRuleSet.PartHead].BreakDamage);
            s.Rules.Units[s.E[boss].Unit].Brain = UnitBrain.Fighter;
            // 出招当中被打出硬直：招式没了，首领跪倒
            Put(s, p, b.X + 6.5f, b.Z - 1f);
            Run(s, 0.3);
            Assert.NotEqual(0, s.E[boss].BossMove);
            s.E[boss].M.StaggerLeft = s.Ticks(3f);
            Run(s, 1);
            Assert.Equal(0, s.E[boss].BossMove);
            var pose = s.BossPoseOf(boss);
            Assert.Equal(BossPose.Down, pose.Kind);
            Vec2 hc; float hy, hr; s.PartCentreOf(boss, MatchRuleSet.PartHead, out hc, out hy, out hr);
            Assert.True(hy - s.E[boss].M.Y < 3f, "the kneeling chief's head is at " + (hy - s.E[boss].M.Y));
            // 这时站到它头前朝头砍：累计在头上
            Put(s, p, hc.X + 2.2f, hc.Z);
            Press(s, p, 3.14159265f, InputCmd.Light, 40);
            Assert.True(s.Parts[boss][MatchRuleSet.PartHead].BreakDamage >= 40f, "head took " + s.Parts[boss][MatchRuleSet.PartHead].BreakDamage);
            // 硬直过去：站起来，姿势回到站着
            Run(s, 2.5);
            Assert.Equal(0, s.E[boss].M.StaggerLeft);
            Assert.NotEqual(BossPose.Down, s.BossPoseOf(boss).Kind);
        }

        // 收招是破绽（BOSS-P04）：这时打中有加成（OpeningMul）；别的时候没有
        [Fact]
        public void HitsDuringRecoveryDoMore()
        {
            Log log; int boss;
            var s = BossLoose(out log, out boss, Rifle);
            int p = s.SlotEntity[0]; var b = s.E[boss].M.Pos; var body = ChiefBody(s, boss); var rifle = W(s, MatchRuleSet.WeaponRifle);
            Assert.Equal(1.2f, body.OpeningMul);
            Put(s, p, b.X + 6.5f, b.Z - 1f); s.E[p].Shield = 1e6f;
            Run(s, 0.3);
            float hp = s.E[boss].Shield;
            s.Damage(p, 0, 0, boss, rifle, 100f, 0, 0, MatchRuleSet.PartChest);        // 前摇里
            Assert.Equal(hp - 100f, s.E[boss].Shield, 2);
            var claw = body.Moves[BossBodies.MoveClawR];
            Run(s, claw.WindupSec + claw.ActiveSec);
            Assert.True(s.BossOpen(boss));
            hp = s.E[boss].Shield;
            s.Damage(p, 0, 0, boss, rifle, 100f, 0, 0, MatchRuleSet.PartChest);        // 收招里
            Assert.Equal(hp - 100f * body.OpeningMul, s.E[boss].Shield, 2);
        }

        // 联网（v101）：每张快照带首领的姿势与各部位的阶段；客户端按它摆出来的方块、命中体积与服务器的一样
        [Fact]
        public void TheClientGetsTheChiefsPoseAndPartStagesAndPlacesTheSameBlocks()
        {
            var r = PveGiant(Landform.Desert, 1);
            var host = new StarStaker.Sim.Net.ArenaHost(r, 0);
            var pipe = new Pipe();
            int id = host.Connect(pipe);
            var buf = new byte[256];
            host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(Rifle));
            host.Receive(id, buf, pipe.Core.WriteHello(buf, 0, StarStaker.Sim.Net.Proto.TierNone, "p"), 0);
            var s = host.Sim; var c = pipe.Core;
            double now = 0;
            Action<int> run = ticks =>
            {
                for (int k = 0; k < ticks; k++)
                {
                    now += 1000.0 / r.TickHz; pipe.Now = now;
                    int n = c.Tick(now, new Vec2(0, 0), 0f, 0, buf);
                    if (n > 0) host.Receive(id, buf, n, now);
                    host.Tick(now);
                }
            };
            run(10);
            s.MatchTick = s.Ticks(r.Pve.MatchSec - r.Pve.BossLastSec) - 1;
            run(12);
            int p = s.SlotEntity[0], boss = s.BossEntity; var fort = s.Terrain.FortCentre;
            for (int i = 0; i < boss; i++) if (s.E[i].Kind == EntityKind.Monster) s.E[i].Alive = false;
            Put(s, boss, fort.X + 80f, fort.Z); s.E[boss].M.Facing = 3.14159265f; s.E[boss].M.StaggerLeft = 0; s.E[boss].Target = -1;
            Put(s, p, fort.X + 80f - 6.5f, fort.Z + 1f); s.E[p].Shield = 1e6f;      // 首领朝西，玩家在它右前方 6.5 米：右手的爪击
            s.Parts[boss][MatchRuleSet.PartHandL].Stage = PartState.Broken; s.Parts[boss][MatchRuleSet.PartTail].Stage = PartState.Severed;
            run(20);
            Assert.Equal(BossBodies.MoveClawR + 1, s.E[boss].BossMove);
            Assert.Equal(1, c.Pve.Bosses); Assert.Equal(boss, c.Pve.BossId[0]);
            Assert.Equal(PartState.Broken, c.BossStage(boss, MatchRuleSet.PartHandL)); Assert.Equal(PartState.Severed, c.BossStage(boss, MatchRuleSet.PartTail)); Assert.Equal(PartState.Intact, c.BossStage(boss, MatchRuleSet.PartHead));
            // 客户端按“最近一张快照的那个 tick”摆出来的姿势，与服务器在那个 tick 的一样
            var cp = c.BossPoseAt(boss, c.Pve.BossTick);
            Assert.Equal(BossBodies.MoveClawR + 1, cp.Kind);
            Assert.InRange(cp.Ticks, 1, 20);
            var body = r.Units[r.Pve.NativeBoss].Body;
            var mine = c.BossPlaced(boss, r.Pve.NativeBoss, c.Pve.BossTick);
            var theirs = body.Place(cp, r.TickHz, new BossBody.Work(body));
            for (int v = 0; v < mine.Volumes.Length; v++) { Assert.Equal(theirs.Volumes[v].Forward, mine.Volumes[v].Forward); Assert.Equal(theirs.Volumes[v].Up, mine.Volumes[v].Up); Assert.Equal(theirs.Volumes[v].Side, mine.Volumes[v].Side); }
            // 画面晚几个 tick：姿势按差的 tick 数往回挪；那一招那时还没开始就是站着
            Assert.Equal(cp.Ticks - 1, c.BossPoseAt(boss, c.Pve.BossTick - 1).Ticks);
            Assert.Equal(BossPose.Idle, c.BossPoseAt(boss, c.Pve.BossTick - 100).Kind);
            // 招式走完：客户端看到它回到站着
            run(s.Ticks(body.Moves[BossBodies.MoveClawR].TotalSec));
            Put(s, p, fort.X - 200f, fort.Z);
            run(s.Ticks(4f));
            Assert.Equal(0, s.E[boss].BossMove);
            Assert.Equal(BossPose.Idle, c.BossPoseAt(boss, c.Pve.BossTick).Kind);
        }
    }
}
