using System;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using Xunit;

namespace StarStaker.Sim.Tests
{
    /// <summary>壳中斗的球形壳体（ARN-32）。</summary>
    public class SphereTests
    {
        static uint seq = 1;

        static Simulation Open(int unitA, out int a, out int b, bool covers = false)
        {
            var r = MatchRuleSet.SphereArena();
            if (!covers) r.TerrainTemplates = new[] { "open" };
            var s = new Simulation(r);
            a = s.JoinPlayer(0, unitA); b = s.JoinPlayer(1, 0);
            s.E[a].M.SafeLeft = 0; s.E[b].M.SafeLeft = 0;
            s.Step(); s.Step();
            return s;
        }

        static void In(Simulation s, int e, Vec2 move, byte buttons, float moveY = 0f, float aim = 0f)
        {
            s.SubmitInput(e, InputCmd.From(move, aim, buttons, 0f).WithVertical(moveY, 0f, true), seq++, 0, -1f);
        }

        static int Hits(EventLog log, int target)
        {
            int n = 0;
            for (int i = 0; i < log.Recent.Count; i++)
                if (log.Recent[i].Type == MatchEventType.Hit && log.Recent[i].B == target && log.Recent[i].D == (int)HitVerdict.Hit) n++;
            return n;
        }

        [Fact]
        public void TheSphereIsAtLeastEightOctagonArenas() // ARN-32
        {
            var r = MatchRuleSet.SphereArena();
            double octagon = 2.0 * (Math.Sqrt(2.0) - 1.0) * 48.0 * 48.0; // 宽 48 米的正八边形
            Assert.True(4.0 * Math.PI * r.SphereRadius * r.SphereRadius >= 8.0 * octagon);
        }

        [Fact]
        public void ChartCoversTheWholeSphereAndFramesAreConsistent()
        {
            var sh = MatchRuleSet.SphereArena().MakeRooms().Shape(0);
            var rng = new Rng(7);
            for (int k = 0; k < 2000; k++)
            {
                var p = new Vec2(rng.Range(0f, sh.Chart), rng.Range(0f, sh.Chart));
                float y = rng.Range(0f, 20f);
                V3 w = sh.World(p, y);
                Assert.Equal(sh.Radius - y, w.Len, 2);
                Vec2 q; float qy;
                sh.ToChart(w.X, w.Y, w.Z, out q, out qy);
                Assert.True((sh.World(q, qy) - w).Len < 0.01f);
                V3 eu, up, ev;
                sh.Frame(p, out eu, out up, out ev);
                Assert.Equal(1f, eu.Len, 3); Assert.Equal(0f, V3.Dot(eu, up), 3);
                Assert.True((V3.Cross(eu, up) - ev).Len < 1e-3f);
                Assert.True(V3.Dot(up, w) < 0f); // “上”朝向中心
                Vec2 rel = new Vec2(rng.Range(-5f, 5f), rng.Range(-5f, 5f)); float ry = rng.Range(-1f, 3f);
                Vec2 t; float ty;
                sh.FromLocal(p, y, rel, ry, out t, out ty);
                Vec2 back; float backY;
                sh.Local(p, y, t, ty, out back, out backY);
                Assert.True(Math.Abs(back.X - rel.X) < 0.02f && Math.Abs(back.Z - rel.Z) < 0.02f && Math.Abs(backY - ry) < 0.02f);
            }
        }

