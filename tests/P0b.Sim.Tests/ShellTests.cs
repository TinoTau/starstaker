using System;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using Xunit;

namespace StarStaker.Sim.Tests
{
    /// <summary>壳中斗的几何与移动（ARN-02、ARN-08 至 ARN-12）。</summary>
    public class ShellTests
    {
        static uint seq = 1;

        static Simulation Open(int unitA, Vec2 pa, Vec2 pb, out int a, out int b, bool covers = false)
        {
            var r = MatchRuleSet.ShellArena();
            if (!covers) r.TerrainTemplates = new[] { "open" };
            var s = new Simulation(r);
            a = s.JoinPlayer(0, unitA); b = s.JoinPlayer(1, 0);
            s.E[a].M.SafeLeft = 0; s.E[b].M.SafeLeft = 0;
            s.E[a].M.Pos = pa; s.E[b].M.Pos = pb;
            s.Step(); s.Step();
            return s;
        }

        static void In(Simulation s, int e, Vec2 move, byte buttons, float moveY = 0f, float pitch = 0f, bool auto = true, float aim = 0f)
        {
            s.SubmitInput(e, InputCmd.From(move, aim, buttons, 0f).WithVertical(moveY, pitch, auto), seq++, 0, -1f);
        }

        static int Hits(EventLog log, int target)
        {
            int n = 0;
            for (int i = 0; i < log.Recent.Count; i++)
                if (log.Recent[i].Type == MatchEventType.Hit && log.Recent[i].B == target && log.Recent[i].D == (int)HitVerdict.Hit) n++;
            return n;
        }

        [Fact]
        public void ShapeRoundTripsAndFramesAgree()
        {
            var sh = new ArenaShape(60f, 20f);
            Assert.Equal(60f / 6.28318548f, sh.Radius, 4);
            Vec2 p; float y;
            sh.FromLocal(new Vec2(12f, 7f), 1f, new Vec2(3f, -2f), 1.5f, out p, out y);
            Vec2 rel; float relY;
            sh.Local(new Vec2(12f, 7f), 1f, p, y, out rel, out relY);
            Assert.Equal(3f, rel.X, 3); Assert.Equal(-2f, rel.Z, 3); Assert.Equal(1.5f, relY, 3);
            // 正对面的内壁就在头顶：水平偏移为 0，高度差是直径
            sh.Local(new Vec2(10f, 5f), 0f, new Vec2(40f, 5f), 0f, out rel, out relY);
            Assert.Equal(0f, rel.X, 2); Assert.Equal(2f * sh.Radius, relY, 2);
        }

        [Fact]
        public void WalkingAroundTheInnerWallComesBackToTheStart() // 首尾相接
        {
            int a, b; var s = Open(0, new Vec2(10f, 3f), new Vec2(40f, 10f), out a, out b); // 沿着安全区外侧走
            bool wrapped = false; float prev = s.E[a].M.Pos.X;
            for (int k = 0; k < 300; k++) { In(s, a, new Vec2(1, 0), 0); s.Step(); if (s.E[a].M.Pos.X < prev - 30f) wrapped = true; prev = s.E[a].M.Pos.X; }
            Assert.True(wrapped);
            Assert.InRange(s.E[a].M.Pos.X, 8f, 12f); // 6 米/秒走 10 秒，正好一圈 60 米
            Assert.Equal(0f, s.E[a].M.Y);
        }

        [Fact]
        public void EndWallsStopMovementAlongTheAxis()
        {
            int a, b; var s = Open(0, new Vec2(10f, 10f), new Vec2(40f, 10f), out a, out b);
            for (int k = 0; k < 200; k++) { In(s, a, new Vec2(0, 1), 0); s.Step(); }
            Assert.InRange(s.E[a].M.Pos.Z, 19f, 20f);
            for (int k = 0; k < 400; k++) { In(s, a, new Vec2(0, -1), 0); s.Step(); }
            Assert.InRange(s.E[a].M.Pos.Z, 0f, 1f);
        }

