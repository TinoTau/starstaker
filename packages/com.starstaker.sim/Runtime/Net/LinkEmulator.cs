// 网络条件模拟（单方向）。模拟的是 WebSocket 所在的 TCP：数据不会丢，也不会乱序；
// 一个包丢失的后果是它和它后面的所有数据一起被卡住，直到重传到达（队头阻塞）。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim.Net
{
    public sealed class LinkEmulator
    {
        struct Item { public double Release; public byte[] Data; }
        readonly Queue<Item> q = new Queue<Item>();
        readonly Rng rng;
        public float DelayMs, JitterMs, Loss, RtoMs;
        /// <summary>true：模拟不可靠传输（WebRTC 数据通道、WebTransport 数据报）——丢了就丢了，不重传，也不卡住后面的数据。</summary>
        public bool Datagram;
        public int Dropped;
        double lastRelease;
        public int Stalls;

        public LinkEmulator(int seed) { rng = new Rng(seed); }

        public void Configure(NetTier t)
        {
            DelayMs = t.RttMs * 0.5f;
            JitterMs = DelayMs * 0.1f;               // 占位：抖动取单程延迟的 10%
            Loss = t.Loss;
            RtoMs = t.RttMs + 100f;                  // 占位：快速重传的恢复时间，约一个往返加三个后续包的间隔
        }

        public bool Enabled { get { return DelayMs > 0f || Loss > 0f; } }
        public int Pending { get { return q.Count; } }

        public void Enqueue(byte[] data, int len, double nowMs)
        {
            var copy = new byte[len];
            Buffer.BlockCopy(data, 0, copy, 0, len);
            double rel = nowMs + DelayMs + (JitterMs > 0f ? rng.Range(0f, JitterMs) : 0f);
            if (Loss > 0f && rng.Next01() < Loss)
            {
                if (Datagram) { Dropped++; return; }
                rel += RtoMs; Stalls++;
            }
            if (rel < lastRelease) rel = lastRelease; // 保序：不能早于前一条
            lastRelease = rel;
            q.Enqueue(new Item { Release = rel, Data = copy });
        }

        public bool TryDequeue(double nowMs, out byte[] data)
        {
            if (q.Count > 0 && q.Peek().Release <= nowMs) { data = q.Dequeue().Data; return true; }
            data = null; return false;
        }
    }
}