        [Fact]
        public void WalkingStraightGoesAroundTheSphereAndComesBack()
        {
            int a, b; var s = Open(0, out a, out b);
            var sh = s.Terrain.ShapeOf(0);
            // 走一条不经过两个安全区的大圆（会经过球面摊开后的各条接缝和两个“极点”）
            s.E[a].M.Pos = sh.ChartOf(0f, 1f, 0f);
            V3 start = sh.World(s.E[a].M.Pos, 0f);
            float far = 0f; int back = -1;
            for (int k = 0; k < 1300; k++)
            {
                // 始终朝“离开出发点”的大圆方向走：用真实空间里的切向量换到当地坐标系
                V3 eu, up, ev; sh.Frame(s.E[a].M.Pos, out eu, out up, out ev);
                V3 n = sh.World(s.E[a].M.Pos, 0f).Normalized;
                V3 tangent = V3.Cross(new V3(1, 0, 0), n).Normalized;
                In(s, a, new Vec2(V3.Dot(tangent, eu), V3.Dot(tangent, ev)), 0); s.Step();
                float d = (sh.World(s.E[a].M.Pos, 0f) - start).Len;
                far = Math.Max(far, d);
                if (k > 600 && d < 1.5f && back < 0) back = k;
            }
            Assert.True(far > 2f * sh.Radius - 1f, "far " + far);        // 到过正对面
            Assert.InRange(back, 1050, 1150);                            // 一圈 2π×35 = 220 米，6 米/秒，约 36.7 秒
            Assert.Equal(0f, s.E[a].M.Y);
        }

        [Fact]
        public void FlyingUpThroughTheCentreLandsOnTheOppositeSide() // ARN-02
        {
            int a, b; var s = Open(0, out a, out b);
            var sh = s.Terrain.ShapeOf(0);
            s.E[a].M.Flight = 10; s.E[a].M.Pos = sh.ChartOf(0.3f, 1f, 0.2f);
            V3 start = sh.World(s.E[a].M.Pos, 0f);
            for (int k = 0; k < 600; k++) { In(s, a, new Vec2(0, 0), 0, 1f); s.Step(); }
            V3 end = sh.World(s.E[a].M.Pos, s.E[a].M.Y);
            Assert.Equal(0f, s.E[a].M.Y);
            Assert.True((end + start).Len < 1.5f, "not antipodal: " + (end + start).Len);
        }

        [Fact]
        public void MovingBackwardInTheAirKeepsTheAltitude() // 用户反馈：空中后退应平行于壳体，不应落到地面
        {
            int a, b; var s = Open(0, out a, out b);
            var sh = s.Terrain.ShapeOf(0);
            s.E[a].M.Flight = 10; s.E[a].M.Hover = true; s.E[a].M.Pos = sh.ChartOf(0.3f, 1f, 0.2f); s.E[a].M.Y = 12f; s.E[a].M.PeakY = 12f;
            V3 w0 = sh.World(s.E[a].M.Pos, s.E[a].M.Y);
            for (int k = 0; k < 300; k++) { In(s, a, new Vec2(-1, 0), 0); s.Step(); Assert.Equal(12f, s.E[a].M.Y, 2); }
            Assert.True((sh.World(s.E[a].M.Pos, s.E[a].M.Y) - w0).Len > 20f);
        }

        [Fact]
        public void HigherUpTurnsFasterButNeverSpins() // 用户反馈：空中比地面转得快，但不能到某处突然很快
        {
            var sh = MatchRuleSet.SphereArena().MakeRooms().Shape(0);
            float ground = 1f / sh.Radius * sh.USpeedScale(0f);
            Assert.Equal(1f, sh.USpeedScale(0f), 3);
            float prev = sh.USpeedScale(0f);
            for (float y = 0.5f; y <= sh.Radius; y += 0.5f)
            {
                float k = sh.USpeedScale(y);
                Assert.True(k >= prev - 1e-4f);         // 越高越快
                Assert.True(k <= 3f);                   // 有上限：约为地面的 3 倍
                prev = k;
            }
            Assert.True(sh.USpeedScale(sh.Radius) > 2.5f && ground > 0f);
        }

