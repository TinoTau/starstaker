// 产区 PvP 第五步（设计文档 V0.27.6 第九十九节）：入口。服务器房间的 mode=pvp 就是模版“产区 PvP”；测试期对面是代打——真人坐在开房间时选好的一方，
// 另一方和己方缺的席位按对手档案补齐、人数一样（TPL-R80）；没有真人的一方由代打指挥投运兵舱，有真人的一方留给真人投。
using System;
using System.Linq;
using StarStaker.Sim.Net;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class ZonePvpEntryTests
    {
        static MatchRuleSet Rules(int perSide)
        {
            return MatchRuleSet.Create("pvp-zone", new MatchParams { Seed = 3, Landform = Landform.Plain, TerrainSeed = 1, Party = perSide, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = new[] { "Pve.Fort.WeaponsFire=false", "Pve.HurricaneEverySec=100000" } });
        }
        static int[] Seated(Simulation s, int f) { return s.SlotEntity.Where(e => s.E[e].Deployed && s.E[e].Faction == f).ToArray(); }
        static int Robots(Simulation s, int f) { int n = 0; for (int i = 0; i < s.Count; i++) if (s.E[i].Alive && s.E[i].Kind == EntityKind.Robot && s.E[i].Faction == f) n++; return n; }

        // 入口这张表：pvp 是服务器房间认的词，对应规则集 pvp-zone；产区数据能换（zone=、fort=）；它不是主动 PvE（调参文件、没有地主那几条不管它）
        [Fact]
        public void TheRoomWordPvpOpensTheZonePvpTemplate()
        {
            var e = MatchEntries.Find("pvp");
            Assert.NotNull(e); Assert.True(e.Room);
            Assert.Equal("pvp-zone", e.RuleSetFor(null, null, ZoneId.None));
            Assert.True(e.ZoneSwappable); Assert.False(e.ZonePve);
            Assert.Contains("pvp", MatchEntries.RoomKeys.Split(new[] { ", " }, StringSplitOptions.None));
        }

        // 真人选了进攻：握手里写的是守方也坐到进攻方；他进场以后双方各补到 2 人（对面两个、己方一个代打），开战；
        // 对面的代打照“满配”那一档（主武器每维 6 级），己方的照“新手”（0 级）；没人进场以前不放代打
        [Fact]
        public void TheHumanSitsOnTheChosenSideAndBotsFillBothSidesByProfile()
        {
            var r = Rules(2); var host = new ArenaHost(r, 0);
            int def = r.Pve.Defenders, att = r.Pve.Attackers;
            host.PvpHumanSide = att; host.PvpFoe = OpponentProfiles.Find("maxed"); host.PvpAlly = OpponentProfiles.Find("novice");
            var buf = new byte[Proto.MaxMessage]; double now = 0;
            Action<double> run = sec => { int n = (int)Math.Round(sec * r.TickHz); for (int k = 0; k < n; k++) { now += 1000.0 / r.TickHz; host.Tick(now); } };
            run(1.0);
            Assert.Empty(Seated(host.Sim, def)); Assert.Empty(Seated(host.Sim, att));
            Assert.Equal(PvePhase.None, host.Sim.Phase);
            var pipe = new InnerTests.NetPipe { Now = now };
            int id = host.Connect(pipe); host.SetSessionKey(id, "guest:aaaaaaaa");
            host.Receive(id, buf, pipe.Core.WriteHello(buf, def, Proto.TierNone, "p"), now);
            run(0.5);
            var s = host.Sim;
            Assert.Equal(att, pipe.Core.Faction);
            int me = pipe.Core.Entity;
            Assert.Equal(att, s.E[me].Faction); Assert.False(s.E[me].Bot);
            var defenders = Seated(s, def); var attackers = Seated(s, att);
            Assert.Equal(2, defenders.Length); Assert.Equal(2, attackers.Length);
            Assert.All(defenders, e => Assert.True(s.E[e].Bot));
            int mate = attackers.Single(e => e != me);
            Assert.True(s.E[mate].Bot);
            Assert.NotEqual(PvePhase.None, s.Phase);
            foreach (int e in defenders) for (int d = 0; d < 3; d++) Assert.Equal(6, s.MainLevel(e, d));
            for (int d = 0; d < 3; d++) Assert.True(s.MainLevel(mate, d) <= 1);   // 新手：只有武器自带的那一级
            // 没有真人的一方（守方）由代打指挥出兵；有真人的一方留给真人：代打指挥不替他投
            run(r.Pods.ChargeIntervalSec + 5.0);   // 代打指挥攒够三舱一起投（TPL-R116）：开局两舱，等第三舱充好
            Assert.True(Robots(s, def) > 0, "the bots' side did not field any robots");
            Assert.Equal(0, Robots(s, att));
            // 真人自己投（运兵光标放在自己脚下：己方单位旁，TPL-R86）
            host.Receive(id, buf, pipe.Core.WriteBeacon(buf, s.E[me].M.Pos), now);
            run(6.0);
            Assert.True(Robots(s, att) > 0, "the human's pod did not land");
            // 进攻方界面上的机器人台数、还能投几次是自己这一方的，不是守方的
            Assert.NotEqual(Robots(s, def), Robots(s, att));
            Assert.Equal(Robots(s, att), pipe.Core.Pve.Robots);
            Assert.Equal(s.Pods[att].Charges, pipe.Core.Pve.PodWaiting);
            // 100 台都投完了：充能还在攒，但界面上“可投”是 0
            int keptCharges = s.Pods[att].Charges, keptLeft = s.Pods[att].Remaining;
            s.Pods[att].Charges = 3; s.Pods[att].Remaining = 0; run(1.0);
            Assert.Equal(0, pipe.Core.Pve.PodWaiting);
            s.Pods[att].Charges = keptCharges; s.Pods[att].Remaining = keptLeft; run(1.0);
            // 复活点：进攻方的客户端收到船边的三个点、自己选的是“自动”；选了 1 号以后收到的是 1（协议 v127）
            Assert.Equal(3, pipe.Core.Growth.SpawnPoints.Length); Assert.Equal(-1, pipe.Core.Growth.SpawnChoice);
            for (int k = 0; k < 3; k++) Assert.True((pipe.Core.Growth.SpawnPoints[k] - s.SquadSpawns[att][k]).Len < 0.1f);
            host.Receive(id, buf, pipe.Core.WriteSpawnChoice(buf, 1), now);
            run(1.0);
            Assert.Equal(1, pipe.Core.Growth.SpawnChoice);
        }

        // 两个真人一起守：等两个人都到了才补代打、开战（开战以后不能再进人）；己方两个都是真人，对面两个代打
        [Fact]
        public void TheMatchWaitsForAllTheHumansBeforeTheBotsFillIn()
        {
            var r = Rules(2); var host = new ArenaHost(r, 0);
            int def = r.Pve.Defenders, att = r.Pve.Attackers;
            host.PvpHumanSide = def; host.PvpFoe = OpponentProfiles.Find("skilled"); host.PvpAlly = OpponentProfiles.Find("skilled"); host.PvpHumans = 2;
            var buf = new byte[Proto.MaxMessage]; double now = 0;
            Action<double> run = sec => { int n = (int)Math.Round(sec * r.TickHz); for (int k = 0; k < n; k++) { now += 1000.0 / r.TickHz; host.Tick(now); } };
            var a = new InnerTests.NetPipe { Now = now }; int ia = host.Connect(a); host.SetSessionKey(ia, "guest:aaaaaaaa");
            host.Receive(ia, buf, a.Core.WriteHello(buf, Proto.SideAuto, Proto.TierNone, "a"), now);
            run(2.0);
            var s = host.Sim;
            Assert.Equal(def, a.Core.Faction);
            Assert.Single(Seated(s, def)); Assert.Empty(Seated(s, att));
            Assert.Equal(PvePhase.None, s.Phase);
            var b = new InnerTests.NetPipe { Now = now }; int ib = host.Connect(b); host.SetSessionKey(ib, "guest:bbbbbbbb");
            host.Receive(ib, buf, b.Core.WriteHello(buf, att, Proto.TierNone, "b"), now);
            run(0.5);
            Assert.Equal(def, b.Core.Faction);
            var mine = Seated(s, def);
            Assert.Equal(2, mine.Length); Assert.All(mine, e => Assert.False(s.E[e].Bot));
            var foes = Seated(s, att);
            Assert.Equal(2, foes.Length); Assert.All(foes, e => Assert.True(s.E[e].Bot));
            Assert.NotEqual(PvePhase.None, s.Phase);
        }
    }
}
