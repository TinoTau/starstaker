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
            // 这些测试查的是旗、船、道具这些玩法，站位按平地算：固定用平地图（地貌本身由 TheSquadArenaIsARandomLandform… 查）
            var all = new string[tuning.Length + 1]; all[0] = "Squad.Landforms=flat"; Array.Copy(tuning, 0, all, 1, tuning.Length);
            var r = MatchRuleSet.Create("squad-4v4", new MatchParams { Seed = 1, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = all });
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
                found = from.X > 1f && from.Z > 1f && from.X < s.Rules.ArenaSize - 1f && from.Z < s.Rules.ArenaSize - 1f && !s.Terrain.CircleBlocked(0, from.X, from.Z, 0.6f) && s.Terrain.Los(0, from, 1f, at, 1f);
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
            Assert.False(s.Terrain.CircleBlocked(0, s.FlagPos.X, s.FlagPos.Z, 0.6f), "the flag sits inside a wall");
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
                Assert.True(t.Los(0, new Vec2(71.05f, 40f + dz), ship1), "towards +X, offset " + dz);
                Assert.True(t.Los(0, new Vec2(8.95f, 40f + dz), ship0), "towards -X, offset " + dz);
                Assert.True(t.Los(0, new Vec2(40f + dz, 71.05f), new Vec2(40f, 74f)), "towards +Z, offset " + dz);
                Assert.True(t.Los(0, new Vec2(40f + dz, 8.95f), new Vec2(40f, 6f)), "towards -Z, offset " + dz);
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

        // SQD-09、SQD-13（用户 2026-12-11 16:54）：“暂时还是用随机地图来测吧，大不了随机地貌随机地形生成半张地图，然后生成对称的另一半”
        [Theory]
        [InlineData("squad-4v4", "flat")]
        [InlineData("squad-4v4", "plain")]
        [InlineData("squad-4v4", "desert")]
        [InlineData("squad-4v4", "canyon")]
        [InlineData("squad-4v4", "ruins")]
        [InlineData("dualship-4v4", "flat")]
        [InlineData("dualship-4v4", "plain")]
        [InlineData("dualship-4v4", "desert")]
        [InlineData("dualship-4v4", "ruins")]
        public void TheSquadArenaIsARandomLandformWhoseRightHalfIsTheMirrorImageOfItsLeftHalf(string mode, string landform)
        {
            int differentMaps = 0; string first = null;
            for (int seed = 1; seed <= 4; seed++)
            {
                var r = MatchRuleSet.Create(mode, new MatchParams { Seed = seed, DynamicJoin = true, Tuning = new[] { "Squad.Landforms=" + landform } });
                Assert.True(r.LandformTerrain);
                Assert.Equal(landform, r.Landform.ToString().ToLowerInvariant());
                var s = new Simulation(r);
                var t = s.Terrain; int n = t.N; var sb = new System.Text.StringBuilder();
                for (int z = 0; z < n; z++)
                    for (int x = 0; x < n; x++)
                    {
                        Assert.True(t.Kind(x, z) == t.Kind(n - 1 - x, z), mode + " " + landform + " seed " + seed + ": cell " + x + "," + z + " differs from its mirror");
                        sb.Append((char)('0' + t.Kind(x, z)));
                    }
                // 地面的高度、水也左右对称
                for (int k = 0; k < 400; k++)
                {
                    float x = 1f + (k % 20) * (r.ArenaSize * 0.5f - 2f) / 20f, z = 1f + (k / 20) * (r.ArenaSize - 2f) / 20f;
                    Assert.Equal(t.FieldHeight(x, z), t.FieldHeight(r.ArenaSize - x, z), 3);
                    sb.Append((int)(t.FieldHeight(x, z) * 10f)).Append(',');
                }
                if (first == null) first = sb.ToString(); else if (first != sb.ToString()) differentMaps++;
                // 旗在中线上；两条船、每一对出生点互为镜像；出生点站得住，走得到旗
                Assert.Equal(r.ArenaSize * 0.5f, s.FlagPos.X, 3);
                Vec2 a = s.E[s.ShipEntity[0]].M.Pos, b = s.E[s.ShipEntity[1]].M.Pos;
                Assert.True(Math.Abs(a.X + b.X - r.ArenaSize) < 0.01f && Math.Abs(a.Z - b.Z) < 0.01f, "the ships are not mirror images: " + a.X + "," + a.Z + " and " + b.X + "," + b.Z);
                Assert.Equal(r.Squad.SpawnPoints, s.SquadSpawns[0].Length);
                var toFlag = new DistanceField(t.NavN);
                toFlag.Build(t, (int)Math.Floor(s.FlagPos.X / t.NavCell), (int)Math.Floor(s.FlagPos.Z / t.NavCell));
                for (int k = 0; k < s.SquadSpawns[0].Length; k++)
                {
                    Vec2 p0 = s.SquadSpawns[0][k], p1 = s.SquadSpawns[1][k];
                    Assert.True(Math.Abs(p0.X + p1.X - r.ArenaSize) < 0.01f && Math.Abs(p0.Z - p1.Z) < 0.01f);
                    Assert.False(t.CircleBlocked(0, p0.X, p0.Z, 0.6f)); Assert.False(t.CircleBlocked(0, p1.X, p1.Z, 0.6f));
                    Assert.True(toFlag.Reached(p0) && toFlag.Reached(p1), "spawn point " + k + " cannot reach the flag");
                    Assert.True(t.FieldHeight(p0.X, p0.Z) >= t.WaterLevel - 0.01f, "spawn point " + k + " is under water");
                }
            }
            Assert.True(differentMaps >= 2, "the maps are not random: " + differentMaps + " of 3 differ from the first");
        }

        // 代打落在寻路没有的格子上（深水边上、深水里、陡坡上）时，照通行规则走得出去；要去的地方本身走不了时改去它旁边能走的地
        [Fact]
        public void ABotStandingWhereThePathGridHasNoCellWalksOutTheWayTheMovementRuleAllows()
        {
            var r = MatchRuleSet.Create("dualship-4v4", new MatchParams { Seed = 5, DynamicJoin = true, Tuning = new[] { "Squad.Landforms=archipelago" } });
            Assert.Equal(Landform.Archipelago, r.Landform);
            var s = new Simulation(r); var t = s.Terrain; var v = new WorldView(s, 0);
            int inWater = 0, onLand = 0, pits = 0;
            for (float z = 2f; z < r.ArenaSize - 2f; z += 1.7f)
                for (float x = 2f; x < r.ArenaSize - 2f; x += 1.7f)
                {
                    var p = new Vec2(x, z); Vec2 escape;
                    bool open = t.NavOpen((int)Math.Floor(x / t.NavCell), (int)Math.Floor(z / t.NavCell));
                    Assert.Equal(!open, v.OffWalkableGround(p, out escape));
                    var near = v.NearestWalkable(p);
                    Assert.True(t.NavOpen((int)Math.Floor(near.X / t.NavCell), (int)Math.Floor(near.Z / t.NavCell)), "the nearest walkable spot to " + x + "," + z + " is not walkable");
                    if (open) { onLand++; Assert.Equal(p.X, near.X); Assert.Equal(p.Z, near.Z); continue; }
                    Assert.True(Math.Abs(escape.Len - 1f) < 0.01f);
                    if (t.WaterDepth(x, z) <= 0f || t.Steep(x, z)) continue;
                    inWater++;
                    // 站在水里：迈出去的那一步没有被“深水只能往浅处走”挡住
                    var to = p + escape * 0.5f;
                    float depthHere = t.WaterDepth(x, z), depthThere = t.WaterDepth(to.X, to.Z);
                    // 水底的小坑：四周一步之外全都更深，照 WLD-87 哪边都迈不出去（人也一样，只能跳），这种点不查
                    bool pit = true;
                    for (int k = 0; k < 16 && pit; k++) pit = t.WaterDepth(x + 0.5f * (float)Math.Cos(k * Math.PI / 8.0), z + 0.5f * (float)Math.Sin(k * Math.PI / 8.0)) > depthHere;
                    if (pit) { pits++; continue; }
                    Assert.True(depthThere <= t.DeepWaterDepth || depthThere <= depthHere, "from " + x + "," + z + " (depth " + depthHere + ") the way out leads into deeper water (" + depthThere + ")");
                }
            Assert.True(inWater > 100 && onLand > 100, "the map has " + inWater + " water samples and " + onLand + " land samples");
            Assert.True(pits * 50 < inWater, pits + " of " + inWater + " water samples are pits with no way out on foot");
            // 平地场地没有这种地方
            var flat = new Simulation(MatchRuleSet.Create("squad-4v4", new MatchParams { Seed = 5, DynamicJoin = true, Tuning = new[] { "Squad.Landforms=flat" } }));
            Vec2 none; Assert.False(new WorldView(flat, 0).OffWalkableGround(flat.FlagPos, out none));
        }

        // 每一局按种子从 Squad.Landforms 里挑一种地貌；客户端握手时从同样的参数挑到同一种、生成同一张地形（它只收到规则名、种子与调参）
        [Fact]
        public void EachSquadMatchPicksItsLandformFromTheSeedAndTheClientBuildsTheSameGround()
        {
            var seen = new System.Collections.Generic.HashSet<Landform>();
            for (int seed = 1; seed <= 24; seed++)
            {
                var r = MatchRuleSet.Create("squad-4v4", new MatchParams { Seed = seed, DynamicJoin = true });
                seen.Add(r.Landform);
                var s = new Simulation(r);
                var again = MatchRuleSet.Create("squad-4v4", new MatchParams { Seed = seed, DynamicJoin = true });
                Assert.Equal(r.Landform, again.Landform);
                var c = new Terrain(again.ArenaSize); c.LoadZone(again);
                Assert.Equal(s.Terrain.N, c.N);
                for (int z = 0; z < c.N; z++) for (int x = 0; x < c.N; x++) Assert.True(s.Terrain.Kind(x, z) == c.Kind(x, z), "seed " + seed + ": the client's cell " + x + "," + z + " differs");
                Assert.Equal(s.Terrain.Obstacles.Length, c.Obstacles.Length);
                Assert.Equal(s.FlagPos.Z, c.FlagSpot.Z);
            }
            Assert.True(seen.Count >= 4, "24 seeds gave only " + seen.Count + " landforms");
            // SQD-14（用户 2026-12-11 21:46）：“群岛不进小队模式”；双船仍然有群岛
            Assert.DoesNotContain(Landform.Archipelago, seen);
            Assert.DoesNotContain("archipelago", MatchRuleSet.Create("squad-4v4").Squad.Landforms);
            Assert.Contains("archipelago", MatchRuleSet.Create("dualship-4v4").Squad.Landforms);
            var ex = Assert.Throws<ArgumentException>(() => MatchRuleSet.Create("squad-4v4", new MatchParams { Seed = 1, Tuning = new[] { "Squad.Landforms=moon" } }));
            Assert.Contains("moon", ex.Message);
        }

        [Fact]
        public void AfterASquadMatchEndsTheClientSeesWhoWonAndHowAndTheServerStartsTheNextMatch()
        {
            var rules = MatchRuleSet.Create("squad-4v4", new MatchParams { Seed = 4, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = new[] { "Squad.RematchAfterSec=2" } });
            Assert.Equal(2f, rules.RematchAfterSec);
            Assert.True(MatchRuleSet.Create("squad-4v4").Params.DynamicJoin, "the server opens a squad room from the default parameters; without dynamic join it refuses the room");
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

        // 双船（DSH-01 至 06，用户 2026-12-11 17:07）：“就是在小队模式的框架上加机器人（暂时只有临时机器人，不做永久机器人）和运兵舱，胜负只有摧毁和20分钟决战，
        // 没有占旗。决战玩家没有复活没有平局。双船是击杀对方的机器人获得升级道具”
        [Fact]
        public void DualShipIsTheSquadFrameWithRobotsAndPodsNoFlagAndItemsEarnedByKillingEnemyRobots()
        {
            var r = MatchRuleSet.Create("dualship-4v4", new MatchParams { Seed = 2, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = new[] { "Squad.ShowdownAtSec=30" } });
            Assert.True(r.Squad.Active && !r.Squad.HasFlag && r.LandformTerrain && r.Params.DynamicJoin);
            Assert.Equal("ship,showdown", r.Squad.WinConditions);
            Assert.True(r.Factions[0].HasPods && r.Factions[1].HasPods);
            Assert.Equal(100, r.Pods.TotalUnits);                       // 每方 100 台（GDD-06-R001.3）
            Assert.Equal(0, r.Squad.UpgradeItems); Assert.Equal(1, r.Squad.ItemsPerRobotKill);
            Assert.True(MatchRuleSet.Create("squad-4v4").Squad.HasFlag);
            Assert.Equal(8000f, r.Units[MatchRuleSet.UnitShip].MaxShield); Assert.Equal(30000f, MatchRuleSet.Create("squad-4v4").Units[MatchRuleSet.UnitShip].MaxShield);   // 双船的船更脆（DSH-08），不影响小队
            var s = new Simulation(r); var log = new Log(); s.Events = log;
            int a = s.JoinPlayer(0, Rifle), b = s.JoinPlayer(1, Rifle);
            s.Step();
            Assert.True(s.ShipEntity[0] >= 0 && s.ShipEntity[1] >= 0);
            Assert.Equal(0, s.UpgradeItems[s.SlotOf[a]]);
            // 双方各投一舱
            s.SubmitDeployPod(0, s.E[a].M.Pos, s.E[a].M.Pos); s.SubmitDeployPod(1, s.E[b].M.Pos, s.E[b].M.Pos);
            Run(s, r.Pods.DropDelaySec + 1.0);
            Func<int, int> robotOf = f => { for (int i = 0; i < s.Count; i++) if (s.E[i].Kind == EntityKind.Robot && s.E[i].Alive && s.E[i].Deployed && s.E[i].Faction == f) return i; return -1; };
            int mine = robotOf(0), theirs = robotOf(1);
            Assert.True(mine >= 0 && theirs >= 0, "the pods did not land");
            // 击杀对方的机器人：击杀它的玩家得一个道具；机器人打死的、自己人的机器人不给
            s.Damage(a, 0, 0, theirs, r.Weapons[MatchRuleSet.WeaponEnvironment], 1e9f, 0, 0, -1);
            Assert.False(s.E[theirs].Alive);
            Assert.Equal(1, s.UpgradeItems[s.SlotOf[a]]); Assert.Equal(0, s.UpgradeItems[s.SlotOf[b]]);
            int theirs2 = robotOf(1);
            s.Damage(mine, 0, 0, theirs2, r.Weapons[MatchRuleSet.WeaponEnvironment], 1e9f, 0, 0, -1);
            Assert.Equal(1, s.UpgradeItems[s.SlotOf[a]]);
            // 站在场地正中不算占旗（没有旗）
            s.E[a].M.Pos = s.FlagPos; s.E[a].M.SafeLeft = 0;
            Run(s, 3);
            Assert.Equal(0, s.FlagHeldTicks[0]); Assert.Equal(-1, s.FlagHolder);
            // 进入决战：在场的机器人全部报废，没投放的运兵舱与充能作废，之后投不出来
            Assert.True(robotOf(0) >= 0);
            Run(s, 30);
            Assert.True(s.Showdown);
            Assert.Equal(-1, robotOf(0)); Assert.Equal(-1, robotOf(1));
            int refusedBefore = log.Count(MatchEventType.PodRefused);
            s.SubmitDeployPod(0, s.E[a].M.Pos, s.E[a].M.Pos);
            Run(s, r.Pods.DropDelaySec + 1.0);
            Assert.Equal(-1, robotOf(0));
            Assert.True(log.Count(MatchEventType.PodRefused) > refusedBefore);
            Run(s, r.Pods.ChargeIntervalSec + 2.0);
            s.SubmitDeployPod(0, s.E[a].M.Pos, s.E[a].M.Pos);
            Run(s, r.Pods.DropDelaySec + 1.0);
            Assert.Equal(-1, robotOf(0));
            // 决战里先全灭对方的一方获胜
            Assert.False(s.Ended);
            Kill(s, b);
            s.Step();
            Assert.True(s.Ended); Assert.Equal(0, s.Winner); Assert.Equal(WinReason.LastStanding, s.WonBy);
        }

        // SQD-11（用户 2026-12-11 17:56）：“给运输船设置多个出生点，相互用掩体隔离，玩家可以选择出生位置，避免被对方包围堵截”
        [Fact]
        public void EachShipHasSeveralSpawnPointsWalledOffFromEachOtherAndAPlayerRespawnsAtTheOneTheyChose()
        {
            foreach (string name in new[] { "squad-4v4", "dualship-4v4" })
                for (int seed = 1; seed <= 4; seed++)
                {
                    var r = MatchRuleSet.Create(name, new MatchParams { Seed = seed, DynamicJoin = true, LagCompMaxMs = 350f });
                    var s = new Simulation(r); var t = s.Terrain;
                    Vec2 c = new Vec2(r.ArenaSize * 0.5f, r.ArenaSize * 0.5f);
                    var toFlag = new DistanceField(t.NavN);
                    toFlag.Build(t, (int)Math.Floor(s.FlagPos.X / t.NavCell), (int)Math.Floor(s.FlagPos.Z / t.NavCell));
                    for (int f = 0; f < 2; f++)
                    {
                        var pts = s.SquadSpawns[f];
                        Assert.Equal(3, pts.Length);
                        for (int k = 0; k < pts.Length; k++)
                        {
                            string what = name + " seed " + seed + " side " + f + " point " + k;
                            Assert.False(t.CircleBlocked(0, pts[k].X, pts[k].Z, 1f), what + " is inside a wall");
                            Assert.True(toFlag.Reached(pts[k]), what + " cannot reach the middle of the arena");
                            // 两方的出生点左右对称（SQD-13：场地是左右翻过去的）
                            var mirror = s.SquadSpawns[1 - f][k];
                            Assert.True(Math.Abs(pts[k].X + mirror.X - 2f * c.X) < 0.01f && Math.Abs(pts[k].Z - mirror.Z) < 0.01f, what + " has no mirror image");
                            // 相邻的出生点互相看不见：中间隔着掩体
                            if (k + 1 < pts.Length) Assert.False(t.Los(0, pts[k], pts[k + 1]), what + " sees the next spawn point");
                        }
                    }
                }
            // 选了哪个就在哪个出生；没选过在中间那个；不是己方有的序号不理
            Log log; int a, b;
            var sim = Start(out log, out a, out b);
            var mine = sim.SquadSpawns[0];
            Assert.True((sim.E[a].M.Pos - mine[1]).Len < 2f, "a new player did not start at the middle spawn point");
            sim.SubmitSpawnChoice(a, 2);
            sim.SubmitSpawnChoice(a, 7);
            Kill(sim, a);
            Run(sim, sim.Rules.RespawnSec + 0.5);
            Assert.True(sim.E[a].Alive);
            Assert.True((sim.E[a].M.Pos - mine[2]).Len < 2f, "the player did not respawn at the chosen point: " + sim.E[a].M.Pos.X + ", " + sim.E[a].M.Pos.Z);
            // 代打倒下时挑敌方玩家最少的出生点
            sim.E[b].M.Pos = mine[2] + new Vec2(1f, 0f);
            Assert.NotEqual(2, sim.QuietestSpawn(0, 15f));
        }

        // SQD-12（用户 2026-12-11 17:56）：“对局结束以后跳出结算画面，玩家无法操作人物”
        [Fact]
        public void OnceTheMatchIsDecidedPlayersCannotMoveOrAttackAndNobodyTakesDamage()
        {
            Log log; int a, b;
            var s = Start(out log, out a, out b);
            s.E[b].M.Pos = s.E[a].M.Pos + new Vec2(3f, 0f); s.E[b].M.SafeLeft = 0; s.E[b].M.InvulnLeft = 0;
            Kill(s, s.ShipEntity[1]);
            s.Step();
            Assert.True(s.Ended && s.MatchOver);
            Vec2 was = s.E[a].M.Pos; float shield = s.E[b].Shield; uint n = 1;
            for (int k = 0; k < 2 * s.Rules.TickHz; k++) { s.SubmitInput(a, InputCmd.From(new Vec2(1f, 0f), 0f, InputCmd.Light), n++, 0, -1f); s.Step(); }
            Assert.True((s.E[a].M.Pos - was).Len < 0.01f, "the player still moved after the match was decided");
            Assert.Equal(shield, s.E[b].Shield);
            s.Damage(a, 0, 0, b, s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 1e9f, 0, 0, -1);
            Assert.True(s.E[b].Alive);
            // 输入照常确认（客户端的预测不会积压）
            Assert.Equal(n - 1, s.LastSeq[s.SlotOf[a]]);
            // 还没分出胜负的时候 Idle 不起作用：另开一局，能走
            var s2 = Start(out log, out a, out b);
            was = s2.E[a].M.Pos; n = 1;
            for (int k = 0; k < s2.Rules.TickHz; k++) { s2.SubmitInput(a, InputCmd.From(new Vec2(1f, 0f), 0f, 0), n++, 0, -1f); s2.Step(); }
            Assert.True((s2.E[a].M.Pos - was).Len > 2f);
        }

        // 双船自动对局里查出来的：直线贴着墙角时，只查中线会说“走得通”，身体却被墙角挡住，单位朝目标直走、顶在墙角上不动
        [Fact]
        public void AStraightWalkThatClipsAWallCornerIsNotCalledClearForABody()
        {
            var t = new Terrain(40f);
            t.AddWall(new Vec2(20.5f, 10.5f), new Vec2(20.5f, 10.5f));     // 一格墙：格子 (20, 10)
            Assert.True(t.Solid(20, 10));
            var a = new Vec2(15f, 11.09f); var b = new Vec2(30f, 11.2f);   // 这条线从墙格上方 0.09 米擦过去
            Assert.True(t.WalkClear(0, a, b));                                 // 中线走得通
            Assert.True(t.CircleBlocked(0, 20.5f, 11.09f, 0.45f));             // 但身体过不去
            Assert.False(t.WalkClear(0, a, b, 0.5f));
            // 离墙角够远就没问题；没有墙的地方也没问题
            Assert.True(t.WalkClear(0, new Vec2(15f, 12f), new Vec2(30f, 12f), 0.5f));
            Assert.True(t.WalkClear(0, new Vec2(15f, 20f), new Vec2(30f, 25f), 0.5f));
            // 终点正好在格子边上（整数坐标）、后面紧挨着墙：从两个方向走过去都走得通（直线检查不能越过终点接着查）
            var u = new Terrain(40f);
            u.AddWall(new Vec2(30.5f, 20.5f), new Vec2(30.5f, 20.5f)); u.AddWall(new Vec2(9.5f, 20.5f), new Vec2(9.5f, 20.5f));
            for (int k = -10; k <= 10; k++)
            {
                float dz = k * 0.013f;
                Assert.True(u.WalkClear(0, new Vec2(25f, 20.5f + dz), new Vec2(30f, 20.5f)), "towards +X, offset " + dz);
                Assert.True(u.WalkClear(0, new Vec2(15f, 20.5f + dz), new Vec2(10f, 20.5f)), "towards -X, offset " + dz);
            }
        }
    }
}
