using System;
using System.Collections.Generic;
using Xunit;

namespace StarStaker.Sim.Tests
{
    /// <summary>战术小队 PvP（SQD-01 至 SQD-07，用户 2026-12-11 13:27）。</summary>
    public class SquadTests
    {
        const int Rifle = MatchRuleSet.UnitRifle;

        sealed class Log : IEventSink
        {
            public readonly List<MatchEvent> All = new List<MatchEvent>();
            public void OnEvent(in MatchEvent e) { All.Add(e); }
            public MatchEvent Last(MatchEventType t) { MatchEvent r = default(MatchEvent); foreach (var e in All) if (e.Type == t) r = e; return r; }
            public int Count(MatchEventType t) { int n = 0; foreach (var e in All) if (e.Type == t) n++; return n; }
        }

        static Simulation Start(out Log log, out int a, out int b, params string[] tuning)
        {
            var r = MatchRuleSet.Create("squad-4v4", new MatchParams { Seed = 1, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = tuning });
            var s = new Simulation(r);
            log = new Log(); s.Events = log;
            a = s.JoinPlayer(0, Rifle); b = s.JoinPlayer(1, Rifle);
            Assert.True(a >= 0 && b >= 0);
            s.Step();
            s.E[a].M.SafeLeft = 0; s.E[b].M.SafeLeft = 0;
            return s;
        }

        static void Kill(Simulation s, int target) { s.Damage(-1, -1, 0, target, s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 1e9f, 0, 0, -1); }
        static void Run(Simulation s, double seconds) { for (int k = 0; k < (int)(seconds * s.Rules.TickHz); k++) s.Step(); }

        [Fact]
        public void TheSquadModeHasNoRobotsAShipPerSideAndFifteenUpgradeItemsThePlayerSpendsAsTheyChoose()
        {
            Log log; int a, b;
            var s = Start(out log, out a, out b);
            var r = s.Rules;
            Assert.True(r.Squad.Active && r.Growth.Enabled);
            foreach (var f in r.Factions) Assert.False(f.HasPods);                       // 小队无机器人（GDD-06-R001.5）
            for (int i = 0; i < s.Count; i++) Assert.NotEqual(EntityKind.Robot, s.E[i].Kind);
            // 每方一艘运输船：停着不动、不出手，是对方能打的目标
            for (int f = 0; f < 2; f++)
            {
                int ship = s.ShipEntity[f];
                Assert.True(ship >= 0 && s.E[ship].Alive && s.E[ship].Deployed); Assert.Equal(f, s.E[ship].Faction); Assert.Equal(MatchRuleSet.UnitShip, s.E[ship].Unit);
                Assert.Equal(r.Units[MatchRuleSet.UnitShip].MaxShield, s.E[ship].Shield);
            }
            Vec2 ship0 = s.E[s.ShipEntity[0]].M.Pos;
            Run(s, 2);
            Assert.Equal(ship0.X, s.E[s.ShipEntity[0]].M.Pos.X); Assert.Equal(ship0.Z, s.E[s.ShipEntity[0]].M.Pos.Z);
            // 开局 15 个升级道具：不分种类，升哪一项由玩家选；满级的那一项不再吃道具
            int q = s.SlotOf[a];
            Assert.Equal(15, s.UpgradeItems[q]); Assert.Equal(15, s.UpgradeItems[s.SlotOf[b]]);
            for (int k = 0; k < 8; k++) { s.SubmitUseElement(a, Rog.Speed, false); s.Step(); }      // 主武器速度：6 级封顶，多按的两下不扣道具
            Assert.Equal(6, s.RogMain[q][Rog.Speed]); Assert.Equal(9, s.UpgradeItems[q]);
            for (int k = 0; k < 4; k++) { s.SubmitUseElement(a, Rog.Track, true); s.Step(); }       // 副武器追踪 4 级
            Assert.Equal(4, s.RogSec[q][Rog.Track]); Assert.Equal(5, s.UpgradeItems[q]);
            for (int k = 0; k < 9; k++) { s.SubmitUseElement(a, Rog.Range, false); s.Step(); }      // 剩下 5 个全给主武器范围：用完为止
            Assert.Equal(5, s.RogMain[q][Rog.Range]); Assert.Equal(0, s.UpgradeItems[q]);
            Assert.Equal(15, s.RogMain[q][Rog.Speed] + s.RogSec[q][Rog.Track] + s.RogMain[q][Rog.Range]);
            Assert.Equal(15, log.Count(MatchEventType.RogueLevel));
            Assert.False(s.Ended);
        }

