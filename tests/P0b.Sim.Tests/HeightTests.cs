using System;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    /// <summary>高度、跳跃、滞空（P1a；ARN-06、ARN-11 至 ARN-21）。</summary>
    public class HeightTests
    {
        static uint seq = 1;

        static Simulation Open(int unitA, int unitB, float ax, float bx, out int a, out int b)
        {
            var r = Cage.Rules().WithoutWindup();
            r.TerrainTemplates = new[] { StationLayout.TemplateOf("open") };
            var s = new Simulation(r);
            a = Cage.Join(s, Cage.Red, unitA); b = Cage.Join(s, Cage.Blue, unitB);
            s.E[a].M.SafeLeft = 0; s.E[b].M.SafeLeft = 0;
            s.E[a].M.Pos = Cage.At(ax, 24.5f); s.E[b].M.Pos = Cage.At(bx, 24.5f);
            s.Step(); s.Step();
            return s;
        }

        static void In(Simulation s, int e, Vec2 move, byte buttons, float moveY = 0f, float lunge = 0f, float lungePitch = 0f)
        {
            s.SubmitInput(e, InputCmd.From(move, 0f, buttons, lunge).WithVertical(moveY, 0f, true).WithLungePitch(lungePitch), seq++, 0, -1f);
        }
        const float Up = 1.5707f;

        static void Cover(Simulation s, int x0, int x1)
        {
            for (int x = x0; x <= x1; x++) for (int z = 23; z <= 25; z++) Cage.Set(s, x, z, true);
        }

        static int Hits(EventLog log, int target)
        {
            int n = 0;
            for (int i = 0; i < log.Recent.Count; i++)
                if (log.Recent[i].Type == MatchEventType.Hit && log.Recent[i].B == target && log.Recent[i].D == (int)HitVerdict.Hit) n++;
            return n;
        }

        [Fact]
        public void JumpReachesJumpHeightAndLands()
        {
            int a, b; var s = Open(0, 0, 10f, 40f, out a, out b);
            In(s, a, new Vec2(0, 0), InputCmd.Jump); s.Step();
            float peak = 0f;
            for (int k = 0; k < 40; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); peak = Math.Max(peak, s.E[a].M.Y); }
            Assert.InRange(peak, 1.1f, 1.3f);
            Assert.Equal(0f, s.E[a].M.Y);
            Assert.Equal(s.Rules.Units[0].MaxShield, s.E[a].Shield); // 普通跳跃不受伤
        }

        [Fact]
        public void CoverStopsAWalkerButCanBeJumpedOnto()
        {
            int a, b; var s = Open(0, 0, 10f, 40f, out a, out b);
            Cover(s, 13, 14);
            for (int k = 0; k < 40; k++) { In(s, a, new Vec2(1, 0), 0); s.Step(); }
            Assert.True(s.E[a].M.Pos.X < Cage.X(13f), "walked into cover: " + s.E[a].M.Pos.X);
            Assert.Equal(0f, s.E[a].M.Y);
            In(s, a, new Vec2(1, 0), InputCmd.Jump); s.Step();
            for (int k = 0; k < 14; k++) { In(s, a, new Vec2(1, 0), 0); s.Step(); }
            for (int k = 0; k < 20; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            Assert.InRange(s.E[a].M.Pos.X, Cage.X(13f), Cage.X(15f));
            Assert.Equal(1f, s.E[a].M.Y, 3); // 站在掩体上
        }

        [Fact]
        public void CoverBlocksAShotFromTheGroundButNotFromOnTop()
        {
            int a, b; var s = Open(0, 0, 10f, 19f, out a, out b);
            Cover(s, 13, 14);
            var log = new EventLog(); s.Events = log;
            In(s, a, new Vec2(0, 0), InputCmd.Light); s.Step();
            for (int k = 0; k < 30; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            Assert.Equal(0, Hits(log, b));
            s.E[a].M.Pos = Cage.At(14.5f, 24.5f); s.E[a].M.Y = 1f; s.E[a].M.PeakY = 1f;
            for (int k = 0; k < 3; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            In(s, a, new Vec2(0, 0), InputCmd.Light); s.Step();
            for (int k = 0; k < 30; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            Assert.Equal(1, Hits(log, b));
        }

        [Fact]
        public void AirDodgeFallsWithoutFlightAndFloatsWithIt() // STN-R46（跳起来也能闪避，改掉 ARN-14 的前半句）、ARN-14（有飞行等级时闪避不受重力）
        {
            int a, b; var s = Open(0, 0, 10f, 40f, out a, out b);
            In(s, a, new Vec2(0, 0), InputCmd.Jump); s.Step();
            for (int k = 0; k < 5; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            Assert.True(s.E[a].M.Y > 0.05f, "not in the air");
            float fx = s.E[a].M.Pos.X, fv = s.E[a].M.VelY;
            In(s, a, new Vec2(1, 0), InputCmd.Dodge); s.Step();
            Assert.True(s.E[a].M.DodgeCd > 0);          // 没有飞行等级，跳在半空也闪避了
            Assert.True(s.E[a].M.InvulnLeft > 0);
            for (int k = 0; k < 6; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            Assert.True(s.E[a].M.Pos.X > fx + 1f);      // 横移了一段
            Assert.True(s.E[a].M.VelY < fv - 0.5f, "gravity did not act during the dodge: " + fv + " -> " + s.E[a].M.VelY);   // 照样受重力（边闪边落）

            s = Open(0, 0, 10f, 40f, out a, out b);
            s.E[a].M.Flight = 1;
            In(s, a, new Vec2(0, 0), InputCmd.Jump); s.Step();
            for (int k = 0; k < 5; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            float y0 = s.E[a].M.Y, x0 = s.E[a].M.Pos.X;
            In(s, a, new Vec2(1, 0), InputCmd.Dodge); s.Step();
            Assert.True(s.E[a].M.DodgeCd > 0);
            for (int k = 0; k < 6; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            Assert.Equal(y0, s.E[a].M.Y, 3);            // 闪避期间不受重力
            Assert.True(s.E[a].M.Pos.X > x0 + 1f);      // 横移了一段
        }

        [Fact]
        public void FallDamageOnlyWithoutHover() // ARN-15
        {
            int a, b; var s = Open(0, 0, 10f, 40f, out a, out b);
            float full = s.Rules.Units[0].MaxShield;
            s.E[a].M.Y = 4.5f; s.E[a].M.PeakY = 4.5f;
            for (int k = 0; k < 40 && s.E[a].M.Y > 0f; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            Assert.Equal(0f, s.E[a].M.Y);
            float lost = (4.5f - s.Rules.FallSafeHeight(0)) * s.Rules.FallDamagePerM;
            Assert.InRange(full - s.E[a].Shield, lost - 1.5f, lost + 0.1f); // 落地后护盾会自动恢复一点

            // 满级之前都有坠落伤害，起算高度是自己的跳跃高度（ARN-26）
            s = Open(0, 0, 10f, 40f, out a, out b);
            s.E[a].M.Flight = 5; s.E[a].M.Y = 4.5f; s.E[a].M.PeakY = 4.5f;
            for (int k = 0; k < 90 && s.E[a].M.Y > 0f; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            Assert.Equal(0f, s.E[a].M.Y);
            lost = (4.5f - s.Rules.FallSafeHeight(5)) * s.Rules.FallDamagePerM;
            Assert.InRange(full - s.E[a].Shield, lost - 1.5f, lost + 0.1f);

            // 满级没有
            s = Open(0, 0, 10f, 40f, out a, out b);
            s.E[a].M.Flight = 10; s.E[a].M.Y = 3f; s.E[a].M.PeakY = 3f;
            for (int k = 0; k < 20; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            Assert.Equal(3f, s.E[a].M.Y, 3); // 完全失重：不会自己掉下来
            for (int k = 0; k < 90; k++) { In(s, a, new Vec2(0, 0), 0, -1f); s.Step(); }
            Assert.Equal(0f, s.E[a].M.Y);
            Assert.Equal(full, s.E[a].Shield);
        }

        [Fact]
        public void HigherFlightLevelMeansLessGravity() // ARN-16、ARN-17
        {
            float[] peak = new float[4];
            for (int lv = 0; lv < 3; lv++)
            {
                int a, b; var s = Open(0, 0, 10f, 40f, out a, out b);
                s.E[a].M.Flight = (byte)lv;
                In(s, a, new Vec2(0, 0), InputCmd.Jump); s.Step();
                for (int k = 0; k < 90; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); peak[lv] = Math.Max(peak[lv], s.E[a].M.Y); }
            }
            Assert.True(peak[0] < peak[1] && peak[1] < peak[2], peak[0] + " " + peak[1] + " " + peak[2]);
            Assert.Equal(1.2f / 0.8f, peak[2], 1); // 2 级：重力剩八成

            // 满级之前不能保持飞行：按升空没有用（ARN-25）
            int e1, e2; var s1 = Open(0, 0, 10f, 40f, out e1, out e2);
            s1.E[e1].M.Flight = 9;
            for (int k = 0; k < 90; k++) { In(s1, e1, new Vec2(0, 0), 0, 1f); s1.Step(); }
            Assert.Equal(0f, s1.E[e1].M.Y);

            int c, d; var s3 = Open(0, 0, 10f, 40f, out c, out d);
            s3.E[c].M.Flight = 10;
            for (int k = 0; k < 90; k++) { In(s3, c, new Vec2(0, 0), 0, 1f); s3.Step(); }
            Assert.Equal(MatchRuleSet.OctagonCeiling, s3.E[c].M.Y, 3); // 满级升到天花板，也只到天花板
            for (int k = 0; k < 60; k++) { In(s3, c, new Vec2(0, 0), 0); s3.Step(); }
            Assert.Equal(MatchRuleSet.OctagonCeiling, s3.E[c].M.Y, 3); // 松手后停在原处
            for (int k = 0; k < 20; k++) { In(s3, c, new Vec2(0, 0), 0, -1f); s3.Step(); }
            Assert.Equal(0f, s3.E[c].M.Y);                  // 俯冲回到地面
            Assert.Equal(s3.Rules.Units[0].MaxShield, s3.E[c].Shield);
        }

        [Fact]
        public void RifleOnTheGroundCanHitAFlyer()
        {
            int a, b; var s = Open(0, 0, 10f, 16f, out a, out b);
            s.E[b].M.Flight = 10; s.E[b].M.Y = 3f;
            var log = new EventLog(); s.Events = log;
            s.Step(); s.Step();
            In(s, a, new Vec2(0, 0), InputCmd.Light); s.Step();
            for (int k = 0; k < 30; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            Assert.Equal(1, Hits(log, b));
        }

        [Fact]
        public void SwordCannotReachAFlyerFromTheGroundEvenWithAJump() // ARN-17、ARN-18
        {
            int a, b; var s = Open(1, 0, 10f, 12f, out a, out b);
            s.E[b].M.Flight = 10; s.E[b].M.Y = MatchRuleSet.OctagonCeiling;
            var log = new EventLog(); s.Events = log;
            s.Step(); s.Step();
            byte atk = InputCmd.Light | InputCmd.LungeTarget;
            In(s, a, new Vec2(0, 0), atk, 0f, 2.5f, Up); s.Step(); // 在地面上：俯仰无效，只做横向
            for (int k = 0; k < 20; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            Assert.Equal(0f, s.E[a].M.Y);
            s.E[a].M.Pos = Cage.At(10f, 24.5f);
            In(s, a, new Vec2(0, 0), InputCmd.Jump); s.Step();
            for (int k = 0; k < 9; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            In(s, a, new Vec2(0, 0), atk, 0f, 2.5f, Up); s.Step(); // 跳到最高点朝上突进：1.2 + 2.5 + 1.5 仍够不着天花板
            for (int k = 0; k < 20; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            Assert.Equal(0, Hits(log, b));
        }

        [Fact]
        public void SwordWithFlightGearReachesAFlyerAndHangsInTheAir() // ARN-18、ARN-19
        {
            // 3 级滞空的剑士跳到最高点再朝上突进，够得着天花板处的飞行者；2 级够不着（ARN-23、ARN-28）
            int a, b; var s = Open(1, 0, 10f, 12f, out a, out b);
            s.E[a].M.Flight = 3;
            s.E[b].M.Flight = 10; s.E[b].M.Y = MatchRuleSet.OctagonCeiling;
            var log = new EventLog(); s.Events = log;
            s.Step(); s.Step();
            In(s, a, new Vec2(0, 0), InputCmd.Jump); s.Step();
            for (int k = 0; k < 12; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            float y0 = s.E[a].M.Y;
            Assert.True(y0 > 1.6f, "apex " + y0);
            In(s, a, new Vec2(0, 0), (byte)(InputCmd.Light | InputCmd.LungeTarget), 0f, 2.5f, Up); s.Step();
            for (int k = 0; k < 8; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            Assert.Equal(1, Hits(log, b));
            Assert.Equal(y0 + 2.5f, s.E[a].M.Y, 1); // 突进把自己带上去了，命中后短暂滞留
            Assert.True(s.E[a].M.HangLeft > 0);
        }

        [Fact]
        public void AirLungeThatMissesDoesNotHang()
        {
            int a, b; var s = Open(1, 0, 10f, 40f, out a, out b);
            s.E[a].M.Flight = 2;
            In(s, a, new Vec2(0, 0), InputCmd.Jump); s.Step();
            for (int k = 0; k < 10; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            In(s, a, new Vec2(0, 0), (byte)(InputCmd.Light | InputCmd.LungeTarget), 0f, 2f); s.Step();
            for (int k = 0; k < 6; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            Assert.Equal(0, s.E[a].M.HangLeft);
        }

        [Fact]
        public void JumpLungeHitFromBelowHangsInTheAir() // 没有飞行等级：跳起突进打到低空的人，命中后短暂滞留（ARN-19）
        {
            int a, b; var s = Open(1, 0, 10f, 12f, out a, out b);
            s.E[b].M.Flight = 2; s.E[b].M.Y = 2.5f;
            var log = new EventLog(); s.Events = log;
            s.Step(); s.Step();
            In(s, a, new Vec2(0, 0), InputCmd.Jump); s.Step();
            for (int k = 0; k < 8; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            In(s, a, new Vec2(0, 0), (byte)(InputCmd.Light | InputCmd.LungeTarget), 0f, 0.5f); s.Step();
            float y = s.E[a].M.Y;
            Assert.True(y > 1.0f, "apex " + y);
            for (int k = 0; k < 8; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            Assert.Equal(1, Hits(log, b));
            Assert.Equal(y, s.E[a].M.Y, 3);
            Assert.True(s.E[a].M.HangLeft > 0);
        }

        [Fact]
        public void Level2SwordCannotReachTheCeilingByJumping() // ARN-23
        {
            int a, b; var s = Open(1, 0, 10f, 12f, out a, out b);
            s.E[a].M.Flight = 2;
            s.E[b].M.Flight = 10; s.E[b].M.Y = MatchRuleSet.OctagonCeiling;
            var log = new EventLog(); s.Events = log;
            s.Step(); s.Step();
            float peak = 0f;
            In(s, a, new Vec2(0, 0), InputCmd.Jump); s.Step();
            for (int k = 0; k < 40; k++)
            {
                bool swing = k == 11; // 在最高点出手
                In(s, a, new Vec2(0, 0), swing ? (byte)(InputCmd.Light | InputCmd.LungeTarget) : (byte)0, 0f, swing ? 2.5f : 0f, swing ? Up : 0f); s.Step();
                peak = Math.Max(peak, s.E[a].M.Y);
            }
            Assert.True(peak > 3.8f, "peak " + peak); // 跳 1.5 再突进 2.5
            Assert.Equal(0, Hits(log, b));
        }

        [Fact]
        public void JumpingOffCoverHurtsButWalkingOffDoesNot() // ARN-26：超过自己的跳跃高度才有伤害
        {
            int a, b; var s = Open(0, 0, 14.5f, 40f, out a, out b);
            Cover(s, 13, 15);
            float full = s.Rules.Units[0].MaxShield;
            s.E[a].M.Y = 1f; s.E[a].M.PeakY = 1f;
            for (int k = 0; k < 40; k++) { In(s, a, new Vec2(1, 0), 0); s.Step(); }
            Assert.Equal(0f, s.E[a].M.Y);
            Assert.Equal(full, s.E[a].Shield);

            s = Open(0, 0, 14.5f, 40f, out a, out b);
            Cover(s, 13, 15);
            s.E[a].M.Y = 1f; s.E[a].M.PeakY = 1f;
            In(s, a, new Vec2(1, 0), InputCmd.Jump); s.Step();
            for (int k = 0; k < 40 && s.E[a].M.Y > 0f; k++) { In(s, a, new Vec2(1, 0), 0); s.Step(); }
            Assert.True(s.E[a].Shield < full - 5f, "shield " + s.E[a].Shield);
        }

        [Fact]
        public void ShootingFromTheAirHitsAGroundTarget()
        {
            int a, b; var s = Open(0, 0, 10f, 18f, out a, out b);
            s.E[a].M.Flight = 10; s.E[a].M.Y = MatchRuleSet.OctagonCeiling; s.E[a].M.Hover = true;
            var log = new EventLog(); s.Events = log;
            s.Step(); s.Step();
            In(s, a, new Vec2(0, 0), InputCmd.Light); s.Step();
            for (int k = 0; k < 30; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            Assert.Equal(1, Hits(log, b));
            // 跳起来的时候也一样
            s = Open(0, 0, 10f, 18f, out a, out b);
            log = new EventLog(); s.Events = log;
            In(s, a, new Vec2(0, 0), InputCmd.Jump); s.Step();
            for (int k = 0; k < 6; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            In(s, a, new Vec2(0, 0), InputCmd.Light); s.Step();
            for (int k = 0; k < 30; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            Assert.Equal(1, Hits(log, b));
        }

        [Fact]
        public void PitchedShotFromTheAirFliesDownToTheAimPoint()
        {
            // 瞄得偏了、没有锁定：子弹也应该飞向瞄准点（地面），而不是水平飞过头顶
            int a, b; var s = Open(0, 0, 10f, 18f, out a, out b);
            s.E[a].M.Flight = 10; s.E[a].M.Y = MatchRuleSet.OctagonCeiling; s.E[a].M.Hover = true;
            s.E[b].M.Pos = Cage.At(18f, 26.6f); // 偏离瞄准线 2.1 米，超出弹性范围
            var log = new EventLog(); s.Events = log;
            s.Step(); s.Step();
            float pitch = (float)Math.Atan2(-MatchRuleSet.OctagonCeiling, 8f);
            s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), 0f, InputCmd.Light, 0f).WithVertical(0f, pitch, false), seq++, 0, -1f);
            s.Step();
            Assert.Equal(1, s.ProjCount);
            Assert.True(s.Proj[0].VelY < -10f, "vy " + s.Proj[0].VelY);
            Assert.Equal(0, Hits(log, b));
        }

        [Fact]
        public void RifleHasALimitedRange() // CMB-07
        {
            int a, b; var s = Open(0, 0, 10f, 10f + 17.5f, out a, out b);
            var log = new EventLog(); s.Events = log;
            In(s, a, new Vec2(0, 0), InputCmd.Light); s.Step();
            for (int k = 0; k < 30; k++) { In(s, a, new Vec2(0, 0), 0); s.Step(); }
            Assert.Equal(0, Hits(log, b));
        }
    }
}
