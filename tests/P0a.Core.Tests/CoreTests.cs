using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace StarStaker.P0a.Core.Tests
{
    public class MatrixTests
    {
        [Fact]
        public void Baseline_matches_spec()
        {
            var b = TestMatrix.Baseline();
            Assert.Equal(8, b.Players); Assert.Equal(200, b.Robots); Assert.Equal(1000, b.BuildingPieces);
            Assert.Equal(20, b.ModelVariety); Assert.Equal(CameraMode.Moba, b.Camera);
            Assert.Equal(16, b.Turrets); Assert.Equal(200, b.MaxProjectiles); Assert.Equal(30f, b.DestructionIntervalSec);
        }

        [Fact]
        public void Matrix_ids_unique_and_each_changes_one_factor_group()
        {
            var all = TestMatrix.All();
            Assert.Equal(all.Count, all.Select(c => c.Id).Distinct().Count());
            Assert.Contains(all, c => c.Id == "B");
            Assert.Equal(new[] { 50, 100, 300 }, all.Where(c => c.Id.StartsWith("M1-")).Select(c => c.Robots).ToArray());
            Assert.Equal(new[] { 100, 500, 5000 }, all.Where(c => c.Id.StartsWith("M2-")).Select(c => c.BuildingPieces).ToArray());
            Assert.True(all.Where(c => c.Id.StartsWith("M4-")).All(c => c.PcOnly));
            var s = TestMatrix.Find("s");
            Assert.False(s.JudgeAgainstGate);
            Assert.Equal(300, s.Robots); Assert.Equal(5000, s.BuildingPieces); Assert.Equal(200, s.ModelVariety); Assert.Equal(50, s.Monsters);
        }

        [Fact]
        public void RunOptions_parse()
        {
            var o = RunOptions.Parse("?run=B,m1-300,nope&dur=60&warm=5&tex=128&shadows=0&tier=phone-mid");
            Assert.Equal(new[] { "B", "M1-300" }, o.RunIds.ToArray());
            Assert.Equal(60f, o.DurationSec); Assert.Equal(5f, o.WarmupSec); Assert.Equal(128, o.TextureSize);
            Assert.Equal(0, o.Shadows); Assert.Equal("phone-mid", o.DeviceTier);
            Assert.Equal(TestMatrix.All().Count, RunOptions.Parse("run=all").RunIds.Count);
            Assert.Empty(RunOptions.Parse("").RunIds);
        }
    }

    public class WorldTests
    {
        [Theory]
        [InlineData(0)] [InlineData(100)] [InlineData(500)] [InlineData(1000)] [InlineData(5000)]
        public void Piece_count_is_exact(int n)
        {
            var c = TestMatrix.Baseline(); c.BuildingPieces = n;
            var w = World.Generate(c);
            Assert.Equal(n, w.Pieces.Length); Assert.Equal(n, w.AliveCount);
            Assert.True(w.Alive.All(a => a));
        }

        [Fact]
        public void Generation_is_deterministic_and_inside_map()
        {
            var c = TestMatrix.Baseline(); c.BuildingPieces = 5000;
            var a = World.Generate(c); var b = World.Generate(c);
            for (int i = 0; i < a.Pieces.Length; i++)
            {
                Assert.Equal(a.Pieces[i].Pos.x, b.Pieces[i].Pos.x); Assert.Equal(a.Pieces[i].Pos.y, b.Pieces[i].Pos.y);
                Assert.Equal(a.Pieces[i].RotY, b.Pieces[i].RotY);
                Assert.InRange(a.Pieces[i].Pos.x, -150f, 150f); Assert.InRange(a.Pieces[i].Pos.z, -150f, 150f);
                Assert.True(a.Pieces[i].Pos.y > 0);
            }
            Assert.Equal(8, a.Pieces.Select(p => p.Group).Distinct().Count());
            Assert.Equal(4, a.Pieces.Select(p => p.Shape).Distinct().Count());
            Assert.True(a.Pieces.Where(p => p.Group == 0).Select(p => p.Octant).Distinct().Count() == 8);
        }

        [Fact]
        public void No_two_pieces_share_a_position()
        {
            var c = TestMatrix.Baseline(); c.BuildingPieces = 5000;
            var w = World.Generate(c);
            var seen = new HashSet<(int, int, int)>();
            foreach (var p in w.Pieces)
                Assert.True(seen.Add(((int)Math.Round(p.Pos.x * 10), (int)Math.Round(p.Pos.y * 10), (int)Math.Round(p.Pos.z * 10))), "overlap at " + p.Pos);
        }

        [Fact]
        public void Destruction_removes_whole_sections_then_regenerates()
        {
            var c = TestMatrix.Baseline();
            var w = World.Generate(c);
            int total = 0, events = 0;
            while (w.AliveCount > 0)
            {
                int r = w.DestroyNextSection();
                Assert.True(r > 0); total += r; events++;
                Assert.True(events <= 64);
            }
            Assert.Equal(1000, total); Assert.Equal(events, w.DestructionEvents);
            Assert.Equal(-1000, w.DestroyNextSection());
            Assert.Equal(1000, w.AliveCount); Assert.Equal(1, w.Regenerations);
        }

        [Fact]
        public void Turrets_sit_on_fortress_and_die_with_their_section()
        {
            var c = TestMatrix.Baseline();
            var w = World.Generate(c);
            Assert.Equal(16, w.TurretPiece.Length);
            Assert.True(w.TurretPiece.All(p => p >= 0 && w.Pieces[p].Group == 0));
            Assert.Equal(16, w.TurretPiece.Distinct().Count());
            while (w.AliveCount > 0) w.DestroyNextSection();
            Assert.True(Enumerable.Range(0, 16).All(t => !w.TurretAlive(t)));
        }
    }

    public class SimTests
    {
        static UnitSim Make(Action<StressConfig> edit = null)
        {
            var c = TestMatrix.Baseline(); edit?.Invoke(c);
            return new UnitSim(c, World.Generate(c));
        }

        [Theory]
        [InlineData("B")] [InlineData("M1-300")] [InlineData("S")] [InlineData("M7-monsters50")]
        public void Unit_counts_and_composition(string id)
        {
            var c = TestMatrix.Find(id);
            var s = new UnitSim(c, World.Generate(c));
            Assert.Equal(c.TotalUnits, s.Count);
            Assert.Equal(c.Players, s.Kind.Count(k => k == UnitKind.Player));
            int melee = s.Kind.Count(k => k == UnitKind.RobotMelee), ranged = s.Kind.Count(k => k == UnitKind.RobotRanged);
            Assert.Equal(c.Robots, melee + ranged); Assert.Equal(melee, ranged);
            Assert.Equal(c.Monsters, s.Kind.Count(k => k == UnitKind.Monster));
            // 两队各半
            int t0 = 0, t1 = 0;
            for (int i = 0; i < s.Count; i++) if (s.Kind[i] == UnitKind.RobotMelee || s.Kind[i] == UnitKind.RobotRanged) { if (s.Team[i] == 0) t0++; else t1++; }
            Assert.Equal(t0, t1);
            // 飞行约 25%，且两队、两兵种都有
            int fly = 0, robots = 0; var combos = new HashSet<(byte, UnitKind)>();
            for (int i = 0; i < s.Count; i++)
                if (s.Kind[i] == UnitKind.RobotMelee || s.Kind[i] == UnitKind.RobotRanged) { robots++; if (s.Flying[i]) { fly++; combos.Add((s.Team[i], s.Kind[i])); } }
            Assert.InRange(fly / (double)robots, 0.2, 0.3); Assert.Equal(4, combos.Count);
            Assert.Equal(2, Enumerable.Range(0, s.Count).Count(i => s.Kind[i] == UnitKind.Player && s.Flying[i]));
            Assert.True(s.Model.All(m => m >= 0 && m < c.ModelVariety));
            Assert.Equal(Math.Min(c.ModelVariety, s.Count), s.Model.Distinct().Count());
        }

        [Fact]
        public void Ten_minutes_of_simulation_stays_valid()
        {
            var s = Make();
            float dt = 1f / 30f; int steps = 600 * 30; float moved = 0; var start = (V3[])s.Pos.Clone();
            for (int k = 0; k < steps; k++)
            {
                s.Step(dt);
                Assert.InRange(s.ProjCount, 0, 200);
                Assert.InRange(s.FxCount, 0, s.Fxs.Length);
            }
            for (int i = 0; i < s.Count; i++)
            {
                Assert.False(float.IsNaN(s.Pos[i].x) || float.IsNaN(s.Pos[i].y) || float.IsNaN(s.Pos[i].z));
                Assert.InRange(s.Pos[i].x, -150f, 150f); Assert.InRange(s.Pos[i].z, -150f, 150f); Assert.True(s.Pos[i].y >= 0f);
                moved += (s.Pos[i] - start[i]).Length;
            }
            Assert.True(moved / s.Count > 5f, "units should move");
            Assert.Equal(s.Cfg.TotalUnits, s.Count);                    // 数量不变：无死亡
            Assert.True(s.ProjectilesFired > 10000, "fired=" + s.ProjectilesFired);
            Assert.True(s.ProjPeak >= 100, "peak=" + s.ProjPeak);       // 弹道负载接近上限
            Assert.InRange(s.DestructionSerial, 19, 20);                // 每30秒一次
            Assert.Equal(s.DestructionSerial, s.World.DestructionEvents + s.World.Regenerations);
        }

        [Fact]
        public void Converge_mode_keeps_most_units_near_the_followed_player()
        {
            var s = Make();
            Assert.True(s.Cfg.Converge); Assert.Equal(2, s.FocusIndex);
            int samples = 0; double fracSum = 0, minFrac = 1;
            for (int k = 0; k < 300 * 30; k++)
            {
                s.Step(1f / 30f);
                if (k < 10 * 30 || k % 30 != 0) continue;   // 预热 10 秒后每秒采样
                int near = 0, total = 0;
                for (int i = 0; i < s.Count; i++)
                {
                    if (s.Kind[i] == UnitKind.VehicleGround || s.Kind[i] == UnitKind.VehicleHover) continue;
                    total++;
                    float dx = s.Pos[i].x - s.Pos[s.FocusIndex].x, dz = s.Pos[i].z - s.Pos[s.FocusIndex].z;
                    if (dx * dx + dz * dz < 40f * 40f) near++;
                }
                double f = near / (double)total; fracSum += f; samples++; if (f < minFrac) minFrac = f;
            }
            Assert.True(fracSum / samples > 0.9, "avg near fraction " + fracSum / samples);
            Assert.True(minFrac > 0.75, "min near fraction " + minFrac);
        }

        [Fact]
        public void Spread_mode_scatters_units()
        {
            var s = Make(c => c.Converge = false);
            for (int k = 0; k < 60 * 30; k++) s.Step(1f / 30f);
            int near = 0;
            for (int i = 0; i < s.Count; i++) { float dx = s.Pos[i].x - s.Pos[2].x, dz = s.Pos[i].z - s.Pos[2].z; if (dx * dx + dz * dz < 40f * 40f) near++; }
            Assert.True(near < s.Count / 2, "near " + near);
        }

        [Fact]
        public void Simulation_is_deterministic()
        {
            var a = Make(); var b = Make();
            for (int k = 0; k < 900; k++) { a.Step(1f / 30f); b.Step(1f / 30f); }
            for (int i = 0; i < a.Count; i++) { Assert.Equal(a.Pos[i].x, b.Pos[i].x); Assert.Equal(a.Pos[i].z, b.Pos[i].z); }
            Assert.Equal(a.ProjectilesFired, b.ProjectilesFired);
        }

        [Fact]
        public void Empty_and_tiny_configs_do_not_crash()
        {
            var s = Make(c => { c.Players = 0; c.Robots = 0; c.Monsters = 0; c.VehiclesGround = 0; c.VehiclesHover = 0; c.Turrets = 0; c.BuildingPieces = 0; });
            for (int k = 0; k < 2000; k++) s.Step(0.05f);
            var t = Make(c => { c.Robots = 1; c.BuildingPieces = 3; c.MaxProjectiles = 1; });
            for (int k = 0; k < 2000; k++) t.Step(0.05f);
            Assert.InRange(t.ProjCount, 0, 1);
        }
    }

    public class StatsTests
    {
        [Fact]
        public void Percentiles_nearest_rank()
        {
            var s = new FrameStats();
            for (int i = 1; i <= 100; i++) s.Add(i);
            Assert.Equal(50f, s.Percentile(50)); Assert.Equal(95f, s.Percentile(95)); Assert.Equal(99f, s.Percentile(99));
            Assert.Equal(100f, s.MaxMs);
            Assert.Equal(1000f / 50.5f, s.AvgFps, 3);
        }

        [Fact]
        public void Spike_window_and_drift()
        {
            var s = new FrameStats();
            for (int i = 0; i < 200; i++) s.Add(10);
            s.MarkEvent(); s.Add(10); s.Add(120); for (int i = 0; i < 20; i++) s.Add(10);
            Assert.Single(s.Spikes); Assert.Equal(120f, s.MaxSpike);
            for (int i = 0; i < 200; i++) s.Add(13);
            Assert.InRange(s.DriftP95, 0.29f, 0.31f);
        }

        [Fact]
        public void Gate_verdicts()
        {
            var c = TestMatrix.Baseline();
            var ok = new FrameStats(); for (int i = 0; i < 1000; i++) ok.Add(i % 50 == 0 ? 49f : 20f);
            Assert.Equal("PASS", Gate.Judge(c, ok, 60));
            var slow = new FrameStats(); for (int i = 0; i < 1000; i++) slow.Add(i % 10 == 0 ? 60f : 20f);
            Assert.Equal("FAIL", Gate.Judge(c, slow, 60));
            var spike = new FrameStats(); for (int i = 0; i < 1000; i++) { if (i == 500) spike.MarkEvent(); spike.Add(i == 501 ? 150f : 20f); }
            Assert.Equal("FAIL", Gate.Judge(c, spike, 60));
            Assert.Equal("RECORD_ONLY", Gate.Judge(TestMatrix.Find("S"), slow, 60));
            Assert.Equal("NO_DATA", Gate.Judge(c, new FrameStats(), 60));
            // 漂移只在长时间测试中判定
            var drift = new FrameStats(); for (int i = 0; i < 1000; i++) drift.Add(i < 500 ? 2f : 3f);
            Assert.True(drift.DriftP95 > 0.4f);
            Assert.Equal("PASS", Gate.Judge(c, drift, 60));
            Assert.Equal("FAIL", Gate.Judge(c, drift, 3600));
        }

        [Fact]
        public void Result_json_is_valid_and_csv_has_matching_columns()
        {
            var r = new RunResult { Cfg = TestMatrix.Baseline() };
            r.Cfg.Note = "引号\"和\\反斜杠\n换行";
            for (int i = 0; i < 500; i++) r.Stats.Add(16.7f);
            r.Stats.MarkEvent(); for (int i = 0; i < 20; i++) r.Stats.Add(30f);
            var j = new JsonW(); j.Obj().P("schema", "p0a-1"); j.Arr("runs"); r.Write(j); j.End(false); j.End();
            using var doc = JsonDocument.Parse(j.ToString());
            var run = doc.RootElement.GetProperty("runs")[0];
            Assert.Equal("B", run.GetProperty("id").GetString());
            Assert.Equal(r.Cfg.Note, run.GetProperty("note").GetString());
            Assert.Equal(520, run.GetProperty("frame").GetProperty("frames").GetInt32());
            Assert.Equal(30.0, run.GetProperty("destruction").GetProperty("spikesMs")[0].GetDouble());
            Assert.Equal(RunResult.CsvHeader.Split(',').Length, r.CsvRow().Split(',').Length);
        }
    }
}
