using System;
using System.Collections.Generic;
using System.Reflection;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using Xunit;

namespace StarStaker.Sim.Tests
{
    /// <summary>
    /// MotorState 是玩家运动状态的唯一定义（代码审查 H-02）。这里逐字段检查三件事不会再漏：
    /// 线上读写、校正时的比较、战斗状态复位。字段清单用反射取，所以以后给 MotorState 加字段而忘了改其中一处，测试会指名报出来。
    /// </summary>
    public class MotorStateTests
    {
        static readonly FieldInfo[] Fields = typeof(MotorState).GetFields(BindingFlags.Public | BindingFlags.Instance);

        /// <summary>给一个字段填上非默认、且在线上宽度以内的值。</summary>
        static object Sample(FieldInfo f)
        {
            if (f.FieldType == typeof(Vec2)) return new Vec2(1.5f, -2.5f);
            if (f.FieldType == typeof(float)) return 1.25f;
            if (f.FieldType == typeof(int)) return 7;
            if (f.FieldType == typeof(uint)) return 123456u;
            if (f.FieldType == typeof(byte)) return (byte)3;
            if (f.FieldType == typeof(bool)) return true;
            if (f.FieldType == typeof(Lay)) return Lay.Upside;   // 车的倒向（STN-R96）
            throw new InvalidOperationException("MotorState." + f.Name + " has a type this test does not know: " + f.FieldType);
        }

        static MotorState With(MotorState m, FieldInfo f, object value)
        {
            object boxed = m;
            f.SetValue(boxed, value);
            return (MotorState)boxed;
        }

        static MotorState AllSet()
        {
            var m = new MotorState();
            foreach (var f in Fields) m = With(m, f, Sample(f));
            return m;
        }

        static bool FieldEquals(FieldInfo f, MotorState a, MotorState b)
        {
            object x = f.GetValue(a), y = f.GetValue(b);
            if (f.FieldType == typeof(Vec2)) { var p = (Vec2)x; var q = (Vec2)y; return p.X == q.X && p.Z == q.Z; }
            return x.Equals(y);
        }

        static MotorState RoundTrip(MotorState m, out int bytes)
        {
            var buf = new byte[256];
            var w = new W(buf);
            Proto.WriteMotor(ref w, in m);
            bytes = w.N;
            var r = new R(buf, 0, w.N);
            var back = Proto.ReadMotor(ref r);
            Assert.Equal(w.N, r.N); // 读的字节数与写的一样多
            return back;
        }

        [Fact]
        public void MotorStateHasFields()
        {
            Assert.True(Fields.Length >= 38, "fields " + Fields.Length);
        }

        [Fact]
        public void EveryFieldSurvivesTheWireOnItsOwn()
        {
            foreach (var f in Fields)
            {
                int n;
                var sent = With(new MotorState(), f, Sample(f));
                var got = RoundTrip(sent, out n);
                foreach (var g in Fields)
                    Assert.True(FieldEquals(g, sent, got), "sent only " + f.Name + ", but " + g.Name + " came back different");
            }
        }

        [Fact]
        public void AllFieldsSurviveTheWireTogetherAndTheSizeIsUnchanged()
        {
            int n;
            var sent = AllSet();
            var got = RoundTrip(sent, out n);
            foreach (var g in Fields) Assert.True(FieldEquals(g, sent, got), g.Name + " came back different");
            Assert.Equal(103, n); // 玩家运动状态在线上的长度：改了就要升 Proto.Version（v145 按方向键爬起来多了 3 字节，100 → 103，STN-R102.3；v144 车会翻多了倒向、翻倒还剩几个 tick 共 2 字节，98 → 100，STN-R96；v143 车头会转多了车速 Speed 4 字节，94 → 98，STN-R96.1；v104 卡肉多了 StopLeft、PendStop、PendStopSeq 共 6 字节，88 → 94，ARC-R458；v62 加了 1 字节的房间编号，87 → 88；ARC-R155。v63 的传送次数挤在开关那个字节的高 5 位里，长度不变。v79 曾加 1 字节、v80 又去掉，ARC-R290、R294）
        }

        [Fact]
        public void ReconcileComparisonNoticesADifferenceInAnyField()
        {
            var shape = ArenaShape.Flat;
            float err;
            var a = AllSet();
            Assert.True(MotorState.Same(in a, in a, shape, 0.05f, out err));
            Assert.Equal(0f, err);
            foreach (var f in Fields)
            {
                var b = With(a, f, Activator.CreateInstance(f.FieldType)); // 这一个字段改回默认值
                Assert.False(MotorState.Same(in a, in b, shape, 0.05f, out err), "Same() ignores " + f.Name);
            }
        }

        [Fact]
        public void ReconcileComparisonToleratesSmallPositionErrorOnly()
        {
            var shape = ArenaShape.Flat;
            float err;
            var a = AllSet();
            var b = a; b.Pos = new Vec2(a.Pos.X + 0.03f, a.Pos.Z); b.Y = a.Y + 0.03f;
            Assert.True(MotorState.Same(in a, in b, shape, 0.05f, out err));
            Assert.InRange(err, 0.04f, 0.05f);
            b.Pos = new Vec2(a.Pos.X + 0.2f, a.Pos.Z);
            Assert.False(MotorState.Same(in a, in b, shape, 0.05f, out err));
            Assert.True(err > 0.19f);
        }

        // ---------------------------------------------------------------- 复位