        [Fact]
        public void RoofedCoverOnTheSphereSheltersFromAbove() // ARN-30
        {
            int a, b; var s = Open(0, out a, out b, true);
            var sh = s.Terrain.ShapeOf(0); var t = s.Terrain;
            Assert.True(t.Covers.Length > 60, "covers " + t.Covers.Length);
            var c = First(t, 0);
            Vec2 under, side, pillar; float y;
            V3 wu = c.Base + c.Eu * 1.5f; sh.ToChart(wu.X, wu.Y, wu.Z, out under, out y);
            V3 ws = c.Base + c.Eu * 1.5f + c.Ev * 6f; sh.ToChart(ws.X, ws.Y, ws.Z, out side, out y);
            sh.ToChart(c.Base.X, c.Base.Y, c.Base.Z, out pillar, out y);
            Assert.True(t.Blocked3(0, pillar.X, pillar.Z, 0.45f, 0f));      // 柱子挡路
            Assert.False(t.Blocked3(0, under.X, under.Z, 0.45f, 0f));       // 顶棚下面可以站
            Assert.Equal(t.RoofBottom - s.Rules.BodyHeight, t.Headroom(0, under.X, under.Z, 0.45f, 0f), 3);
            Assert.True(t.Los(0, side, 0.8f, under, 0.8f));                 // 贴地从旁边看得见
            Assert.False(t.Los(0, under, 8f, under, 0.8f));                 // 从正上方看不见
            Assert.Equal(t.RoofTop, t.Ground(0, under.X, under.Z, 0.45f, 6f), 3); // 从上面落下来会落在顶上
        }

        static Terrain.CoverObj First(Terrain t, int type)
        {
            for (int i = t.Covers.Length / 3; i < t.Covers.Length; i++) if (t.Covers[i].Type == type) return t.Covers[i];
            throw new Exception("no cover of type " + type);
        }

        static Vec2 At(Terrain t, Terrain.CoverObj c, float ou, float ov)
        {
            V3 w = c.Base + c.Eu * ou + c.Ev * ov;
            Vec2 p; float y;
            t.ShapeOf(0).ToChart(w.X, w.Y, w.Z, out p, out y);
            return p;
        }

        [Fact]
        public void WallCornerCoversTwoSidesAndTheTop() // ARN-39：墙角
        {
            int a, b; var s = Open(0, out a, out b, true);
            var t = s.Terrain; var c = First(t, 1);
            Vec2 inside = At(t, c, -0.9f, -0.9f);
            Assert.False(t.Blocked3(0, inside.X, inside.Z, 0.45f, 0f));
            Assert.False(t.Los(0, At(t, c, -5f, -0.9f), 0.8f, inside, 0.8f));   // 隔着一面墙
            Assert.False(t.Los(0, At(t, c, -0.9f, -5f), 0.8f, inside, 0.8f));   // 隔着另一面墙
            Assert.True(t.Los(0, At(t, c, 4f, 3f), 0.8f, inside, 0.8f));        // 开口的方向看得见
            Assert.False(t.Los(0, inside, 8f, inside, 0.8f));                    // 头顶有顶棚
        }

        [Fact]
        public void BunkerIsOpenOnOneSideOnly() // ARN-39：掩体房
        {
            int a, b; var s = Open(0, out a, out b, true);
            var t = s.Terrain; var c = First(t, 3);
            Vec2 inside = At(t, c, 0f, 0f);
            Assert.False(t.Blocked3(0, inside.X, inside.Z, 0.45f, 0f));
            Assert.True(t.Los(0, At(t, c, 6f, 0f), 0.8f, inside, 0.8f));
            Assert.False(t.Los(0, At(t, c, -6f, 0f), 0.8f, inside, 0.8f));
            Assert.False(t.Los(0, At(t, c, 0f, 6f), 0.8f, inside, 0.8f));
            Assert.False(t.Los(0, At(t, c, 0f, -6f), 0.8f, inside, 0.8f));
            Assert.False(t.Los(0, inside, 8f, inside, 0.8f));
        }