        [Fact]
        public void DestroyingTheEnemyShipWins()
        {
            Log log; int a, b;
            var s = Start(out log, out a, out b);
            Run(s, 1);
            Assert.False(s.Ended);
            Kill(s, s.ShipEntity[1]);
            s.Step();
            Assert.True(s.Ended); Assert.Equal(0, s.Winner); Assert.Equal(WinReason.ShipDestroyed, s.WonBy);
            var end = log.Last(MatchEventType.MatchEnd);
            Assert.Equal(0, end.A); Assert.Equal((int)WinReason.ShipDestroyed, end.B);
            // 两艘在同一个 tick 里被摧毁：没有平局，后被摧毁的那一方胜
            s = Start(out log, out a, out b);
            Kill(s, s.ShipEntity[0]); Kill(s, s.ShipEntity[1]);
            s.Step();
            Assert.True(s.Ended); Assert.Equal(1, s.Winner);
            Assert.True(s.OutSeq[1] > s.OutSeq[0]);
        }

        sealed class Pipe : StarStaker.Sim.Net.IOutbox
        {
            public StarStaker.Sim.Net.ClientCore Core = new StarStaker.Sim.Net.ClientCore();
            public double Now;
            public void Send(byte[] data, int len) { Core.OnMessage(data, len, Now); }
        }

