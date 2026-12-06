using System;
using StarStaker.NetBench;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using Xunit;

namespace StarStaker.Sim.Tests
{
    /// <summary>联网层：预测、校正、网络条件模拟（P0c）。全部在虚拟时间里运行，结果可重复。</summary>
    public class NetTests
    {
        [Fact]
        public void LonePlayerPredictionIsExactEvenOnBadNetwork()
        {
            // 场上只有一个人时没有别人来挤，客户端预测应当与服务器逐位一致：一次校正都不该有
            var r = NetHarness.Run(3, 1, 60, 5);
            Assert.Equal(0, r.CorrectionsPerMin);
            Assert.True(r.RttP50 > 150, "confirm p50=" + r.RttP50);
        }

        [Fact]
        public void EightPlayersOnPerfectNetworkHaveNoLargeCorrectionsAndNoFreezes()
        {
            var r = NetHarness.Run(-1, 8, 90, 3);
            Assert.Equal(0, r.LargeCorrectionsPerMin);
            Assert.Equal(0, r.StarvedPct);
            Assert.True(r.Kills > 5, "kills=" + r.Kills);
            Assert.True(r.KbpsDown < 80, "kbps=" + r.KbpsDown);
        }

        [Fact]
        public void ReliableTransportFreezesUnderLossAndDatagramDoesNot()
        {
            var tcp = NetHarness.Run(3, 4, 60, 2);
            var udp = NetHarness.Run(3, 4, 60, 2, 100, -1f, true);
            Assert.True(tcp.StarvedPct > 5, "tcp frozen=" + tcp.StarvedPct);
            Assert.True(udp.StarvedPct < 1, "datagram frozen=" + udp.StarvedPct);
        }

        [Fact]
        public void LagCompensationReducesShotDisputes()
        {
            var off = NetHarness.Run(1, 8, 120, 4, 100, 0f, false, true, false);
            var on = NetHarness.Run(1, 8, 120, 4, 100, 200f, false, true, false);
            Assert.True(on.ShotClientOnlyPct < off.ShotClientOnlyPct * 0.6, off.ShotClientOnlyPct + " -> " + on.ShotClientOnlyPct);
        }

        [Fact]
        public void ElasticHitMakesWhatTheShooterSawCountAndRemovesPullbacks() // NET-01、NET-02
        {
            var plain = NetHarness.Run(1, 8, 180, 4, 100, 200f, false, true, false);
            var elastic = NetHarness.Run(1, 8, 180, 4);
            Assert.True(elastic.ShotDisputePct < 5, "elastic dispute " + elastic.ShotDisputePct);
            Assert.True(elastic.ShotDisputePct < plain.ShotDisputePct * 0.5, plain.ShotDisputePct + " -> " + elastic.ShotDisputePct);
            Assert.True(elastic.CorrectionsPerMin < 1, "corrections " + elastic.CorrectionsPerMin);
        }

        [Fact]
        public void LinkEmulatorKeepsOrderAndStallsEverythingBehindALoss()
        {
            var l = new LinkEmulator(1) { DelayMs = 50, Loss = 0f, RtoMs = 200 };
            for (int i = 0; i < 5; i++) l.Enqueue(new[] { (byte)i }, 1, i * 10);
            byte[] d;
            Assert.False(l.TryDequeue(49, out d));
            Assert.True(l.TryDequeue(50, out d)); Assert.Equal(0, d[0]);
            Assert.False(l.TryDequeue(59, out d));
            // 丢包：后面的数据也要等
            var lossy = new LinkEmulator(1) { DelayMs = 50, Loss = 1f, RtoMs = 200 };
            lossy.Enqueue(new byte[] { 1 }, 1, 0);
            lossy.Loss = 0f;
            lossy.Enqueue(new byte[] { 2 }, 1, 10);
            Assert.False(lossy.TryDequeue(249, out d));
            Assert.True(lossy.TryDequeue(250, out d)); Assert.Equal(1, d[0]);
            Assert.True(lossy.TryDequeue(250, out d)); Assert.Equal(2, d[0]);
        }

        [Fact]
        public void ServerExecutesExactlyTheInputsItReceives()
        {
            // 输入没到时角色等待；一次到了很多就加快处理。无论哪种，执行的输入条数等于收到的条数
            var s = new Simulation(MatchRuleSet.PublicArena());
            int a = s.JoinPlayer(0, 0);
            var start = s.E[a].Pos;
            for (int k = 0; k < 10; k++) s.Step();
            Assert.Equal(start.X, s.E[a].Pos.X);
            for (uint q = 1; q <= 12; q++) s.SubmitInput(a, InputCmd.From(new Vec2(1, 0), 0f, 0), q, 0, -1f);
            int ticks = 0;
            while (s.QueuedInputs(a) > 0) { s.Step(); ticks++; }
            Assert.True(ticks < 12);
            Assert.Equal(12u, s.LastSeq[s.SlotOf[a]]);
            float speed = s.Rules.Units[s.E[a].Unit].Speed;
            Assert.Equal(start.X + 12 * speed / 30f, s.E[a].Pos.X, 3);
        }
    }
}