        [Fact]
        public void TwoTierPlatformGivesHighGroundByJumping() // ARN-39：高低差
        {
            int a, b; var s = Open(0, out a, out b, true);
            var t = s.Terrain; var sh = t.ShapeOf(0); var c = First(t, 2);
            // 从平台外面朝它走，走不上去；跳一下上第一级（1 米），再跳一下上第二级（2 米）
            s.E[a].M.Pos = At(t, c, -4.5f, 0f);
            for (int k = 0; k < 60; k++)
            {
                V3 eu, up, ev; sh.Frame(s.E[a].M.Pos, out eu, out up, out ev);
                bool jump = k == 20 || k == 45;
                In(s, a, new Vec2(V3.Dot(c.Eu, eu), V3.Dot(c.Eu, ev)), jump ? InputCmd.Jump : (byte)0); s.Step();
                if (k == 19) Assert.Equal(0f, s.E[a].M.Y);          // 走不上去
                if (k == 44) Assert.Equal(1f, s.E[a].M.Y, 2);       // 第一级
            }
            for (int k = 0; k < 20; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            Assert.Equal(2f, s.E[a].M.Y, 2);                         // 第二级
        }

        [Fact]
        public void PressingJumpDuringADiveFliesUpAgain() // ARN-40
        {
            int a, b; var s = Open(0, out a, out b);
            s.E[a].M.Flight = 10; s.E[a].M.Hover = true; s.E[a].M.Pos = s.Terrain.ShapeOf(0).ChartOf(0.3f, 1f, 0.2f); s.E[a].M.Y = 10f; s.E[a].M.PeakY = 10f;
            for (int k = 0; k < 15; k++) { In(s, a, new Vec2(0, 0), 0, -1f); s.Step(); }
            float low = s.E[a].M.Y;
            Assert.True(low < 6f && low > 0f, "dive " + low);
            for (int k = 0; k < 15; k++) { In(s, a, new Vec2(0, 0), InputCmd.Jump, -1f); s.Step(); } // 还按着俯冲，同时按跳跃
            Assert.True(s.E[a].M.Y > low + 1.5f, "rose to " + s.E[a].M.Y);
            // 落地之后按跳跃也能直接起飞
            for (int k = 0; k < 60; k++) { In(s, a, new Vec2(0, 0), 0, -1f); s.Step(); }
            Assert.Equal(0f, s.E[a].M.Y);
            for (int k = 0; k < 15; k++) { In(s, a, new Vec2(0, 0), InputCmd.Jump); s.Step(); }
            Assert.True(s.E[a].M.Y > 1.5f);
        }

        [Fact]
        public void ShotsWorkOnTheSphere()
        {
            int a, b; var s = Open(0, out a, out b);
            var sh = s.Terrain.ShapeOf(0);
            s.E[a].M.Pos = sh.ChartOf(0.2f, 1f, 0.3f);
            Vec2 pb; float pby; sh.FromLocal(s.E[a].M.Pos, 0f, new Vec2(6f, 5f), 0f, out pb, out pby);
            s.E[b].M.Pos = pb; s.E[b].M.Y = 0f;
            s.Step(); s.Step();
            var log = new EventLog(); s.Events = log;
            float aim = (float)Math.Atan2(5f, 6f);
            In(s, a, new Vec2(0, 0), InputCmd.Light, 0f, aim); s.Step();
            for (int k = 0; k < 30; k++) { In(s, a, new Vec2(0, 0), 0, 0f, aim); s.Step(); }
            Assert.Equal(1, Hits(log, b));
        }

        [Fact]
        public void BotsFindEachOtherAndFightOnTheSphere()
        {
            var host = new ArenaHost(MatchRuleSet.SphereArena(), 8);
            double now = 0;
            for (int k = 0; k < 30 * 240; k++) { now += 1000.0 / 30.0; host.Tick(now); }
            Assert.True(host.EventCounts[(int)MatchEventType.Hit] > 10, "hits " + host.EventCounts[(int)MatchEventType.Hit]);
            for (int q = 0; q < host.Sim.SlotEntity.Length; q++)
            {
                int i = host.Sim.SlotEntity[q];
                if (!host.Sim.E[i].Deployed) continue;
                Assert.False(float.IsNaN(host.Sim.E[i].M.Pos.X) || float.IsNaN(host.Sim.E[i].M.Y));
                Assert.InRange(host.Sim.E[i].M.Pos.X, 0f, 128f);
                Assert.InRange(host.Sim.E[i].M.Pos.Z, 0f, 128f);
            }
        }
    }
}
