// 双船迁移第三步（设计文档 V0.27.6 第一百四十八节）：入口。服务器房间的 mode=dualship 指到新的那张表 pvp-dualship；和产区 PvP 的测试期入口是同一套——
// 真人都坐 0 方，另一方和己方缺的席位按对手档案补齐、人数一样；没有真人的一方由代打指挥投运兵舱。打完只结一次，客户端看得到两艘船、输赢和每个玩家的数。
using System;
using System.Linq;
using StarStaker.Sim.Net;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class DualShipEntryTests
    {
        static MatchRuleSet Rules(int perSide, params string[] more)
        {
            return MatchRuleSet.Create("pvp-dualship", new MatchParams { Seed = 5, Party = perSide, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = new[] { "Squad.Landforms=flat" }.Concat(more).ToArray() });
        }
        static int[] Seated(Simulation s, int f) { return s.SlotEntity.Where(e => s.E[e].Deployed && s.E[e].Faction == f).ToArray(); }
        static int Robots(Simulation s, int f) { int n = 0; for (int i = 0; i < s.Count; i++) if (s.E[i].Alive && s.E[i].Kind == EntityKind.Robot && s.E[i].Faction == f) n++; return n; }

        // 入口这张表：dualship 指的是新的那一张；它和 pvp 是“坐船来打的 PvP”（房间认 foe=、party=、robots= 那一套），别的入口都不是；双船不能换产区数据
        [Fact]
        public void TheRoomWordDualshipOpensTheNewTable()
        {
            var e = MatchEntries.Find("dualship");
            Assert.NotNull(e); Assert.True(e.Room);
            Assert.Equal("pvp-dualship", e.RuleSetFor(null, null, ZoneId.None));
            Assert.True(e.ShipPvp); Assert.False(e.ZoneSwappable); Assert.False(e.ZonePve);
            foreach (var entry in MatchEntries.All) Assert.Equal(entry.Key == "pvp" || entry.Key == "dualship" || entry.Key == "squad", entry.ShipPvp);
            Assert.DoesNotContain("dualship-4v4", MatchRuleSet.Names);   // 老的那一张删了（r498）
            Assert.Throws<ArgumentException>(() => MatchRuleSet.Create("dualship-4v4"));
        }

        // 真人坐 0 方（握手里写哪一方都一样）；他进场以后双方各补到 2 人、开战；对面由代打指挥出兵，己方留给真人投；
        // 客户端：收到自己船边的三个复活点；两艘船都是场上的单位、各归一方；打掉对方的船——客户端看到“0 方赢”，服务器只结算一次
        [Fact]
        public void TheHumanSitsOnSideZeroBotsFillBothSidesAndTheClientSeesBothShipsAndTheResult()
        {
            var r = Rules(2); var host = new ArenaHost(r, 0);
            host.PvpHumanSide = r.Pve.Defenders; host.PvpFoe = OpponentProfiles.Find("maxed"); host.PvpAlly = OpponentProfiles.Find("novice");
            Assert.Equal(0, host.PvpHumanSide);
            int settled = 0; bool defendersWon = false; host.PveSettled = x => { settled++; defendersWon = x.DefendersWon; };
            var buf = new byte[Proto.MaxMessage]; double now = 0;
            Action<double> run = sec => { int n = (int)Math.Round(sec * r.TickHz); for (int k = 0; k < n; k++) { now += 1000.0 / r.TickHz; host.Tick(now); } };
            run(1.0);
            Assert.Empty(Seated(host.Sim, 0)); Assert.Empty(Seated(host.Sim, 1)); Assert.Equal(PvePhase.None, host.Sim.Phase);
            var pipe = new InnerTests.NetPipe { Now = now };
            int id = host.Connect(pipe); host.SetSessionKey(id, "guest:aaaaaaaa");
            host.Receive(id, buf, pipe.Core.WriteHello(buf, 1, Proto.TierNone, "p"), now);
            run(0.5);
            var s = host.Sim; int me = pipe.Core.Entity;
            Assert.Equal(0, pipe.Core.Faction); Assert.Equal(0, s.E[me].Faction); Assert.False(s.E[me].Bot);
            Assert.Equal("pvp-dualship", pipe.Core.Rules.Name); Assert.True(pipe.Core.Rules.Pve.ShipEachSide);
            var mine = Seated(s, 0); var foes = Seated(s, 1);
            Assert.Equal(2, mine.Length); Assert.Equal(2, foes.Length);
            Assert.All(foes, e => Assert.True(s.E[e].Bot)); Assert.True(s.E[mine.Single(e => e != me)].Bot);
            Assert.NotEqual(PvePhase.None, s.Phase);
            foreach (int e in foes) for (int d = 0; d < 3; d++) Assert.Equal(6, s.MainLevel(e, d));
            // 复活点：自己船边的三个，默认“自动”
            Assert.Equal(3, pipe.Core.Growth.SpawnPoints.Length); Assert.Equal(-1, pipe.Core.Growth.SpawnChoice);
            for (int k = 0; k < 3; k++) Assert.True((pipe.Core.Growth.SpawnPoints[k] - s.SquadSpawns[0][k]).Len < 0.1f);
            // 客户端自己造的地形上两艘船的位置和服务器一样
            for (int f = 0; f < 2; f++) Assert.True((pipe.Core.Terrain.ShipSpotOf(f) - s.E[s.PveShipOf(f)].M.Pos).Len < 0.01f);
            // 自己的船是看得见的单位，归 0 方
            RemoteEntity ship;
            Assert.True(pipe.Core.GetRemote(s.PveShipOf(0), now, out ship)); Assert.Equal(MatchRuleSet.UnitShip, ship.Unit); Assert.Equal(0, ship.Faction); Assert.True(ship.Shield01 > 0.99f);
            // 没有真人的一方由代打指挥出兵（攒够三舱一起投）；有真人的一方不替他投
            run(r.Pods.ChargeIntervalSec + 5.0);
            Assert.True(Robots(s, 1) > 0, "the bots' side did not field any robots");
            Assert.Equal(0, Robots(s, 0));
            host.Receive(id, buf, pipe.Core.WriteBeacon(buf, s.E[me].M.Pos), now);   // 真人自己投在脚下
            run(6.0);
            Assert.True(Robots(s, 0) > 0, "the human's pod did not land");
            Assert.False(s.Ended); Assert.Equal(0, settled);
            // 打掉对方的船：0 方赢，客户端看到结束，服务器结一次
            s.Damage(-1, -1, 0, s.PveShipOf(1), r.Weapons[MatchRuleSet.WeaponEnvironment], 1e9f, 0, 0, -1);
            run(1.0);
            Assert.True(s.Ended); Assert.Equal(0, s.Winner);
            Assert.Equal(PvePhase.Won, pipe.Core.Pve.Phase);
            Assert.Equal(1, settled); Assert.True(defendersWon);
            run(30.0);
            Assert.Equal(1, settled); Assert.True(host.Sim.Ended);   // 打完不自动再开一局
        }

        // 平局也结算一次，客户端看到的是平局（协议里这一种结果走得通）
        [Fact]
        public void ADrawIsSettledOnceAndReachesTheClient()
        {
            var r = Rules(1, "Pve.MatchSec=3", "Pve.PvpShowdownSec=4"); var host = new ArenaHost(r, 0);
            host.PvpHumanSide = 0; host.PvpFoe = OpponentProfiles.Find("novice");
            int settled = 0; host.PveSettled = x => { settled++; Assert.False(x.DefendersWon); };
            var buf = new byte[Proto.MaxMessage]; double now = 0;
            Action<double> run = sec => { int n = (int)Math.Round(sec * r.TickHz); for (int k = 0; k < n; k++) { now += 1000.0 / r.TickHz; host.Tick(now); } };
            var pipe = new InnerTests.NetPipe { Now = now };
            int id = host.Connect(pipe); host.SetSessionKey(id, "guest:aaaaaaaa");
            host.Receive(id, buf, pipe.Core.WriteHello(buf, Proto.SideAuto, Proto.TierNone, "p"), now);
            run(0.5);
            var s = host.Sim;
            // 两边的人都钉在自己的出生点上、打不着对方：等决战的时限走完。决战里客户端收到的“还剩几个 tick”跟着服务器走（v133）
            bool sawShowdown = false;
            for (int k = 0; k < 9 * r.TickHz && !s.Ended; k++)
            {
                foreach (int e in s.SlotEntity) if (s.E[e].Deployed) { s.E[e].Shield = s.MaxShieldOf(e); s.E[e].M.Pos = s.SquadSpawns[s.E[e].Faction][0]; }
                run(1.0 / r.TickHz);
                if (s.Showdown && !s.Ended && pipe.Core.Pve.ShowdownTicksLeft > 0) { sawShowdown = true; Assert.InRange(pipe.Core.Pve.ShowdownTicksLeft - s.ShowdownTicksLeft, 0, r.TickHz); }
            }
            Assert.True(sawShowdown);
            Assert.True(s.Ended); Assert.Equal(PvePhase.Draw, s.Phase); Assert.Equal(-1, s.Winner); Assert.Equal(WinReason.TimeUp, s.WonBy);
            run(0.5);
            Assert.Equal(PvePhase.Draw, pipe.Core.Pve.Phase); Assert.Equal(WinReason.TimeUp, pipe.Core.Pve.WonBy);
            Assert.Equal(1, settled);
        }
    }
}
