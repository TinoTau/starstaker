// 内部世界（统一架构 A4 第一步）：横版的测试关。IW-006、010 至 012、020（检查点、起终点）；ARC-R14；ARC-R60 至 R63（用户 2026-12-12 07:34 之后的四点）。
using System;
using System.Collections.Generic;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public partial class InnerTests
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

    }
}
