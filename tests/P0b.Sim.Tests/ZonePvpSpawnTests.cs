// 产区 PvP 第五步（下）（设计文档 V0.27.6 第一百零六节；TPL-R80“给几个固定的复活点，避免被堵”）：进攻方自己选在船边哪一个复活点复活；
// 没选过、选了“自动”的去附近对方玩家最少的那一个；不是己方有的序号不理。和战术小队选出生点是同一条指令（SubmitSpawnChoice）。
using System;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class ZonePvpSpawnTests
    {
        static Simulation Match(out int d, out int a)
        {
            var r = MatchRuleSet.Create("pvp-zone", new MatchParams { Seed = 3, Landform = Landform.Plain, TerrainSeed = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = new[] { "Pve.Fort.WeaponsFire=false", "Pve.HurricaneEverySec=100000" } });
            var s = new Simulation(r);
            d = s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle); a = s.JoinPlayer(r.Pve.Attackers, MatchRuleSet.UnitRifle);
            for (int k = 0; k < 10; k++) s.Step();
            Assert.NotEqual(PvePhase.None, s.Phase);
            return s;
        }
        /// <summary>打死，等到复活，返回复活的位置。</summary>
        static Vec2 DieAndComeBack(Simulation s, int e)
        {
            s.E[e].M.SafeLeft = 0;
            for (int k = 0; k < 200 && s.E[e].Alive; k++) s.Damage(-1, -1, 0, e, s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 10000000f, 0, 0, -1);
            Assert.False(s.E[e].Alive);
            for (int k = 0; k < 60 * s.Rules.TickHz && !s.E[e].Alive; k++) s.Step();
            Assert.True(s.E[e].Alive, "the player never came back");
            return s.E[e].M.Pos;
        }

        [Fact]
        public void AnAttackerRespawnsAtThePointHePickedAndAutoGoesBackToTheQuietestOne()
        {
            var s = Match(out int d, out int a);
            int att = s.Rules.Pve.Attackers, def = s.Rules.Pve.Defenders;
            var points = s.SquadSpawns[att];
            Assert.Equal(3, points.Length);
            int q = s.SlotOf[a];
            Assert.Equal(-1, s.SpawnChoiceOf(q));   // 没选过：自动
            foreach (int pick in new[] { 2, 0, 1 })
            {
                s.SubmitSpawnChoice(a, pick);
                Assert.Equal(pick, s.SpawnChoiceOf(q));
                Vec2 at = DieAndComeBack(s, a);
                Assert.True((at - points[pick]).Len < 3f, "picked point " + pick + " but came back " + (at - points[pick]).Len + " m from it");
                for (int other = 0; other < 3; other++) if (other != pick) Assert.True((at - points[other]).Len > 3f);
            }
            // 不是己方有的序号：不理，还是上一次选的
            s.SubmitSpawnChoice(a, 3); s.SubmitSpawnChoice(a, 200);
            Assert.Equal(1, s.SpawnChoiceOf(q));
            // 选回“自动”：对方的人站在 1 号点上，复活不去 1 号
            s.SubmitSpawnChoice(a, Simulation.AutoSpawn);
            Assert.Equal(-1, s.SpawnChoiceOf(q));
            s.E[d].M.Room = (byte)Terrain.MainRoom; s.E[d].M.Pos = points[1]; s.E[d].M.Y = s.Terrain.FieldHeight(points[1].X, points[1].Z);
            Vec2 back = DieAndComeBack(s, a);
            Assert.True((back - points[1]).Len > 3f, "auto sent him to the point an enemy is standing on");
            // 守方只有一个复活的地方：选了也不算
            Assert.Single(s.SquadSpawns[def]);
            s.SubmitSpawnChoice(d, 2);
            Assert.Equal(-1, s.SpawnChoiceOf(s.SlotOf[d]));
        }

        // 决战的时限到了没有一方被全灭：产区 PvP 是守方赢（见下一条）；规则集写了 PvpTimeoutDraw 的（双船，TPL-R124、R125）是平局——没有赢家
        [Fact]
        public void WhenTheShowdownRunsOutARuleSetCanCallItADraw()
        {
            var r = MatchRuleSet.Create("pvp-zone", new MatchParams { Seed = 3, Landform = Landform.Plain, TerrainSeed = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f,
                Tuning = new[] { "Pve.Fort.WeaponsFire=false", "Pve.HurricaneEverySec=100000", "Pve.MatchSec=5", "Pve.PvpShowdownSec=10", "Pve.PvpTimeoutDraw=true" } });
            Assert.False(MatchRuleSet.Create("pvp-zone").Pve.PvpTimeoutDraw);
            var s = new Simulation(r);
            s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle); s.JoinPlayer(r.Pve.Attackers, MatchRuleSet.UnitRifle);
            for (int k = 0; k < 14 * r.TickHz; k++) s.Step();
            Assert.True(s.Showdown); Assert.False(s.Ended);
            for (int k = 0; k < 2 * r.TickHz; k++) s.Step();
            Assert.True(s.Ended); Assert.Equal(PvePhase.Draw, s.Phase); Assert.Equal(-1, s.Winner);
            Assert.True(s.MatchOver);
        }

        // 决战（TPL-R99）：开始以后安全区失效——场地带的那几圈撤掉、身上的无敌清零，站在船边的人打得死；决战最多打 PvpShowdownSec，到点没有一方被全灭算守方赢
        [Fact]
        public void InTheShowdownSafeZonesEndAndWhenItsTimeRunsOutTheDefendersWin()
        {
            var r = MatchRuleSet.Create("pvp-zone", new MatchParams { Seed = 3, Landform = Landform.Plain, TerrainSeed = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f,
                Tuning = new[] { "Pve.Fort.WeaponsFire=false", "Pve.HurricaneEverySec=100000", "Pve.MatchSec=5", "Pve.PvpShowdownSec=10" } });
            var s = new Simulation(r);
            int d = s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle), a = s.JoinPlayer(r.Pve.Attackers, MatchRuleSet.UnitRifle);
            for (int k = 0; k < 10; k++) s.Step();
            Assert.False(s.Showdown);
            Assert.True(s.Terrain.SafeRings.Length > 0); Assert.True(s.E[a].M.SafeLeft > 0);   // 进攻方入场在船边的圈里，带着无敌
            Assert.True(s.Terrain.CommandSafeSec > 0f);
            for (int k = 0; k < 6 * r.TickHz; k++) s.Step();
            Assert.True(s.Showdown); Assert.False(s.Ended);
            Assert.Empty(s.Terrain.SafeRings); Assert.True(s.Terrain.SafeZonesEnded);
            Assert.Equal(0, s.E[a].M.SafeLeft); Assert.Equal(0, s.E[d].M.SafeLeft);
            Assert.Equal(0f, s.Terrain.CommandSafeSec);
            Assert.InRange(s.ShowdownTicksLeft, 8 * r.TickHz, 10 * r.TickHz);   // 决战还剩多少（进决战一秒多了）（下发给客户端的那个数）
            // 还差一点到点：没结束；到点：守方赢（两边都还活着）
            for (int k = 0; k < 8 * r.TickHz; k++) s.Step();
            Assert.False(s.Ended); Assert.InRange(s.ShowdownTicksLeft, 1, 2 * r.TickHz);
            for (int k = 0; k < 3 * r.TickHz; k++) s.Step();
            Assert.True(s.Ended); Assert.Equal(PvePhase.Won, s.Phase); Assert.Equal(r.Pve.Defenders, s.Winner);
            Assert.Equal(WinReason.TimeUp, s.WonBy); Assert.Equal(0, s.ShowdownTicksLeft);
            Assert.True(s.E[a].Alive && s.E[d].Alive);
        }
    }
}
