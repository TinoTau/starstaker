// 产区 PvP 里代打指挥的两处打法（设计文档 V0.27.6 第一百三十八节）：
// 运兵舱攒够三舱一起投（TPL-R116“连扔三个来包围敌方玩家，只扔一个的话也就是帮忙拆火”）；
// 守方的机器人在对方的 100 台投完、场上又看不见对方的机器人时，一起出去打对方的船。
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class ZonePvpCommanderTests
    {
        const int Def = 0, Att = 1;

        sealed class Log : IEventSink
        {
            public readonly List<MatchEvent> All = new List<MatchEvent>();
            public void OnEvent(in MatchEvent e) { All.Add(e); }
            public int Pods(int f) { return All.Count(e => e.Type == MatchEventType.PodCalled && e.A == f); }
        }

        static Simulation Match(out Log log)
        {
            var tuning = new[] { "Pve.Fort.WeaponsFire=false", "Pve.HurricaneEverySec=100000" };
            var s = new Simulation(MatchRuleSet.Create("pvp-zone", new MatchParams { Seed = 3, Landform = Landform.Plain, TerrainSeed = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = tuning }));
            log = new Log(); s.Events = log;
            s.JoinPlayer(Def, MatchRuleSet.UnitRifle); s.JoinPlayer(Att, MatchRuleSet.UnitRifle); s.Step();
            Assert.True(s.MatchRunning);
            return s;
        }
        static void Run(Simulation s, float sec, params KeyValuePair<IController, WorldView>[] brains)
        {
            for (int k = 0; k < (int)(sec * s.Rules.TickHz); k++) { foreach (var b in brains) b.Key.Think(b.Value, s); s.Step(); }
        }
        static KeyValuePair<IController, WorldView> Brain(IController c, Simulation s, int f) { return new KeyValuePair<IController, WorldView>(c, new WorldView(s, f)); }
        static List<int> Robots(Simulation s, int f) { var l = new List<int>(); for (int e = 0; e < s.Count; e++) if (s.E[e].Kind == EntityKind.Robot && s.E[e].Faction == f && s.E[e].Alive && s.E[e].Deployed) l.Add(e); return l; }

        [Fact]
        public void TheCommanderSavesThreePodsAndDropsThemTogether()
        {
            Log log; var s = Match(out log);
            var both = new[] { Brain(new BotCommander(-1, s.Terrain.FortCentre), s, Att), Brain(new BotCommander(-1, s.Terrain.FortCentre), s, Def) };
            Assert.Equal(2, s.Pods[Att].Charges);   // 开局两舱：不够三舱，先不投
            Run(s, s.Rules.Pods.ChargeIntervalSec - 3f, both);
            Assert.Equal(0, log.Pods(Att)); Assert.Equal(0, log.Pods(Def));
            Run(s, 6f, both);                        // 第三舱充好：三舱一起投
            Assert.Equal(3, log.Pods(Att)); Assert.Equal(3, log.Pods(Def));
            Assert.Equal(0, s.Pods[Att].Charges);
            // 只剩一舱的量：有一舱投一舱，不等
            s.Pods[Att].Remaining = s.Rules.Pods.PodSize; s.Pods[Att].Charges = 1;
            Run(s, 2f, both[0]);
            Assert.Equal(4, log.Pods(Att));
        }

        [Fact]
        public void DefendersRobotsRaidTheShipOnlyOnceTheAttackersHaveNoPodsLeft()
        {
            Log log; var s = Match(out log);
            var def = new WorldView(s, Def);
            s.SubmitDeployPod(Def, Simulation.FromWorkshop, Simulation.FromWorkshop); Run(s, s.Rules.Pods.DropDelaySec + 1f);
            var mine = Robots(s, Def); Assert.Equal(s.Rules.Pods.PodSize, mine.Count);
            var auto = Brain(new RobotCommander(), s, Def);
            Run(s, 3f, auto);
            Assert.Equal(-1, def.ShipToRaid(0f));    // 对方的运兵舱还没投完：不出去
            Assert.DoesNotContain(mine, e => s.E[e].Order == RobotOrderKind.Attack);
            s.Pods[Att].Remaining = 0;
            Assert.Equal(s.PveShipEntity, def.ShipToRaid(0f));
            Assert.Equal(-1, new WorldView(s, Att).ShipToRaid(0f));   // 进攻方没有“出去打船”这回事
            Run(s, 3f, auto);
            Assert.All(mine, e => { Assert.Equal(RobotOrderKind.Attack, s.E[e].Order); Assert.Equal(s.PveShipEntity, s.E[e].OrderTarget); });
            // 台数不够（RaidMin）就不出去：守着
            var few = new RobotCommander { RaidMin = mine.Count + 1 };
            foreach (int e in mine) s.SubmitRobotOrder(Def, e, RobotOrderKind.Move, s.E[e].M.Pos, s.E[e].M.Pos, -1);
            Run(s, 3f, Brain(few, s, Def));
            Assert.DoesNotContain(mine, e => s.E[e].Order == RobotOrderKind.Attack);
        }
    }
}
