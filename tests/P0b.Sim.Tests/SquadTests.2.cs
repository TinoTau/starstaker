// SquadTests 的第 2 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：EachShipHasSeveralSpawnPointsWalledOffFromEachOtherAndAPlayerRespawnsAtTheOneTheyChose、OnceTheMatchIsDecidedPlayersCannotMoveOrAttackAndNobodyTakesDamage、AStraightWalkThatClipsAWallCornerIsNotCalledClearForABody
using System;
using System.Collections.Generic;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public partial class SquadTests
    {
        // 双船原来在这里有一条（DualShipIsTheSquadFrameWithRobotsAndPodsNoFlagAndItemsEarnedByKillingEnemyRobots：小队的框架加机器人、亲手击杀得道具，DSH-01 至 06）。
        // 老写法 r498 删了：双船现在是产区 PvP 那一套上的 pvp-dualship，它的测试在 DualShipPvpTests、DualShipEntryTests。

        // SQD-11（用户 2026-12-11 17:56）：“给运输船设置多个出生点，相互用掩体隔离，玩家可以选择出生位置，避免被对方包围堵截”
        [Fact]
        public void EachShipHasSeveralSpawnPointsWalledOffFromEachOtherAndAPlayerRespawnsAtTheOneTheyChose()
        {
            foreach (string name in new[] { "pvp-squad", "pvp-dualship" })   // 两种对局用的是同一块对称场地（SquadGround.cs）
                for (int seed = 1; seed <= 4; seed++)
                {
                    var r = MatchRuleSet.Create(name, new MatchParams { Seed = seed, DynamicJoin = true, LagCompMaxMs = 350f });
                    var s = new Simulation(r); var t = s.Terrain;
                    Vec2 c = new Vec2(r.ArenaSize * 0.5f, r.ArenaSize * 0.5f);
                    var toFlag = new DistanceField(t.NavN);
                    toFlag.Build(t, (int)Math.Floor(t.FlagSpot.X / t.NavCell), (int)Math.Floor(t.FlagSpot.Z / t.NavCell));   // 中场（旗的位置是场地定的；双船没有旗，也有这一点）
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
            // 选了哪个就在哪个出生；不是己方有的序号不理。没选过的人去对方玩家最少的那个（第一百五十四节先定的第 6 条；老的小队是中间那个，那一句断言删了）
            Log log; int a, b;
            var sim = Start(out log, out a, out b);
            var mine = sim.SquadSpawns[0];
            Assert.Equal(-1, sim.SpawnChoiceOf(sim.SlotOf[a]));
            Assert.Contains(mine, p => (sim.E[a].M.Pos - p).Len < 2f);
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
            Kill(s, s.PveShipOf(1));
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
