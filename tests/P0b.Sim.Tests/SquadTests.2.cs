// SquadTests 的第 2 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：DualShipIsTheSquadFrameWithRobotsAndPodsNoFlagAndItemsEarnedByKillingEnemyRobots、EachShipHasSeveralSpawnPointsWalledOffFromEachOtherAndAPlayerRespawnsAtTheOneTheyChose、OnceTheMatchIsDecidedPlayersCannotMoveOrAttackAndNobodyTakesDamage、AStraightWalkThatClipsAWallCornerIsNotCalledClearForABody
using System;
using System.Collections.Generic;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public partial class SquadTests
    {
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
