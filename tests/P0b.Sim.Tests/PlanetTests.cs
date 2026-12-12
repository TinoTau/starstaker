using System;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using Xunit;

namespace StarStaker.Sim.Tests
{
    /// <summary>迷你星球（ARN-01、ARN-38）与四支队伍（ARN-37）。</summary>
    public class PlanetTests
    {
        static uint seq = 1;

        static Simulation Open(out int a, out int b, bool covers = false)
        {
            var r = MatchRuleSet.PlanetArena();
            if (!covers) r.TerrainTemplates = new[] { "open" };
            var s = new Simulation(r);
            a = s.JoinPlayer(0, 0); b = s.JoinPlayer(1, 0);
            s.E[a].M.SafeLeft = 0; s.E[b].M.SafeLeft = 0;
            s.E[a].M.Pos = s.Terrain.ShapeOf(0).ChartOf(0.1f, 1f, 0.2f);
            s.Step(); s.Step();
            return s;
        }

        static void In(Simulation s, int e, Vec2 move, byte buttons, float moveY = 0f, float aim = 0f)
        {
            s.SubmitInput(e, InputCmd.From(move, aim, buttons, 0f).WithVertical(moveY, 0f, true), seq++, 0, -1f);
        }

        static void Place(Simulation s, int from, int who, float ahead, float y)
        {
            Vec2 p; float py;
            s.Terrain.ShapeOf(0).FromLocal(s.E[from].M.Pos, 0f, new Vec2(ahead, 0f), 0f, out p, out py);
            s.E[who].M.Pos = p; s.E[who].M.Y = y; s.E[who].M.PeakY = y;
        }

        static int Hits(EventLog log, int target)
        {
            int n = 0;
            for (int i = 0; i < log.Recent.Count; i++)
                if (log.Recent[i].Type == MatchEventType.Hit && log.Recent[i].B == target && log.Recent[i].D == (int)HitVerdict.Hit) n++;
            return n;
        }

        [Fact]
        public void FourTeamsOnBothCurvedArenas() // ARN-37、ARN-38
        {
            foreach (var r in new[] { MatchRuleSet.SphereArena(), MatchRuleSet.PlanetArena() })
            {
                Assert.Equal(4, r.Factions.Length);
                Assert.Equal(4, r.Zones.Count);
                var sh = r.MakeRooms().Shape(0);
                for (int i = 0; i < 4; i++)
                    for (int j = i + 1; j < 4; j++)
                    {
                        Assert.True(r.IsHostile(i, j));
                        // 四个安全区两两距离相等
                        Assert.Equal(sh.GroundDist(r.Zones[0].Center, r.Zones[1].Center), sh.GroundDist(r.Zones[i].Center, r.Zones[j].Center), 1);
                    }
            }
        }

        [Fact]
        public void YouStandOnTheOutsideAndGravityPullsYouBack()
        {
            int a, b; var s = Open(out a, out b);
            var sh = s.Terrain.ShapeOf(0);
            Assert.True(sh.Outer);
            V3 eu, up, ev; sh.Frame(s.E[a].M.Pos, out eu, out up, out ev);
            Assert.True(V3.Dot(up, sh.World(s.E[a].M.Pos, 0f)) > 0f);                 // “上”背离球心
            Assert.Equal(sh.Radius + 2f, sh.World(s.E[a].M.Pos, 2f).Len, 3);
            float peak = 0f;
            In(s, a, new Vec2(0, 0), InputCmd.Jump); s.Step();
            for (int k = 0; k < 40; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); peak = Math.Max(peak, s.E[a].M.Y); }
            Assert.InRange(peak, 1.1f, 1.3f);
            Assert.Equal(0f, s.E[a].M.Y);
        }

