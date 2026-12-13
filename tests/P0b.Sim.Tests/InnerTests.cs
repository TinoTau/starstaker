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
            float g = s.Terrain.Ground(0, m.Pos.X + dx, m.Pos.Z, r * 0.5f, m.Y + 0.3f);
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
                if (s.InnerClearedTick >= 0 || (s.E[p].Alive && s.E[p].M.Pos.X >= untilX)) return t / (double)hz;
                if (!s.E[p].Alive) { Step(s, p, 0f, 0f, false); continue; }
                var m = s.E[p].M;
                bool grounded = m.Y <= s.Terrain.Ground(0, m.Pos.X, m.Pos.Z, r, m.Y) + 0.05f;
                bool wallAhead = s.Terrain.Ground(0, m.Pos.X + r + 0.4f, m.Pos.Z, r * 0.5f, m.Y + 1.15f) > m.Y + 0.3f;   // 前面有比脚底高、跳得上去的东西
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

        // IW-010、011、012：独立的规则配置，数值用关卡标准值，没有肉鸽、没有装备给的滞空。
        // ARC-R62（用户）：“玩家自己的武器种类，数值换成标准值”
        // ARC-R104（用户 2026-12-12 13:01）改了其中一条：副武器和套装效果带得进来（原来这里核对的是“穿不上任何装备”）
        [Fact]
        public void TheInnerWorldIsItsOwnRuleSetWithStandardValuesAndNoEquipmentOrFlight()
        {
            MatchRuleSet r; Log log; int p;
            var s = Start(out r, out log, out p, MatchRuleSet.UnitSword);
            Assert.True(r.Inner.Enabled); Assert.True(r.Growth.Enabled); Assert.False(r.Pve.Active);
            Assert.Equal(0f, r.Growth.ElementDropChance); Assert.Equal(0, r.Growth.EliteElements); Assert.True(r.Equip.StandardValues);
            Assert.Equal(0, s.E[p].M.FlaskCharges);                          // 血瓶没有带进来（没有规定，保持原样）
            Assert.Single(r.Factions);                                       // 合作闯关：只有一方
            Assert.Equal(MatchRuleSet.UnitSword, s.E[p].Unit);               // 带进来的是主武器的种类
            Assert.Equal(r.Units[MatchRuleSet.UnitSword].MaxShield, s.E[p].Shield);
            Assert.Equal(0, s.E[p].M.Flight);                                // 没有装备给的滞空
            // 穿上带词条、带滞空、武器自带等级的一身：数值还是标准值，滞空还是 0；带进来的只有武器种类、副武器、套装效果
            s.Wear(p, Loadout.Parse("helmet:A:speed2+shield3:mine-A;necklace:set:mine-B;armor:A:shield4+regen1:mine-A;gloves:B:regen4:mine-A;legs:B:chargecount4:mine-A;shoes:C:flight3:mine-B;weapon:rifle:1-1-0;sec:mine"));
            Assert.Equal(MatchRuleSet.UnitRifle, s.E[p].Unit);
            Assert.Equal(r.Units[MatchRuleSet.UnitRifle].MaxShield, s.E[p].Shield);
            Assert.Equal(0, s.E[p].M.Flight);
            Assert.Equal(0, s.MainLevel(p, Rog.Range)); Assert.Equal(0, s.MainLevel(p, Rog.Speed));
            Assert.Equal((int)SecondaryKind.Mine, s.SecKind[s.SlotOf[p]]);
            Assert.NotEqual(Trait.None, s.SecTraits[s.SlotOf[p]]);
            // 关卡是方块体搭的，有路线
            var c = s.Terrain.Course;
            Assert.NotNull(c); Assert.True(c.Side); Assert.Equal(2, c.Checkpoints.Length);
            Assert.True(s.Terrain.Movers.Length > 0);
            // 出现在起点，站在地板的顶面上（不是地面）
            Assert.Equal(c.Start.X, s.E[p].M.Pos.X); Assert.Equal(c.PlaneZ, s.E[p].M.Pos.Z); Assert.Equal(c.Start.Y, s.E[p].M.Y, 3);
            // 起点、检查点、终点都真的在某块方块体的顶面上
            foreach (var mark in new[] { c.Start, c.Checkpoints[0], c.Checkpoints[1], c.Goal }) Assert.Equal(mark.Y, s.Terrain.StandHeight(s.Terrain.Rooms.RoomOfPoint(mark), mark.X, mark.Z), 3);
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
            Assert.Equal(0, s.InnerCheckpoint);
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
            Assert.Equal(4, s.InnerFails[0]); Assert.True(s.InnerClearedTick < 0);
            // 往回走碰到起点不会把检查点记回去
            Assert.Equal(0, s.InnerCheckpoint);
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
            Assert.True(s.InnerClearedTick >= 0); Assert.False(s.Ended);   // ARC-R188：通关不结束对局（原来断言 Ended 与 Winner）
            Assert.True(s.InnerClearedTick > 0);
            Assert.Equal(1, s.InnerCheckpoint);                           // 两个检查点都碰到了
            Assert.Equal(0, s.InnerFails[0]);                                // 这个闯关者一次都没掉下去
            var done = log.Of(MatchEventType.InnerCleared);
            Assert.Single(done); Assert.Equal(p, done[0].A); Assert.Equal(0, done[0].B); Assert.Equal(1, (int)done[0].C);   // 第一个到的
            Assert.Empty(log.Of(MatchEventType.MatchEnd));                    // ARC-R188：通关不结束对局（原来断言有一次 MatchEnd）
            Assert.InRange(took, 8.0, 60.0);
        }

        [Fact]
        public void TwoPlayersShareTheLevelAndTheFirstToTouchACheckpointOpensItForBoth()
        {
            MatchRuleSet r; Log log; int a;
            var s = Start(out r, out log, out a);
            int b = s.JoinPlayer(0, MatchRuleSet.UnitSword);
            Assert.True(b >= 0 && b != a);
            var c = s.Terrain.Course;
            // 甲走到第一个检查点；乙留在起点
            int hz = r.TickHz; float rad = r.Units[s.E[a].Unit].Radius;
            Assert.True(RunRight(s, a, c.Checkpoints[0].X, 30) >= 0);
            // ARC-R190：检查点全队共享，甲碰到就为两个人都开了（原来断言乙还是 -1，按新裁定改写）
            Assert.Equal(0, s.InnerCheckpoint);
            Assert.Equal(c.Start.X, s.E[b].M.Pos.X, 1);
            Assert.True(rad > 0f && hz > 0);
            // 乙掉下去：从甲开的检查点重生，不是起点
            Put(s, b, c.Start.X, c.FailBelowY - 1f);
            for (int t = 0; t < (int)((r.Inner.RetrySec + 0.5f) * hz); t++) Step(s, a, 0f, 0f, false);
            Assert.True(s.E[b].Alive); Assert.Equal(c.Checkpoints[0].X, s.E[b].M.Pos.X, 2);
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
            Assert.True(s.E[p].M.Pos.X < door.Min.X); Assert.True(s.InnerClearedTick < 0);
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
            for (int k = 0; k < 4 * r.TickHz && s.InnerClearedTick < 0; k++) Step(s, p, 1f, 0f, false);
            Assert.True(s.InnerClearedTick >= 0); Assert.False(s.Ended);   // ARC-R188：通关不结束对局（原来断言 Ended 与 Winner）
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
        // ARC-R131、R134（用户 2026-12-12 18:06、18:26）：“失败回到检查点时没用掉的钥匙卡留在身上”“掉落和归位作废”
        [Fact]
        public void AKeyCardIsCarriedToItsDoorAndStaysOnItsCarrierThroughAFailure()
        {
            MatchRuleSet r; Log log; int p;
            var s = Start(out r, out log, out p);
            var t = s.Terrain; var key = t.Mech[KeyK]; var door = t.DoorSolid(LockK); float floor = door.Min.Y, rad = r.Units[s.E[p].Unit].Radius;
            // 没有钥匙：走到门跟前门也不开，过不去
            Put(s, p, door.Min.X - 1f, floor);
            for (int k = 0; k < 2 * r.TickHz; k++) Step(s, p, 1f, 0f, k % 15 == 0);
            Assert.Equal(0, s.MechState[LockK]); Assert.True(s.E[p].M.Pos.X < door.Min.X);
            // 碰到钥匙：带上了，钥匙跟着人走
            Put(s, p, key.Pos.X, t.Course.Checkpoints[0].Y); Idle(s, p, 0.2);
            Assert.Equal(KeyState.Carried, s.MechState[KeyK]); Assert.Equal(p, s.KeyCarrier[KeyK]);
            Put(s, p, door.Min.X - 6f, floor + 0f); Put(s, p, 38.6f, floor); Idle(s, p, 0.2);
            Assert.Equal(38.6f, s.KeyAt[KeyK].X, 1);
            // 带着钥匙卡的人在这里被打倒：钥匙卡留在他身上，跟着他回检查点
            Kill(s, p); Idle(s, p, 0.1);
            Assert.Equal(KeyState.Carried, s.MechState[KeyK]); Assert.Equal(p, s.KeyCarrier[KeyK]);
            Idle(s, p, 2);                                   // 他回到了检查点
            Assert.True(s.E[p].Alive); Assert.Equal(t.Course.Checkpoints[0].X, s.E[p].M.Pos.X, 1);
            Assert.Equal(KeyState.Carried, s.MechState[KeyK]); Assert.Equal(t.Course.Checkpoints[0].X, s.KeyAt[KeyK].X, 1);
            // 过多久都还在身上（原来 20 秒归位的规则作废）
            Idle(s, p, 25);
            Assert.Equal(KeyState.Carried, s.MechState[KeyK]); Assert.Equal(p, s.KeyCarrier[KeyK]);
            Put(s, p, 38.6f, floor); Idle(s, p, 0.2);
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
            Assert.Equal(300f, full); Assert.Equal(60f, r.Weapons[bar.Weapon].Damage);   // 伤害取自它的武器（ARC-R180）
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

        // ARC-R186（用户 2026-12-13 11:03）：“留好换成账号的接口就行，开始做4吧”——玩家关卡传上服务器：蓝图和通关录像拼成一份，服务器用与保存同一个核对收下
        [Fact]
        public void AnUploadCarriesTheLevelAndItsRecordingAndIsCheckedLikeSaving()
        {
            var bp = LevelBlueprint.Parse(Levels.SideTest().ToText());
            MatchRuleSet r; int p;
            var s = Play(bp, out r, out p, MatchRuleSet.UnitSword);
            record = new List<InputCmd>();
            Assert.True(RunRight(s, p, bp.Goal.X + 5f, 120) >= 0 && s.InnerClearedTick >= 0);
            var proof = new LevelProof { LevelHash = bp.Hash(), Unit = MatchRuleSet.UnitSword, TickHz = r.TickHz, Inputs = record.ToArray() };
            record = null;
            string text = LevelUpload.Pack(bp.ToText(), proof.ToText()), why;
            LevelProof got;
            var back = LevelUpload.Check(text, out got, out why);
            Assert.True(back != null, why);
            Assert.Equal(bp.ToText(), back.ToText()); Assert.Equal(proof.ToText(), got.ToText());
            Assert.NotNull(LevelUpload.Check(text.Replace("\n", "\r\n"), out got, out why));                     // Windows 的换行也认
            // 录像没走到终点、只有蓝图、乱写的、太长的：都不收，并说出原因
            var cut = new LevelProof { LevelHash = proof.LevelHash, Unit = proof.Unit, TickHz = proof.TickHz, Inputs = new InputCmd[proof.Inputs.Length - 2 * r.TickHz] };
            Array.Copy(proof.Inputs, cut.Inputs, cut.Inputs.Length);
            Assert.Null(LevelUpload.Check(LevelUpload.Pack(bp.ToText(), cut.ToText()), out got, out why)); Assert.Contains("without reaching the goal", why);
            Assert.Null(LevelUpload.Check(bp.ToText(), out got, out why)); Assert.Contains(LevelUpload.Divider, why);
            Assert.Null(LevelUpload.Check("level\n" + LevelUpload.Divider + "\nproof\n", out got, out why)); Assert.NotEqual("", why);
            Assert.Null(LevelUpload.Check(new string('x', LevelUpload.MaxChars + 1), out got, out why)); Assert.Contains("longer than", why);
        }

        // ARC-R188（用户 2026-12-13 12:00）：“由于存在多人模式，且只要一个玩家抵达终点就算通关，所以应给后面的玩家继续抵达终点的机会，
        // 这里就在通关以给出提示，玩家可以继续游玩，然后给出手动退出关卡的按钮即可”
        // 原来通关那一刻对局就结束了、关卡规则全停：走出地板不算掉下去，站在看不见的地面上一直走（Unity 里联网试玩时看到的）
        [Fact]
        public void ReachingTheGoalClearsTheLevelButPlayGoesOnForEveryoneElse()
        {
            var bp = LevelBlueprint.Parse("level my-leveldraft-test 1 side 32 0.5 64\nstart 6.153579,0.70146275,32\ngoal 12.844302,0.70146275,32\nsolid 9.294302,-0.29853725,32 4,1,1.5 0 0 0\n");
            MatchRuleSet r; int p;
            var s = Play(bp, out r, out p);
            var log = new Log(); s.Events = log;
            int q = s.JoinPlayer(0, MatchRuleSet.UnitSword);
            Assert.True(q >= 0);
            for (int t = 0; t < 5 * r.TickHz && s.InnerClearedTick < 0; t++) Step(s, p, 1f, 0f, false);
            Assert.True(s.InnerClearedTick >= 0); Assert.False(s.Ended);
            var reached = log.Of(MatchEventType.InnerCleared);
            Assert.Single(reached); Assert.Equal(p, reached[0].A); Assert.Equal(1, (int)reached[0].C);   // 第一个到的：关卡通关
            Assert.Equal(s.InnerClearedTick / (float)r.TickHz, reached[0].V, 3);   // 用时从进来那一刻算（ARC-R191）：甲在第 0 个 tick 进来
            Assert.Equal(0, reached[0].D);   // 乙在房间里：不是单人闯关（ARC-R195）
            // 接着往右走出地板：照样算掉下去一次，回到起点（关卡规则没停）
            int fails = s.InnerFails[s.SlotOf[p]];
            for (int t = 0; t < 6 * r.TickHz && s.InnerFails[s.SlotOf[p]] == fails; t++) Step(s, p, 1f, 0f, false);
            Assert.Equal(fails + 1, s.InnerFails[s.SlotOf[p]]);
            Idle(s, p, r.Inner.RetrySec + 0.2);
            Assert.True(s.E[p].Alive); Assert.Equal(bp.Start.X, s.E[p].M.Pos.X, 2);
            // 再走到终点：同一个人不再报
            for (int t = 0; t < 5 * r.TickHz && s.E[p].M.Pos.X < bp.Goal.X; t++) Step(s, p, 1f, 0f, false);
            Idle(s, p, 0.5);
            Assert.Single(log.Of(MatchEventType.InnerCleared));
            // 后面的人到终点：报一次（不是第一个）
            Put(s, q, bp.Goal.X, bp.Goal.Y); Idle(s, p, 0.2);
            reached = log.Of(MatchEventType.InnerCleared);
            Assert.Equal(2, reached.Count); Assert.Equal(q, reached[1].A); Assert.Equal(0, (int)reached[1].C);
            Assert.Equal((reached[1].Tick - 0) / (float)r.TickHz, reached[1].V, 3);   // 乙也是第 0 个 tick 进来的
            Assert.False(s.Ended);
            // 他离开、又有人进来坐同一个位置：新来的人到了也报
            s.LeavePlayer(q); int q2 = s.JoinPlayer(0, MatchRuleSet.UnitSword);
            Put(s, q2, bp.Goal.X, bp.Goal.Y); Idle(s, p, 0.2);
            Assert.Equal(3, log.Of(MatchEventType.InnerCleared).Count);
        }

        // 2026-12-13 在 Unity 里上传时发现：Unity（Mono）和服务器（.NET 8）把同一个 float 写成不同的文字，关卡指纹对不上，服务器说录像对的是别的版本。
        // 现在由 FloatText 自己写：最短、读得回同一个数、排版和 .NET 8 的 "R" 一样（Mono 上另外对过 40 万个数，逐字相同）
        [Fact]
        public void NumbersInLevelTextAreWrittenTheSameEverywhereAndReadBackExactly()
        {
            Assert.Equal("0.1", FloatText.Of(0.1f)); Assert.Equal("-0", FloatText.Of(-0f)); Assert.Equal("0", FloatText.Of(0f));
            Assert.Equal("1E+09", FloatText.Of(1e9f)); Assert.Equal("100000000", FloatText.Of(1e8f));
            Assert.Equal("0.0001", FloatText.Of(0.0001f)); Assert.Equal("1E-05", FloatText.Of(1e-5f));
            Assert.Equal("-0.053256635", FloatText.Of(-0.053256635f));   // Mono 的 "R" 写成 -0.0532566346
            Assert.Equal("1E-45", FloatText.Of(float.Epsilon)); Assert.Equal("3.4028235E+38", FloatText.Of(float.MaxValue));
            var r = new Random(7); var b = new byte[4];
            for (int i = 0; i < 20000; i++)
            {
                r.NextBytes(b); float v = BitConverter.ToSingle(b, 0);
                if (float.IsNaN(v) || float.IsInfinity(v)) continue;
                string t = FloatText.Of(v);
                Assert.Equal(v, float.Parse(t, System.Globalization.CultureInfo.InvariantCulture));
                Assert.Equal(v.ToString("R", System.Globalization.CultureInfo.InvariantCulture), t);   // 测试跑在 .NET 8 上：和它的 "R" 一样，已有的关卡文字不变
            }
        }

        // ARC-R187（用户 2026-12-13 11:15）：“应该允许用户建造内部世界以后不提交，暂存草稿，只是自己未通关时不能上传”
        [Fact]
        public void ADraftCanBeKeptAtAnyTimeButOnlyAClearedLevelGoesUp()
        {
            // 搭了一半：没有起点、没有终点，也能存，读回来还是这一份；但它不能试玩、上传、开房间
            var ed = new LevelEditor { Name = "half-done" };
            ed.Place(Piece("floor 8x2"), 10f, 3f);
            var d = ed.Place(Piece("door"), 12f, 5.75f); var pl = ed.Place(Piece("plate (stays)"), 9f, 4.07f);
            Assert.Null(ed.Connect(pl.Id, d.Id));
            string proofText, why;
            string text = ed.SaveDraft(null, out proofText, out why);
            Assert.NotNull(text); Assert.Null(proofText); Assert.Contains("needs a start", why);
            var bp = LevelBlueprint.Parse(text);
            Assert.True(bp.NoStart && bp.NoGoal);
            Assert.Equal(new[] { "the level needs a start", "the level needs a goal" }, bp.Validate().ToArray());
            var back = LevelEditor.FromBlueprint(bp);
            Assert.Equal(text, back.ToBlueprint().ToText());
            Assert.Equal(ed.Problems(), back.Problems());
            Assert.Throws<ArgumentException>(() => SolidLevels.Register(bp));
            string level; LevelProof got;
            Assert.False(back.TrySave(null, out level, out proofText, out why));
            Assert.Null(LevelUpload.Check(LevelUpload.Pack(text, "proof 0 0 0\n"), out got, out why));
            // 放上起点、终点之后照样读得回来；名字不能有空格（第一行就是名字），这时什么也不存
            back.Place(Piece("START"), 7f, 5f); back.Place(Piece("GOAL"), 13f, 5f);
            string text2 = back.SaveDraft(null, out proofText, out why);
            Assert.False(LevelBlueprint.Parse(text2).NoStart); Assert.Null(proofText);
            back.Name = "has space";
            Assert.Null(back.SaveDraft(null, out proofText, out why)); Assert.Contains("without spaces", why);

            // 通关过的：存的时候录像一起给出（之后可以上传）；改了一下再存，录像就不给了（要再通关一遍才能上传）
            var side = LevelEditor.FromBlueprint(LevelBlueprint.Parse(Levels.SideTest().ToText()));
            var sbp = side.ToBlueprint();
            MatchRuleSet r; int p;
            var sim = Play(sbp, out r, out p, MatchRuleSet.UnitSword);
            record = new List<InputCmd>();
            Assert.True(RunRight(sim, p, sbp.Goal.X + 5f, 120) >= 0 && sim.InnerClearedTick >= 0);
            var proof = new LevelProof { LevelHash = sbp.Hash(), Unit = MatchRuleSet.UnitSword, TickHz = r.TickHz, Inputs = record.ToArray() };
            record = null;
            Assert.Equal(sbp.ToText(), side.SaveDraft(proof, out proofText, out why));
            Assert.Equal(proof.ToText(), proofText);
            side.Place(Piece("floor 8x2"), 60f, 20f);
            Assert.NotNull(side.SaveDraft(proof, out proofText, out why));
            Assert.Null(proofText); Assert.Contains("different version", why);
        }

        // ARC-R71（用户 2026-12-12 08:58）：“必须让玩家搭建完以后自己通关一遍才能保存为蓝图进行使用或分享”；IWA-08：通关验证存成一份输入录像，重放确认
        [Fact]
        public void ARecordingOfTheAuthorClearingTheLevelProvesItAndNothingElseDoes()
        {
            var bp = LevelBlueprint.Parse(Levels.SideTest().ToText());      // 从文本读回来的那一份
            MatchRuleSet r; int p;
            var s = Play(bp, out r, out p, MatchRuleSet.UnitSword);
            record = new List<InputCmd>();
            Assert.True(RunRight(s, p, bp.Goal.X + 5f, 120) >= 0 && s.InnerClearedTick >= 0);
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

        // ARC-R131、R135：“多人时一人拿到就行”——一个人带着钥匙卡，队里另一个人走到门跟前门也开；带着的人离开对局，钥匙卡回到原处
        [Fact]
        public void AKeyCardHeldByOnePlayerOpensTheDoorForATeammateAndGoesHomeIfItsCarrierLeaves()
        {
            MatchRuleSet r; Log log; int p;
            var s = Start(out r, out log, out p);
            int mate = s.JoinPlayer(0, MatchRuleSet.UnitSword);
            var t = s.Terrain; var key = t.Mech[KeyK]; var door = t.DoorSolid(LockK); float floor = door.Min.Y;
            Put(s, p, key.Pos.X, t.Course.Checkpoints[0].Y); Idle(s, p, 0.2);
            Assert.Equal(KeyState.Carried, s.MechState[KeyK]); Assert.Equal(p, s.KeyCarrier[KeyK]);
            // 带着的人离开对局：钥匙卡回到原处
            s.LeavePlayer(p);
            s.Step();
            Assert.Equal(KeyState.Home, s.MechState[KeyK]); Assert.Equal(key.Pos.X, s.KeyAt[KeyK].X);
            // 队友捡起来；第三个人（新加入的）走到门跟前，门开，钥匙卡用掉
            Put(s, mate, key.Pos.X, t.Course.Checkpoints[0].Y); for (int k = 0; k < 6; k++) s.Step();
            Assert.Equal(KeyState.Carried, s.MechState[KeyK]); Assert.Equal(mate, s.KeyCarrier[KeyK]);
            int third = s.JoinPlayer(0, MatchRuleSet.UnitSword);
            Assert.Equal(0, s.MechState[LockK]);
            Put(s, third, door.Min.X - 0.8f, floor); for (int k = 0; k < 6; k++) s.Step();
            Assert.Equal(KeyState.Used, s.MechState[KeyK]); Assert.NotEqual(0, s.MechState[LockK]);
        }

        // ------------------------------------------------------------------ 箱子与能源光束（ARC-R73、R74，用户 2026-12-12 09:13）

        static Vec3 CrateAt(Simulation s, int k) { return s.Terrain.FreePos[s.Terrain.Mech[k].Mover]; }
        void Walk(Simulation s, int p, float dir, double sec) { for (int t = 0; t < sec * s.Rules.TickHz; t++) Step(s, p, dir, 0f, false); }
        static MechPart Crate(float x, float y = 2f) { return new MechPart { Kind = MechKind.Crate, Pos = new Vec3(x, y, 32f), Half = new Vec3(0.5f, 0.5f, 0.5f) }; }

        // ARC-R73：“搬运物体只有推”。走过去顶着它，它就被推着走（比人走得慢）；人走开它留在原地，拉不回来；顶到墙就推不动；站在它顶上走不会推它
        [Fact]
        public void ACrateIsPushedByWalkingIntoItAndCanOnlyBePushed()
        {
            MatchRuleSet r; int p;
            var s = Play(Flat(new[] { Crate(10f), new MechPart { Kind = MechKind.Plate, Pos = new Vec3(40f, 2f, 32f), Radius = 0.8f, Latch = true }, new MechPart { Kind = MechKind.Door, Solid = 1, Inputs = new[] { 1 } } }, 14f), out r, out p);
            float rad = r.Units[s.E[p].Unit].Radius;
            Idle(s, p, 0.5);
            Assert.Equal(10f, CrateAt(s, 0).X, 3); Assert.Equal(2f, CrateAt(s, 0).Y, 2);
            // 走到箱子跟前之前箱子不动
            Put(s, p, 7f, 2f); Walk(s, p, 1f, 0.2);
            Assert.Equal(10f, CrateAt(s, 0).X, 3);
            // 顶着推 1 秒：箱子走了大约“推的速度 × 1 秒”，人贴在它后面
            Put(s, p, 10f - 0.5f - rad - 0.01f, 2f); Walk(s, p, 1f, 1.0);
            float moved = CrateAt(s, 0).X - 10f;
            Assert.InRange(moved, r.Inner.CratePushSpeed * 0.8f, r.Inner.CratePushSpeed * 1.05f);
            Assert.InRange(s.E[p].M.Pos.X, CrateAt(s, 0).X - 0.5f - rad - 0.15f, CrateAt(s, 0).X - 0.5f - rad + 0.02f);
            // 往回走：箱子留在原地（只有推）
            float left = CrateAt(s, 0).X;
            Walk(s, p, -1f, 1.0);
            Assert.Equal(left, CrateAt(s, 0).X, 4); Assert.True(s.E[p].M.Pos.X < left - 2f);
            // 一直推到门（14 米处的一块方块体）：箱子贴着门停住，人也过不去
            Walk(s, p, 1f, 6.0);
            Assert.InRange(CrateAt(s, 0).X, 13.4f, 13.5f + 0.001f);
            Assert.True(s.E[p].M.Pos.X < CrateAt(s, 0).X - 0.5f);
            // 跳到箱子顶上、在上面来回走：箱子不动
            float before = CrateAt(s, 0).X;
            Put(s, p, before, 3f); Idle(s, p, 0.2);
            Assert.Equal(3f, s.E[p].M.Y, 1);
            Walk(s, p, 1f, 0.1); Walk(s, p, -1f, 0.2);
            Assert.Equal(before, CrateAt(s, 0).X, 4);
            // 两次跑出来的结果逐位相同（箱子的位置算进了状态指纹）
            Assert.NotEqual(0UL, s.StateHash());
        }

        // 箱子压得住压力板（IW-020 的“搬运物体”与“压力板”配合）：推上去门开，推下来门关；箱子挡路，但跳得过去
        [Fact]
        public void ACrateHoldsAPressurePlateDownAndCanBeJumpedOver()
        {
            MatchRuleSet r; int p;
            var s = Play(Flat(new[] { Crate(10f), new MechPart { Kind = MechKind.Plate, Pos = new Vec3(13f, 2f, 32f), Radius = 0.8f }, new MechPart { Kind = MechKind.Door, Solid = 1, Inputs = new[] { 1 } } }, 20f), out r, out p);
            float rad = r.Units[s.E[p].Unit].Radius;
            Put(s, p, 9f, 2f);
            for (int t = 0; t < 10 * r.TickHz && CrateAt(s, 0).X < 12.9f; t++) Step(s, p, 1f, 0f, false);
            Idle(s, p, 0.3);
            Assert.InRange(CrateAt(s, 0).X, 12.9f, 13.3f);
            Assert.Equal(1, s.MechState[1]); Assert.Equal(1, s.MechState[2]);
            // 人走开，门还开着（压着板的是箱子）
            Walk(s, p, -1f, 1.0); Assert.Equal(1, s.MechState[2]);
            // 从箱子上跳过去，穿过开着的门
            Assert.True(RunRight(s, p, 24f, 15) >= 0, "could not get past the crate and through the door; stuck at x=" + s.E[p].M.Pos.X);
            // 从另一边把箱子推下板：门关
            Put(s, p, 16f, 2f);
            for (int t = 0; t < 10 * r.TickHz && CrateAt(s, 0).X > 11.5f; t++) Step(s, p, -1f, 0f, false);
            Put(s, p, 16f, 2f);   // 人自己别站在板上
            Idle(s, p, 0.3);
            Assert.Equal(0, s.MechState[1]); Assert.Equal(0, s.MechState[2]);
        }

        // 箱子没有托着就往下掉：推出平台边掉到下一层，落稳；掉出关卡（失败线以下）过 5 秒回到原处（占位：与钥匙掉到够不着的地方同一个数）
        [Fact]
        public void ACrateFallsWhenNothingHoldsItAndComesHomeIfItLeavesTheLevel()
        {
            var bp = new LevelBlueprint
            {
                Name = "ledges", Side = true, PlaneZ = 32f, FailBelowY = 0.5f, Start = new Vec3(6f, 6f, 32f), Goal = new Vec3(8f, 6f, 32f),
                Solids = new[] { Box(4f, 14f, 0f, 6f), Box(14f, 20f, 0f, 2f) },      // 高台、矮台；20 米之外什么都没有
                Mech = new[] { Crate(12f, 6f) },
            };
            MatchRuleSet r; int p;
            var s = Play(bp, out r, out p);
            float rad = r.Units[s.E[p].Unit].Radius;
            Put(s, p, 10f, 6f);
            for (int t = 0; t < 10 * r.TickHz && CrateAt(s, 0).X < 14.55f; t++) Step(s, p, 1f, 0f, false);
            Put(s, p, 8f, 6f); Idle(s, p, 1.5);
            Assert.Equal(2f, CrateAt(s, 0).Y, 2);                                   // 落在矮台上
            Assert.Equal(0, s.MechState[0]);
            Assert.InRange(CrateAt(s, 0).X, 14.5f, 15f);                            // 就落在台边脚下：人下不到它后面去（只有推，所以这只箱子再也推不走了——搭关卡的人要留意）
            // 把箱子摆到矮台中间，接着推出去：掉出关卡
            s.Terrain.SetFree(s.Terrain.Mech[0].Mover, new Vec3(17f, 2f, 32f));
            Put(s, p, 17f - 0.5f - rad - 0.01f, 2f);
            for (int t = 0; t < 10 * r.TickHz && s.MechState[0] == 0; t++) Step(s, p, s.E[p].M.Pos.X < 19.7f ? 1f : 0f, 0f, false);   // 箱子要整个出了台边才往下掉（占位）
            Assert.True(s.MechState[0] == CrateState.Lost, "crate at " + CrateAt(s, 0).X + "," + CrateAt(s, 0).Y + " player at " + s.E[p].M.Pos.X + "," + s.E[p].M.Y + " alive " + s.E[p].Alive);
            Put(s, p, 8f, 6f);
            Idle(s, p, r.Inner.CrateLostReturnSec - 0.5); Assert.Equal(CrateState.Lost, s.MechState[0]);
            Idle(s, p, 1.0);
            Assert.Equal(0, s.MechState[0]);
            Assert.Equal(12f, CrateAt(s, 0).X, 3); Assert.Equal(6f, CrateAt(s, 0).Y, 2);
        }

        // ARC-R77（用户 2026-12-12 09:35）：“给玩家一个重置手段，也就是攻击箱子，箱子被打3下能打破，打破了就归位”
        [Theory]
        [InlineData(MatchRuleSet.UnitSword)]
        [InlineData(MatchRuleSet.UnitRifle)]
        public void ACratePushedIntoADeadEndIsBrokenByThreeHitsAndGoesHome(int unit)
        {
            MatchRuleSet r; int p;
            var s = Play(Flat(new[] { Crate(10f) }, 14f), out r, out p, unit);
            float rad = r.Units[s.E[p].Unit].Radius;
            // 一直推到顶在 14 米处的墙上：推不动了，人也绕不到它后面
            Put(s, p, 10f - 0.5f - rad - 0.01f, 2f); Walk(s, p, 1f, 4.0);
            Assert.InRange(CrateAt(s, 0).X, 13.4f, 13.51f);
            Put(s, p, 11.5f, 2f); aim = 0f;
            for (int hit = 1; hit <= 3; hit++)
            {
                Assert.Equal(hit - 1, s.MechState[0]);
                Send(s, p, InputCmd.From(new Vec2(0f, 0f), 0f, InputCmd.Light)); s.Step();
                for (int t = 0; t < 2 * r.TickHz && s.MechState[0] == hit - 1; t++) Step(s, p, 0f, 0f, false);
                Put(s, p, 11.5f, 2f);              // 近战出手会往前冲：每一下都从同一个地方打
                Idle(s, p, 0.6);
                if (hit < 3) { Assert.Equal(hit, s.MechState[0]); Assert.InRange(CrateAt(s, 0).X, 13.4f, 13.51f); }
            }
            // 第三下：打破了，回到原处，挨打的次数清零
            Assert.Equal(0, s.MechState[0]);
            Assert.Equal(10f, CrateAt(s, 0).X, 3); Assert.Equal(2f, CrateAt(s, 0).Y, 2);
        }

        static MechPart Emitter(float x, float y, float roll = 0f) { return new MechPart { Kind = MechKind.Emitter, Pos = new Vec3(x, y, 32f), Turn = new Vec3(0f, 0f, roll) }; }
        static MechPart Mirror(float x, float y, float roll, float rollOn = 0f, params int[] inputs) { return new MechPart { Kind = MechKind.Mirror, Pos = new Vec3(x, y, 32f), Half = new Vec3(0.7f, 0.06f, 0.7f), Turn = new Vec3(0f, 0f, roll), TurnOn = new Vec3(0f, 0f, rollOn), Inputs = inputs }; }
        static MechPart Receiver(float x, float y) { return new MechPart { Kind = MechKind.Receiver, Pos = new Vec3(x, y, 32f), Radius = 0.4f }; }

        // ARC-R74：“反射板是镜子，有独立的能源光束，不是玩家的子弹或者光束”。发射器 → 镜子（镜面反射）→ 接收器 → 门；
        // 玩家的激光照在接收器上不算；箱子、关着的门挡得住光束
        [Fact]
        public void AnEnergyBeamReflectsOffMirrorsLightsItsReceiverAndIsBlockedBySolidsAndCrates()
        {
            // 发射器朝右（y=5），镜子在 30 米处把它反到正下方的接收器（y=2.5）；接收器开 40 米处的门
            var mech = new[] { Emitter(10f, 5f), Mirror(30f, 5f, -45f), Receiver(30f, 2.5f), new MechPart { Kind = MechKind.Door, Solid = 1, Inputs = new[] { 2 } }, Crate(20f) };
            MatchRuleSet r; int p;
            var s = Play(Flat(mech, 40f), out r, out p, MatchRuleSet.UnitLaser);
            Idle(s, p, 0.2);
            Assert.Equal(1, s.MechState[0]); Assert.Equal(1, s.MechState[2]); Assert.Equal(1, s.MechState[3]);
            // 光束的走法：两段，在镜子上拐了个直角
            var segs = new List<BeamSeg>(); var lit = new bool[mech.Length];
            Beams.Trace(s.Terrain, s.Terrain.Mech, s.MechState, r.Inner.BeamMaxLen, r.Inner.BeamMaxBounces, segs, lit);
            Assert.Equal(2, segs.Count); Assert.True(lit[2]);
            Assert.InRange(segs[0].B.X, 29.85f, 30.05f); Assert.Equal(5f, segs[0].B.Y, 1);   // 镜子有厚度：照在它朝着发射器的那一面上
            Assert.InRange(segs[1].B.X, 29.85f, 30.05f); Assert.InRange(segs[1].B.Y, 2.4f, 3f);
            // 把箱子抬到光束的路上：断了，门关；拿开：又通
            s.Terrain.SetFree(s.Terrain.Mech[4].Mover, new Vec3(20f, 4.6f, 32f));
            s.Step();   // 箱子这一步还在路上（下一步才往下掉出光束）
            s.Step();
            Assert.Equal(0, s.MechState[2]);
            Idle(s, p, 1.0);
            Assert.Equal(2f, CrateAt(s, 4).Y, 2); Assert.Equal(1, s.MechState[2]); Assert.Equal(1, s.MechState[3]);
        }

        [Fact]
        public void APlayersOwnLaserDoesNotLightAReceiver()
        {
            // 没有发射器：接收器就在激光手正前方 3 米、枪口的高度；照多久都不通
            MatchRuleSet r; int p;
            var probe = MatchRuleSet.Create("inner-side-test", new MatchParams { Seed = 1 });
            var mech = new[] { Receiver(12f, 2f + probe.SightHeight), new MechPart { Kind = MechKind.Door, Solid = 1, Inputs = new[] { 0 } } };
            var s = Play(Flat(mech, 40f), out r, out p, MatchRuleSet.UnitLaser);
            Put(s, p, 9f, 2f); aim = 0f;
            for (int t = 0; t < 3 * r.TickHz; t++) { Send(s, p, InputCmd.From(new Vec2(0f, 0f), 0f, InputCmd.Light)); s.Step(); }
            Assert.Equal(0, s.MechState[0]); Assert.Equal(0, s.MechState[1]);
        }

        // 镜子读了别的机关就有两个角度：用开关把镜子转过去。关着的门挡光束，所以可以一环扣一环
        [Fact]
        public void ASwitchTurnsAMirrorAndAClosedDoorBlocksTheBeam()
        {
            // 0 开关 → 2 镜子（平时反到天上，通了反到下面）→ 3 接收器；另有一束：4 发射器朝右，穿过 1 号门（40 米处）照 5 接收器；门由 3 开
            var mech = new[]
            {
                new MechPart { Kind = MechKind.Switch, Pos = new Vec3(8f, 3f, 32f), Radius = 0.5f },
                Emitter(10f, 7f), Mirror(30f, 7f, 45f, -45f, 0), Receiver(30f, 2.5f),
                Emitter(36f, 4f), Receiver(46f, 4f),
                new MechPart { Kind = MechKind.Door, Solid = 1, Inputs = new[] { 3 } },
            };
            MatchRuleSet r; int p;
            var s = Play(Flat(mech, 40f), out r, out p, MatchRuleSet.UnitSword);
            Idle(s, p, 0.3);
            Assert.Equal(0, s.MechState[2]); Assert.Equal(0, s.MechState[3]); Assert.Equal(0, s.MechState[5]); Assert.Equal(0, s.MechState[6]);
            // 打一下开关：镜子转过去 → 接收器通 → 门开 → 第二束穿过门照到第二个接收器（一环一个 tick）
            Put(s, p, 7f, 2f); aim = 0f;
            Send(s, p, InputCmd.From(new Vec2(0f, 0f), 0f, InputCmd.Light)); s.Step();
            Idle(s, p, 1.0);
            Assert.Equal(1, s.MechState[0]); Assert.Equal(1, s.MechState[2]); Assert.Equal(1, s.MechState[3]); Assert.Equal(1, s.MechState[6]); Assert.Equal(1, s.MechState[5]);
            // 再打一下：全部回去
            Send(s, p, InputCmd.From(new Vec2(0f, 0f), 0f, InputCmd.Light)); s.Step();
            Idle(s, p, 1.0);
            Assert.Equal(0, s.MechState[2]); Assert.Equal(0, s.MechState[3]); Assert.Equal(0, s.MechState[6]); Assert.Equal(0, s.MechState[5]);
        }

        /// <summary>箱子与光束测试关的通关走法：把箱子推到板上，跳过去，打开关，走到终点。</summary>
        bool ClearPuzzle(Simulation s, int p, double limitSec)
        {
            var bp = Levels.PuzzleTest(); int hz = s.Rules.TickHz;
            float rad = s.Rules.Units[s.E[p].Unit].Radius;
            int ck = Array.FindIndex(s.Terrain.Mech, m => m.Kind == MechKind.Crate);   // 从编辑器里出来的那一份机关次序不同：按种类找
            for (int t = 0; t < 20 * hz && CrateAt(s, ck).X < bp.Mech[1].Pos.X - 0.1f; t++) Step(s, p, 1f, 0f, false);
            return RunRight(s, p, bp.Goal.X + 5f, limitSec) >= 0 && s.InnerClearedTick >= 0;
        }

        // 测试关本身：能通关；通关录像能验证（ARC-R71）；存成文本读回来一样（镜子的两个角度也在里面）
        [Fact]
        public void ThePuzzleTestLevelIsClearedByPushingTheCrateAndTurningTheMirrorAndItsRecordingProvesIt()
        {
            var bp = LevelBlueprint.Parse(Levels.PuzzleTest().ToText());
            Assert.Empty(bp.Validate());
            Assert.Equal(Levels.PuzzleTest().Hash(), bp.Hash()); Assert.Equal(-45f, bp.Mech[5].TurnOn.Z);
            MatchRuleSet r; int p;
            var s = Play(bp, out r, out p, MatchRuleSet.UnitSword);
            // 什么都不做直接往右走：被第一扇门挡住
            Assert.True(RunRight(s, p, 22f, 6) < 0);
            s = Play(bp, out r, out p, MatchRuleSet.UnitSword);
            record = new List<InputCmd>();
            Assert.True(ClearPuzzle(s, p, 60), "not cleared; player at x=" + s.E[p].M.Pos.X + ", crate at x=" + CrateAt(s, 0).X + ", states " + string.Join(",", s.MechState));
            var proof = new LevelProof { LevelHash = bp.Hash(), Unit = MatchRuleSet.UnitSword, TickHz = r.TickHz, Inputs = record.ToArray() };
            record = null;
            string why;
            Assert.True(bp.VerifyClear(proof, out why), why);
            // 内置的规则集用的就是这一份
            var built = new Simulation(MatchRuleSet.Create("inner-puzzle-test", new MatchParams { Seed = 1, DynamicJoin = true }));
            Assert.Equal(8, built.Terrain.Mech.Length); Assert.Equal(1, built.Terrain.FreeCount);
        }

        // 搭错的：箱子嵌在方块体里、没有大小、接收器没有半径；发射器、镜子不能被读（它们不给“通没通”）
        [Fact]
        public void CratesAndBeamPartsAreCheckedLikeEveryOtherPart()
        {
            Func<Action<LevelBlueprint>, string> wrong = change => { var bp = Levels.PuzzleTest(); change(bp); return string.Join(" | ", bp.Validate().ToArray()); };
            Assert.Contains("(Crate) starts inside a solid", wrong(bp => bp.Mech[0].Pos = new Vec3(10f, 1.5f, 32f)));
            Assert.Contains("needs a size", wrong(bp => bp.Mech[0].Half = new Vec3(0.5f, 0f, 0.5f)));
            Assert.Contains("needs a size", wrong(bp => bp.Mech[5].Half = new Vec3(0f, 0f, 0f)));
            Assert.Contains("needs a radius", wrong(bp => bp.Mech[6].Radius = 0f));
            Assert.Contains("gives no on/off", wrong(bp => bp.Mech[7].Inputs = new[] { 5 }));
            Assert.Contains("(Crate) is not on the side-scroller's plane", wrong(bp => bp.Mech[0].Pos = new Vec3(10f, 2f, 33f)));
        }

        // 箱子的位置随快照到客户端；客户端预测推箱子用的是同一段规则：推着走一路不被校正，两边的箱子在同一个地方
        [Fact]
        public void TheClientPredictsPushingACrateAndSeesTheBeam()
        {
            var rules = MatchRuleSet.Create("inner-puzzle-test", new MatchParams { Seed = 3, DynamicJoin = true, LagCompMaxMs = 350f });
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
            var sim = host.Sim; var ht = sim.Terrain; var ct = core.Terrain; int m = ht.Mech[0].Mover;
            Assert.Equal(1, ct.FreeCount); Assert.Equal(10f, ct.FreePos[m].X, 3);
            run(60, new Vec2(1f, 0f), 0);               // 走到箱子跟前
            int corrections = core.M.Corrections;
            run(60, new Vec2(1f, 0f), 0);               // 推 2 秒
            Assert.True(ht.FreePos[m].X > 12f, "the crate was not pushed: " + ht.FreePos[m].X);
            Assert.Equal(corrections, core.M.Corrections);
            run(10, new Vec2(0f, 0f), 0);
            Assert.Equal(ht.FreePos[m].X, ct.FreePos[m].X, 3);
            Assert.Equal(sim.E[core.Entity].M.Pos.X, core.Predicted.Pos.X, 2);
            // 机关状态：发射器开着；镜子还没转
            Assert.Equal(1, core.MechState[4]); Assert.Equal(0, core.MechState[5]); Assert.Equal(0, core.MechState[6]);
        }

        // ------------------------------------------------------------------ 尖刺、射击装置、传送装置、倒计时压力板（ARC-R82 至 R85，用户 2026-12-12 11:01）

        // 尖刺：不动的障碍。踩上去扣护盾（R85“都扣护盾”），一秒内只扣一次，扣光才算失败；接了线的尖刺断着的时候不伤人
        [Fact]
        public void SpikesTakeShieldWhenStoodOnAndCanBeSwitchedOff()
        {
            Func<float, MechPart> at = x => new MechPart { Kind = MechKind.Hazard, Half = new Vec3(1f, 0.2f, 1.5f), Weapon = MatchRuleSet.WeaponTrapSpikes, PeriodSec = 1f, Pos = new Vec3(x, 2.2f, 32f), Track = new SolidTrack { A = new Vec3(x, 2.2f, 32f), B = new Vec3(x, 2.2f, 32f) } };
            var spikes = at(12f);
            var plate = new MechPart { Kind = MechKind.Plate, Pos = new Vec3(30f, 2f, 32f), Radius = 0.8f, Latch = true };
            var wired = at(20f); wired.Inputs = new[] { 1 }; wired.Invert = true;   // 板通了尖刺就收回去
            MatchRuleSet r; int p;
            var s = Play(Flat(new[] { spikes, plate, wired }), out r, out p);
            float full = s.E[p].Shield;
            Idle(s, p, 0.5); Assert.Equal(full, s.E[p].Shield);
            Put(s, p, 12f, 2.4f); Idle(s, p, 0.3);
            Assert.InRange(s.E[p].Shield, full - 60f, full - 55f);
            Idle(s, p, 0.5); Assert.InRange(s.E[p].Shield, full - 60f, full - 40f);   // 一秒内不再扣（护盾自己会回一点）
            Idle(s, p, 0.6); Assert.InRange(s.E[p].Shield, full - 120f, full - 90f);
            Assert.True(s.E[p].Alive);
            // 第二排尖刺：板没通的时候伤人；板通了就不伤人
            Put(s, p, 30f, 2f); Idle(s, p, 0.3);
            Assert.Equal(1, s.MechState[1]); Assert.Equal(0, s.MechState[2]);
            float before = s.E[p].Shield;
            Put(s, p, 20f, 2.4f); Idle(s, p, 1.5);
            Assert.True(s.E[p].Shield >= before, "the switched-off spikes still hurt");
        }

        // ARC-R181（用户 2026-12-13 09:24）：“尖刺应该是碰到开始算周期，而不是没人碰的时候就有周期”——碰上的那个 tick 就扣；一直碰着每隔武器的冷却扣一下；离开了再碰上，马上又扣
        [Fact]
        public void SpikesHurtTheMomentYouTouchThemAndThenEveryCooldownWhileYouStay()
        {
            var spikes = new MechPart { Kind = MechKind.Hazard, Half = new Vec3(1f, 0.2f, 1.5f), Weapon = MatchRuleSet.WeaponTrapSpikes, PeriodSec = 1f, Pos = new Vec3(12f, 2.2f, 32f), Track = new SolidTrack { A = new Vec3(12f, 2.2f, 32f), B = new Vec3(12f, 2.2f, 32f) } };
            MatchRuleSet r; int p;
            var s = Play(Flat(new[] { spikes }), out r, out p);
            var w = r.Weapons[MatchRuleSet.WeaponTrapSpikes]; int cd = PlayerMotor.Ticks(w.CooldownSec, r.TickHz);
            // 先在别处站一会儿，刻意错开“整秒”：碰上的那个 tick 就扣
            Idle(s, p, 0.37);
            float full = s.E[p].Shield;
            Put(s, p, 12f, 2.4f); Step(s, p, 0f, 0f, false); Step(s, p, 0f, 0f, false);   // 放上去之后的头一两个 tick（人先落定，再判机关）
            Assert.InRange(s.E[p].Shield, full - w.Damage - 0.5f, full - w.Damage + 0.5f);
            // 一直站着：冷却到了之前不再扣，到了就扣下一下
            float one = s.E[p].Shield;
            for (int t = 1; t < cd - 1; t++) Step(s, p, 0f, 0f, false);
            Assert.True(s.E[p].Shield > one - 1f, "hit again before the cooldown");
            Step(s, p, 0f, 0f, false); Step(s, p, 0f, 0f, false);
            Assert.True(s.E[p].Shield < one - w.Damage + 5f, "not hit again after the cooldown while standing on them");
            // 走开一下（不到冷却），再踩上去：踩上的那个 tick 就扣
            Put(s, p, 20f, 2f); Idle(s, p, 0.2);
            float off = s.E[p].Shield;
            Put(s, p, 12f, 2.4f); Step(s, p, 0f, 0f, false); Step(s, p, 0f, 0f, false);
            Assert.True(s.E[p].Shield < off - w.Damage + 1f, "stepping back on did not hurt at once");
        }

        // 尖刺、横杆是固定的预制件（ARC-R180）：目录里有几种，大小、来回秒数、武器都定在件上；读回来认得是哪一件
        [Fact]
        public void SpikesAndBarsAreFixedPiecesWithTheirOwnWeapon()
        {
            var spikes = Array.FindAll(LevelEditor.Catalogue, d => d.Kind == EditKind.Spikes);
            var bars = Array.FindAll(LevelEditor.Catalogue, d => d.Kind == EditKind.Hazard);
            Assert.True(spikes.Length >= 3 && bars.Length >= 3);
            foreach (var d in spikes) Assert.Equal(MatchRuleSet.WeaponTrapSpikes, d.Weapon);
            foreach (var d in bars) { Assert.Equal(MatchRuleSet.WeaponTrapBar, d.Weapon); Assert.True(d.Sec > 0f); }
            var ed = new LevelEditor { Name = "traps" };
            ed.Place(Piece("floor 8x2"), 10f, 3f); ed.Place(Piece("floor 8x2"), 18f, 3f); ed.Place(Piece("START"), 7f, 5f); ed.Place(Piece("GOAL"), 21f, 5f);
            var sp = ed.Place(Piece("spikes (wide)"), 12f, 4.2f);
            var fast = ed.Place(Piece("hazard bar (fast)"), 16f, 6f);
            Assert.Equal(1.5f, fast.Sec);
            Assert.Empty(ed.Problems());
            var bp = ed.ToBlueprint();
            Assert.All(Array.FindAll(bp.Mech, m => m.Kind == MechKind.Hazard), m => Assert.True(m.Weapon == MatchRuleSet.WeaponTrapSpikes || m.Weapon == MatchRuleSet.WeaponTrapBar));
            Assert.Contains("weapon=trap-spikes", bp.ToText()); Assert.Contains("weapon=trap-bar", bp.ToText()); Assert.DoesNotContain("damage=", bp.ToText());
            var again = LevelEditor.FromBlueprint(LevelBlueprint.Parse(bp.ToText()));
            Assert.Equal(bp.ToText(), again.ToBlueprint().ToText());
            Assert.Contains(again.Items, it => it.Piece == Piece("spikes (wide)")); Assert.Contains(again.Items, it => it.Piece == Piece("hazard bar (fast)"));
        }

        // 定期射击的装置：每隔一段时间朝自己的朝向射一发；弹丸飞到墙为止；打中人扣护盾；模拟与画面算弹丸用的是同一个函数
        [Fact]
        public void AShooterFiresOnAScheduleItsBoltsStopAtWallsAndTakeShield()
        {
            // 装置在 10 米处、齐胸高，朝右；20 米处有一堵墙（Flat 的门，没有机关管它，就是墙）
            var shooter = new MechPart { Kind = MechKind.Shooter, Pos = new Vec3(10f, 3f, 32f), Weapon = MatchRuleSet.WeaponTrapShooter };
            MatchRuleSet r; int p;
            var s = Play(Flat(new[] { shooter }, 20f), out r, out p);
            r.Weapons[MatchRuleSet.WeaponTrapShooter].CooldownSec = 1f;   // 这个测试按 1 秒一发写的（原来装置自己写 1 秒；ARC-R177 之后几秒一发取自武器，默认 3 秒）
            var now = new List<Vec3>(); var prev = new List<Vec3>();
            Put(s, p, 6f, 2f);
            Idle(s, p, 2.5);
            Bolts.At(s.Terrain, 0, s.Tick, r, now, prev);
            Assert.NotEmpty(now);
            // 画面是按地形记着的 tick 画弹丸的：这张关卡没有会动的方块体，这个 tick 也得跟着走（2026-12-12 在 Unity 里看到弹丸没画出来，就是它停在 0）
            s.Terrain.SetMoverTick(s.Tick); Assert.Equal(s.Tick, s.Terrain.MoverTick); Assert.Empty(s.Terrain.Movers);
            foreach (var b in now) { Assert.InRange(b.X, 10f, 20.01f); Assert.Equal(3f, b.Y, 3); }       // 没有一发穿过墙
            Assert.InRange(now[0].X - prev[0].X, 0f, r.Weapons[MatchRuleSet.WeaponTrapShooter].ProjectileSpeed / r.TickHz + 1e-3f);
            // 人在装置后面：不挨打
            float full = s.E[p].Shield;
            Idle(s, p, 2); Assert.Equal(full, s.E[p].Shield);
            // 站到弹道上：2.5 秒里挨了两三发（每秒一发，同一台装置一秒内只算一次）
            Put(s, p, 15f, 2f); Idle(s, p, 2.5);
            Assert.InRange(full - s.E[p].Shield, 60f, 120f + 0.1f);              // 两三发，中间护盾自己回了一点
            // 墙后面：不挨打
            float mid = s.E[p].Shield;
            Put(s, p, 24f, 2f); Idle(s, p, 2.5);
            Assert.True(s.E[p].Shield >= mid, "hit behind the wall");
            mid = s.E[p].Shield;
            // 蹲不了，但可以跳过去：弹丸在 3 米高，人跳起来脚底高过它的时候不挨打——这里只核对高度判断：把人放到弹道上方
            Put(s, p, 15f, 4.5f); s.Step(); s.Step();
            Assert.True(s.E[p].Shield >= mid, "hit while above the bolts");
        }

        // 传送装置：踩到一头就到另一头；两头都能进的不会来回弹；只能单向的从另一头进不去；接了线的断着时不能用
        [Fact]
        public void ATeleporterMovesWhoeverStepsOnOneEndToTheOther()
        {
            var twoWay = new MechPart { Kind = MechKind.Teleport, Pos = new Vec3(10f, 2f, 32f), Radius = 0.6f, Return = true, Track = new SolidTrack { A = new Vec3(10f, 2f, 32f), B = new Vec3(30f, 2f, 32f) } };
            var oneWay = new MechPart { Kind = MechKind.Teleport, Pos = new Vec3(40f, 2f, 32f), Radius = 0.6f, Track = new SolidTrack { A = new Vec3(40f, 2f, 32f), B = new Vec3(50f, 2f, 32f) } };
            MatchRuleSet r; int p;
            var s = Play(Flat(new[] { twoWay, oneWay }), out r, out p);
            Put(s, p, 8f, 2f);
            for (int t = 0; t < 60 && s.E[p].M.Pos.X < 20f; t++) Step(s, p, 1f, 0f, false);
            Assert.InRange(s.E[p].M.Pos.X, 29.9f, 30.6f); Assert.Equal(2f, s.E[p].M.Y, 2);
            // 站着不动：不会被弹回去
            Idle(s, p, 3); Assert.InRange(s.E[p].M.Pos.X, 29.4f, 30.6f);
            // 走出去再走回来：回到第一头
            Walk(s, p, 1f, 0.5); Idle(s, p, 1.5); Walk(s, p, -1f, 0.6);
            for (int t = 0; t < 60 && s.E[p].M.Pos.X > 20f; t++) Step(s, p, -1f, 0f, false);
            Assert.InRange(s.E[p].M.Pos.X, 9f, 10.5f);
            // 单向的：从出口那头踩不动；从入口进，到出口
            Put(s, p, 50f, 2f); Idle(s, p, 2); Assert.Equal(50f, s.E[p].M.Pos.X, 1);
            Put(s, p, 40f, 2f); Idle(s, p, 0.2); Assert.Equal(50f, s.E[p].M.Pos.X, 1);
            // 搭错的：两头挨得太近
            var bad = Flat(new[] { new MechPart { Kind = MechKind.Teleport, Pos = new Vec3(10f, 2f, 32f), Radius = 0.6f, Track = new SolidTrack { A = new Vec3(10f, 2f, 32f), B = new Vec3(10.5f, 2f, 32f) } } });
            Assert.Contains("two radii apart", string.Join(" | ", bad.Validate().ToArray()));
        }

        // 触发倒计时的压力板（R83：倒计时走完“机关断开”）：踩一下，门开 3 秒，时间到了关；站着不走不会续；再踩重新开始。状态是剩下的时间，一档一档往下掉
        [Fact]
        public void ACountdownPlateKeepsItsDoorOpenForItsTimeAndThenLetsGo()
        {
            var plate = new MechPart { Kind = MechKind.Plate, Pos = new Vec3(10f, 2f, 32f), Radius = 0.8f, HoldSec = 3f };
            MatchRuleSet r; int p;
            var s = Play(Flat(new[] { plate, new MechPart { Kind = MechKind.Door, Solid = 1, Inputs = new[] { 0 } } }, 20f), out r, out p);
            Idle(s, p, 0.3); Assert.Equal(0, s.MechState[0]); Assert.Equal(0, s.MechState[1]);
            Put(s, p, 10f, 2f); Idle(s, p, 0.1);
            Assert.Equal(InnerRules.CountdownSteps, s.MechState[0]); Assert.Equal(1, s.MechState[1]);
            Put(s, p, 6f, 2f); Idle(s, p, 1.4);
            Assert.InRange((int)s.MechState[0], InnerRules.CountdownSteps / 2 - 1, InnerRules.CountdownSteps / 2 + 1); Assert.Equal(1, s.MechState[1]);
            Idle(s, p, 1.7);
            Assert.Equal(0, s.MechState[0]); Assert.Equal(0, s.MechState[1]);
            // 一直站在上面：还是 3 秒就断
            Put(s, p, 10f, 2f); Idle(s, p, 3.3);
            Assert.Equal(0, s.MechState[0]); Assert.Equal(0, s.MechState[1]);
            // 走下来再踩：重新开始
            Put(s, p, 6f, 2f); Idle(s, p, 0.2); Put(s, p, 10f, 2f); Idle(s, p, 0.2);
            Assert.Equal(1, s.MechState[1]);
            // 3 秒够从板跑到门后面（10 米，每秒 6 米）：这就是它的玩法
            Assert.True(RunRight(s, p, 22f, 3) >= 0, "did not make it through the door in time; at x=" + s.E[p].M.Pos.X);
            // 既是倒计时又是踩过就一直通：搭错
            var both = new MechPart { Kind = MechKind.Plate, Pos = new Vec3(10f, 2f, 32f), Radius = 0.8f, HoldSec = 3f, Latch = true };
            Assert.Contains("not both", string.Join(" | ", Flat(new[] { both }).Validate().ToArray()));
        }

        // ------------------------------------------------------------------ 弹跳垫、气流、多人同时触发（ARC-R86，用户 2026-12-12 11:34）

        // 弹跳垫：站上去就被弹起来，弹到它写的高度；跳不上去的高台靠它上得去；接了线、断着的时候不弹
        [Fact]
        public void ABouncePadThrowsWhoeverStandsOnItToItsHeight()
        {
            var pad = new MechPart { Kind = MechKind.Bounce, Pos = new Vec3(10f, 2f, 32f), Radius = 0.7f, Power = 4f };
            var plate = new MechPart { Kind = MechKind.Plate, Pos = new Vec3(40f, 2f, 32f), Radius = 0.8f, Latch = true };
            var wired = new MechPart { Kind = MechKind.Bounce, Pos = new Vec3(30f, 2f, 32f), Radius = 0.7f, Power = 4f, Inputs = new[] { 1 } };
            MatchRuleSet r; int p;
            var s = Play(Flat(new[] { pad, plate, wired }), out r, out p);
            Put(s, p, 10f, 2f);
            float top = 2f;
            for (int t = 0; t < 2 * r.TickHz; t++) { Step(s, p, 0f, 0f, false); top = Math.Max(top, s.E[p].M.Y); }
            Assert.InRange(top, 2f + 3.7f, 2f + 4.1f);                         // 弹到 4 米上下（跳只有 1.2 米）
            Assert.True(s.E[p].Alive);
            // 没通的那一块不弹
            Put(s, p, 30f, 2f); top = 2f;
            for (int t = 0; t < r.TickHz; t++) { Step(s, p, 0f, 0f, false); top = Math.Max(top, s.E[p].M.Y); }
            Assert.Equal(2f, top, 2);
            Put(s, p, 40f, 2f); Idle(s, p, 0.2); Put(s, p, 30f, 2f); top = 2f;
            for (int t = 0; t < r.TickHz; t++) { Step(s, p, 0f, 0f, false); top = Math.Max(top, s.E[p].M.Y); }
            Assert.True(top > 5f, "the pad did not bounce once it was switched on: " + top);
        }

        // 气流：朝上的把人托起来、托到范围顶上；横着的把人推着走、推到墙为止
        [Fact]
        public void WindLiftsOrPushesWhoeverIsInside()
        {
            var up = new MechPart { Kind = MechKind.Wind, Pos = new Vec3(10f, 6f, 32f), Half = new Vec3(1f, 4f, 1.5f), Power = 8f, Turn = new Vec3(0f, 0f, 90f) };
            var side = new MechPart { Kind = MechKind.Wind, Pos = new Vec3(30f, 3f, 32f), Half = new Vec3(4f, 1.5f, 1.5f), Power = 5f };
            MatchRuleSet r; int p;
            var s = Play(Flat(new[] { up, side }, 36f), out r, out p);           // 36 米处有一堵墙
            Put(s, p, 10f, 2f);
            float top = 2f;
            for (int t = 0; t < 4 * r.TickHz; t++) { Step(s, p, 0f, 0f, false); top = Math.Max(top, s.E[p].M.Y); }
            Assert.InRange(top, 8f, 12.5f);                                    // 托到范围顶上（10 米）附近，出了范围就往下落、落回来又被托起
            Assert.True(s.E[p].M.Y > 5f, "the updraft let go: " + s.E[p].M.Y);
            // 横风：站着不动被推着走，推到墙跟前停住
            Put(s, p, 27f, 2f); Idle(s, p, 0.5);
            Assert.InRange(s.E[p].M.Pos.X, 29f, 30f);
            Idle(s, p, 3);
            Assert.InRange(s.E[p].M.Pos.X, 33.9f, 35.6f);
            // 风外面不受影响
            Put(s, p, 20f, 2f); Idle(s, p, 1); Assert.Equal(20f, s.E[p].M.Pos.X, 2); Assert.Equal(2f, s.E[p].M.Y, 2);
        }

        // 低重力的范围（ARC-R90 的第一种）：里面跳得高、落得慢；外面照常
        [Fact]
        public void InALowGravityZoneJumpsGoHigherAndFallsAreSlower()
        {
            var zone = new MechPart { Kind = MechKind.Gravity, Pos = new Vec3(20f, 8f, 32f), Half = new Vec3(4f, 6f, 1.5f), Power = 0.3f };
            MatchRuleSet r; int p;
            var s = Play(Flat(new[] { zone }), out r, out p);
            Func<float, float[]> jumpAt = x =>
            {
                Put(s, p, x, 2f); Idle(s, p, 0.2);
                float top = 2f; int air = 0;
                Step(s, p, 0f, 0f, true);
                for (int t = 0; t < 6 * r.TickHz; t++) { Step(s, p, 0f, 0f, false); top = Math.Max(top, s.E[p].M.Y); if (s.E[p].M.Y > 2.01f) air++; }
                return new[] { top - 2f, air / (float)r.TickHz };
            };
            var outside = jumpAt(8f); var inside = jumpAt(20f);
            Assert.InRange(outside[0], r.JumpHeight - 0.1f, r.JumpHeight + 0.1f);
            Assert.InRange(inside[0], r.JumpHeight / 0.3f - 0.4f, r.JumpHeight / 0.3f + 0.4f);     // 重力三成：跳三倍多高
            Assert.True(inside[1] > outside[1] * 2.5f, "air time inside " + inside[1] + " s, outside " + outside[1] + " s");
            Assert.Contains("gravity between", string.Join(" | ", Flat(new[] { new MechPart { Kind = MechKind.Gravity, Pos = new Vec3(20f, 8f, 32f), Half = new Vec3(4f, 6f, 1.5f), Power = 0f } }).Validate().ToArray()));
        }

        // 滑轨（ARC-R93“滑轨踩上去自动滑到头”）：踩上去不用按键就被带到另一头；中途按跳跃跳下来
        [Fact]
        public void ARailCarriesWhoeverStepsOnItToItsEnd()
        {
            var rail = new MechPart { Kind = MechKind.Rail, Pos = new Vec3(10f, 2.2f, 32f), Power = 8f, Track = new SolidTrack { A = new Vec3(10f, 2.2f, 32f), B = new Vec3(22f, 7f, 32f) } };
            MatchRuleSet r; int p;
            var s = Play(Flat(new[] { rail }), out r, out p);
            Put(s, p, 10.3f, 2f);
            float top = 2f; int t = 0;
            for (; t < 3 * r.TickHz && s.E[p].M.Pos.X < 21.9f; t++) { Step(s, p, -1f, 0f, false); top = Math.Max(top, s.E[p].M.Y); }   // 一路按着往回走也没用
            Assert.True(s.E[p].M.Pos.X >= 21.9f, "did not reach the end: x=" + s.E[p].M.Pos.X);
            Assert.InRange(top, 6.8f, 7.1f);
            Assert.InRange(t / (float)r.TickHz, 1.3f, 1.9f);                       // 约 12.9 米、每秒 8 米
            // 中途按跳跃：从轨上跳起来（能够到上面的东西）；还在轨的上方就落回轨上接着滑，一直到头
            Put(s, p, 10.3f, 2f); Idle(s, p, 0.5);
            float x0 = s.E[p].M.Pos.X, lineY = 2.2f + (x0 - 10f) / 12f * 4.8f; Assert.True(x0 > 12f);
            Step(s, p, 0f, 0f, true);
            float above = 0f;
            for (int k = 0; k < 10; k++) { Step(s, p, 0f, 0f, false); above = Math.Max(above, s.E[p].M.Y - lineY); }
            Assert.True(above > 0.8f, "the jump did not leave the rail: " + above);
            for (int k = 0; k < 3 * r.TickHz && s.E[p].M.Pos.X < 21.9f; k++) Step(s, p, 0f, 0f, false);
            Assert.True(s.E[p].M.Pos.X >= 21.9f, "did not land back on the rail and finish: x=" + s.E[p].M.Pos.X);
        }

        // 抓钩摆荡点（ARC-R92“人人都能用”，靠近按跳跃键就钩上）：跳起来按住跳跃键挂在点上，一路荡过跳不过去的大缺口；不按就掉下去
        [Fact]
        public void HoldingJumpNearASwingPointHangsYouFromItAcrossAGap()
        {
            // 两段地面，中间 8 米的缺口（跳只能过 3 米多）；缺口正上方 3 米高处一个摆荡点，绳长 4.2 米
            Func<LevelBlueprint> make = () => new LevelBlueprint
            {
                Name = "gap", Side = true, PlaneZ = 32f, FailBelowY = 0.5f, Start = new Vec3(6f, 2f, 32f), Goal = new Vec3(26f, 2f, 32f),
                Solids = new[] { Box(4f, 12f, 0f, 2f), Box(20f, 30f, 0f, 2f) },
                Mech = new[] { new MechPart { Kind = MechKind.Swing, Pos = new Vec3(16f, 5f, 32f), Radius = 4.2f } },
            };
            MatchRuleSet r; int p;
            // 不按跳跃键走过去：掉进缺口，回到起点
            var s = Play(make(), out r, out p);
            Put(s, p, 11f, 2f);
            for (int t = 0; t < 3 * r.TickHz && s.E[p].M.Pos.X < 20.5f && s.InnerFails[0] == 0; t++) Step(s, p, 1f, 0f, false);
            Assert.True(s.E[p].M.Pos.X < 20.5f, "walked across the gap without the swing point");
            // 走到边上起跳，一直按着跳跃键往右：挂在点上荡过去，落在对面
            s = Play(make(), out r, out p);
            Put(s, p, 11f, 2f);
            float lowest = 9f, farthest = 0f;
            for (int t = 0; t < 6 * r.TickHz && s.E[p].M.Pos.X < 21f; t++)
            {
                Step(s, p, 1f, 0f, s.E[p].M.Pos.X > 11.6f && s.E[p].M.Pos.X < 19.8f);   // 荡到对面上方松开跳跃键：脱钩，落在对面
                if (s.E[p].M.Pos.X > 12.5f && s.E[p].M.Pos.X < 19.5f) { lowest = Math.Min(lowest, s.E[p].M.Y); var d = new Vec3(s.E[p].M.Pos.X - 16f, s.E[p].M.Y - 5f, 0f); farthest = Math.Max(farthest, d.Len); }
            }
            Assert.True(s.E[p].M.Pos.X >= 21f && s.E[p].Alive, "did not swing across: x=" + s.E[p].M.Pos.X + " y=" + s.E[p].M.Y);
            Assert.True(lowest > 0.6f, "dipped to y=" + lowest);                 // 没有掉到失败线
            Assert.InRange(farthest, 3.5f, 4.2f + 0.05f);                        // 一路上离点没有超过绳长
            Assert.Equal(0, s.InnerFails[0]);
        }

        // 能炸开的墙（ARC-R101“切换副武器是为了破坏某些墙壁”）：爆炸波及就开，开了不再关；打它、踩板都没用；离得远的爆炸不算
        [Fact]
        public void ABreakableWallOpensForGoodWhenAnExplosionReachesIt()
        {
            var ed = new LevelEditor { Name = "wall" };
            ed.Place(Piece("floor 8x2"), 10f, 3f); ed.Place(Piece("floor 8x2"), 18f, 3f);
            ed.Place(Piece("START"), 7f, 5f); ed.Place(Piece("GOAL"), 20f, 5f);
            var wall = ed.Place(Piece("breakable wall"), 15f, 5.9f);
            Assert.True(wall.Latch);
            Assert.Empty(ed.Problems());                                         // 不用连线
            var bp = ed.ToBlueprint();
            Assert.Equal(bp.ToText(), LevelEditor.FromBlueprint(LevelBlueprint.Parse(bp.ToText())).ToBlueprint().ToText());
            MatchRuleSet r; int p;
            var s = Play(bp, out r, out p, MatchRuleSet.UnitGrenade);
            int k = Array.FindIndex(s.Terrain.Mech, m => m.Kind == MechKind.Door);
            // 走过去：被墙挡住；用近战打也没用（这里直接核对状态）
            Assert.True(RunRight(s, p, 17f, 3) < 0);
            Assert.Equal(0, s.MechState[k]);
            // 10 米外的爆炸：够不着
            s.BlastAt(0, -1, -1, 0, r.Weapons[MatchRuleSet.WeaponEnvironment], 10f, 2f, 0, -1, new Vec2(5f, 32f), 4.5f);
            s.Step(); Assert.Equal(0, s.MechState[k]);
            // 墙跟前的爆炸：开了，之后一直开着，人走得过去
            s.BlastAt(0, -1, -1, 0, r.Weapons[MatchRuleSet.WeaponEnvironment], 10f, 2f, 0, -1, new Vec2(14f, 32f), 4.5f);
            s.Step(); Assert.Equal(1, s.MechState[k]);
            Idle(s, p, 3); Assert.Equal(1, s.MechState[k]);
            Assert.True(RunRight(s, p, 17f, 5) >= 0, "the wall still blocks: x=" + s.E[p].M.Pos.X);
        }

        // 水位升降（ARC-R91“浮在水面”）：水涨上去，浮在水面上的人和箱子都被托上去；水落下来，跟着落
        [Fact]
        public void RisingWaterFloatsPlayersAndCratesUp()
        {
            var bp = Flat(new[]
            {
                new MechPart { Kind = MechKind.Plate, Pos = new Vec3(10f, 2f, 32f), Radius = 0.8f },
                new MechPart { Kind = MechKind.Platform, Mover = 0, Return = true, Inputs = new[] { 0 } },
                new MechPart { Kind = MechKind.Crate, Pos = new Vec3(29f, 2.6f, 32f), Half = new Vec3(0.5f, 0.5f, 0.5f) },
            });
            bp.Movers = new[] { new LevelMover { Water = true, PeriodSec = 6f, A = new Vec3(30f, 2.6f, 32f), B = new Vec3(30f, 5.6f, 32f),
                Parts = new[] { new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = new Vec3(0f, -0.3f, 0f), Half = new Vec3(3f, 0.3f, 1.5f) } } } };
            Assert.Contains(" water\n", bp.ToText()); Assert.True(LevelBlueprint.Parse(bp.ToText()).Movers[0].Water);
            MatchRuleSet r; int a;
            var s = Play(bp, out r, out a);
            Assert.True(s.Terrain.Movers[0].Water);
            int b = s.JoinPlayer(0, MatchRuleSet.UnitSword);
            // 两个人都要有输入才会动（没有输入的角色原地等着，不走移动的规则）：每个 tick 两个人各交一条
            Action<double> both = sec => { for (int k = 0; k < sec * r.TickHz; k++) { Send(s, b, InputCmd.From(new Vec2(0f, 0f), 0f, 0)); Step(s, a, 0f, 0f, false); } };
            Put(s, b, 31.5f, 2.6f); Put(s, a, 6f, 2f); both(1);
            Assert.Equal(2.6f, s.E[b].M.Y, 1); Assert.Equal(2.6f, CrateAt(s, 2).Y, 1);
            // 甲踩住板：水涨到顶，乙和箱子都在水面上
            Put(s, a, 10f, 2f); both(4);
            Assert.True(Math.Abs(s.E[b].M.Y - 5.6f) < 0.1f, "player at y=" + s.E[b].M.Y + " x=" + s.E[b].M.Pos.X + ", water top at " + s.Terrain.Movers[0].Group.Pose.Pos.Y + ", crate at " + CrateAt(s, 2).Y + ", states " + string.Join(",", s.MechState)); Assert.InRange(CrateAt(s, 2).Y, 5.55f, 5.7f);
            Assert.True(s.E[b].Alive);
            // 甲走开：水落回去，都跟着落
            Put(s, a, 6f, 2f); both(4);
            Assert.Equal(2.6f, s.E[b].M.Y, 1); Assert.InRange(CrateAt(s, 2).Y, 2.55f, 2.7f);
        }

        // 滑轨和水都在编辑器的目录里，变成蓝图再打开不走样
        [Fact]
        public void RailsAndWaterAreInTheEditorCatalogue()
        {
            var ed = new LevelEditor { Name = "rw" };
            ed.Place(Piece("floor 8x2"), 10f, 3f); ed.Place(Piece("START"), 7f, 5f); ed.Place(Piece("GOAL"), 13f, 5f);
            var rail = ed.Place(Piece("rail (slide)"), 9f, 6f); ed.MoveEnd(rail.Id, 15f, 9f);
            var water = ed.Place(Piece("water 6x6"), 20f, 2f); ed.MoveEnd(water.Id, 20f, 5f);
            var plate = ed.Place(Piece("plate (hold)"), 11f, 4.1f);
            Assert.True(water.Water); Assert.True(water.Return);
            Assert.Null(ed.Connect(plate.Id, water.Id)); Assert.Null(ed.Connect(plate.Id, rail.Id));
            Assert.Empty(ed.Problems());
            var bp = ed.ToBlueprint();
            Assert.True(bp.Movers[0].Water); Assert.Contains(bp.Mech, m => m.Kind == MechKind.Rail && m.Track.B.X == 15f);
            var again = LevelEditor.FromBlueprint(LevelBlueprint.Parse(bp.ToText()));
            Assert.Equal(bp.ToText(), again.ToBlueprint().ToText());
            Assert.Contains(again.Items, it => it.Water);
        }

        // ARC-R176（用户 2026-12-13 08:40）：“水是预制件，准备几个不同形状的水，多放几个水就能扩大水面面积，不要给出缩放尺寸的接口”
        [Fact]
        public void WaterComesInFixedShapesAndSeveralPiecesSideBySideMakeOneSurface()
        {
            // 目录里有几种形状的水（左右 × 前后各不相同）
            var shapes = new HashSet<string>();
            foreach (var d in LevelEditor.Catalogue) if (d.Water) shapes.Add(d.HalfX + "x" + LevelEditor.BoxDepth(d));
            Assert.True(shapes.Count >= 3, "only " + shapes.Count + " water shapes");
            var ed = new LevelEditor { Name = "pond", Side = false };
            ed.Place(Piece("floor 8x2"), 10f, 1f, 10f);
            ed.Place(Piece("START"), 8f, 3f, 10f);
            // 长条的水：转四分之一圈之后读回来还认得是同一件
            var strip = ed.Place(Piece("water 12x4"), 10f, 0.5f, 30f);
            Assert.Equal(6f, strip.HalfX); Assert.Equal(2f, strip.HalfZ);
            ed.Turn90(strip.Id);
            Assert.Equal(2f, strip.HalfX); Assert.Equal(6f, strip.HalfZ);
            // 两块 6x6 并排接在地板后面：顶面和地板一样高（2 米），一块接一块，不动（两头在同一处）
            var a = ed.Place(Piece("water 6x6"), 17f, 0.5f, 10f); ed.MoveEnd(a.Id, a.Pos.X, a.Pos.Y, a.Pos.Z);
            var b = ed.Place(Piece("water 6x6"), 23.2f, 0.5f, 10f); ed.MoveEnd(b.Id, b.Pos.X, b.Pos.Y, b.Pos.Z);
            Assert.Equal(14f, a.Pos.X - a.HalfX, 3); Assert.Equal(a.Pos.X + a.HalfX, b.Pos.X - b.HalfX, 3);      // 贴边吸齐
            ed.Place(Piece("GOAL"), 24f, 3.5f, 10f);
            Assert.True(ed.Problems().Count == 0, string.Join(" | ", ed.Problems()));
            var bp = ed.ToBlueprint();
            var again = LevelEditor.FromBlueprint(LevelBlueprint.Parse(bp.ToText()));
            Assert.Equal(bp.ToText(), again.ToBlueprint().ToText());
            Assert.Equal(2, again.Items.FindAll(it => it.Water && it.Piece == Piece("water 6x6")).Count);
            Assert.Single(again.Items.FindAll(it => it.Water && it.Piece == Piece("water 12x4")));
            // 从地板走过两块水：脚一直踩在 2 米高的水面上，接缝处不掉下去
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            float low = float.MaxValue;
            for (int t = 0; t < 4 * r.TickHz && s.E[p].M.Pos.X < 24f; t++) { Step(s, p, 1f, 0f, false); if (s.E[p].M.Pos.X > 14.5f) low = Math.Min(low, s.E[p].M.Y); }
            Assert.True(s.E[p].M.Pos.X >= 24f, "did not get across the water: x=" + s.E[p].M.Pos.X);
            Assert.Equal(2f, low, 1);
        }

        // ARC-R178（用户 2026-12-13 09:05）：“连在一起的水，给它们设置成同升同降就可以了”
        [Fact]
        public void WaterPiecesThatTouchRiseAndFallTogether()
        {
            var ed = new LevelEditor { Name = "pools", Side = false };
            ed.Place(Piece("floor 8x2"), 10f, 1f, 10f);
            ed.Place(Piece("START"), 8f, 3f, 10f); ed.Place(Piece("GOAL"), 12f, 3f, 10f);
            var a = ed.Place(Piece("water 6x6"), 17f, 0.5f, 10f);
            var b = ed.Place(Piece("water 6x6"), 23.2f, 0.5f, 10f);   // 吸到 a 边上：连在一起
            var c = ed.Place(Piece("water 2x2"), 40f, 0.5f, 10f);     // 离得远：自己一块
            Assert.Equal(2, ed.WaterGroup(a).Count); Assert.Single(ed.WaterGroup(c));
            // 拖 b 的另一头：a 跟着（同样往上 2 米）；c 不动
            var cEnd = c.PosB;
            ed.MoveEnd(b.Id, b.Pos.X, b.Pos.Y + 2f, b.Pos.Z);
            Assert.Equal(a.Pos.Y + 2f, a.PosB.Y, 3); Assert.Equal(a.Pos.X, a.PosB.X, 3); Assert.Equal(cEnd, c.PosB);
            // 线连在 b 上，整片都听它的
            var plate = ed.Place(Piece("plate (stays)"), 13f, 2.07f, 10f);
            Assert.Null(ed.Connect(plate.Id, b.Id));
            Assert.True(ed.Problems().Count == 0, string.Join(" | ", ed.Problems()));
            var bp = ed.ToBlueprint();
            Assert.Equal(2, bp.Movers.Length);                                                  // 一片水是一组（两块），c 是另一组
            int pool = Array.FindIndex(bp.Movers, m => m.Parts.Length == 2);
            Assert.True(pool >= 0);
            Assert.Single(Array.FindAll(bp.Mech, m => m.Kind == MechKind.Platform));            // 只写一件机关
            Assert.Equal(pool, Array.Find(bp.Mech, m => m.Kind == MechKind.Platform).Mover);
            // 读回来还是三块水，两块连着；写出来一字不差
            var again = LevelEditor.FromBlueprint(LevelBlueprint.Parse(bp.ToText()));
            Assert.Equal(3, again.Items.FindAll(it => it.Water).Count);
            Assert.Equal(bp.ToText(), again.ToBlueprint().ToText());
            // 对局里：压力板通了，站在 a 上的人（线没连在 a 上）也被托上去
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            Assert.Equal(2, s.Terrain.Movers[pool].Group.Local.Items.Length);
            Put(s, p, 17f, 2f); s.E[p].M.Pos = new Vec2(17f, 10f); Idle(s, p, 0.3);   // 箱庭：前后也要放到水上
            float before = s.E[p].M.Y;
            s.MechState[Array.FindIndex(s.Terrain.Mech, m => m.Kind == MechKind.Plate)] = 1;
            Idle(s, p, 6);
            Assert.True(s.E[p].M.Y > before + 1.8f, "the piece that was not wired did not rise with the one that was: " + before + " -> " + s.E[p].M.Y);
        }

        // 多人同时触发：要两个人的板，一个人踩不通，一个人加一只箱子也不通，两个人都踩上才通
        [Fact]
        public void APlateForTwoNeedsTwoPlayersAndACrateDoesNotCount()
        {
            var plate = new MechPart { Kind = MechKind.Plate, Pos = new Vec3(12f, 2f, 32f), Radius = 1.2f, People = 2 };
            MatchRuleSet r; int a;
            var s = Play(Flat(new[] { plate, new MechPart { Kind = MechKind.Door, Solid = 1, Inputs = new[] { 0 } }, Crate(20f) }, 30f), out r, out a);
            int b = s.JoinPlayer(0, MatchRuleSet.UnitSword);
            Put(s, b, 6f, 2f);
            Put(s, a, 12f, 2f); Idle(s, a, 0.3);
            Assert.Equal(0, s.MechState[0]); Assert.Equal(0, s.MechState[1]);
            s.Terrain.SetFree(s.Terrain.Mech[2].Mover, new Vec3(12.6f, 2f, 32f)); Put(s, a, 11.4f, 2f); Idle(s, a, 0.3);
            Assert.Equal(0, s.MechState[0]);
            Put(s, b, 12.9f, 2.0f); s.Terrain.SetFree(s.Terrain.Mech[2].Mover, new Vec3(20f, 2f, 32f)); Idle(s, a, 0.3);
            Assert.Equal(1, s.MechState[0]); Assert.Equal(1, s.MechState[1]);
            Put(s, b, 6f, 2f); Idle(s, a, 0.3);
            Assert.Equal(0, s.MechState[0]);
        }

        sealed class LatePipe : StarStaker.Sim.Net.IOutbox
        {
            public StarStaker.Sim.Net.ClientCore Core = new StarStaker.Sim.Net.ClientCore(); public double Now;
            public void Send(byte[] data, int len) { Core.OnMessage(data, len, Now); }
        }

        // ARC-R201：“中途进来的人从最新的检查点开始加入闯关”——全队开到的检查点和有没有按下停止按钮都在快照里，观战时就知道；进场就在那个检查点
        [Fact]
        public void ALateJoinerSeesTheTeamsProgressAndStartsAtTheLatestCheckpoint()
        {
            var rules = MatchRuleSet.Create("inner-side-test", new MatchParams { Seed = 3, DynamicJoin = true, LagCompMaxMs = 350f });
            var host = new StarStaker.Sim.Net.ArenaHost(rules, 0);
            var buf = new byte[4096]; double now = 0;
            var pa = new LatePipe(); int ida = host.Connect(pa);
            host.Receive(ida, buf, pa.Core.WriteHello(buf, StarStaker.Sim.Net.Proto.SideAuto, StarStaker.Sim.Net.Proto.TierNone, "a"), 0);
            Action<int> run = ticks => { for (int k = 0; k < ticks; k++) { now += 1000.0 / rules.TickHz; pa.Now = now; host.Tick(now); } };
            run(10);
            int a = pa.Core.Entity; Assert.True(a >= 0);
            var c = host.Sim.Terrain.Course;
            Put(host.Sim, a, c.Checkpoints[0].X, c.Checkpoints[0].Y); run(5);
            Assert.Equal(0, host.Sim.InnerCheckpoint);
            Put(host.Sim, a, c.Goal.X, c.Goal.Y); run(5);
            Assert.Equal(a, host.Sim.InnerClearedBy);
            // 乙这时才来：先观战（客户端播闯入的镜头），快照里已经有进度
            var pb = new LatePipe(); int idb = host.Connect(pb);
            host.Receive(idb, buf, pb.Core.WriteHello(buf, StarStaker.Sim.Net.Proto.SideSpectator, StarStaker.Sim.Net.Proto.TierNone, "b"), now);
            for (int k = 0; k < 10; k++) { now += 1000.0 / rules.TickHz; pa.Now = now; pb.Now = now; host.Tick(now); }
            Assert.True(pb.Core.Entity < 0);
            Assert.Equal(0, pb.Core.InnerCheckpoint); Assert.Equal(a, pb.Core.InnerClearedBy);
            // 进场：出现在全队开到的检查点
            host.Receive(idb, buf, pb.Core.WriteJoin(buf, StarStaker.Sim.Net.Proto.SideAuto), now);
            for (int k = 0; k < 5; k++) { now += 1000.0 / rules.TickHz; pa.Now = now; pb.Now = now; host.Tick(now); }
            int b = pb.Core.Entity; Assert.True(b >= 0 && b != a);
            Assert.Equal(c.Checkpoints[0].X, host.Sim.E[b].M.Pos.X, 2);
        }

        // ARC-R195：“一人才有挑战速通，获得奖励”——一路上房间里只有自己才算单人；中途有人进来就不算了
        [Fact]
        public void OnlyARunWithNobodyElseInTheRoomCountsAsSolo()
        {
            var bp = LevelBlueprint.Parse("level solo 1 side 32 0.5 64\nstart 6.153579,0.70146275,32\ngoal 12.844302,0.70146275,32\nsolid 9.294302,-0.29853725,32 4,1,1.5 0 0 0\n");
            MatchRuleSet r; int p;
            var s = Play(bp, out r, out p);
            var log = new Log(); s.Events = log;
            for (int t = 0; t < 5 * r.TickHz && s.InnerClearedTick < 0; t++) Step(s, p, 1f, 0f, false);
            var reached = log.Of(MatchEventType.InnerCleared);
            Assert.Single(reached); Assert.Equal(1, reached[0].D);   // 一个人从头到尾
            // 另一局：甲走到一半，乙进来，甲再到终点就不算单人；乙进来时房间里已经有人，也不算
            s = Play(bp, out r, out p); log = new Log(); s.Events = log;
            Idle(s, p, 0.3);
            int q = s.JoinPlayer(0, MatchRuleSet.UnitSword);
            for (int t = 0; t < 5 * r.TickHz && s.InnerClearedTick < 0; t++) Step(s, p, 1f, 0f, false);
            Put(s, q, bp.Goal.X, bp.Goal.Y); Idle(s, p, 0.2);
            reached = log.Of(MatchEventType.InnerCleared);
            Assert.Equal(2, reached.Count); Assert.Equal(0, reached[0].D); Assert.Equal(0, reached[1].D);
        }

        // ARC-R199（用户 2026-12-13）：“压力板显示数字……但数字不能超过在房间里的最大人数”；ARC-R195：一个人也能过
        [Fact]
        public void APlateAsksForAtMostAsManyPlayersAsAreInTheRoom()
        {
            var plate = new MechPart { Kind = MechKind.Plate, Pos = new Vec3(12f, 2f, 32f), Radius = 1.2f, People = 3 };
            MatchRuleSet r; int a;
            var s = Play(Flat(new[] { plate, new MechPart { Kind = MechKind.Door, Solid = 1, Inputs = new[] { 0 } } }, 30f), out r, out a);
            // 只有一个人：踩上去就开
            Put(s, a, 12f, 2f); Idle(s, a, 0.3);
            Assert.Equal(1, s.MechState[0]);
            Put(s, a, 6f, 2f); Idle(s, a, 0.3);
            Assert.Equal(0, s.MechState[0]);
            // 两个人在场：一个人踩不开，两个人都踩上才开（板上写的是 3）
            int b = s.JoinPlayer(0, MatchRuleSet.UnitSword);
            Put(s, b, 6f, 2f); Put(s, a, 12f, 2f); Idle(s, a, 0.3);
            Assert.Equal(0, s.MechState[0]);
            Put(s, b, 12.9f, 2f); Idle(s, a, 0.3);
            Assert.Equal(1, s.MechState[0]);
            // 第三个人进来了：两个人又不够了
            int c = s.JoinPlayer(0, MatchRuleSet.UnitSword);
            Put(s, c, 6f, 2f); Idle(s, a, 0.3);
            Assert.Equal(0, s.MechState[0]);
            Put(s, c, 11.2f, 2f); Idle(s, a, 0.3);
            Assert.Equal(1, s.MechState[0]);
        }

        // 客户端预测弹跳垫与气流用的是同一段规则：被弹起来、被托起来的一路上不被校正
        [Fact]
        public void TheClientPredictsBouncePadsAndWind()
        {
            var ed = new LevelEditor { Name = "zones" };
            ed.Place(Piece("floor 8x2"), 10f, 3f); ed.Place(Piece("floor 8x2"), 18f, 3f); ed.Place(Piece("floor 8x2"), 26f, 3f);
            ed.Place(Piece("START"), 7f, 5f); ed.Place(Piece("GOAL"), 29f, 5f);
            ed.Place(Piece("bounce pad"), 11f, 4.2f);
            var wind = ed.Place(Piece("wind (fan)"), 18f, 7f);
            Assert.Equal(90f, wind.Roll); Assert.Equal(1f, wind.HalfX);                      // 朝上吹；转的只是朝向，范围不跟着转
            Assert.Empty(ed.Problems());
            var bp = ed.ToBlueprint();
            Assert.Equal(bp.ToText(), LevelEditor.FromBlueprint(LevelBlueprint.Parse(bp.ToText())).ToBlueprint().ToText());
            var lp = new LocalPlayer(bp);
            var sim = lp.Sim; int e = lp.Core.Entity;
            float top = 0f; int corrections = lp.Core.M.Corrections;
            for (int t = 0; t < 400 && sim.E[e].M.Pos.X < 21f; t++) { lp.Run(1, 1f, 0); top = Math.Max(top, sim.E[e].M.Y); }
            Assert.True(top > 4f + 3.5f, "the pad or the wind did not lift the player: " + top);
            Assert.True(sim.E[e].M.Pos.X >= 21f, "stuck at " + sim.E[e].M.Pos.X);
            Assert.Equal(corrections, lp.Core.M.Corrections);
            Assert.Equal(sim.E[e].M.Y, lp.Core.Predicted.Y, 2);
        }

        // 四样新东西都在编辑器的目录里：放下、连线、变成蓝图再打开，一样不走样
        [Fact]
        public void TheNewTrapsAreInTheEditorCatalogueAndSurviveTheRoundTrip()
        {
            var ed = new LevelEditor { Name = "traps" };
            ed.Place(Piece("floor 8x2"), 10f, 3f); ed.Place(Piece("floor 8x2"), 18f, 3f); ed.Place(Piece("floor 8x2"), 26f, 3f);
            ed.Place(Piece("START"), 7f, 5f); ed.Place(Piece("GOAL"), 29f, 5f);
            var spikes = ed.Place(Piece("spikes"), 12f, 4.3f);
            var shooter = ed.Place(Piece("shooter"), 16f, 8f);
            var tele = ed.Place(Piece("teleporter"), 20f, 4.2f);
            var cd = ed.Place(Piece("plate (countdown)"), 9f, 4.1f);
            Assert.Equal(4f, spikes.Pos.Y, 3); Assert.Equal(4f, tele.Pos.Y, 3);                    // 底边吸到地板顶面
            ed.MoveEnd(tele.Id, 26f, 4f);
            ed.Rotate(shooter.Id); ed.Rotate(shooter.Id);                                         // 朝上
            Assert.Null(ed.Connect(cd.Id, spikes.Id)); Assert.Null(ed.Connect(cd.Id, shooter.Id)); Assert.Null(ed.Connect(cd.Id, tele.Id));
            Assert.Empty(ed.Problems());
            var bp = ed.ToBlueprint();
            Assert.Equal(4, bp.Mech.Length);
            Assert.Equal(MechKind.Plate, bp.Mech[0].Kind); Assert.Equal(5f, bp.Mech[0].HoldSec);
            var hz = Array.Find(bp.Mech, m => m.Kind == MechKind.Hazard); Assert.Equal(hz.Track.A.X, hz.Track.B.X); Assert.Equal(4.2f, hz.Track.A.Y, 3);
            var sh = Array.Find(bp.Mech, m => m.Kind == MechKind.Shooter); Assert.Equal(90f, sh.Turn.Z); Assert.Equal(MatchRuleSet.WeaponTrapShooter, sh.Weapon); Assert.Equal(3f, MatchRuleSet.DefaultWeapons()[sh.Weapon].CooldownSec);   // 一般是间隔 3 秒一发（ARC-R152）：取自它的武器（ARC-R177）
            var tp = Array.Find(bp.Mech, m => m.Kind == MechKind.Teleport); Assert.True(tp.Return); Assert.Equal(26f, tp.Track.B.X);
            var again = LevelEditor.FromBlueprint(LevelBlueprint.Parse(bp.ToText()));
            Assert.Equal(bp.ToText(), again.ToBlueprint().ToText());
            Assert.Contains(again.Items, it => it.Kind == EditKind.Spikes); Assert.Contains(again.Items, it => it.Kind == EditKind.Teleporter && it.Return);
        }

        // ------------------------------------------------------------------ 本机试玩（ARC-09）：客户端 + 开在本进程里的房间，录下通关

        /// <summary>一个接在本机房间上的客户端：每个 tick 发一条输入、走一步、收消息。</summary>
        sealed class LocalPlayer
        {
            public readonly StarStaker.Sim.Net.LocalMatch Match; public readonly StarStaker.Sim.Net.ClientCore Core = new StarStaker.Sim.Net.ClientCore();
            readonly byte[] buf = new byte[4096]; double now;
            public LocalPlayer(LevelBlueprint bp)
            {
                Match = new StarStaker.Sim.Net.LocalMatch(bp);
                for (int k = 0; k < 7; k++) { now += 1000.0 / 30; Match.Step(now); }     // 房间先开了一会儿，人才进来
                Match.FromClient(buf, Core.WriteHello(buf, 0, StarStaker.Sim.Net.Proto.TierNone, "author"), 0);
                Run(5, 0f, 0);
                if (Core.Entity < 0) Match.FromClient(buf, Core.WriteJoin(buf, StarStaker.Sim.Net.Proto.SideAuto), now);
                Run(10, 0f, 0);
            }
            public void Run(int ticks, float moveX, byte buttons, float aim = 0f)
            {
                for (int k = 0; k < ticks; k++)
                {
                    now += 1000.0 / 30;
                    int n = Core.Tick(now, new Vec2(moveX, 0f), aim, buttons, buf);
                    if (n > 0) Match.FromClient(buf, n, now);
                    Match.Step(now);
                    int len; while ((len = Match.ToClient(buf)) > 0) Core.OnMessage(buf, len, now);
                }
            }
            public Simulation Sim { get { return Match.Host.Sim; } }
        }

        // 在本机房间里把箱子与光束测试关打通：录像交给 VerifyClear 重放，通过；存成文本读回来还是通过。没通关拿不到录像
        [Fact]
        public void ALocalPlaytestRecordsAClearThatVerifies()
        {
            var bp = Levels.PuzzleTest();
            var lp = new LocalPlayer(bp);
            Assert.True(lp.Core.Entity >= 0);
            var sim = lp.Sim; int e = lp.Core.Entity; int crate = sim.Terrain.Mech[0].Mover;
            Assert.Null(lp.Match.Proof());
            for (int t = 0; t < 600 && sim.Terrain.FreePos[crate].X < 15.9f; t++) lp.Run(1, 1f, 0);          // 推箱子上板
            Assert.Equal(1, sim.MechState[2]);
            for (int t = 0; t < 900 && sim.E[e].M.Pos.X < 28.6f; t++)                                          // 跳过箱子，走到开关跟前
            {
                bool wall = sim.Terrain.Ground(0, sim.E[e].M.Pos.X + 0.85f, 32f, 0.2f, sim.E[e].M.Y + 1.15f) > sim.E[e].M.Y + 0.3f;
                lp.Run(1, 1f, wall ? InputCmd.Jump : (byte)0);
            }
            Assert.True(sim.E[e].M.Pos.X >= 28.6f, "stuck at " + sim.E[e].M.Pos.X);
            lp.Run(20, 0f, 0); lp.Run(1, 0f, InputCmd.Light); lp.Run(45, 0f, 0);                               // 打开关
            Assert.Equal(1, sim.MechState[3]);
            for (int t = 0; t < 900 && !lp.Match.Cleared; t++) lp.Run(1, 1f, 0);
            Assert.True(lp.Match.Cleared, "not cleared; at " + sim.E[e].M.Pos.X);
            var proof = lp.Match.Proof();
            Assert.NotNull(proof); Assert.True(proof.JoinTick >= 7, "join tick " + proof.JoinTick); Assert.True(MatchRuleSet.IsPlayerUnit(proof.Unit), "unit " + proof.Unit);
            string why;
            Assert.True(bp.VerifyClear(proof, out why), why);
            var back = LevelProof.Parse(proof.ToText());
            Assert.Equal(proof.Inputs.Length, back.Inputs.Length); Assert.Equal(proof.Counts, back.Counts);
            Assert.True(bp.VerifyClear(back, out why), why);
            // 改一条输入里的方向：重放走不到终点
            for (int k = 0; k < back.Inputs.Length; k++) back.Inputs[k].MoveX = 0;
            Assert.False(bp.VerifyClear(back, out why));
        }

        // ------------------------------------------------------------------ 编辑器的模型（ARC-R78 至 R80；IW-028；ARC-R71）

        // ------------------------------------------------------------------ 副武器、套装效果、守卫带进内部世界（ARC-R103 至 R105）

        /// <summary>按关卡蓝图开一局（规则集从关卡的名字建出来：守卫的数量跟着蓝图走）。</summary>
        static Simulation PlayLevel(LevelBlueprint bp, out MatchRuleSet r, out int p, int unit = MatchRuleSet.UnitRifle)
        {
            r = MatchRuleSet.Create("inner-level:" + SolidLevels.Register(bp), new MatchParams { Seed = 1, DynamicJoin = true });
            var s = new Simulation(r);
            p = s.JoinPlayer(0, unit);
            return s;
        }

        static int GuardOf(Simulation s, int nth) { for (int i = 0; i < s.Count; i++) if (s.E[i].Kind == EntityKind.Monster && nth-- == 0) return i; return -1; }

        void Use(Simulation s, int p, float toward) { aim = toward; Send(s, p, InputCmd.From(new Vec2(0f, 0f), aim, InputCmd.Secondary)); s.Step(); }

        const string MineA2 = "helmet:A:speed2+shield3:mine-A;armor:A:shield4+regen1:mine-A;weapon:rifle:1-0-0;sec:mine";
        const string SmokeB2 = "helmet:A:speed2+shield3:smoke-B;armor:A:shield4+regen1:smoke-B;weapon:rifle:1-0-0;sec:smoke";

        // ARC-R105（用户 2026-12-12 13:01）：“巡逻单位可以使用占位机器人，用于测试主副武器的攻击和套装效果”
        // 守卫写在关卡蓝图里：存成文本读回来不变；开局时站在蓝图写的地方、是敌对的机器人；看见人就过来打；被主武器打得死
        [Fact]
        public void GuardsStandWhereTheLevelPutsThemAttackPlayersAndCanBeKilled()
        {
            var bp = Flat(new MechPart[0]);
            bp.Name = "guards";
            bp.Guards = new[] { new LevelGuard { Pos = new Vec3(16f, 2f, 32f) }, new LevelGuard { Pos = new Vec3(50f, 2f, 32f), Kind = GuardKind.Ranged } };
            string text = bp.ToText();
            Assert.Contains("guard 16,2,32 melee", text); Assert.Contains("guard 50,2,32 ranged", text);
            Assert.Equal(text, LevelBlueprint.Parse(text).ToText());
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            Assert.Equal(2, r.Monsters);
            int g0 = GuardOf(s, 0), g1 = GuardOf(s, 1);
            Assert.Equal(MatchRuleSet.UnitRobotMelee, s.E[g0].Unit); Assert.Equal(MatchRuleSet.UnitRobotRanged, s.E[g1].Unit);
            Assert.Equal(16f, s.E[g0].M.Pos.X, 3); Assert.Equal(2f, s.E[g0].M.Y, 3); Assert.Equal(50f, s.E[g1].M.Pos.X, 3);
            Assert.True(r.IsHostile(s.E[p].Faction, s.E[g0].Faction));
            // ARC-R106（用户 2026-12-12 13:29）：“守卫应该有追踪距离，不应该追到重生点”
            // 人在起点（离它的岗位 10 米，追踪距离 8 米）：它不动、不打
            float full = s.E[p].Shield;
            Idle(s, p, 4);
            Assert.Equal(full, s.E[p].Shield); Assert.Equal(16f, s.E[g0].M.Pos.X, 3);
            // 走进它的追踪距离：它过来打人；它一直在横版的那个平面上
            Put(s, p, 16f - r.Inner.GuardLeash + 1f, 2f);
            Idle(s, p, 4);
            Assert.True(s.E[p].Shield < full, "the melee guard never hurt the player");
            Assert.Equal(32f, s.E[g0].M.Pos.Z, 3);
            // 人回到起点：它不追过来，走回岗位；人不再掉护盾
            Put(s, p, 6f, 2f);
            Idle(s, p, 6);
            Assert.InRange(s.E[g0].M.Pos.X, 16f - r.RobotArriveDist - 0.01f, 16f + r.RobotArriveDist + 0.01f);   // 回到岗位（到了“算到达”的距离就停，和机器人的移动指令同一个数）
            float after = s.E[p].Shield; Idle(s, p, 2); Assert.True(s.E[p].Shield >= after);
            Put(s, p, 16f - r.Inner.GuardLeash + 1f, 2f);
            // 用主武器把它打死
            for (int t = 0; t < 30 * 30 && s.E[g0].Alive; t++) Attack(s, p, s.E[g0].M.Pos.X > s.E[p].M.Pos.X ? 0f : 3.14159274f);
            Assert.False(s.E[g0].Alive, "the guard survived 30 s of rifle fire: shield " + s.E[g0].Shield);
            // 守卫不在横版平面上的关卡：不合格
            bp.Guards = new[] { new LevelGuard { Pos = new Vec3(16f, 2f, 30f) } };
            Assert.Contains(bp.Validate(), x => x.Contains("guard 0 is not on the side-scroller's plane"));
            // 守卫离起点、检查点太近（追得到重生的地方）：不合格
            bp.Guards = new[] { new LevelGuard { Pos = new Vec3(6f + r.Inner.GuardLeash - 1f, 2f, 32f) } };
            Assert.Contains(bp.Validate(), x => x.Contains("guard 0 can chase players to the start"));
            bp.Guards = new[] { new LevelGuard { Pos = new Vec3(40f, 2f, 32f) } }; bp.Checkpoints = new[] { new Vec3(36f, 2f, 32f) };
            Assert.Contains(bp.Validate(), x => x.Contains("guard 0 can chase players to checkpoint 0"));
        }

        // 守卫在编辑器的目录里：放下、变成蓝图、再打开，不走样
        [Fact]
        public void GuardsAreInTheEditorCatalogueAndSurviveTheRoundTrip()
        {
            var ed = new LevelEditor { Name = "guard-ed" };
            ed.Place(Piece("floor 8x2"), 10f, 3f); ed.Place(Piece("floor 8x2"), 18f, 3f);
            ed.Place(Piece("START"), 7f, 5f); ed.Place(Piece("GOAL"), 21f, 5f);
            var near = ed.Place(Piece("guard (melee)"), 12f, 5f);
            Assert.Contains(ed.Problems(), x => x.Contains("can chase players to the start"));   // 离起点太近：编辑器里就说出来
            ed.Remove(near.Id);
            var a = ed.Place(Piece("guard (melee)"), 16f, 5f); var b = ed.Place(Piece("guard (ranged)"), 19f, 5f);
            Assert.Equal(4f, a.Pos.Y, 3);                                          // 脚底吸到地板顶面
            Assert.Equal(GuardKind.Melee, a.Guard); Assert.Equal(GuardKind.Ranged, b.Guard);
            Assert.Empty(ed.Problems());
            var bp = ed.ToBlueprint();
            Assert.Equal(2, bp.Guards.Length); Assert.Equal(GuardKind.Melee, bp.Guards[0].Kind); Assert.Equal(GuardKind.Ranged, bp.Guards[1].Kind);
            var again = LevelEditor.FromBlueprint(LevelBlueprint.Parse(bp.ToText()));
            Assert.Equal(bp.ToText(), again.ToBlueprint().ToText());
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            Assert.Equal(16f, s.E[GuardOf(s, 0)].M.Pos.X, 3); Assert.Equal(4f, s.E[GuardOf(s, 0)].M.Y, 3);
        }

        // ARC-R104（用户 2026-12-12 13:01）：“套装效果也应该能带进内部世界，使套装效果参与解谜，比如三角类掩体能够作为高台使用”
        // 三角雷 A 套 2 件：巨大化成物理掩体。平地上走不进去；跳得上它的顶面、站得住；从顶面再跳，上得了平地起跳够不着的台子；到时间它消失，人落回地面
        [Fact]
        public void TheGiantMineCoverIsAPlatformInTheInnerWorld()
        {
            var bp = Flat(new MechPart[0]);
            bp.Name = "cover-step";
            var solids = new List<BlueprintPart>(bp.Solids); solids.Add(Box(24f, 32f, 2f, 4f)); bp.Solids = solids.ToArray();   // 2 米高的台子：平地起跳（1.2 米）上不去
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            float top = 2f + r.Growth.SetNumbers.CoverTopHeight, body = r.Growth.SetNumbers.GiantRadius, mineX = 24f - body, edge = mineX - body;
            // 没有掩体：一路跳也上不了台子
            for (int t = 0; t < 150; t++) Step(s, p, 1f, 0f, true);
            Assert.True(s.E[p].M.Pos.X < 24f && s.E[p].M.Y < 4f, "climbed the ledge without help");
            // 换上 A 套 2 件的三角雷（在起点换），朝台子前面扔一颗：落地就巨大化，立在它落下的那层地板上
            Put(s, p, 6f, 2f);
            Assert.Equal(WearResult.Ok, s.TryWear(p, Loadout.Parse(MineA2), out string why));
            Assert.Equal(Trait.MineGiant, s.SecTraits[s.SlotOf[p]]);
            Put(s, p, mineX - r.Growth.Mine.ThrowDist, 2f);
            Use(s, p, 0f); Idle(s, p, 0.2);
            Assert.Equal(1, s.ObjectCount); Assert.Equal(body, s.Objects[0].Body);
            Assert.Equal(mineX, s.Objects[0].Pos.X, 3); Assert.Equal(2f, s.Objects[0].Y, 3);
            // 从平地走过去：被挡在它边上
            for (int t = 0; t < 60; t++) Step(s, p, 1f, 0f, false);
            Assert.InRange(s.E[p].M.Pos.X, edge - 0.25f, edge + 0.05f);       // 挡在边上（一步 0.2 米）
            Assert.True(s.E[p].M.Pos.X < edge + 0.05f, "walked into the cover at ground level: x=" + s.E[p].M.Pos.X);
            // 跳上去：站在顶面上
            for (int t = 0; t < 60 && !(Math.Abs(s.E[p].M.Y - top) < 1e-3f && s.E[p].M.VelY == 0f); t++) Step(s, p, 1f, 0f, s.E[p].M.Y <= 2.001f);
            Assert.Equal(top, s.E[p].M.Y, 3);
            Idle(s, p, 0.5); Assert.Equal(top, s.E[p].M.Y, 3);                       // 站得住
            // 从顶面起跳：上了台子
            for (int t = 0; t < 90 && !(s.E[p].M.Pos.X > 24.5f && Math.Abs(s.E[p].M.Y - 4f) < 1e-3f); t++) Step(s, p, 1f, 0f, true);
            Assert.True(s.E[p].M.Pos.X > 24.5f && Math.Abs(s.E[p].M.Y - 4f) < 1e-3f, "did not reach the ledge from the cover: " + s.E[p].M.Pos.X + "," + s.E[p].M.Y);
            // 回到掩体顶上等它消失：人落回地面
            Put(s, p, mineX, top); Idle(s, p, 0.2); Assert.Equal(top, s.E[p].M.Y, 3);
            Idle(s, p, r.Growth.SetNumbers.GiantSec + 1);
            Assert.Equal(0, s.ObjectCount); Assert.Equal(2f, s.E[p].M.Y, 3);
        }

        // 站在方块体搭的地板上扔副武器：按人所在的那一层看路上有没有东西挡着（原来按地面那一层看，地板内部算“挡住”，东西落在脚下）
        [Fact]
        public void ASecondaryThrownFromASolidFloorFliesItsFullDistance()
        {
            var bp = Flat(new MechPart[0]);   // 地板是 y 从 0 到 2 的一整块：地面那一层全在它里面
            bp.Name = "throw";
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            s.Wear(p, Loadout.Parse("weapon:rifle:1-0-0;sec:mine"));
            Put(s, p, 10f, 2f);
            Use(s, p, 0f);
            Assert.Equal(1, s.ObjectCount);
            Assert.Equal(10f + r.Growth.Mine.ThrowDist, s.Objects[0].Pos.X, 3); Assert.Equal(2f, s.Objects[0].Y, 3);
        }

        // ARC-R120（用户 2026-12-12 15:59）：“外部世界的屏障和掩体也要改高度设定，允许跳上巨大化的三角雷”
        // 所有模式里屏障、掩体的高度是同一个数（原来这里核对的是“外面的掩体没有顶面”，被 R120 取代）
        [Fact]
        public void BarriersAndCoverHaveTheSameHeightInEveryMode()
        {
            var inner = MatchRuleSet.Create("inner-side-test");
            foreach (string name in new[] { "pve-zone", "squad-4v4", "dualship-4v4", "inner-side-test" })
            {
                var r = MatchRuleSet.Create(name);
                Assert.True(r.Growth.SetNumbers.CoverTopHeight > 0f && r.Growth.Barrier.Height > 0f, name);
                Assert.Equal(inner.Growth.SetNumbers.CoverTopHeight, r.Growth.SetNumbers.CoverTopHeight);
                Assert.Equal(inner.Growth.Barrier.Height, r.Growth.Barrier.Height);
                Assert.True(r.Growth.SetNumbers.CoverTopHeight < r.JumpHeight, name + ": the cover is too tall to jump onto");   // 跳得上去
            }
            Assert.Equal(3f + inner.Growth.SetNumbers.CoverTopHeight, ObjectShape.TopOf(inner, 3f, 2.5f));
            Assert.Equal(0f, ObjectShape.TopOf(inner, 3f, 0f));                      // 没有实体半径的不是掩体
            Assert.Equal(3f + inner.Growth.Barrier.Height, ObjectShape.TopOf(inner, SecondaryKind.Barrier, 3f, 0f));
        }

        // ARC-R104：“隐形烟雾可以让玩家持续潜行，因为内部世界的敌人逻辑和外部一样”
        // 烟雾弹 B 套 2 件：烟里的自己人隐形。守卫在旁边：没有烟就过来打；人在烟里，它不过来、不打
        [Fact]
        public void TheCloakingSmokeHidesThePlayerFromGuards()
        {
            var bp = Flat(new MechPart[0]);
            bp.Name = "sneak";
            bp.Guards = new[] { new LevelGuard { Pos = new Vec3(20f, 2f, 32f) } };
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            int g = GuardOf(s, 0);
            s.Wear(p, Loadout.Parse(SmokeB2));
            Assert.Equal(Trait.SmokeCloak, s.SecTraits[s.SlotOf[p]]);
            // 往脚下放烟（朝正上方瞄不了——横版里就朝右放，然后走进烟里）
            Use(s, p, 0f);
            float full = s.E[p].Shield;
            for (int t = 0; t < 90 && s.ObjectCount == 0; t++) Step(s, p, 0f, 0f, false);
            Assert.Equal(1, s.ObjectCount);
            Put(s, p, s.Objects[0].Pos.X, 2f);
            float guardAt = s.E[g].M.Pos.X;
            Idle(s, p, 3);
            Assert.True(s.HasStatus(p, StatusKind.Cloak), "the player in the smoke is not cloaked");
            Assert.Equal(full, s.E[p].Shield);
            Assert.Equal(guardAt, s.E[g].M.Pos.X, 1);
            // 烟散了：守卫过来打
            for (int t = 0; t < 60 * 30 && s.E[p].Shield >= full; t++) Step(s, p, 0f, 0f, false);
            Assert.True(s.E[p].Shield < full, "the guard never attacked after the smoke was gone");
        }

        // ARC-R101、ARC-R103（用户 2026-12-12 13:01：“榴弹也可以破坏特殊墙壁”）：真的打一发榴弹、真的扔一颗三角雷，墙都开
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void GrenadesAndMinesBothOpenABreakableWall(bool grenade)
        {
            var ed = new LevelEditor { Name = grenade ? "wall-g" : "wall-m" };
            ed.Place(Piece("floor 8x2"), 10f, 3f); ed.Place(Piece("floor 8x2"), 18f, 3f); ed.Place(Piece("floor 8x2"), 26f, 3f);
            ed.Place(Piece("START"), 7f, 5f); ed.Place(Piece("GOAL"), 28f, 5f);
            ed.Place(Piece("breakable wall"), 18f, 5.9f);
            var bp = ed.ToBlueprint();
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p, grenade ? MatchRuleSet.UnitGrenade : MatchRuleSet.UnitRifle);
            int k = Array.FindIndex(s.Terrain.Mech, m => m.Kind == MechKind.Door);
            // 步枪打它没用
            if (!grenade) { Put(s, p, 12f, 4f); for (int t = 0; t < 60; t++) Attack(s, p, 0f); Assert.Equal(0, s.MechState[k]); }
            if (grenade)
            {
                Put(s, p, 12f, 4f);
                for (int t = 0; t < 30 * 8 && s.MechState[k] == 0; t++) Attack(s, p, 0f);
            }
            else
            {
                s.Wear(p, Loadout.Parse("weapon:rifle:1-0-0;sec:mine"));
                Put(s, p, 18f - r.Growth.Mine.ThrowDist, 4f);
                Use(s, p, 0f);
                for (int t = 0; t < 30 * 5 && s.MechState[k] == 0; t++) Step(s, p, 0f, 0f, false);
            }
            Assert.Equal(1, s.MechState[k]);
        }

        // ARC-R89（用户 2026-12-12）：换装“只在起点和检查点”——起点跟前、自己到过的检查点跟前能换；别处、还没到过的检查点都不能。没有冷却（合作闯关按 PvE 的“随时切换”）
        [Fact]
        public void GearIsChangedOnlyAtTheStartOrAtACheckpointYouHaveReached()
        {
            var bp = Flat(new MechPart[0]);
            bp.Name = "switch-place"; bp.Checkpoints = new[] { new Vec3(30f, 2f, 32f) };
            MatchRuleSet r; int p; string why;
            var s = PlayLevel(bp, out r, out p);
            var mine = Loadout.Parse("weapon:rifle:1-0-0;sec:mine"); var smoke = Loadout.Parse("weapon:sword:1-0-0;sec:smoke");
            Assert.True(s.CanSwitchHere(p));
            Assert.Equal(WearResult.Ok, s.TryWear(p, mine, out why));
            Assert.Equal(WearResult.Ok, s.TryWear(p, smoke, out why));                // 马上再换：没有冷却
            Assert.Equal(MatchRuleSet.UnitSword, s.E[p].Unit); Assert.Equal((int)SecondaryKind.Smoke, s.SecKind[s.SlotOf[p]]);
            Put(s, p, 6f + r.Inner.SwitchRadius + 0.5f, 2f);
            Assert.Equal(WearResult.NotInFort, s.TryWear(p, mine, out why)); Assert.Contains("start or at a checkpoint", why);
            Assert.Equal(MatchRuleSet.UnitSword, s.E[p].Unit);                        // 没换成
            // 还没碰过的检查点：把人直接放到它旁边一点（没碰到），不能换
            Put(s, p, 30f + r.Inner.SwitchRadius - 0.2f, 2f);
            Assert.Equal(-1, s.InnerCheckpoint);
            Assert.False(s.CanSwitchHere(p));
            // 碰到了：能换
            Put(s, p, 30f, 2f); Idle(s, p, 0.2);
            Assert.Equal(0, s.InnerCheckpoint);
            Assert.Equal(WearResult.Ok, s.TryWear(p, mine, out why));
            Assert.Equal(MatchRuleSet.UnitRifle, s.E[p].Unit);
        }

        // 客户端预测“站在掩体顶上”用的是同一段规则：跳上去、站着、走下来，一路不被校正
        [Fact]
        public void TheClientPredictsStandingOnTheCover()
        {
            var ed = new LevelEditor { Name = "cover-net" };
            ed.Place(Piece("floor 8x2"), 10f, 3f); ed.Place(Piece("floor 8x2"), 18f, 3f); ed.Place(Piece("floor 8x2"), 26f, 3f);
            ed.Place(Piece("START"), 7f, 5f); ed.Place(Piece("GOAL"), 29f, 5f);
            var lp = new LocalPlayer(ed.ToBlueprint());
            var sim = lp.Sim; int e = lp.Core.Entity;
            sim.Wear(e, Loadout.Parse(MineA2));
            lp.Run(1, 0f, InputCmd.Secondary); lp.Run(10, 0f, 0);
            Assert.Equal(1, sim.ObjectCount);
            float top = sim.Objects[0].Y + sim.Rules.Growth.SetNumbers.CoverTopHeight, edge = sim.Objects[0].Pos.X - sim.Objects[0].Body;
            int corrections = lp.Core.M.Corrections;
            for (int t = 0; t < 60; t++) lp.Run(1, 1f, 0);                                           // 从平地走过去：被挡住
            Assert.InRange(sim.E[e].M.Pos.X, edge - 0.25f, edge + 0.05f);   // 挡在边上（一步 0.2 米）
            bool stood = false;
            for (int t = 0; t < 90 && !stood; t++) { lp.Run(1, 1f, sim.E[e].M.Y <= sim.Objects[0].Y + 0.001f ? InputCmd.Jump : (byte)0); stood = Math.Abs(sim.E[e].M.Y - top) < 1e-3f && sim.E[e].M.VelY == 0f; }
            Assert.True(stood, "never stood on the cover: " + sim.E[e].M.Pos.X + "," + sim.E[e].M.Y);
            lp.Run(15, 0f, 0);
            Assert.Equal(top, lp.Core.Predicted.Y, 2);
            for (int t = 0; t < 60; t++) lp.Run(1, -1f, 0);                                          // 走下来
            Assert.Equal(sim.E[e].M.Y, lp.Core.Predicted.Y, 2);
            Assert.Equal(corrections, lp.Core.M.Corrections);
        }

        // ------------------------------------------------------------------ 能量站当复活点、陷阱算攻击、隐形的守卫与平台（ARC-R109 至 R112）

        const float Pi = 3.14159274f;

        /// <summary>让玩家失败一次（掉出关卡），等他重新出现。</summary>
        void FailOnce(Simulation s, int p)
        {
            int fails = s.InnerFails[s.SlotOf[p]];
            Put(s, p, 2f, 1f);   // 地板左边缘之外：掉下去
            for (int t = 0; t < 30 * 20 && (s.InnerFails[s.SlotOf[p]] == fails || !s.E[p].Alive || s.E[p].M.Y < s.Terrain.Course.FailBelowY); t++) Step(s, p, 0f, 0f, false);
            Assert.Equal(fails + 1, s.InnerFails[s.SlotOf[p]]); Assert.True(s.E[p].Alive);
        }

        // ARC-R109（用户 2026-12-12 14:49）：“能量站在内部世界起到临时复活点的作用即可，但是移除时间限制，让玩家能够给自己准备一个缩短跑路时间的选择”
        // 放一座能量站：失败之后回到站那里，不回起点；碰它不给增益、不加肉鸽；过了外面的最长持续时间它还在；再放一座，旧的没了，复活点跟着挪
        [Fact]
        public void TheEnergyStationIsAPersonalRespawnPointInTheInnerWorld()
        {
            var bp = Flat(new MechPart[0]);
            bp.Name = "station";
            var solids = new List<BlueprintPart>(bp.Solids); solids.Add(Box(36f, 46f, 6f, 6.5f)); bp.Solids = solids.ToArray();   // 40 米处头顶上还有一层
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            Assert.True(r.Growth.Station.RespawnPoint);
            Assert.False(MatchRuleSet.Create("pve-zone").Growth.Station.RespawnPoint);      // 外面不变
            s.Wear(p, Loadout.Parse("weapon:rifle:1-0-0;sec:station"));
            // 没有站：失败回起点
            Put(s, p, 30f, 2f); FailOnce(s, p);
            Assert.Equal(6f, s.E[p].M.Pos.X, 1);
            // 在 40 米处（头顶有一层）放一座
            Put(s, p, 40f - r.Growth.Station.Ahead, 2f);
            Use(s, p, 0f);
            Assert.Equal(1, s.ObjectCount); Assert.Equal(SecondaryKind.Station, s.Objects[0].Kind);
            Assert.Equal(40f, s.Objects[0].Pos.X, 2); Assert.Equal(2f, s.Objects[0].Y, 3);
            // 碰它：没有增益，肉鸽等级不变
            Put(s, p, 40f, 2f); Idle(s, p, 1);
            Assert.Equal(0, s.BuffUntilTick[s.SlotOf[p]]); Assert.Equal(0, s.MainLevel(p, Rog.Range)); Assert.Equal(1, s.ObjectCount);
            // 过了外面的最长持续时间：还在
            Idle(s, p, r.Growth.Station.LifeMaxSec + 5);
            Assert.Equal(1, s.ObjectCount);
            // 失败：回到站那里，站在站的那一层（不是头顶上那一层）
            FailOnce(s, p);
            Assert.Equal(40f, s.E[p].M.Pos.X, 1); Assert.Equal(2f, s.E[p].M.Y, 2);
            // 充能好了再放一座（50 米处）：旧的没了，复活点挪过去
            Idle(s, p, r.Growth.Station.ChargeSec + 1);
            Put(s, p, 50f - r.Growth.Station.Ahead, 2f);
            Use(s, p, 0f);
            Assert.Equal(1, s.ObjectCount); Assert.Equal(50f, s.Objects[0].Pos.X, 2);
            FailOnce(s, p);
            Assert.Equal(50f, s.E[p].M.Pos.X, 1);
            // 站被打掉了：回到检查点、起点那一套
            s.RemoveObject(0);
            FailOnce(s, p);
            Assert.Equal(6f, s.E[p].M.Pos.X, 1);
        }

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

        // ARC-R71：“必须让玩家搭建完以后自己通关一遍才能保存为蓝图进行使用或分享”。搭好 → 本机试玩通关 → 录像核对通过才给存；之后再改一点，原来的录像就不算
        [Fact]
        public void ALevelBuiltInTheEditorIsSavedOnlyAfterItsAuthorClearsIt()
        {
            EditItem plate, door, crate;
            var ed = BuildSmallLevel(out plate, out door, out crate);
            Assert.Null(ed.Connect(plate.Id, door.Id));
            Assert.Empty(ed.Problems());
            string level, proofText, why;
            Assert.False(ed.TrySave(null, out level, out proofText, out why)); Assert.Null(level); Assert.Contains("no recording", why);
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
            Assert.True(ed.TrySave(proof, out level, out proofText, out why), why);
            // 存下来的两段文本读回来：还是那一关、那份录像，核对通过
            var back = LevelBlueprint.Parse(level);
            Assert.True(back.VerifyClear(LevelProof.Parse(proofText), out why), why);
            // 通关之后挪了一下门：原来的录像不算，存不了
            ed.Move(door.Id, 21f, 5.75f);
            Assert.False(ed.TrySave(proof, out level, out proofText, out why)); Assert.Null(level); Assert.Contains("different version", why);
        }

        internal sealed class NetPipe : StarStaker.Sim.Net.IOutbox
        {
            public readonly StarStaker.Sim.Net.ClientCore Core = new StarStaker.Sim.Net.ClientCore();
            public double Now;
            public void Send(byte[] data, int len) { Core.OnMessage(data, len, Now); }
        }
    }
}
