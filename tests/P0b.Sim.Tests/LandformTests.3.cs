// LandformTests 的第 3 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：FlatArenasHaveNoHeightfieldAndTheirTerrainAnswersAsBefore、FlatLandformPlaysLikeAnEmptyArena、ClientPredictionNeedsNoCorrectionOnSlopesWaterAndCliffs
using System;
using System.Collections.Generic;
using StarStaker.NetBench;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public partial class LandformTests
    {
        [Fact]
        public void FlatArenasHaveNoHeightfieldAndTheirTerrainAnswersAsBefore()
        {
            var rng = new Rng(11);
            foreach (string name in MatchRuleSet.Names)
            {
                var r = MatchRuleSet.Create(name);
                if (r.LandformTerrain) continue;
                if (r.SolidLevel != null) continue;   // 带方块体的场地不是“只有平地与格子掩体”的场地，由 SolidTests 查
                var s = new Simulation(r); var t = s.Terrain;
                Assert.Null(t.Solids);
                Assert.Null(t.H); Assert.Null(t.Surface);
                Assert.Equal(Terrain.NoWater, t.WaterLevel);
                Assert.Equal(1f, t.NavCell); Assert.Equal(t.N, t.NavN);
                Assert.Equal(0, t.Band(-5f)); Assert.Equal(0, t.Band(0f)); Assert.Equal(0, t.Band(500f));
                int rounds = r.TerrainTemplates == null ? 1 : r.TerrainTemplates.Length;
                for (int round = 0; round < rounds; round++)
                {
                    if (round > 0) t.LoadArenaTemplate(0, r.TerrainTemplates[round], r.Octagon, r.Zones);
                    for (int k = 0; k < 4000; k++)
                    {
                        float x = rng.Range(-2f, r.ArenaSize + 2f), z = rng.Range(-2f, r.ArenaSize + 2f), y = rng.Range(0f, 3f), rad = rng.Range(0.3f, 0.7f);
                        float x2 = x + rng.Range(-1f, 1f), z2 = z + rng.Range(-1f, 1f);
                        Assert.Equal(0f, t.FieldHeight(x, z));
                        Assert.False(t.Quicksand(x, z));
                        Assert.True(t.WaterDepth(x, z) < -900f);
                        // 通行规则在平地上就是原来的“身体有没有碰到掩体”
                        Assert.Equal(t.Blocked3(0, x2, z2, rad, y), t.MoveBlocked(0, x, z, x2, z2, rad, y));
                        // 弹道：在地面以下，或在掩体里
                        if (y > 0f) Assert.True(t.BlocksAt(0, new Vec2(x, z), -y));
                        if (t.ShapeOf(0).Shell) continue;
                        // 脚下的地面：原来的算法（圆盖住的格子里最高的顶面；顶棚只在人已经在它上面时才算；边界不算）
                        float g = 0f;
                        for (int cz = (int)Math.Floor(z - rad); cz <= (int)Math.Floor(z + rad); cz++)
                            for (int cx = (int)Math.Floor(x - rad); cx <= (int)Math.Floor(x + rad); cx++)
                            {
                                int kind = t.Kind(cx, cz);
                                float h = kind == 1 ? t.CoverHeight : kind == 3 && y >= t.RoofTop - 0.05f ? t.RoofTop : 0f;
                                if (h > g) g = h;
                            }
                        Assert.Equal(g, t.Ground(0, x, z, rad, y));
                        // 地面单位“能不能直走”与只看掩体的视线查询是同一回事（起点在场地里面时）
                        var a = new Vec2(rng.Range(1f, r.ArenaSize - 1f), rng.Range(1f, r.ArenaSize - 1f)); var b = new Vec2(rng.Range(1f, r.ArenaSize - 1f), rng.Range(1f, r.ArenaSize - 1f));
                        Assert.Equal(t.Los(0, a, b), t.WalkClear(0, a, b));
                    }
                }
            }
        }

        [Fact]
        public void FlatLandformPlaysLikeAnEmptyArena()
        {
            // 地貌“平地”是有高度场的地形，只是高度全为 0、没有水：玩家在上面走、跳、落地，与没有高度场的空场地逐位相同
            var zr = Zone(Landform.Flat);
            zr.Growth.Enabled = false; // 这条比的是地形：成长线（血瓶的充能次数在运动状态里）关掉，两边才是同一种对局
            var flat = new MatchRuleSet { Name = "t", ArenaSize = 768f, TerrainTemplates = new[] { "open" }, DynamicJoin = true, Ceiling = zr.Ceiling,
                                          Weapons = MatchRuleSet.DefaultWeapons(), Units = MatchRuleSet.DefaultUnits(), Factions = new[] { new FactionSetup { Players = 4, Spawn = zr.Factions[0].Spawn } } };
            var a = new Simulation(zr); var b = new Simulation(flat);
            Assert.NotNull(a.Terrain.H); Assert.Null(b.Terrain.H);
            int pa = a.JoinPlayer(0, MatchRuleSet.UnitSword), pb = b.JoinPlayer(0, MatchRuleSet.UnitSword);
            Assert.Equal(pa, pb);
            var rng = new Rng(5);
            for (int k = 0; k < 900; k++)
            {
                var move = new Vec2(rng.Range(-1f, 1f), rng.Range(-1f, 1f)); float aim = rng.Range(0f, 6.28f);
                byte buttons = (byte)((rng.Next01() < 0.05f ? InputCmd.Jump : 0) | (rng.Next01() < 0.1f ? InputCmd.Light : 0) | (rng.Next01() < 0.02f ? InputCmd.Dodge : 0));
                var cmd = InputCmd.From(move, aim, buttons, 2f);
                a.SubmitInput(pa, cmd, (uint)(k + 1), 0, -1f); b.SubmitInput(pb, cmd, (uint)(k + 1), 0, -1f);
                a.Step(); b.Step();
                float err;
                Assert.True(MotorState.Same(in a.E[pa].M, in b.E[pb].M, ArenaShape.Flat, 0f, out err), "tick " + k + ": motor states differ by " + err);
            }
            Assert.Equal(a.StateHash(), b.StateHash());
        }

        // ------------------------------------------------------------------ 联网：产区里的预测

        [Theory]
        [InlineData(Landform.Plain, 300f)]
        [InlineData(Landform.Canyon, 150f)]
        [InlineData(Landform.Archipelago, 200f)]
        public void ClientPredictionNeedsNoCorrectionOnSlopesWaterAndCliffs(Landform lf, float roam)
        {
            // 4 个真实的客户端在产区里游走 120 秒（150 毫秒延迟、1% 丢包）：上坡下坡、涉水、跌下悬崖，服务器一次都不用纠正
            var r = NetHarness.Run(Zone(lf, 1, 40), 2, 4, 120, 3, 66, false, true, roam);
            Assert.Equal(0.0, r.CorrectionsPerMin);
            Assert.True(r.MaxY - r.MinY > 3f, lf + ": simulated players stayed on level ground (" + r.MinY + " to " + r.MaxY + ")");
            if (lf != Landform.Plain) Assert.True(r.WadeTicks > 100, lf + ": nobody waded");
            Assert.True(r.KbpsDown > 0);
        }
    }
}
