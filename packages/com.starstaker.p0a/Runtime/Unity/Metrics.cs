// P0a 指标采集（T-P0a-06）：渲染计数、GPU/CPU 帧时间、内存峰值。
using System;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;
using StarStaker.P0a.Core;

namespace StarStaker.P0a
{
    public sealed class Metrics : IDisposable
    {
        ProfilerRecorder draw, tris, batches, setPass;
        double drawSum, trisSum, batchSum, setPassSum, drawMax, trisMax; long n;
        double gpuSum, cpuSum; long gpuN, cpuN;
        double visSum; long visN;
        readonly FrameTiming[] ft = new FrameTiming[1];
        double allocPeak, reservedPeak, managedPeak, wasmPeak, jsPeak, allocStart = -1;
        int memTick;

        public void Begin()
        {
            draw = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            allocStart = Profiler.GetTotalAllocatedMemoryLong();
            SampleMemory();
        }

        public void Sample()
        {
            if (draw.Valid)
            {
                double d = draw.LastValue, t = tris.Valid ? tris.LastValue : 0;
                drawSum += d; trisSum += t; n++;
                if (d > drawMax) drawMax = d; if (t > trisMax) trisMax = t;
                if (batches.Valid) batchSum += batches.LastValue;
                if (setPass.Valid) setPassSum += setPass.LastValue;
            }
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, ft) > 0)
            {
                // 个别平台偶尔返回天文数字，丢弃明显无效的样本。
                double g = ft[0].gpuFrameTime, c = ft[0].cpuFrameTime;
                if (g > 0 && g < 1000) { gpuSum += g; gpuN++; }
                if (c > 0 && c < 1000) { cpuSum += c; cpuN++; }
            }
            if (++memTick >= 30) { memTick = 0; SampleMemory(); }   // 约每半秒采一次内存
        }

        public void SampleVisible(int visibleSkinned) { visSum += visibleSkinned; visN++; }

        void SampleMemory()
        {
            allocPeak = Math.Max(allocPeak, Profiler.GetTotalAllocatedMemoryLong());
            reservedPeak = Math.Max(reservedPeak, Profiler.GetTotalReservedMemoryLong());
            managedPeak = Math.Max(managedPeak, GC.GetTotalMemory(false));
            if (WebBridge.IsWeb)
            {
                wasmPeak = Math.Max(wasmPeak, WebBridge.Number(WebBridge.WasmHeap));
                jsPeak = Math.Max(jsPeak, WebBridge.Number(WebBridge.JsHeap));
            }
        }

        public void Fill(RunResult r)
        {
            SampleMemory();
            if (n > 0)
            {
                r.DrawCallsAvg = drawSum / n; r.DrawCallsMax = drawMax; r.TrisAvg = trisSum / n; r.TrisMax = trisMax;
                r.BatchesAvg = batchSum > 0 ? batchSum / n : -1; r.SetPassAvg = setPassSum / n;
            }
            if (gpuN > 0) r.GpuMsAvg = gpuSum / gpuN;
            if (cpuN > 0) r.CpuMainMsAvg = cpuSum / cpuN;
            if (visN > 0) r.VisibleSkinnedAvg = visSum / visN;
            r.MemUnityAllocPeak = allocPeak; r.MemUnityReservedPeak = reservedPeak; r.MemManagedPeak = managedPeak;
            r.MemWasmHeapPeak = WebBridge.IsWeb ? wasmPeak : -1; r.MemJsHeapPeak = WebBridge.IsWeb && jsPeak > 0 ? jsPeak : -1;
            r.MemUnityAllocStart = allocStart; r.MemUnityAllocEnd = Profiler.GetTotalAllocatedMemoryLong();
        }

        public void Dispose()
        {
            if (draw.Valid) draw.Dispose(); if (tris.Valid) tris.Dispose();
            if (batches.Valid) batches.Dispose(); if (setPass.Valid) setPass.Dispose();
        }
    }
}
