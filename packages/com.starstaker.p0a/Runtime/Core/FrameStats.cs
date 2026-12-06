// P0a 帧时间统计与结果输出。对应 P0a-CLIENT-STRESS.md §四、§五。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace StarStaker.P0a.Core
{
    public sealed class FrameStats
    {
        readonly List<float> ms = new List<float>(40000);
        readonly List<float> spikes = new List<float>();
        int spikeFramesLeft; float spikeMax;
        public const int SpikeWindowFrames = 10;

        public int Frames { get { return ms.Count; } }
        public IList<float> Spikes { get { return spikes; } }
        public double TotalMs { get; private set; }

        public void Add(float frameMs)
        {
            ms.Add(frameMs); TotalMs += frameMs;
            if (spikeFramesLeft > 0)
            {
                if (frameMs > spikeMax) spikeMax = frameMs;
                if (--spikeFramesLeft == 0) spikes.Add(spikeMax);
            }
        }

        /// <summary>标记一次破坏事件：记录其后若干帧内的最大帧时间。</summary>
        public void MarkEvent()
        {
            if (spikeFramesLeft > 0) spikes.Add(spikeMax);
            spikeFramesLeft = SpikeWindowFrames; spikeMax = 0f;
        }

        public float Percentile(double p) { return Percentile(ms, 0, ms.Count, p); }

        public static float Percentile(List<float> src, int start, int count, double p)
        {
            if (count <= 0) return 0f;
            var a = new float[count];
            src.CopyTo(start, a, 0, count);
            Array.Sort(a);
            int idx = (int)Math.Ceiling(p / 100.0 * count) - 1;   // 最近秩法
            if (idx < 0) idx = 0; if (idx >= count) idx = count - 1;
            return a[idx];
        }

        public float AvgFps { get { return TotalMs > 0 ? (float)(ms.Count * 1000.0 / TotalMs) : 0f; } }
        public float MaxMs { get { float m = 0; for (int i = 0; i < ms.Count; i++) if (ms[i] > m) m = ms[i]; return m; } }
        public float MaxSpike { get { float m = 0; for (int i = 0; i < spikes.Count; i++) if (spikes[i] > m) m = spikes[i]; return m; } }

        /// <summary>长时间漂移：最后 20% 帧的 P95 相对最前 20% 帧的 P95 的变化比例（0.2 = 劣化 20%）。</summary>
        public float DriftP95
        {
            get
            {
                int n = ms.Count / 5;
                if (n < 20) return 0f;
                float a = Percentile(ms, 0, n, 95), b = Percentile(ms, ms.Count - n, n, 95);
                return a > 0 ? (b - a) / a : 0f;
            }
        }
    }

    /// <summary>关卡阈值（G-P0a）。</summary>
    public static class Gate
    {
        public const float P95LimitMs = 50f;        // 20 FPS 底线（V0.24.1.2 用户裁决）
        public const float SpikeLimitMs = 100f;     // 破坏事件单帧上限（建议值）
        public const float DriftLimit = 0.20f;      // 长时间 P95 劣化上限
        public const double DriftMinSec = 1800;     // 只有长时间测试（≥30 分钟）才判定漂移；短测里场景变化造成的波动不算劣化

        public static string Judge(StressConfig cfg, FrameStats st, double measuredSec)
        {
            if (!cfg.JudgeAgainstGate) return "RECORD_ONLY";
            if (st.Frames == 0) return "NO_DATA";
            bool driftOk = measuredSec < DriftMinSec || st.DriftP95 <= DriftLimit;
            bool ok = st.Percentile(95) <= P95LimitMs && st.MaxSpike <= SpikeLimitMs && driftOk;
            return ok ? "PASS" : "FAIL";
        }
    }

    /// <summary>极简 JSON 写入器（核心库不依赖任何 JSON 库）。</summary>
    public sealed class JsonW
    {
        readonly StringBuilder sb = new StringBuilder(4096);
        readonly Stack<bool> first = new Stack<bool>();
        void Sep() { if (first.Count > 0) { if (!first.Peek()) sb.Append(','); else { first.Pop(); first.Push(false); } } }
        void Key(string k) { Sep(); if (k != null) { Str(k); sb.Append(':'); } }
        void Str(string s)
        {
            sb.Append('"');
            foreach (char c in s ?? "")
            {
                if (c == '"') sb.Append("\\\""); else if (c == '\\') sb.Append("\\\\");
                else if (c == '\n') sb.Append("\\n"); else if (c == '\r') sb.Append("\\r"); else if (c == '\t') sb.Append("\\t");
                else if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            sb.Append('"');
        }
        public JsonW Obj(string k = null) { Key(k); sb.Append('{'); first.Push(true); return this; }
        public JsonW Arr(string k = null) { Key(k); sb.Append('['); first.Push(true); return this; }
        public JsonW End(bool obj = true) { first.Pop(); sb.Append(obj ? '}' : ']'); return this; }
        public JsonW P(string k, string v) { Key(k); Str(v); return this; }
        public JsonW P(string k, bool v) { Key(k); sb.Append(v ? "true" : "false"); return this; }
        public JsonW P(string k, long v) { Key(k); sb.Append(v.ToString(CultureInfo.InvariantCulture)); return this; }
        public JsonW P(string k, double v)
        {
            Key(k);
            if (double.IsNaN(v) || double.IsInfinity(v)) sb.Append("null");
            else sb.Append(Math.Round(v, 3).ToString(CultureInfo.InvariantCulture));
            return this;
        }
        public override string ToString() { return sb.ToString(); }
    }

    /// <summary>单个配置的一次测量结果。引擎相关指标由 Unity 层填入。</summary>
    public sealed class RunResult
    {
        public StressConfig Cfg;
        public FrameStats Stats = new FrameStats();
        public double MeasuredSec, WarmupSec;
        // 内存（字节；-1=取不到）
        public double MemUnityAllocPeak = -1, MemUnityReservedPeak = -1, MemManagedPeak = -1, MemWasmHeapPeak = -1, MemJsHeapPeak = -1;
        public double MemUnityAllocStart = -1, MemUnityAllocEnd = -1;
        // 渲染计数（平均/最大；-1=取不到）
        public double DrawCallsAvg = -1, DrawCallsMax = -1, TrisAvg = -1, TrisMax = -1, BatchesAvg = -1, SetPassAvg = -1;
        public double GpuMsAvg = -1, CpuMainMsAvg = -1;
        public double VisibleSkinnedAvg = -1;   // 平均有多少个蒙皮单位在镜头内（验证“同屏”）
        public long ProjectilesFired, ProjectilesDropped; public int ProjPeak;
        public int DestructionEvents, Regenerations;
        public int UnitsActual, PiecesActual;
        public double BuildWorldMs;
        public bool Aborted; public string AbortReason = "";

        public void Write(JsonW j)
        {
            var c = Cfg; var s = Stats;
            j.Obj();
            j.P("id", c.Id).P("note", c.Note).P("verdict", Aborted ? "ABORTED" : Gate.Judge(c, s, MeasuredSec)).P("abortReason", AbortReason);
            j.Obj("config")
                .P("players", (long)c.Players).P("robots", (long)c.Robots).P("monsters", (long)c.Monsters)
                .P("vehiclesGround", (long)c.VehiclesGround).P("vehiclesHover", (long)c.VehiclesHover).P("turrets", (long)c.Turrets)
                .P("buildingPieces", (long)c.BuildingPieces).P("modelVariety", (long)c.ModelVariety)
                .P("camera", c.Camera.ToString()).P("presentation", c.Presentation.ToString()).P("anim", c.Anim.ToString())
                .P("mapSize", (double)c.MapSize).P("seed", (long)c.Seed).P("maxProjectiles", (long)c.MaxProjectiles)
                .P("destructionIntervalSec", (double)c.DestructionIntervalSec).End();
            j.Obj("frame")
                .P("frames", (long)s.Frames).P("measuredSec", MeasuredSec).P("warmupSec", WarmupSec)
                .P("avgFps", (double)s.AvgFps)
                .P("p50Ms", (double)s.Percentile(50)).P("p95Ms", (double)s.Percentile(95)).P("p99Ms", (double)s.Percentile(99))
                .P("maxMs", (double)s.MaxMs).P("driftP95", (double)s.DriftP95).P("driftJudged", MeasuredSec >= Gate.DriftMinSec)
                .P("gpuMsAvg", GpuMsAvg).P("cpuMainMsAvg", CpuMainMsAvg).End();
            j.Obj("destruction").P("events", (long)DestructionEvents).P("regenerations", (long)Regenerations)
                .P("maxSpikeMs", (double)s.MaxSpike);
            j.Arr("spikesMs"); foreach (var v in s.Spikes) j.P(null, (double)v); j.End(false);
            j.End();
            j.Obj("memoryBytes")
                .P("unityAllocPeak", MemUnityAllocPeak).P("unityReservedPeak", MemUnityReservedPeak).P("managedPeak", MemManagedPeak)
                .P("wasmHeapPeak", MemWasmHeapPeak).P("jsHeapPeak", MemJsHeapPeak)
                .P("unityAllocStart", MemUnityAllocStart).P("unityAllocEnd", MemUnityAllocEnd).End();
            j.Obj("render")
                .P("drawCallsAvg", DrawCallsAvg).P("drawCallsMax", DrawCallsMax).P("batchesAvg", BatchesAvg).P("setPassAvg", SetPassAvg)
                .P("trianglesAvg", TrisAvg).P("trianglesMax", TrisMax).P("visibleSkinnedAvg", VisibleSkinnedAvg).End();
            j.Obj("load")
                .P("unitsActual", (long)UnitsActual).P("piecesActual", (long)PiecesActual).P("buildWorldMs", BuildWorldMs)
                .P("projectilesFired", ProjectilesFired).P("projectilesDropped", ProjectilesDropped).P("projectilesPeak", (long)ProjPeak).End();
            j.End();
        }

        public const string CsvHeader = "id,verdict,frames,avgFps,p50Ms,p95Ms,p99Ms,maxMs,driftP95,maxSpikeMs,drawCallsAvg,trianglesAvg,unityAllocPeakMB,wasmHeapPeakMB,units,pieces,variety,camera,presentation,anim";
        public string CsvRow()
        {
            var ci = CultureInfo.InvariantCulture; var s = Stats; var c = Cfg;
            return string.Join(",", new[] {
                c.Id, Aborted ? "ABORTED" : Gate.Judge(c, s, MeasuredSec), s.Frames.ToString(ci), s.AvgFps.ToString("0.0", ci),
                s.Percentile(50).ToString("0.00", ci), s.Percentile(95).ToString("0.00", ci), s.Percentile(99).ToString("0.00", ci),
                s.MaxMs.ToString("0.0", ci), s.DriftP95.ToString("0.000", ci), s.MaxSpike.ToString("0.0", ci),
                DrawCallsAvg.ToString("0", ci), TrisAvg.ToString("0", ci),
                (MemUnityAllocPeak / 1048576.0).ToString("0.0", ci), (MemWasmHeapPeak / 1048576.0).ToString("0.0", ci),
                UnitsActual.ToString(ci), PiecesActual.ToString(ci), c.ModelVariety.ToString(ci),
                c.Camera.ToString(), c.Presentation.ToString(), c.Anim.ToString() });
        }
    }
}