        // FlaskCharges：血瓶剩几次是带在身上的消耗品，不是进行到一半的动作，死亡、换地形都不改它（EQP-33；2026-12-10 实测发现复位把它清成了 0）
        static readonly HashSet<string> KeptByReset = new HashSet<string> { "Pos", "Facing", "Flight", "SafeLeft", "FlaskCharges" };

        static Simulation Arena(out int a)
        {
            var r = Cage.Rules();
            r.TerrainTemplates = new[] { StationLayout.TemplateOf("open") };
            var s = new Simulation(r);
            a = Cage.Join(s, Cage.Red, MatchRuleSet.UnitHammer);
            return s;
        }

        static void Dirty(Simulation s, int a)
        {
            var pos = s.E[a].M.Pos;
            s.E[a].M = AllSet();
            s.E[a].M.Pos = pos;
            s.E[a].PendLeft = 5; s.E[a].FocusTicks = 9; s.E[a].FocusTarget = 3; s.E[a].BeamUntilTick = int.MaxValue;
            s.E[a].StaggerCount = 3; s.E[a].StaggerImmuneUntil = int.MaxValue;
        }

        static void AssertEntitySideReset(Simulation s, int a)
        {
            Assert.Equal(s.Rules.Units[s.E[a].Unit].MaxShield, s.E[a].Shield);
            Assert.Equal(0, s.E[a].PendLeft);
            Assert.Equal(0, s.E[a].FocusTicks);
            Assert.Equal(-1, s.E[a].FocusTarget);
            Assert.Equal(0, s.E[a].BeamUntilTick);
            Assert.Equal(0, s.E[a].StaggerCount);
            Assert.Equal(0, s.E[a].StaggerImmuneUntil);
        }

        [Fact]
        public void TerrainRotationResetsEveryMotorFieldExceptPositionFacingAndFlight() // MAP-11、ARE-27
        {
            int a; var s = Arena(out a);
            Dirty(s, a);
            var dirty = s.E[a].M;
            s.RotateTerrain();
            var m = s.E[a].M;
            var clean = new MotorState();
            foreach (var f in Fields)
            {
                if (KeptByReset.Contains(f.Name)) continue;
                Assert.True(FieldEquals(f, m, clean), "terrain rotation left " + f.Name + " = " + f.GetValue(m));
            }
            Assert.Equal(dirty.Facing, m.Facing);
            Assert.Equal(dirty.Flight, m.Flight);                       // 飞行等级是装备词条，不随复位丢失
            Assert.Equal(s.Ticks(s.Rules.SafeInvulnSec), m.SafeLeft);   // 重新获得安全区无敌
            AssertEntitySideReset(s, a);
        }

        [Fact]
        public void RespawnUsesTheSameResetAsJoining() // ARE-04、ARE-18
        {
            int a; var s = Arena(out a);
            int b = Cage.Join(s, Cage.Blue, MatchRuleSet.UnitRifle);
            s.Step();
            s.E[a].M.SafeLeft = 0;
            s.E[a].Shield = 1f;
            s.Damage(b, s.E[b].Faction, a, s.Rules.Weapons[s.Rules.Units[MatchRuleSet.UnitRifle].Weapon]);
            Assert.False(s.E[a].Alive);
            Dirty(s, a); // 死的时候身上带着各种进行到一半的状态
            var dirty = s.E[a].M;
            for (int k = 0; k < s.Ticks(s.Rules.RespawnSec) + 2 && !s.E[a].Alive; k++) s.Step();
            Assert.True(s.E[a].Alive);
            var m = s.E[a].M;
            var clean = new MotorState();
            foreach (var f in Fields)
            {
                if (KeptByReset.Contains(f.Name)) continue; // PVE-33：复活是个人状态重置，没有例外字段
                Assert.True(FieldEquals(f, m, clean), "respawn left " + f.Name + " = " + f.GetValue(m));
            }
            Assert.Equal(dirty.Flight, m.Flight);
            Assert.True(m.SafeLeft > 0);
            AssertEntitySideReset(s, a);
        }

        [Fact]
        public void RespawnDoesNotResumeAWindupFromBeforeDeath() // 审查 H-02：复活漏清前摇
        {
            // 没有安全区无敌的规则集里，死前按下的那一击（前摇进行到一半）不应在复活后打出来
            var r = MatchRuleSet.Arena();
            var s = new Simulation(r);
            var log = new EventLog(); s.Events = log;
            int a = -1, b = -1;
            for (int i = 0; i < s.Count; i++)
            {
                if (s.E[i].Kind != EntityKind.Player) continue;
                if (s.E[i].Faction == 0 && a < 0) a = i;
                if (s.E[i].Faction == 1 && b < 0) b = i;
            }
            var weapon = s.Rules.Weapons[s.Rules.Units[s.E[a].Unit].Weapon];
            uint seq = 1;
            s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), 0f, InputCmd.Light), seq++, 0, -1f);
            s.Step();
            Assert.True(s.E[a].M.WindLeft > 0, "weapon " + weapon.Name + " has no windup");
            s.E[a].Shield = 1f;
            s.Damage(b, s.E[b].Faction, a, s.Rules.Weapons[s.Rules.Units[s.E[b].Unit].Weapon]);
            Assert.False(s.E[a].Alive);
            for (int k = 0; k < s.Ticks(s.Rules.RespawnSec) + 2 && !s.E[a].Alive; k++) s.Step();
            Assert.True(s.E[a].Alive);
            Assert.Equal(0, s.E[a].M.WindLeft);
            Assert.Equal(0, s.E[a].M.SafeLeft); // 这个规则集没有安全区无敌：前摇不会被它顺带清掉
        }
    }
}