        [Fact]
        public void TheOppositeWallIsVisibleButOutOfRifleRange() // ARN-08、ARN-09
        {
            int a, b; var s = Open(0, new Vec2(13.5f, 10f), new Vec2(43.5f, 10f), out a, out b, true);
            Assert.True(s.Terrain.Los(0, s.E[a].M.Pos, 0.8f, s.E[b].M.Pos, 0.8f)); // 隔着中空看得见，内壁上的掩体挡不住
            var log = new EventLog(); s.Events = log;
            In(s, a, new Vec2(0, 0), InputCmd.Light); s.Step();
            for (int k = 0; k < 30; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            Assert.Equal(0, Hits(log, b)); // 对面约 17.5 米，步枪射程 16 米

            var r = MatchRuleSet.ShellArena(); r.TerrainTemplates = new[] { "open" }; r.Weapons[1].Range = 20f;
            s = new Simulation(r);
            a = s.JoinPlayer(0, 0); b = s.JoinPlayer(1, 0);
            s.E[a].M.SafeLeft = 0; s.E[b].M.SafeLeft = 0; s.E[a].M.Pos = new Vec2(10f, 10f); s.E[b].M.Pos = new Vec2(40f, 10f);
            s.Step(); s.Step();
            log = new EventLog(); s.Events = log;
            In(s, a, new Vec2(0, 0), InputCmd.Light); s.Step();
            for (int k = 0; k < 30; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            Assert.Equal(1, Hits(log, b)); // 射程够就打得到头顶对面的人
        }

        [Fact]
        public void CoverOnTheWallBlocksShotsAlongTheWall()
        {
            // 两人离得近：内壁是凹的，离远了视线会从矮掩体上方越过去
            int a, b; var s = Open(0, new Vec2(11.8f, 10.5f), new Vec2(14.6f, 10.5f), out a, out b);
            for (int z = 9; z <= 11; z++) s.Terrain.Set(13, z, true);
            var log = new EventLog(); s.Events = log;
            In(s, a, new Vec2(0, 0), InputCmd.Light); s.Step();
            for (int k = 0; k < 30; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            Assert.Equal(0, Hits(log, b));
            for (int z = 9; z <= 11; z++) s.Terrain.Set(13, z, false);
            In(s, a, new Vec2(0, 0), InputCmd.Light); s.Step();
            for (int k = 0; k < 30; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            Assert.Equal(1, Hits(log, b));
        }

        [Fact]
        public void ShotsAcrossTheSeamHit()
        {
            int a, b; var s = Open(0, new Vec2(57f, 10.5f), new Vec2(3f, 10.5f), out a, out b);
            var log = new EventLog(); s.Events = log;
            In(s, a, new Vec2(0, 0), InputCmd.Light); s.Step(); // 朝 +X 方向打，目标在接缝另一侧
            for (int k = 0; k < 30; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            Assert.Equal(1, Hits(log, b));
        }

        [Fact]
        public void GravityFadesTowardTheAxis() // ARN-12
        {
            int a, b; var s = Open(0, new Vec2(10f, 10f), new Vec2(40f, 10f), out a, out b);
            float R = s.Terrain.ShapeOf(0).Radius;
            s.E[a].M.Y = 2f; s.E[a].M.PeakY = 2f;
            for (int k = 0; k < 6; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            float low = -s.E[a].M.VelY;
            s.E[a].M.Y = R - 1f; s.E[a].M.PeakY = R - 1f; s.E[a].M.VelY = 0f;
            for (int k = 0; k < 6; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            float high = -s.E[a].M.VelY;
            Assert.True(high > 0f && high < low * 0.5f, low + " vs " + high);
        }

        [Fact]
        public void HoldingAscendFliesAcrossTheHollowToTheOppositeWall() // ARN-02
        {
            int a, b; var s = Open(0, new Vec2(10f, 10f), new Vec2(40f, 4f), out a, out b);
            s.E[a].M.Flight = 10;
            float top = 0f; bool flipped = false;
            for (int k = 0; k < 300; k++)
            {
                In(s, a, new Vec2(0, 0), 0, 1f); s.Step();
                top = Math.Max(top, s.E[a].M.Y);
                if (Math.Abs(s.E[a].M.Pos.X - 40f) < 0.5f) flipped = true;
            }
            Assert.True(flipped);
            Assert.True(top > s.Terrain.ShapeOf(0).Radius - 0.5f);
            Assert.Equal(40f, s.E[a].M.Pos.X, 1);
            Assert.Equal(0f, s.E[a].M.Y);          // 落在对面的内壁上
            Assert.Equal(s.Rules.Units[0].MaxShield, s.E[a].Shield);
        }

        [Fact]
        public void HigherUpTheSameSpeedSweepsMoreOfTheWall() // ARN-10
        {
            int a, b; var s = Open(0, new Vec2(10f, 10f), new Vec2(40f, 4f), out a, out b);
            float R = s.Terrain.ShapeOf(0).Radius;
            s.E[a].M.Flight = 10; s.E[a].M.Y = R * 0.5f; s.E[a].M.Hover = true; s.E[a].M.PeakY = R * 0.5f;
            float x0 = s.E[a].M.Pos.X;
            for (int k = 0; k < 30; k++) { In(s, a, new Vec2(1, 0), 0); s.Step(); }
            Assert.InRange(s.E[a].M.Pos.X - x0, 10.5f, 12.5f); // 地面上一秒走 6 米；在半径一半的高度，扫过的内壁是 12 米
        }

        [Fact]
        public void GrenadeLobbedUpwardFallsBackToTheFiringSide() // ARN-09
        {
            int a, b; var s = Open(MatchRuleSet.UnitGrenade, new Vec2(10f, 10f), new Vec2(40f, 4f), out a, out b);
            var log = new EventLog(); s.Events = log;
            In(s, a, new Vec2(0, 0), InputCmd.Light, 0f, 1.35f, false); s.Step();
            for (int k = 0; k < 200; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            bool found = false;
            for (int i = 0; i < log.Recent.Count; i++)
                if (log.Recent[i].Type == MatchEventType.Explode)
                {
                    found = true;
                    Assert.InRange(log.Recent[i].X, 8f, 26f);            // 落回发射的这一侧（对面在 40 附近）
                    Assert.True(log.Recent[i].P < 150, "height cm " + log.Recent[i].P);
                }
            Assert.True(found);
        }

        [Fact]
        public void BotsFightInsideTheShell()
        {
            var host = new ArenaHost(MatchRuleSet.ShellArena(), 6);
            double now = 0;
            for (int k = 0; k < 30 * 90; k++) { now += 1000.0 / 30.0; host.Tick(now); }
            Assert.True(host.EventCounts[(int)MatchEventType.Hit] > 20, "hits " + host.EventCounts[(int)MatchEventType.Hit]);
            Assert.True(host.EventCounts[(int)MatchEventType.Kill] > 0, "kills " + host.EventCounts[(int)MatchEventType.Kill]);
            for (int q = 0; q < host.Sim.SlotEntity.Length; q++)
            {
                int i = host.Sim.SlotEntity[q];
                if (!host.Sim.E[i].Deployed) continue;
                Assert.InRange(host.Sim.E[i].M.Pos.X, 0f, 60f);
                Assert.InRange(host.Sim.E[i].M.Pos.Z, 0f, 20f);
                Assert.False(float.IsNaN(host.Sim.E[i].M.Y));
            }
        }

        // 掩体模板里第一座：柱子在 (4,4)、(5,4)，顶棚盖住 u 3..6、v 3..5
        [Fact]
        public void RoofedCoverShelterFromAboveButNotFromTheSide() // ARN-30
        {
            int a, b; var s = Open(0, new Vec2(10.5f, 3.5f), new Vec2(6.5f, 3.5f), out a, out b, true);
            Assert.Equal(3, s.Terrain.Kind(6, 3));
            Assert.Equal(1, s.Terrain.Kind(4, 4));
            var log = new EventLog(); s.Events = log;
            // 从旁边沿着地面打：顶棚在头顶上方，挡不住
            In(s, a, new Vec2(0, 0), InputCmd.Light, 0f, 0f, true, 3.14159f); s.Step();
            for (int k = 0; k < 30; k++) { In(s, a, new Vec2(0, 0), 0, 0f, 0f, true, 3.14159f); s.Step(); }
            Assert.Equal(1, Hits(log, b));
            // 从正上方的空中打：被顶棚挡住
            s.E[a].M.Flight = 10; s.E[a].M.Hover = true; s.E[a].M.Pos = new Vec2(6.5f, 3.5f); s.E[a].M.Y = 6f; s.E[a].M.PeakY = 6f;
            for (int k = 0; k < 5; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            int before = Hits(log, b);
            Assert.False(s.Terrain.Los(0, s.E[a].M.Pos, s.E[a].M.Y + 0.8f, s.E[b].M.Pos, 0.8f));
            In(s, a, new Vec2(0, 0), InputCmd.Light); s.Step();
            for (int k = 0; k < 30; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            Assert.Equal(before, Hits(log, b));
        }

        [Fact]
        public void YouCanWalkUnderTheRoofButNotJumpThroughItAndFlyersCanLandOnTop() // ARN-30
        {
            int a, b; var s = Open(0, new Vec2(8.5f, 3.5f), new Vec2(40f, 10f), out a, out b, true);
            for (int k = 0; k < 20; k++) { In(s, a, new Vec2(-1, 0), 0); s.Step(); }
            Assert.InRange(s.E[a].M.Pos.X, 3f, 7f); // 走进了顶棚下面
            float peak = 0f;
            In(s, a, new Vec2(0, 0), InputCmd.Jump); s.Step();
            for (int k = 0; k < 30; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); peak = Math.Max(peak, s.E[a].M.Y); }
            Assert.True(peak <= 0.41f, "peak " + peak); // 头顶到板底
            // 在外面起跳够不到顶：跳不上去
            s.E[a].M.Pos = new Vec2(8.5f, 3.5f);
            In(s, a, new Vec2(-1, 0), InputCmd.Jump); s.Step();
            for (int k = 0; k < 40; k++) { In(s, a, new Vec2(-1, 0), 0); s.Step(); }
            Assert.Equal(0f, s.E[a].M.Y);
            // 满级飞行可以落在顶上
            s.E[a].M.Flight = 10; s.E[a].M.Hover = true; s.E[a].M.Pos = new Vec2(5.5f, 3.5f); s.E[a].M.Y = 5f; s.E[a].M.PeakY = 5f;
            for (int k = 0; k < 60; k++) { In(s, a, new Vec2(0, 0), 0, -1f); s.Step(); }
            Assert.Equal(s.Terrain.RoofTop, s.E[a].M.Y, 2);
        }
    }
}
