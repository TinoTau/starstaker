// 内部世界（统一架构 A4 第一步）：横版的测试关。IW-006、010 至 012、020（检查点、起终点）；ARC-R14；ARC-R60 至 R63（用户 2026-12-12 07:34 之后的四点）。
using System;
using System.Collections.Generic;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class InnerTests
    {
        sealed class Log : IEventSink
        {
            public readonly List<MatchEvent> All = new List<MatchEvent>();
            public void OnEvent(in MatchEvent e) { All.Add(e); }
            public List<MatchEvent> Of(MatchEventType t) { var l = new List<MatchEvent>(); foreach (var e in All) if (e.Type == t) l.Add(e); return l; }
        }

        uint seq = 1;
        float aim;   // 这名测试玩家此刻朝哪边瞄（出手有前摇：结算时用的是那一刻的朝向，所以出手之后要一直朝那边）

        static Simulation Start(out MatchRuleSet r, out Log log, out int p, int unit = MatchRuleSet.UnitRifle)
        {
            r = MatchRuleSet.Create("inner-side-test", new MatchParams { Seed = 1, DynamicJoin = true });
            var s = new Simulation(r);
            log = new Log(); s.Events = log;
            p = s.JoinPlayer(0, unit);
            Assert.True(p >= 0);
            return s;
        }

        List<InputCmd> record;   // 不为 null 时把发出去的每一条输入记下来（通关录像）

        void Send(Simulation s, int p, InputCmd c)
        {
            if (record != null) record.Add(c);
            s.SubmitInput(p, c, seq++, 0, -1f);
        }

        void Step(Simulation s, int p, float moveX, float moveZ, bool jump)
        {
            Send(s, p, InputCmd.From(new Vec2(moveX, moveZ), aim, jump ? InputCmd.Jump : (byte)0));
            s.Step();
        }

        /// <summary>左右不超过 within 米、与自己差不多高的开关的编号；没有返回 -1。right：它在自己的右边。</summary>
        static int SwitchNear(Simulation s, int p, float within, out bool right)
        {
            var parts = s.Terrain.Mech; var m = s.E[p].M; right = true;
            for (int k = 0; parts != null && k < parts.Length; k++)
            {
                if (parts[k].Kind != MechKind.Switch) continue;
                float dx = parts[k].Pos.X - m.Pos.X;
                if (Math.Abs(dx) <= within && Math.Abs(parts[k].Pos.Y - (m.Y + s.Rules.SightHeight)) < 0.5f) { right = dx >= 0f; return k; }
            }
            return -1;
        }

        /// <summary>脚下 dx 米之外、与脚底差不多高的地方有没有东西可以踩（静止的与会动的方块体都算）。</summary>
        static bool FloorAt(Simulation s, int p, float dx)
        {
            var m = s.E[p].M; float r = s.Rules.Units[s.E[p].Unit].Radius;
            float g = s.Terrain.Ground(m.Pos.X + dx, m.Pos.Z, r * 0.5f, m.Y + 0.3f);
            return g > m.Y - 0.4f;
        }

        /// <summary>
        /// 一个只会“往右走、该跳就跳、该等就等”的闯关者：前面有台阶或矮墙就跳；前面是缺口，跳得过去就跳，跳不过去就等会动的板过来。
        /// 走到 untilX 或对局结束为止；返回用了多少秒，超过 limitSec 返回 -1。
        /// </summary>
        double RunRight(Simulation s, int p, float untilX, double limitSec)
        {
            int hz = s.Rules.TickHz; float r = s.Rules.Units[s.E[p].Unit].Radius;
            for (int t = 0; t < limitSec * hz; t++)
            {
                if (s.Ended || (s.E[p].Alive && s.E[p].M.Pos.X >= untilX)) return t / (double)hz;
                if (!s.E[p].Alive) { Step(s, p, 0f, 0f, false); continue; }
                var m = s.E[p].M;
                bool grounded = m.Y <= s.Terrain.Ground(m.Pos.X, m.Pos.Z, r, m.Y) + 0.05f;
                bool wallAhead = s.Terrain.Ground(m.Pos.X + r + 0.4f, m.Pos.Z, r * 0.5f, m.Y + 1.15f) > m.Y + 0.3f;   // 前面有比脚底高、跳得上去的东西
                if (!grounded) { Step(s, p, 1f, 0f, false); continue; }
                // 旁边不到 1.6 米有一个还没通的开关：站住，朝它打（ARC-R65）；通了再接着走
                bool swRight; int sw = SwitchNear(s, p, 1.6f, out swRight);
                if (sw >= 0 && s.MechState[sw] == 0)
                {
                    aim = swRight ? 0f : 3.14159265f;
                    Send(s, p, InputCmd.From(new Vec2(0f, 0f), aim, (t % 30) == 0 ? InputCmd.Light : (byte)0)); s.Step();
                    continue;
                }
                aim = 0f;
                if (wallAhead) { Step(s, p, 1f, 0f, true); continue; }
                if (FloorAt(s, p, r + 0.3f)) { Step(s, p, 1f, 0f, false); continue; }
                // 前面是缺口：2.6 至 3.4 米外有地方落脚就跳；否则原地等（等板过来）
                bool canJump = FloorAt(s, p, 2.9f) || FloorAt(s, p, 3.4f);
                Step(s, p, canJump ? 1f : 0f, 0f, canJump);
            }
            return -1;
        }

        // IW-010、011、012：独立的规则配置，抑制外部装备、肉鸽、装备给的滞空；数值用关卡标准值。
        // ARC-R62（用户）：“玩家自己的武器种类，数值换成标准值”
        [Fact]
        public void TheInnerWorldIsItsOwnRuleSetWithStandardValuesAndNoEquipmentOrFlight()
        {
            MatchRuleSet r; Log log; int p;
            var s = Start(out r, out log, out p, MatchRuleSet.UnitSword);
            Assert.True(r.Inner.Enabled); Assert.False(r.Growth.Enabled); Assert.False(r.Pve.Active);
            Assert.Single(r.Factions);                                       // 合作闯关：只有一方
            Assert.Equal(MatchRuleSet.UnitSword, s.E[p].Unit);               // 带进来的是主武器的种类
            Assert.Equal(r.Units[MatchRuleSet.UnitSword].MaxShield, s.E[p].Shield);
            Assert.Equal(0, s.E[p].M.Flight);                                // 没有装备给的滞空
            // 没有成长线：这一局里穿不上任何装备
            Assert.Throws<InvalidOperationException>(() => s.Wear(p, new Loadout()));
            // 关卡是方块体搭的，有路线
            var c = s.Terrain.Course;
            Assert.NotNull(c); Assert.True(c.Side); Assert.Equal(2, c.Checkpoints.Length);
            Assert.True(s.Terrain.Movers.Length > 0);
            // 出现在起点，站在地板的顶面上（不是地面）
            Assert.Equal(c.Start.X, s.E[p].M.Pos.X); Assert.Equal(c.PlaneZ, s.E[p].M.Pos.Z); Assert.Equal(c.Start.Y, s.E[p].M.Y, 3);
            // 起点、检查点、终点都真的在某块方块体的顶面上
            foreach (var mark in new[] { c.Start, c.Checkpoints[0], c.Checkpoints[1], c.Goal }) Assert.Equal(mark.Y, s.Terrain.StandHeight(mark.X, mark.Z), 3);
        }

        // ARC-R60（用户）：横版“完全锁在一个平面上”
        [Fact]
        public void InASideScrollerNobodyLeavesThePlaneWhateverTheyPress()
        {
            MatchRuleSet r; Log log; int p;
            var s = Start(out r, out log, out p);
            float z = s.Terrain.Course.PlaneZ, x0 = s.E[p].M.Pos.X;
            for (int t = 0; t < 2 * r.TickHz; t++) { Step(s, p, 0f, 1f, false); Assert.Equal(z, s.E[p].M.Pos.Z); }     // 只按“往里走”：原地不动
            Assert.Equal(x0, s.E[p].M.Pos.X, 3);
            for (int t = 0; t < r.TickHz; t++) { Step(s, p, 0.7f, -0.7f, t % 20 == 0); Assert.Equal(z, s.E[p].M.Pos.Z); } // 斜着走加跳：只有左右那一半算数
            Assert.True(s.E[p].M.Pos.X > x0 + 1f);
            // 闪避、突进也出不了平面
            for (int t = 0; t < r.TickHz; t++)
            {
                Send(s, p, InputCmd.From(new Vec2(0f, 1f), 1.5708f, t == 0 ? InputCmd.Dodge : (byte)0)); s.Step();
                Assert.Equal(z, s.E[p].M.Pos.Z);
            }
        }

        // ARC-R63（用户）：“回到最近的检查点，次数不限”；IW-020 的检查点与起终点
        [Fact]
        public void FallingSendsYouBackToTheLastCheckpointAsOftenAsItTakes()
        {
            MatchRuleSet r; Log log; int p;
            var s = Start(out r, out log, out p);
            var c = s.Terrain.Course;
            // 还没碰到检查点：走进第一个缺口掉下去，回到起点
            for (int t = 0; t < 10 * r.TickHz && s.InnerFails[0] == 0; t++) Step(s, p, 1f, 0f, false);
            Assert.Equal(1, s.InnerFails[0]); Assert.False(s.E[p].Alive);
            for (int t = 0; t < (int)(r.Inner.RetrySec * r.TickHz) + 2; t++) Step(s, p, 0f, 0f, false);
            Assert.True(s.E[p].Alive); Assert.Equal(c.Start.X, s.E[p].M.Pos.X, 2); Assert.Equal(c.Start.Y, s.E[p].M.Y, 2);
            Assert.Equal(r.Units[s.E[p].Unit].MaxShield, s.E[p].Shield);
            // 走到第一个检查点
            Assert.True(RunRight(s, p, c.Checkpoints[0].X, 30) >= 0);
            Assert.Equal(0, s.InnerCheckpoint[0]);
            var hit = log.Of(MatchEventType.InnerCheckpoint);
            Assert.Single(hit); Assert.Equal(p, hit[0].A); Assert.Equal(0, hit[0].B);
            // 从这里走进大缺口（不等板）：掉下去三次，每次都回到这个检查点
            for (int n = 0; n < 3; n++)
            {
                int fails = s.InnerFails[0];
                for (int t = 0; t < 20 * r.TickHz && s.InnerFails[0] == fails; t++) Step(s, p, 1f, 0f, false);
                Assert.Equal(fails + 1, s.InnerFails[0]);
                for (int t = 0; t < (int)(r.Inner.RetrySec * r.TickHz) + 2; t++) Step(s, p, 0f, 0f, false);
                Assert.True(s.E[p].Alive); Assert.Equal(c.Checkpoints[0].X, s.E[p].M.Pos.X, 2); Assert.Equal(c.Checkpoints[0].Y, s.E[p].M.Y, 2);
            }
            Assert.Equal(4, s.InnerFails[0]); Assert.False(s.Ended);
            // 往回走碰到起点不会把检查点记回去
            Assert.Equal(0, s.InnerCheckpoint[0]);
        }

        // 整关能用标准数值从头走到尾：跳过缺口、跳上台阶、等会动的板、翻过矮墙、走上坡道，碰到终点就通关
        [Theory]
        [InlineData(MatchRuleSet.UnitRifle)]
        [InlineData(MatchRuleSet.UnitSword)]
        public void TheTestLevelCanBeClearedFromStartToGoalWithStandardValues(int unit)
        {
            MatchRuleSet r; Log log; int p;
            var s = Start(out r, out log, out p, unit);
            var c = s.Terrain.Course;
            double took = RunRight(s, p, c.Goal.X + 5f, 120);
            Assert.True(took >= 0, "did not finish: stopped at x=" + s.E[p].M.Pos.X + " y=" + s.E[p].M.Y + " after " + s.InnerFails[0] + " falls");
            Assert.True(s.Ended); Assert.Equal(0, s.Winner);
            Assert.True(s.InnerClearedTick > 0);
            Assert.Equal(1, s.InnerCheckpoint[0]);                           // 两个检查点都碰到了
            Assert.Equal(0, s.InnerFails[0]);                                // 这个闯关者一次都没掉下去
            var done = log.Of(MatchEventType.InnerCleared);
            Assert.Single(done); Assert.Equal(p, done[0].A); Assert.Equal(0, done[0].B);
            Assert.Single(log.Of(MatchEventType.MatchEnd));
            Assert.InRange(took, 8.0, 60.0);
        }

        [Fact]
        public void TwoPlayersShareTheLevelAndEachKeepsTheirOwnCheckpoint()
        {
            MatchRuleSet r; Log log; int a;
            var s = Start(out r, out log, out a);
            int b = s.JoinPlayer(0, MatchRuleSet.UnitSword);
            Assert.True(b >= 0 && b != a);
            var c = s.Terrain.Course;
            // 甲走到第一个检查点；乙留在起点
            int hz = r.TickHz; float rad = r.Units[s.E[a].Unit].Radius;
            Assert.True(RunRight(s, a, c.Checkpoints[0].X, 30) >= 0);
            int qa = s.SlotOf[a], qb = s.SlotOf[b];
            Assert.Equal(0, s.InnerCheckpoint[qa]); Assert.Equal(-1, s.InnerCheckpoint[qb]);
            Assert.Equal(c.Start.X, s.E[b].M.Pos.X, 1);
            Assert.True(rad > 0f && hz > 0);
        }

        // ------------------------------------------------------------------ 机关（统一架构 A4 第二步；IW-020、IW-037；ARC-R65、R66）
        // 测试关里的四件：0 开关（缺口边上）→ 1 缺口里的板；2 压力板（踩过就一直通）→ 3 终点前的门

        const int SwitchK = 0, PlatformK = 1, PlateK = 2, DoorK = 3, KeyK = 4, LockK = 5, BarK = 6;

        static void Put(Simulation s, int e, float x, float y)
        {
            s.E[e].M.Pos = new Vec2(x, s.Terrain.Course.PlaneZ); s.E[e].M.Y = y; s.E[e].M.PeakY = y; s.E[e].M.Vel = new Vec2(0, 0); s.E[e].M.VelY = 0f; s.E[e].M.SafeLeft = 0;
        }

        void Idle(Simulation s, int p, double sec) { for (int t = 0; t < sec * s.Rules.TickHz; t++) Step(s, p, 0f, 0f, false); }

        void Attack(Simulation s, int p, float toward)
        {
            aim = toward;
            Send(s, p, InputCmd.From(new Vec2(0f, 0f), aim, InputCmd.Light)); s.Step();
        }

        float PlateX(Simulation s) { return s.Terrain.Movers[0].Group.Pose.Pos.X; }

        // ARC-R65（用户 2026-12-12 08:05 前后）：开关“用攻击打它”——近战砍到、子弹打到都算，每打一下切换一次
        [Theory]
        [InlineData(MatchRuleSet.UnitSword, -1.2f)]    // 单手剑：站在开关左边跟前
        [InlineData(MatchRuleSet.UnitRifle, 3.0f)]     // 步枪：从开关右边三米外回头打
        public void ASwitchTogglesEachTimeItIsStruckAndThePlatformItControlsRunsOnlyWhileItIsOn(int unit, float offset)
        {
            MatchRuleSet r; Log log; int p;
            var s = Start(out r, out log, out p, unit);
            var sw = s.Terrain.Mech[SwitchK]; float floor = s.Terrain.Course.Checkpoints[0].Y;
            float toward = offset < 0f ? 0f : 3.14159265f, away = offset < 0f ? 3.14159265f : 0f;
            Put(s, p, sw.Pos.X + offset, floor);
            // 没打开关：板停在对面不动
            float parked = PlateX(s);
            Idle(s, p, 3);
            Assert.Equal(0, s.MechState[SwitchK]); Assert.Equal(0, s.MechState[PlatformK]); Assert.Equal(parked, PlateX(s));
            Assert.True(parked > sw.Pos.X + 5f);
            // 背对着它打：不算
            Attack(s, p, away); Idle(s, p, 1.5);
            Assert.Equal(0, s.MechState[SwitchK]);
            Put(s, p, sw.Pos.X + offset, floor);   // 近战出手会往前突进一点：放回原位
            // 朝它打一下：通了，板开过来
            Attack(s, p, toward); Idle(s, p, 1.5);
            Assert.Equal(1, s.MechState[SwitchK]); Assert.Equal(1, s.MechState[PlatformK]);
            Assert.True(PlateX(s) < parked - 0.5f, "the platform did not start moving");
            var changed = log.Of(MatchEventType.MechChanged).FindAll(e => e.A == SwitchK || e.A == PlatformK);
            Assert.Equal(2, changed.Count); Assert.Equal(SwitchK, changed[0].A); Assert.Equal(1, changed[0].B); Assert.Equal(PlatformK, changed[1].A);
            // 再打一下：断了，板停在原地不动
            Put(s, p, sw.Pos.X + offset, floor);
            Attack(s, p, toward); Idle(s, p, 1.0);
            Assert.Equal(0, s.MechState[SwitchK]); Assert.Equal(0, s.MechState[PlatformK]);
            float stopped = PlateX(s);
            Idle(s, p, 3);
            Assert.Equal(stopped, PlateX(s));
            // 第三下：从停下的地方接着走（不是跳回起点）
            Put(s, p, sw.Pos.X + offset, floor);
            Attack(s, p, toward); Idle(s, p, 1.0);
            Assert.Equal(1, s.MechState[PlatformK]);
            Assert.InRange(Math.Abs(PlateX(s) - stopped), 0.05f, 1.0f);   // 一秒里最多走 0.8 米：是接着走的，不是跳到别处
        }

        // 压力板踩过一次就一直通（Latch）；它控制的门通了才开，开了之后走得过去
        [Fact]
        public void ALatchingPressurePlateOpensItsDoorForGood()
        {
            MatchRuleSet r; Log log; int p;
            var s = Start(out r, out log, out p);
            var t = s.Terrain; var plate = t.Mech[PlateK]; var door = t.DoorSolid(DoorK); float rad = r.Units[s.E[p].Unit].Radius;
            float doorX = (door.Min.X + door.Max.X) * 0.5f, deck = door.Min.Y;
            // 门关着：挡路
            Assert.Equal(0, t.DoorsOpen);
            Assert.True(t.Solids.BlocksBody(doorX, t.Course.PlaneZ, rad, deck + 0.05f, r.BodyHeight));
            Put(s, p, door.Min.X - rad - 0.3f, deck);
            for (int k = 0; k < 2 * r.TickHz; k++) Step(s, p, 1f, 0f, k % 15 == 0);       // 顶着门走、跳：过不去
            Assert.True(s.E[p].M.Pos.X < door.Min.X); Assert.False(s.Ended);
            // 站到压力板旁边（不在板上）：不通；踩上去：通，门开
            Put(s, p, plate.Pos.X - plate.Radius - 0.5f, plate.Pos.Y); Idle(s, p, 0.5);
            Assert.Equal(0, s.MechState[PlateK]);
            Put(s, p, plate.Pos.X, plate.Pos.Y); Idle(s, p, 0.2);
            Assert.Equal(1, s.MechState[PlateK]); Assert.Equal(1, s.MechState[DoorK]);
            Assert.Equal(1 << DoorK, t.DoorsOpen);
            Assert.False(t.Solids.BlocksBody(doorX, t.Course.PlaneZ, rad, deck + 0.05f, r.BodyHeight));
            // 在板的正上方跳起来（脚离开板面）也还通着；走开也还通着
            Put(s, p, plate.Pos.X - 3f, plate.Pos.Y); Idle(s, p, 3);
            Assert.Equal(1, s.MechState[PlateK]); Assert.Equal(1, s.MechState[DoorK]);
            // 现在走得过门，碰到终点
            Put(s, p, door.Min.X - rad - 0.3f, deck);
            for (int k = 0; k < 4 * r.TickHz && !s.Ended; k++) Step(s, p, 1f, 0f, false);
            Assert.True(s.Ended); Assert.Equal(0, s.Winner);
        }

        // ARC-R66（用户）：门要关上时门框里有人——“等人走开再关”。这里把测试关的压力板改成“踩着才通”的那一种来试
        [Fact]
        public void ADoorHeldByAPressurePlateClosesWhenThePlateIsLeftButWaitsForAnyoneStandingInIt()
        {
            MatchRuleSet r; Log log; int a;
            var s = Start(out r, out log, out a);
            int b = s.JoinPlayer(0, MatchRuleSet.UnitSword);
            var t = s.Terrain; var plate = t.Mech[PlateK]; var door = t.DoorSolid(DoorK);
            plate.Latch = false;
            float doorX = (door.Min.X + door.Max.X) * 0.5f, deck = door.Min.Y;
            Put(s, b, door.Min.X - 2.5f, deck);
            // 甲踩着板：门开；甲走下来：门关
            Put(s, a, plate.Pos.X, plate.Pos.Y); Idle(s, a, 0.3);
            Assert.Equal(1, s.MechState[DoorK]);
            Put(s, a, plate.Pos.X - 3f, plate.Pos.Y); Idle(s, a, 0.3);
            Assert.Equal(0, s.MechState[PlateK]); Assert.Equal(0, s.MechState[DoorK]); Assert.Equal(0, t.DoorsOpen);
            // 甲再踩上去，乙站进门框；甲走下来：门等着不关，乙没有被夹、也没有被挤走
            Put(s, a, plate.Pos.X, plate.Pos.Y); Idle(s, a, 0.3);
            Put(s, b, doorX, deck);
            Put(s, a, plate.Pos.X - 3f, plate.Pos.Y); Idle(s, a, 2);
            Assert.Equal(0, s.MechState[PlateK]); Assert.Equal(1, s.MechState[DoorK]);
            Assert.Equal(doorX, s.E[b].M.Pos.X, 2); Assert.True(s.E[b].Alive);
            // 乙走出门框：门这才关上
            Put(s, b, door.Min.X - 2.5f, deck); Idle(s, a, 0.3);
            Assert.Equal(0, s.MechState[DoorK]); Assert.Equal(0, t.DoorsOpen);
        }

        // 被控制的东西读几件触发器：任何一件通了就算，或者全部通了才算；还可以反过来（IW-037 的“事件连接”，第一批只有这一层）
        [Fact]
        public void AControlledPartCanNeedAnyOrAllOfItsTriggersAndCanBeInverted()
        {
            MatchRuleSet r; Log log; int p;
            var s = Start(out r, out log, out p);
            var t = s.Terrain; var door = t.Mech[DoorK]; var plate = t.Mech[PlateK];
            plate.Latch = false;
            float away = plate.Pos.X - 3f;
            Action<bool> stand = on => { Put(s, p, on ? plate.Pos.X : away, plate.Pos.Y); Idle(s, p, 0.2); };
            // 全部通了才算：压力板与开关
            door.Inputs = new[] { SwitchK, PlateK }; door.All = true;
            stand(true); Assert.Equal(0, s.MechState[DoorK]);
            s.E[p].M.Facing = 0f;
            // 直接到开关跟前打一下
            var sw = t.Mech[SwitchK];
            Put(s, p, sw.Pos.X - 1f, t.Course.Checkpoints[0].Y); Attack(s, p, 0f); Idle(s, p, 0.3);
            Assert.Equal(1, s.MechState[SwitchK]); Assert.Equal(0, s.MechState[DoorK]);     // 只有开关通：不够
            stand(true); Assert.Equal(1, s.MechState[DoorK]);                               // 两件都通：开
            stand(false); Assert.Equal(0, s.MechState[DoorK]);
            // 任何一件通了就算
            door.All = false; Idle(s, p, 0.1);
            Assert.Equal(1, s.MechState[DoorK]);                                            // 开关还通着
            // 反过来：通了反而关
            door.Invert = true; Idle(s, p, 0.1);
            Assert.Equal(0, s.MechState[DoorK]);
        }

        // 机关的状态随快照到客户端：门开没开、板走到哪，客户端自己的地形跟着改，预测用的是同一份（IWA-06）
        [Fact]
        public void TheClientLearnsDoorAndPlatformStateAndPredictsRidingTheControlledPlatform()
        {
            var rules = MatchRuleSet.Create("inner-side-test", new MatchParams { Seed = 3, DynamicJoin = true, LagCompMaxMs = 350f });
            var host = new StarStaker.Sim.Net.ArenaHost(rules, 0);
            var pipe = new NetPipe(); var buf = new byte[2048];
            int id = host.Connect(pipe);
            var core = pipe.Core;
            host.Receive(id, buf, core.WriteHello(buf, 0, StarStaker.Sim.Net.Proto.TierNone, "p"), 0);
            double now = 0;
            Action<int, Vec2, byte> run = (ticks, move, buttons) =>
            {
                for (int k = 0; k < ticks; k++)
                {
                    now += 1000.0 / rules.TickHz; pipe.Now = now;
                    int n = core.Tick(now, move, 0f, buttons, buf);
                    if (n > 0) host.Receive(id, buf, n, now);
                    host.Tick(now);
                }
            };
            run(5, new Vec2(0f, 0f), 0);
            if (core.Entity < 0) host.Receive(id, buf, core.WriteJoin(buf, StarStaker.Sim.Net.Proto.SideAuto), now);
            run(30, new Vec2(0f, 0f), 0);
            Assert.True(core.Entity >= 0);
            var sim = host.Sim; int e = core.Entity; var ht = sim.Terrain; var ct = core.Terrain;
            Assert.Equal(7, ct.Mech.Length); Assert.Equal(new byte[] { 0, 0, 0, 0, 0, 0, 1 }, core.MechState);   // 只有那根一直开着的杆是 1
            // 服务器上把人放到开关跟前，客户端按一下攻击：两边的开关都通了，板在两边走的是同一条轨迹
            var sw = ht.Mech[SwitchK];
            Put(sim, e, sw.Pos.X - 1f, ht.Course.Checkpoints[0].Y);
            run(20, new Vec2(0f, 0f), 0);
            run(1, new Vec2(0f, 0f), InputCmd.Light);
            run(45, new Vec2(0f, 0f), 0);
            Assert.Equal(1, sim.MechState[SwitchK]); Assert.Equal(1, core.MechState[SwitchK]); Assert.Equal(1, core.MechState[PlatformK]);
            Assert.Equal(1, ct.Drive[0].Rate);
            Assert.Equal(ht.MoverPhase(0, sim.Tick), ct.MoverPhase(0, sim.Tick));
            Assert.Equal(ht.MoverPhase(0, sim.Tick + 40), ct.MoverPhase(0, sim.Tick + 40));
            // 把人放到走着的板上：站 4 秒、再来回走，客户端不被校正
            var plate = ht.Movers[0].Group;
            Put(sim, e, plate.Pose.Pos.X, plate.Pose.Pos.Y);
            run(30, new Vec2(0f, 0f), 0);
            Assert.True(sim.E[e].Alive, "the player put on the platform died");
            Assert.Equal(plate.Pose.Pos.X, sim.E[e].M.Pos.X, 1);
            int corrections = core.M.Corrections; float x0 = sim.E[e].M.Pos.X, farthest = 0f;
            for (int k = 0; k < 12; k++) { run(10, new Vec2(0f, 0f), 0); farthest = Math.Max(farthest, Math.Abs(sim.E[e].M.Pos.X - x0)); }
            for (int k = 0; k < 4; k++) run(8, new Vec2((k & 1) == 0 ? 0.5f : -0.5f, 0f), 0);
            Assert.True(farthest > 0.5f, "the platform did not carry the player");
            Assert.Equal(corrections, core.M.Corrections);
            // 服务器上把人放到压力板上：门开了，客户端的地形里那扇门也不挡了
            var pl = ht.Mech[PlateK]; var door = ht.DoorSolid(DoorK);
            Assert.True(ct.Solids.BlocksBody((door.Min.X + door.Max.X) * 0.5f, ht.Course.PlaneZ, 0.4f, door.Min.Y + 0.05f, rules.BodyHeight));
            Put(sim, e, pl.Pos.X, pl.Pos.Y);
            run(30, new Vec2(0f, 0f), 0);
            Assert.Equal(1, core.MechState[DoorK]); Assert.Equal(ht.DoorsOpen, ct.DoorsOpen);
            Assert.False(ct.Solids.BlocksBody((door.Min.X + door.Max.X) * 0.5f, ht.Course.PlaneZ, 0.4f, door.Min.Y + 0.05f, rules.BodyHeight));
        }

        // ------------------------------------------------------------------ 机关第二批（ARC-R68、R69；激光打开关；自己回位的升降机）

        void Kill(Simulation s, int p) { s.Damage(-1, -1, 0, p, s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 1e6f, 0, 0, -1); }

        // ARC-R68（用户 2026-12-12 08:30 前后）：碰到就捡起、带着走，带到对应的门前门就开；
        // “带着钥匙的人死了钥匙就掉在原地，如果一定时间内（20秒）没人再次捡到钥匙，就回到原来的地方”
        [Fact]
        public void AKeyIsCarriedToItsDoorDropsWhereItsCarrierFallsAndGoesHomeAfterTwentySeconds()
        {
            MatchRuleSet r; Log log; int p;
            var s = Start(out r, out log, out p);
            var t = s.Terrain; var key = t.Mech[KeyK]; var door = t.DoorSolid(LockK); float floor = door.Min.Y, rad = r.Units[s.E[p].Unit].Radius;
            Assert.Equal(20f, r.Inner.KeyReturnSec);
            // 没有钥匙：走到门跟前门也不开，过不去
            Put(s, p, door.Min.X - 1f, floor);
            for (int k = 0; k < 2 * r.TickHz; k++) Step(s, p, 1f, 0f, k % 15 == 0);
            Assert.Equal(0, s.MechState[LockK]); Assert.True(s.E[p].M.Pos.X < door.Min.X);
            // 碰到钥匙：带上了，钥匙跟着人走
            Put(s, p, key.Pos.X, t.Course.Checkpoints[0].Y); Idle(s, p, 0.2);
            Assert.Equal(KeyState.Carried, s.MechState[KeyK]); Assert.Equal(p, s.KeyCarrier[KeyK]);
            Put(s, p, door.Min.X - 6f, floor + 0f); Put(s, p, 38.6f, floor); Idle(s, p, 0.2);
            Assert.Equal(38.6f, s.KeyAt[KeyK].X, 1);
            // 带着钥匙的人在这里被打倒：钥匙掉在他倒下的地方，不跟着他回检查点
            Kill(s, p); Idle(s, p, 0.1);
            Assert.Equal(KeyState.Dropped, s.MechState[KeyK]); Assert.Equal(-1, s.KeyCarrier[KeyK]); Assert.Equal(38.6f, s.KeyAt[KeyK].X, 1);
            Idle(s, p, 2);                                   // 他回到了检查点
            Assert.True(s.E[p].Alive); Assert.Equal(t.Course.Checkpoints[0].X, s.E[p].M.Pos.X, 1);
            Assert.Equal(KeyState.Dropped, s.MechState[KeyK]);
            // 19 秒时还在地上；过了 20 秒没人捡：回到原来的地方
            Idle(s, p, 16.5);
            Assert.Equal(KeyState.Dropped, s.MechState[KeyK]);
            Idle(s, p, 1.5);
            Assert.Equal(KeyState.Home, s.MechState[KeyK]); Assert.Equal(key.Pos.X, s.KeyAt[KeyK].X);
            // 再捡一次，再被打倒；这次 20 秒之内走回去捡起来
            Put(s, p, key.Pos.X, t.Course.Checkpoints[0].Y); Idle(s, p, 0.2);
            Put(s, p, 38.6f, floor); Idle(s, p, 0.2);
            Kill(s, p); Idle(s, p, 3);
            Assert.Equal(KeyState.Dropped, s.MechState[KeyK]);
            Put(s, p, 38.6f, floor); Idle(s, p, 0.2);
            Assert.Equal(KeyState.Carried, s.MechState[KeyK]);
            // 带到门跟前：门开，钥匙用掉；之后人走开、被打倒，门都还开着
            Put(s, p, door.Min.X - 1f, floor); Idle(s, p, 0.2);
            Assert.Equal(KeyState.Used, s.MechState[KeyK]); Assert.Equal(1, s.MechState[LockK]);
            Assert.False(t.Solids.BlocksBody((door.Min.X + door.Max.X) * 0.5f, t.Course.PlaneZ, rad, floor + 0.05f, r.BodyHeight));
            Kill(s, p); Idle(s, p, 25);
            Assert.Equal(KeyState.Used, s.MechState[KeyK]); Assert.Equal(1, s.MechState[LockK]);
        }

        // ARC-R69（用户）：周期障碍“扣护盾，护盾扣光才算失败”
        [Fact]
        public void APeriodicHazardTakesShieldEachTimeItTouchesYouAndOnlyAnEmptyShieldIsAFailure()
        {
            MatchRuleSet r; Log log; int p;
            var s = Start(out r, out log, out p);
            var bar = s.Terrain.Mech[BarK]; float full = r.Units[s.E[p].Unit].MaxShield, floor = bar.Track.A.Y - bar.Half.Y;
            Assert.Equal(300f, full); Assert.Equal(60f, bar.Damage);
            // 站在杆扫过的那一段的正中：它一个来回（3 秒）碰到人两次，每次扣 60；它不挡路，人没有被推走
            float mid = (bar.Track.A.X + bar.Track.B.X) * 0.5f;
            Put(s, p, mid, floor);
            float least = full; int hits = 0;
            for (int t = 0; t < 3 * r.TickHz; t++) { Step(s, p, 0f, 0f, false); if (s.E[p].Shield < least - 1f) { hits++; Assert.InRange(least - s.E[p].Shield, 50f, 60.5f); least = s.E[p].Shield; } }   // 每次 60，减去两次之间护盾自己回的一点
            Assert.Equal(2, hits); Assert.Equal(mid, s.E[p].M.Pos.X, 1); Assert.Equal(0, s.InnerFails[0]);
            // 一直站着：扣到第五下护盾空了，这才算一次失败，回到检查点（这里是起点）
            for (int t = 0; t < 12 * r.TickHz && s.InnerFails[0] == 0; t++) { Step(s, p, 0f, 0f, false); s.E[p].Shield = Math.Min(s.E[p].Shield, least); least = s.E[p].Shield; }
            Assert.Equal(1, s.InnerFails[0]);
            Idle(s, p, 1.2);
            Assert.True(s.E[p].Alive); Assert.Equal(s.Terrain.Course.Start.X, s.E[p].M.Pos.X, 1); Assert.Equal(full, s.E[p].Shield);
            // 站在它扫不到的地方：不扣
            Put(s, p, bar.Track.B.X + 1.2f, floor); Idle(s, p, 4);
            Assert.Equal(full, s.E[p].Shield);
        }

        // 激光这类出手即到的武器也拨得动开关（ARC-R65 的补充：第一批只接了近战与子弹）
        [Fact]
        public void ABeamWeaponStrikesASwitchToo()
        {
            MatchRuleSet r; Log log; int p;
            var s = Start(out r, out log, out p, MatchRuleSet.UnitLaser);
            var sw = s.Terrain.Mech[SwitchK];
            Put(s, p, sw.Pos.X + 3f, s.Terrain.Course.Checkpoints[0].Y);
            aim = 0f;                                              // 先背对着照：不算
            for (int t = 0; t < 10; t++) { Send(s, p, InputCmd.From(new Vec2(0f, 0f), aim, InputCmd.Light)); s.Step(); }
            Assert.Equal(0, s.MechState[SwitchK]);
            aim = 3.14159265f;                                     // 转过来照它一小会儿（比“同一下只算一次”的 0.4 秒短）：切换一次
            for (int t = 0; t < 8; t++) { Send(s, p, InputCmd.From(new Vec2(0f, 0f), aim, InputCmd.Light)); s.Step(); }
            Idle(s, p, 0.1);
            Assert.Equal(1, s.MechState[SwitchK]);
        }

        // 自己回位的升降机（MechPart.Return）：通了升到另一头停住，断了自己降回来；半路上换了通断，从所在的地方掉头
        [Fact]
        public void AGoAndReturnLiftTravelsWhileItsPlateIsHeldStopsAtTheFarEndAndComesBackWhenReleased()
        {
            var r = MatchRuleSet.Create("inner-side-test", new MatchParams { Seed = 1, DynamicJoin = true });
            r.SolidLevel = "lift-test";
            var s = new Simulation(r);
            int p = s.JoinPlayer(0, MatchRuleSet.UnitRifle);
            var t = s.Terrain; var plate = t.Mech[0]; var track = t.Movers[0].Track;
            Func<float> liftY = () => t.Movers[0].Group.Pose.Pos.Y;
            // 没人踩：停在底下不动
            Put(s, p, plate.Pos.X - 3f, plate.Pos.Y); Idle(s, p, 2);
            Assert.Equal(track.A.Y, liftY());
            // 踩着：升到顶（半个周期，3 秒），然后停在顶上，不往回走
            Put(s, p, plate.Pos.X, plate.Pos.Y); Idle(s, p, 1.5);
            Assert.InRange(liftY(), track.A.Y + 1.2f, track.A.Y + 1.8f);
            Idle(s, p, 2);
            Assert.Equal(track.B.Y, liftY(), 3);
            Idle(s, p, 5);
            Assert.Equal(track.B.Y, liftY(), 3);
            // 走开：自己降回来；降到一半再踩上去，从那里掉头往上
            Put(s, p, plate.Pos.X - 3f, plate.Pos.Y); Idle(s, p, 1.5);
            float half = liftY();
            Assert.InRange(half, track.A.Y + 1.2f, track.A.Y + 1.8f);
            Put(s, p, plate.Pos.X, plate.Pos.Y); Idle(s, p, 0.5);
            Assert.InRange(liftY(), half + 0.3f, half + 0.7f);
            // 再走开：降到底，停在底下
            Put(s, p, plate.Pos.X - 3f, plate.Pos.Y); Idle(s, p, 6);
            Assert.Equal(track.A.Y, liftY(), 3);
        }

        // ------------------------------------------------------------------ 关卡是数据：关卡蓝图（ARC-R18、ARC-R71；IW-028、029；IWA-08）

        static Simulation Play(LevelBlueprint bp, out MatchRuleSet r, out int p, int unit = MatchRuleSet.UnitRifle)
        {
            r = MatchRuleSet.Create("inner-side-test", new MatchParams { Seed = 1, DynamicJoin = true });
            r.SolidLevel = SolidLevels.Register(bp); r.ArenaSize = bp.Size;
            var s = new Simulation(r);
            p = s.JoinPlayer(0, unit);
            return s;
        }

        static BlueprintPart Box(float x0, float x1, float y0, float y1)
        {
            return new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = new Vec3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, 32f), Half = new Vec3((x1 - x0) * 0.5f, (y1 - y0) * 0.5f, 1.5f) };
        }

        /// <summary>一段平地，上面按需要立几扇门（每扇是一块方块体）：试机关用。</summary>
        static LevelBlueprint Flat(MechPart[] mech, params float[] doorsAt)
        {
            var solids = new List<BlueprintPart> { Box(4f, 60f, 0f, 2f) };
            foreach (float x in doorsAt) solids.Add(Box(x, x + 0.6f, 2f, 5.5f));
            return new LevelBlueprint { Name = "flat", Side = true, PlaneZ = 32f, FailBelowY = 0.5f, Start = new Vec3(6f, 2f, 32f), Goal = new Vec3(58f, 2f, 32f), Solids = solids.ToArray(), Mech = mech };
        }

        // BLD-07、IW-029：蓝图保存形状与全部配置。存成文本、读回来逐字相同；从文本读回来的关卡定型出来与原来的是同一个
        [Fact]
        public void ALevelBlueprintSurvivesBeingWrittenAsTextAndReadBack()
        {
            var bp = Levels.SideTest();
            Assert.Empty(bp.Validate());
            string text = bp.ToText();
            var back = LevelBlueprint.Parse(text);
            Assert.Equal(text, back.ToText()); Assert.Equal(bp.Hash(), back.Hash());
            Assert.Empty(back.Validate());
            var a = bp.Build(30); var b = back.Build(30);
            Assert.Equal(a.Statics.Items.Length, b.Statics.Items.Length); Assert.Equal(a.Mech.Length, b.Mech.Length); Assert.Equal(a.Movers[0].Track.PeriodTicks, b.Movers[0].Track.PeriodTicks);
            for (int i = 0; i < a.Statics.Items.Length; i++) { Assert.Equal(a.Statics.Items[i].Min.X, b.Statics.Items[i].Min.X); Assert.Equal(a.Statics.Items[i].Max.Y, b.Statics.Items[i].Max.Y); Assert.Equal(a.Statics.Items[i].AxisX.Y, b.Statics.Items[i].AxisX.Y); }
            Assert.Equal(a.Mech[6].Track.PeriodTicks, b.Mech[6].Track.PeriodTicks); Assert.Equal(3 * 30, b.Mech[6].Track.PeriodTicks);
            // 改一个数，指纹就变
            back.Goal = new Vec3(back.Goal.X - 1f, back.Goal.Y, back.Goal.Z);
            Assert.NotEqual(bp.Hash(), back.Hash());
            // 读不懂的文本说明是哪一行
            Assert.Throws<FormatException>(() => LevelBlueprint.Parse("solid 0,0,0 1,1,1 0 0 0\n"));
            Assert.Contains("line 2", Assert.Throws<FormatException>(() => LevelBlueprint.Parse("level x 1 side 32 0.5 64\nmech lever radius=1\n")).Message);
        }

        // 玩家自己搭的关卡可以很复杂，也可以搭错：每一处不合规矩的地方给一句话，一处都没有才能定型、登记（ARC-R71）
        [Fact]
        public void AnInvalidLevelBlueprintSaysWhatIsWrongAndCannotBeBuilt()
        {
            Func<Action<LevelBlueprint>, string> wrong = change => { var bp = Levels.SideTest(); change(bp); return string.Join(" | ", bp.Validate().ToArray()); };
            Assert.Contains("names solid 99", wrong(bp => bp.Mech[3].Solid = 99));
            Assert.Contains("both the door for solid 8", wrong(bp => bp.Mech[5].Solid = 8));
            Assert.Contains("does not come before it", wrong(bp => bp.Mech[1].Inputs = new[] { 2 }));                 // 读排在后面的：连成环的也是这一条
            Assert.Contains("gives no on/off", wrong(bp => bp.Mech[5].Inputs = new[] { 3 }));                         // 门读门
            Assert.Contains("senses the world and cannot read", wrong(bp => bp.Mech[2].Inputs = new[] { 0 }));
            Assert.Contains("reads no other part", wrong(bp => bp.Mech[3].Inputs = new int[0]));
            Assert.Contains("the start does not stand on top of a solid", wrong(bp => bp.Start = new Vec3(13f, 2f, 32f)));   // 在缺口上方
            Assert.Contains("checkpoint 0 is not on the side-scroller's plane", wrong(bp => bp.Checkpoints[0] = new Vec3(27.5f, 4f, 33f)));
            Assert.Contains("the goal is below the fail line", wrong(bp => bp.Goal = new Vec3(57f, 0.2f, 32f)));
            Assert.Contains("solid 0 has no size", wrong(bp => bp.Solids[0].Half = new Vec3(0f, 1f, 1f)));
            Assert.Contains("needs a hold time", wrong(bp => { bp.Mech[6] = new MechPart { Kind = MechKind.Timer, Inputs = new[] { 0 } }; }));
            Assert.Contains("at most 30", wrong(bp => { var many = new List<MechPart>(bp.Mech); while (many.Count < 31) many.Add(new MechPart { Kind = MechKind.Sensor, Pos = new Vec3(6f, 3f, 32f), Radius = 1f }); bp.Mech = many.ToArray(); }));
            var bad = Levels.SideTest(); bad.Mech[3].Solid = 99;
            Assert.Throws<InvalidOperationException>(() => bad.Build(30));
            Assert.Throws<ArgumentException>(() => SolidLevels.Register(bad));
        }

        // ARC-R71（用户 2026-12-12 08:58）：“必须让玩家搭建完以后自己通关一遍才能保存为蓝图进行使用或分享”；IWA-08：通关验证存成一份输入录像，重放确认
        [Fact]
        public void ARecordingOfTheAuthorClearingTheLevelProvesItAndNothingElseDoes()
        {
            var bp = LevelBlueprint.Parse(Levels.SideTest().ToText());      // 从文本读回来的那一份
            MatchRuleSet r; int p;
            var s = Play(bp, out r, out p, MatchRuleSet.UnitSword);
            record = new List<InputCmd>();
            Assert.True(RunRight(s, p, bp.Goal.X + 5f, 120) >= 0 && s.Ended);
            var proof = new LevelProof { LevelHash = bp.Hash(), Unit = MatchRuleSet.UnitSword, TickHz = r.TickHz, Inputs = record.ToArray() };
            record = null;
            string why;
            Assert.True(bp.VerifyClear(proof, out why), why);
            Assert.True(bp.VerifyClear(proof, out why), why);                // 重放几遍都一样
            // 录像没走到终点（少了最后两秒）：不算
            var cut = new LevelProof { LevelHash = proof.LevelHash, Unit = proof.Unit, TickHz = proof.TickHz, Inputs = new InputCmd[proof.Inputs.Length - 2 * r.TickHz] };
            Array.Copy(proof.Inputs, cut.Inputs, cut.Inputs.Length);
            Assert.False(bp.VerifyClear(cut, out why)); Assert.Contains("without reaching the goal", why);
            // 通关之后又改了关卡：原来的录像不算（哪怕只是把终点挪近）
            var edited = LevelBlueprint.Parse(bp.ToText()); edited.Goal = new Vec3(edited.Goal.X - 0.5f, edited.Goal.Y, edited.Goal.Z);
            Assert.False(edited.VerifyClear(proof, out why)); Assert.Contains("different version", why);
            // 冒充是在改过的那一份上录的：重放一遍，走得到就算、走不到就不算——这里把锁着的门的钥匙挪到够不着的高处，走不到
            var locked = LevelBlueprint.Parse(bp.ToText()); locked.Mech[4].Pos = new Vec3(28.8f, 12f, 32f);
            var forged = new LevelProof { LevelHash = locked.Hash(), Unit = proof.Unit, TickHz = proof.TickHz, Inputs = proof.Inputs };
            Assert.False(locked.VerifyClear(forged, out why)); Assert.Contains("without reaching the goal", why);
            // 不是玩家能用的单位、帧率不对、没有录像、关卡本身不合规矩
            Assert.False(bp.VerifyClear(new LevelProof { LevelHash = bp.Hash(), Unit = MatchRuleSet.UnitMonster, TickHz = r.TickHz, Inputs = proof.Inputs }, out why));
            Assert.False(bp.VerifyClear(new LevelProof { LevelHash = bp.Hash(), Unit = proof.Unit, TickHz = 60, Inputs = proof.Inputs }, out why));
            Assert.False(bp.VerifyClear(null, out why));
            var broken = LevelBlueprint.Parse(bp.ToText()); broken.Mech[3].Solid = 99;
            Assert.False(broken.VerifyClear(proof, out why)); Assert.Contains("not valid", why);
        }

        // 机关第三批：感应器、线路（能源传导）、定时器。连接可以一件接一件：感应器 → 线路（反过来）→ 门；感应器 → 延时 → 门；自己循环的定时器 → 门
        [Fact]
        public void SensorsRelaysAndTimersChainInOneTickWithoutLoops()
        {
            var mech = new[]
            {
                new MechPart { Kind = MechKind.Sensor, Pos = new Vec3(10f, 3.5f, 32f), Radius = 2f },             // 0：10 米处的感应器，范围伸到空中
                new MechPart { Kind = MechKind.Relay, Inputs = new[] { 0 }, Invert = true },                       // 1：线路，反过来：没人的时候通
                new MechPart { Kind = MechKind.Door, Solid = 1, Inputs = new[] { 1 } },                            // 2：没人靠近感应器时开着的门
                new MechPart { Kind = MechKind.Timer, Inputs = new[] { 0 }, HoldSec = 2f },                        // 3：延时 2 秒
                new MechPart { Kind = MechKind.Door, Solid = 2, Inputs = new[] { 3 } },                            // 4：感应到之后开、人走了再开 2 秒
                new MechPart { Kind = MechKind.Timer, OnSec = 1f, OffSec = 1f },                                   // 5：自己循环，通 1 秒断 1 秒
                new MechPart { Kind = MechKind.Relay, Inputs = new[] { 5, 0 }, All = true },                       // 6：循环通着、并且有人
                new MechPart { Kind = MechKind.Door, Solid = 3, Inputs = new[] { 6 } },                            // 7
            };
            var bp = Flat(mech, 20f, 30f, 40f);
            Assert.Empty(bp.Validate());
            MatchRuleSet r; int p;
            var s = Play(bp, out r, out p);
            var log = new Log(); s.Events = log;
            Put(s, p, 15f, 2f); Idle(s, p, 0.5);
            Assert.Equal(new byte[] { 0, 1, 1 }, new[] { s.MechState[0], s.MechState[1], s.MechState[2] });   // 没人：线路通、门开
            Assert.Equal(0, s.MechState[4]);
            // 走进感应器的范围：同一个 tick 里线路断、那扇门关（门框里没人），延时的那扇开
            log.All.Clear();
            Put(s, p, 10f, 2f); Step(s, p, 0f, 0f, false);
            Assert.Equal(new byte[] { 1, 0, 0, 1, 1 }, new[] { s.MechState[0], s.MechState[1], s.MechState[2], s.MechState[3], s.MechState[4] });
            var chain = log.Of(MatchEventType.MechChanged).FindAll(e => e.A <= 4);
            Assert.Equal(5, chain.Count); foreach (var e in chain) Assert.Equal(chain[0].Tick, e.Tick);
            // 在范围里跳起来（脚离地）：感应器仍然通（它不用踩着）
            for (int t = 0; t < 12; t++) { Step(s, p, 0f, 0f, t == 0); Assert.Equal(1, s.MechState[0]); }
            // 走开：线路立刻通；延时的那扇门再开 2 秒才关
            Put(s, p, 15f, 2f); Step(s, p, 0f, 0f, false);
            Assert.Equal(0, s.MechState[0]); Assert.Equal(1, s.MechState[1]); Assert.Equal(1, s.MechState[4]);
            Idle(s, p, 1.8); Assert.Equal(1, s.MechState[4]);
            Idle(s, p, 0.4); Assert.Equal(0, s.MechState[4]);
            // 自己循环的定时器：每 2 秒里通 1 秒；“全部通了才算”的线路只在循环通着、并且有人的时候通
            int onTicks = 0;
            for (int t = 0; t < 4 * r.TickHz; t++) { Step(s, p, 0f, 0f, false); onTicks += s.MechState[5]; Assert.Equal(0, s.MechState[6]); }
            Assert.Equal(2 * r.TickHz, onTicks);
            Put(s, p, 10f, 2f);
            int both = 0;
            for (int t = 0; t < 4 * r.TickHz; t++) { Step(s, p, 0f, 0f, false); both += s.MechState[7]; Assert.Equal(s.MechState[5], s.MechState[6]); }
            Assert.InRange(both, 2 * r.TickHz - 2, 2 * r.TickHz + 2);
        }

        // ARC-R70（用户 2026-12-12 08:58）：“钥匙归位本来就是为了避免玩家无法再次取得钥匙，如果掉到够不着的地方能够立即被识别出来，就设定5秒归位”
        [Fact]
        public void AKeyDroppedWhereNobodyCanReachItGoesHomeAfterFiveSeconds()
        {
            MatchRuleSet r; Log log; int p;
            var s = Start(out r, out log, out p);
            var key = s.Terrain.Mech[KeyK];
            Assert.Equal(5f, r.Inner.KeyLostReturnSec); Assert.Equal(20f, r.Inner.KeyReturnSec);
            // 捡起钥匙，走进大缺口掉下去
            Put(s, p, key.Pos.X, s.Terrain.Course.Checkpoints[0].Y); Idle(s, p, 0.2);
            Assert.Equal(KeyState.Carried, s.MechState[KeyK]);
            for (int t = 0; t < 10 * r.TickHz && s.InnerFails[0] == 0; t++) Step(s, p, 1f, 0f, false);
            Assert.Equal(1, s.InnerFails[0]);
            Idle(s, p, 0.1);
            Assert.Equal(KeyState.Dropped, s.MechState[KeyK]);
            Assert.True(s.KeyAt[KeyK].X > 30f && s.KeyAt[KeyK].Y < 3f);   // 在缺口里、比两边的地板低
            // 4.5 秒时还在缺口里，过了 5 秒就回到原处；回去之后照常能捡
            Idle(s, p, 4.4);
            Assert.Equal(KeyState.Dropped, s.MechState[KeyK]);
            Idle(s, p, 0.8);
            Assert.Equal(KeyState.Home, s.MechState[KeyK]); Assert.Equal(key.Pos.X, s.KeyAt[KeyK].X);
            Put(s, p, key.Pos.X, s.Terrain.Course.Checkpoints[0].Y); Idle(s, p, 0.2);
            Assert.Equal(KeyState.Carried, s.MechState[KeyK]);
            // 掉在站得上去的地板上的，仍然是 20 秒（上面那条测试查的）：这里只确认它被认作“够得着”
            Put(s, p, 38.6f, s.Terrain.Course.Checkpoints[1].Y); Idle(s, p, 0.2);
            Kill(s, p); Idle(s, p, 6);
            Assert.Equal(KeyState.Dropped, s.MechState[KeyK]);
        }

        sealed class NetPipe : StarStaker.Sim.Net.IOutbox
        {
            public readonly StarStaker.Sim.Net.ClientCore Core = new StarStaker.Sim.Net.ClientCore();
            public double Now;
            public void Send(byte[] data, int len) { Core.OnMessage(data, len, Now); }
        }
    }
}