        // ARC-R172（2026-12-13，取代 ARN-01 的“远处的人会被地平线挡住”）：视线、子弹都沿弧面走，没有地平线
        [Fact]
        public void ThereIsNoHorizonSightAndBulletsFollowTheArc()
        {
            int a, b; var s = Open(out a, out b);
            var t = s.Terrain;
            Place(s, a, b, 8f, 0f);
            Assert.True(t.Los(0, s.E[a].M.Pos, 0.8f, s.E[b].M.Pos, 0.8f));       // 近处看得见
            Place(s, a, b, 20f, 0f);
            Assert.True(t.Los(0, s.E[a].M.Pos, 0.8f, s.E[b].M.Pos, 0.8f));       // 20 米外也看得见：视线沿着弧面，没有地平线
            // 20 米外的人打得到：子弹沿着弧面飞
            var log = new EventLog(); s.Events = log;
            s.Rules.Weapons[1].Range = 40f;
            s.Step(); s.Step();
            In(s, a, new Vec2(0, 0), InputCmd.Light); s.Step();
            for (int k = 0; k < 40; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            Assert.True(Hits(log, b) > 0, "the bullet did not follow the arc to the target");
        }

        [Fact]
        public void WalkingStraightGoesAroundThePlanet()
        {
            int a, b; var s = Open(out a, out b);
            var sh = s.Terrain.ShapeOf(0);
            s.E[a].M.Pos = sh.ChartOf(0f, 1f, 0f);
            V3 start = sh.World(s.E[a].M.Pos, 0f);
            float far = 0f; int back = -1;
            for (int k = 0; k < 1100; k++)
            {
                V3 eu, up, ev; sh.Frame(s.E[a].M.Pos, out eu, out up, out ev);
                V3 n = sh.World(s.E[a].M.Pos, 0f).Normalized;
                V3 tangent = V3.Cross(new V3(1, 0, 0), n).Normalized;
                In(s, a, new Vec2(V3.Dot(tangent, eu), V3.Dot(tangent, ev)), 0); s.Step();
                float d = (sh.World(s.E[a].M.Pos, 0f) - start).Len;
                far = Math.Max(far, d);
                if (k > 500 && d < 1.5f && back < 0) back = k;
            }
            Assert.True(far > 2f * sh.Radius - 1f, "far " + far);
            Assert.InRange(back, 900, 990); // 一圈 2π×30 = 188 米，6 米/秒，约 31.4 秒
        }

        [Fact]
        public void FlightStopsAtTheCeiling()
        {
            int a, b; var s = Open(out a, out b);
            s.E[a].M.Flight = 10;
            for (int k = 0; k < 300; k++) { In(s, a, new Vec2(0, 0), 0, 1f); s.Step(); }
            Assert.Equal(s.Rules.Ceiling, s.E[a].M.Y, 2); // 不会飞走
        }

        [Fact]
        public void RoofedCoverSheltersFromAboveOnThePlanetToo() // ARN-38
        {
            int a, b; var s = Open(out a, out b, true);
            var sh = s.Terrain.ShapeOf(0); var t = s.Terrain;
            Assert.True(t.Covers.Length > 40, "covers " + t.Covers.Length);
            var c = t.Covers[0];
            for (int i = t.Covers.Length / 3; i < t.Covers.Length; i++) if (t.Covers[i].Type == 0) { c = t.Covers[i]; break; }
            Assert.Equal(0, c.Type);
            Vec2 under, side; float y;
            V3 wu = c.Base + c.Eu * 1.5f; sh.ToChart(wu.X, wu.Y, wu.Z, out under, out y);
            V3 ws = c.Base + c.Eu * 1.5f + c.Ev * 5f; sh.ToChart(ws.X, ws.Y, ws.Z, out side, out y);
            Assert.False(t.Blocked3(0, under.X, under.Z, 0.45f, 0f));
            Assert.True(t.Los(0, side, 0.8f, under, 0.8f));
            Assert.False(t.Los(0, under, 8f, under, 0.8f));
        }

        [Fact]
        public void SixteenBotsInFourTeamsFightOnThePlanet()
        {
            var host = new ArenaHost(MatchRuleSet.PlanetArena(), 16);
            double now = 0;
            for (int k = 0; k < 30 * 180; k++) { now += 1000.0 / 30.0; host.Tick(now); }
            Assert.True(host.EventCounts[(int)MatchEventType.Hit] > 20, "hits " + host.EventCounts[(int)MatchEventType.Hit]);
            int[] per = new int[4];
            for (int q = 0; q < host.Sim.SlotEntity.Length; q++)
            {
                int i = host.Sim.SlotEntity[q];
                if (!host.Sim.E[i].Deployed) continue;
                per[host.Sim.E[i].Faction]++;
                Assert.False(float.IsNaN(host.Sim.E[i].M.Pos.X) || float.IsNaN(host.Sim.E[i].M.Y));
                Assert.InRange(host.Sim.E[i].M.Y, 0f, host.Sim.Rules.Ceiling + 0.01f);
            }
            for (int f = 0; f < 4; f++) Assert.Equal(4, per[f]);
        }
    }
}