        [Fact]
        public void APlayerShootsTheEnemyShipDownAndTheClientSeesTheObjectivesAndItsUpgradeItems()
        {
            // 运输船是一个打得中的目标：真实的开枪（不是测试直接扣血）把它打掉
            Log log; int a, b;
            var s = Start(out log, out a, out b, "Units.transport-ship.MaxShield=200");
            int ship = s.ShipEntity[1];
            Vec2 at = s.E[ship].M.Pos;
            // 找一个离船 8 米、与船之间没有墙挡着的位置
            Vec2 from = at; bool found = false;
            for (int k = 0; k < 16 && !found; k++)
            {
                double ang = k * Math.PI / 8.0;
                from = new Vec2(at.X + 8f * (float)Math.Cos(ang), at.Z + 8f * (float)Math.Sin(ang));
                found = from.X > 1f && from.Z > 1f && from.X < s.Rules.ArenaSize - 1f && from.Z < s.Rules.ArenaSize - 1f && !s.Terrain.CircleBlocked(from.X, from.Z, 0.6f) && s.Terrain.Los(from, 1f, at, 1f);
            }
            Assert.True(found, "no clear line to the ship");
            s.E[a].M.Pos = from; s.E[a].M.SafeLeft = 0;
            s.E[b].M.Pos = new Vec2(from.X, from.Z); s.E[b].Alive = false;                     // 对面的人不在场，免得挡枪
            float aim = (float)Math.Atan2(at.Z - from.Z, at.X - from.X);
            uint n = 1;
            for (int k = 0; k < 20 * s.Rules.TickHz && !s.Ended; k++) { s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), aim, InputCmd.Light), n++, 0, -1f); s.Step(); }
            Assert.True(s.Ended, "the ship was never shot down: shield left " + s.E[ship].Shield);
            Assert.Equal(0, s.Winner); Assert.Equal(WinReason.ShipDestroyed, s.WonBy);

            // 客户端：快照里带着每方的船、旗、离决战多久、自己还剩几个升级道具；用掉一个之后少一个
            var rules = MatchRuleSet.Create("squad-4v4", new MatchParams { Seed = 1, DynamicJoin = true, LagCompMaxMs = 350f });
            var host = new StarStaker.Sim.Net.ArenaHost(rules, 0);
            var pipe = new Pipe();
            int id = host.Connect(pipe);
            var buf = new byte[1024];
            host.Receive(id, buf, pipe.Core.WriteHello(buf, 0, StarStaker.Sim.Net.Proto.TierNone, "p"), 0);
            double now = 0;
            Action<int> run = ticks => { for (int k = 0; k < ticks; k++) { now += 1000.0 / rules.TickHz; pipe.Now = now; host.Tick(now); } };
            run(60);
            var g = pipe.Core.Growth;
            Assert.True(g.Seen && g.Own && g.Squad, "seen " + g.Seen + " own " + g.Own + " squad " + g.Squad + " welcomed " + pipe.Core.Welcomed + " entity " + pipe.Core.Entity + " rejected " + pipe.Core.Rejected + " growthRule " + (pipe.Core.Rules != null && pipe.Core.Rules.Growth.Enabled) + " snaps " + pipe.Core.M.Snapshots);
            Assert.Equal(2, g.Ship.Length); Assert.Equal(host.Sim.ShipEntity[0], g.Ship[0]); Assert.Equal(host.Sim.ShipEntity[1], g.Ship[1]);
            Assert.Equal(1f, g.Ship01[1], 2); Assert.Equal(-1, g.FlagHolder); Assert.False(g.Showdown);
            Assert.InRange(g.ShowdownInSec, 1196, 1200);
            Assert.InRange(g.FlagPos.X, host.Sim.FlagPos.X - 0.01f, host.Sim.FlagPos.X + 0.01f);
            Assert.Equal(15, g.UpgradeItems);
            StarStaker.Sim.Net.RemoteEntity ship1;
            Assert.True(pipe.Core.GetRemote(g.Ship[1], now + 100000, out ship1)); Assert.Equal(MatchRuleSet.UnitShip, ship1.Unit); Assert.Equal(1, ship1.Faction);
            host.Receive(id, buf, pipe.Core.WriteUseElement(buf, Rog.Track, false), now);
            run(60);
            Assert.Equal(14, pipe.Core.Growth.UpgradeItems);
            Assert.True(pipe.Core.Growth.Main[Rog.Track] >= 1);
        }

        [Fact]
        public void HoldingTheFlagInTheMiddleForTenMinutesInTotalWins()
        {
            Log log; int a, b;
            var s = Start(out log, out a, out b, "Squad.FlagHoldSec=4");
            Assert.Equal(600f, MatchRuleSet.Create("squad-4v4").Squad.FlagHoldSec);              // 默认是 10 分钟
            var r = s.Rules;
            Func<int, float, float, bool> put = (e, dx, dz) => { s.E[e].M.Pos = new Vec2(s.FlagPos.X + dx, s.FlagPos.Z + dz); s.E[e].M.Vel = new Vec2(0, 0); return true; };
            Assert.False(s.Terrain.CircleBlocked(s.FlagPos.X, s.FlagPos.Z, 0.6f), "the flag sits inside a wall");
            // 只有红方的人在圈里：红方在占，累计
            put(a, 0, 0); put(b, 30, 0);
            Run(s, 1);
            Assert.Equal(0, s.FlagHolder); Assert.InRange(s.FlagHeldTicks[0], r.TickHz - 2, r.TickHz);
            // 双方都在圈里：谁也不算
            put(b, 1, 0);
            int held = s.FlagHeldTicks[0];
            Run(s, 1);
            Assert.Equal(-1, s.FlagHolder); Assert.Equal(held, s.FlagHeldTicks[0]); Assert.Equal(0, s.FlagHeldTicks[1]);
            // 红方走开、蓝方留下：蓝方开始累计；红方之前占的不清零（累计）
            put(a, -30, 0);
            Run(s, 2);
            Assert.Equal(1, s.FlagHolder); Assert.Equal(held, s.FlagHeldTicks[0]);
            Assert.False(s.Ended);
            // 红方回来把蓝方挤走，补满剩下的时间：红方先占满，直接胜利
            put(b, 30, 0); put(a, 0, 0);
            for (int k = 0; k < 10 * r.TickHz && !s.Ended; k++) { put(a, 0, 0); put(b, 30, 0); s.Step(); }
            Assert.True(s.Ended); Assert.Equal(0, s.Winner); Assert.Equal(WinReason.FlagHeld, s.WonBy);
            Assert.Equal(s.Ticks(4f), s.FlagHeldTicks[0]);
        }

        [Fact]
        public void AfterTwentyMinutesNobodyRespawnsAndTheSideWipedFirstLosesWithNoDraw()
        {
            Log log; int a, b;
            var s = Start(out log, out a, out b, "Squad.ShowdownAtSec=6", "RespawnSec=1");
            Assert.Equal(1200f, MatchRuleSet.Create("squad-4v4").Squad.ShowdownAtSec);           // 默认是 20 分钟
            // 决战之前：倒下了会复活，全灭也不算输
            Kill(s, b);
            s.Step();
            Assert.False(s.E[b].Alive); Assert.False(s.Ended);
            Run(s, 2);
            Assert.True(s.E[b].Alive, "before the showdown a player respawns");
            Assert.False(s.Showdown);
            Run(s, 4);
            Assert.True(s.Showdown); Assert.Equal(1, log.Count(MatchEventType.Showdown)); Assert.Equal(0, s.TicksToShowdown);
            Assert.False(s.Ended);
            // 决战：倒下的不再复活；一方全灭，另一方胜
            s.E[b].M.SafeLeft = 0;
            Kill(s, b);
            s.Step();
            Assert.True(s.Ended); Assert.Equal(0, s.Winner); Assert.Equal(WinReason.LastStanding, s.WonBy);
            Run(s, 3);
            Assert.False(s.E[b].Alive, "in the showdown nobody respawns");
            // 双方最后一人在同一个 tick 里倒下：没有平局，按击杀的先后，后倒下的一方胜；击杀时间记到毫秒
            s = Start(out log, out a, out b, "Squad.ShowdownAtSec=1");
            Run(s, 1.5);
            Assert.True(s.Showdown);
            s.E[a].M.SafeLeft = 0; s.E[b].M.SafeLeft = 0;
            Kill(s, b); Kill(s, a);
            s.Step();
            Assert.True(s.Ended); Assert.Equal(0, s.Winner);                                    // 蓝方先倒，红方后倒：红方胜
            Assert.True(s.OutSeq[0] > s.OutSeq[1]);
            Assert.InRange(s.OutMs[0], 1500L, 1600L);                                              // 对局开始 1.5 秒之后的那个 tick，记的是毫秒
            // 胜利方式是一张表：只留 flag 的规则集里，打掉船不结束对局；写了不认识的名字报错
            s = Start(out log, out a, out b, "Squad.WinConditions=flag");
            Kill(s, s.ShipEntity[1]);
            Run(s, 1);
            Assert.False(s.Ended);
            Assert.Throws<ArgumentException>(() => new Simulation(MatchRuleSet.Create("squad-4v4", new MatchParams { Seed = 1, Tuning = new[] { "Squad.WinConditions=ship,chess" } })));
        }

        // 小队自动对局里查出来的：平地视线（Terrain.Los 不带高度的那一版）在终点正好落在格子边上时（整数坐标，运输船就停在这种地方）
        // 会从终点旁边迈过去、一直查到场地边的墙，面对面站着却“看不见”。只有朝 +X、+Z 方向看才会碰到，所以表现成 0 方打不动 1 方的船。
        [Fact]
        public void SightAcrossOpenGroundToAPointExactlyOnACellEdgeIsNotBlockedFromEitherSide()
        {
            var t = new Terrain(80f);
            var ship0 = new Vec2(6f, 40f); var ship1 = new Vec2(74f, 40f);
            for (int k = -20; k <= 20; k++)
            {
                float dz = k * 0.013f;
                Assert.True(t.Los(new Vec2(71.05f, 40f + dz), ship1), "towards +X, offset " + dz);
                Assert.True(t.Los(new Vec2(8.95f, 40f + dz), ship0), "towards -X, offset " + dz);
                Assert.True(t.Los(new Vec2(40f + dz, 71.05f), new Vec2(40f, 74f)), "towards +Z, offset " + dz);
                Assert.True(t.Los(new Vec2(40f + dz, 8.95f), new Vec2(40f, 6f)), "towards -Z, offset " + dz);
            }
        }

        // SQD-08（用户 2026-12-11）：“三角雷百分比伤害对运输船和建筑伤害都降低为3%，不能让玩家依赖”
        [Fact]
        public void ATriMineTakesThreePercentOffATransportShipAndAThirdOffAPlayer()
        {
            var rules = MatchRuleSet.Create("squad-4v4", new MatchParams { Seed = 3, DynamicJoin = true });
            var mine = rules.Weapons[MatchRuleSet.WeaponTriMine];
            Assert.Equal(0.03f, mine.StructureShieldFraction);
            Assert.Equal(0.33f, mine.MaxShieldFraction);
            Assert.True(rules.Units[MatchRuleSet.UnitShip].Structure);
            Log log; int a, b;
            var s = Start(out log, out a, out b);
            s.Wear(a, Loadout.Parse(rules.Equip.WeaponItem(Rifle) + ";sec:mine"));
            int ship = s.ShipEntity[1];
            float throwDist = rules.Growth.Mine.ThrowDist;
            // 甲站在对方的船西边、正好一扔的距离上；乙（对方玩家）站在船边上：一颗雷同时炸到船和乙
            s.E[a].M.Pos = s.E[ship].M.Pos + new Vec2(-throwDist - 3f, 0f);
            s.E[b].M.Pos = s.E[ship].M.Pos + new Vec2(-3.5f, 0f); s.E[b].M.InvulnLeft = 0; s.E[b].M.SafeLeft = 0;
            float shipFull = s.MaxShieldOf(ship), playerFull = s.MaxShieldOf(b);
            s.E[ship].Shield = shipFull; s.E[b].Shield = playerFull;
            uint seq = 1;
            s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), 0f, InputCmd.Secondary), seq++, 0, -1f); s.Step();
            Run(s, rules.Growth.Mine.FlightSec + rules.Growth.Mine.FuseSec + 0.2);
            Assert.Equal(1, log.Count(MatchEventType.Explode));
            Assert.Equal(shipFull * 0.97f, s.E[ship].Shield, 0);
            Assert.True(s.E[b].Shield <= playerFull * 0.67f + 1f && s.E[b].Shield >= playerFull * 0.66f - 1f, "the player next to the ship has " + s.E[b].Shield + " of " + playerFull);
        }

        // SQD-09（用户 2026-12-11 16:54）：“暂时还是用随机地图来测吧，大不了随机地貌随机地形生成半张地图，然后生成对称的另一半”
        [Fact]
        public void TheSquadArenaIsRandomWallsMirroredThroughTheCentreSoBothSidesGetTheSameGround()
        {
            int differentMaps = 0; string first = null;
            for (int seed = 1; seed <= 6; seed++)
            {
                var r = MatchRuleSet.Create("squad-4v4", new MatchParams { Seed = seed, DynamicJoin = true });
                Assert.True(r.MirrorWalls);
                var s = new Simulation(r);
                var t = s.Terrain; int n = t.N, walls = 0; var sb = new System.Text.StringBuilder();
                for (int z = 0; z < n; z++)
                    for (int x = 0; x < n; x++)
                    {
                        Assert.True(t.Solid(x, z) == t.Solid(n - 1 - x, n - 1 - z), "seed " + seed + ": cell " + x + "," + z + " differs from its mirror");
                        if (t.Solid(x, z)) walls++;
                        sb.Append(t.Solid(x, z) ? '#' : '.');
                    }
                Assert.True(walls > 20, "seed " + seed + ": hardly any walls (" + walls + ")");
                if (first == null) first = sb.ToString(); else if (first != sb.ToString()) differentMaps++;
                // 旗在正中附近，两条船关于场地中心对称
                Vec2 c = new Vec2(r.ArenaSize * 0.5f, r.ArenaSize * 0.5f);
                Vec2 a = s.E[s.ShipEntity[0]].M.Pos, b = s.E[s.ShipEntity[1]].M.Pos;
                Assert.True((a + b - c - c).Len < 1.5f, "seed " + seed + ": the ships are not opposite each other: " + a.X + "," + a.Z + " and " + b.X + "," + b.Z);
            }
            Assert.True(differentMaps >= 4, "the maps are not random: " + differentMaps + " of 5 differ from the first");
        }

        [Fact]
        public void AfterASquadMatchEndsTheClientSeesWhoWonAndHowAndTheServerStartsTheNextMatch()
        {
            var rules = MatchRuleSet.Create("squad-4v4", new MatchParams { Seed = 4, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = new[] { "Squad.RematchAfterSec=2" } });
            Assert.Equal(2f, rules.RematchAfterSec);
            var host = new StarStaker.Sim.Net.ArenaHost(rules, 0);
            var pipe = new Pipe(); var buf = new byte[1024];
            int id = host.Connect(pipe);
            var core = pipe.Core;
            host.Receive(id, buf, core.WriteHello(buf, 0, StarStaker.Sim.Net.Proto.TierNone, "p"), 0);
            double now = 0;
            Action<int> run = ticks => { for (int k = 0; k < ticks; k++) { now += 1000.0 / rules.TickHz; pipe.Now = now; host.Tick(now); } };
            run(30);
            Assert.True(core.Growth.Squad); Assert.Equal(-1, core.Growth.SquadWinner);
            Kill(host.Sim, host.Sim.ShipEntity[1]);
            run(15);
            Assert.True(host.Sim.Ended);
            Assert.Equal(0, core.Growth.SquadWinner); Assert.Equal(WinReason.ShipDestroyed, core.Growth.SquadWonBy);
            Assert.Equal(0, host.Rematches);
            run(3 * rules.TickHz);
            Assert.Equal(1, host.Rematches);
            Assert.False(host.Sim.Ended);
            Assert.Equal(-1, core.Growth.SquadWinner);
            Assert.True(core.Growth.Ship01[1] > 0.99f);
        }
    }
}
