// 本机试玩的房间（ARC-09：试玩、创作者亲自通关都是“在本机用正式的模拟代码跑这份蓝图”）。
// 它就是一个开在客户端进程里的 ArenaHost：客户端照常发消息、收快照，走的是联网对局的同一套代码，只是中间没有网络。
// 同时把创作者进场的时刻、每一条交进模拟的输入记下来——通关之后这就是通关录像（IWA-08、ARC-R71），交给 LevelBlueprint.VerifyClear 重放确认。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim.Net
{
    public sealed class LocalMatch : IOutbox, IPlayTap
    {
        public readonly LevelBlueprint Level;
        public readonly ArenaHost Host;
        readonly int session;
        readonly Queue<byte[]> toClient = new Queue<byte[]>();
        readonly double tickMs;
        double nextTickMs = double.NaN;

        // 录像
        int entity = -1, unit, joinTick = -1, clearedAt = -1;
        readonly List<InputCmd> inputs = new List<InputCmd>();
        readonly List<byte> counts = new List<byte>();
        bool joinedTwice;

        /// <summary>从第几个检查点开始（LevelBlueprint.Checkpoints 的下标）；-1 是起点。</summary>
        public readonly int From;

        /// <summary>
        /// 蓝图不合规矩会直接报错（PlayRules 里登记时检查）：先看 Validate。
        /// from：从第几个检查点开始试手感（STN-R135）——就当全队已经开到了那里，出现、复活都在那。这样走到终点不算通关（STN-R136.1），没有录像。
        /// </summary>
        public LocalMatch(LevelBlueprint level, int from = -1)
        {
            if (from < -1 || from >= level.Checkpoints.Length) throw new ArgumentOutOfRangeException("from", "the level has " + level.Checkpoints.Length + " checkpoints, there is no number " + from);
            Level = level; From = from;
            var rules = level.PlayRules();
            Host = new ArenaHost(rules, 0);
            Host.Sim.PlayTap = this; Host.Sim.InnerCheckpoint = from;
            tickMs = 1000.0 / rules.TickHz;
            session = Host.Connect(this);
        }

        // ---- 客户端这一头（NetSocket 的本机模式调这三个） ----
        void IOutbox.Send(byte[] data, int len) { var copy = new byte[len]; Array.Copy(data, copy, len); toClient.Enqueue(copy); }

        /// <summary>客户端发来一条消息。</summary>
        public void FromClient(byte[] data, int len, double nowMs) { Host.Receive(session, data, len, nowMs); }

        /// <summary>取一条发给客户端的消息；没有返回 0。</summary>
        public int ToClient(byte[] buf)
        {
            if (toClient.Count == 0) return 0;
            var m = toClient.Dequeue();
            if (m.Length > buf.Length) throw new ProtocolException("local match message does not fit the " + buf.Length + "-byte receive buffer");
            Array.Copy(m, buf, m.Length);
            return m.Length;
        }

        /// <summary>按真实时间往前走：到点了就走一个 tick（落后太多只追 5 个，免得卡一下之后一口气跑很久）。</summary>
        public void Pump(double nowMs)
        {
            if (double.IsNaN(nextTickMs)) nextTickMs = nowMs;
            if (nowMs - nextTickMs > 5 * tickMs) nextTickMs = nowMs - 5 * tickMs;
            while (nowMs >= nextTickMs) { Step(nextTickMs); nextTickMs += tickMs; }
        }

        /// <summary>走一个 tick（测试直接调它）。</summary>
        public void Step(double nowMs)
        {
            var sim = Host.Sim;
            bool rec = entity >= 0 && clearedAt < 0;
            int before = inputs.Count;
            if (rec) recordingTick = true;
            Host.Tick(nowMs);                     // 里面先把到了的消息交给模拟（输入在这时交进去），再走一步
            recordingTick = false;
            if (rec) { counts.Add((byte)Math.Min(255, inputs.Count - before + pending)); pending = 0; }
            if (clearedAt < 0 && sim.InnerClearedTick >= 0) clearedAt = sim.Tick;
        }

        bool recordingTick; int pending;

        void IPlayTap.Joined(int tick, int e, int u)
        {
            if (entity >= 0) { joinedTwice = true; return; }
            entity = e; unit = u; joinTick = tick;
        }

        void IPlayTap.Input(int tick, int e, InputCmd input)
        {
            if (e != entity || clearedAt >= 0) return;
            inputs.Add(input);
            if (!recordingTick) pending++;       // 在两个 tick 之间交进来的（消息一到就交的那种）：算在下一个 tick 头上
        }

        /// <summary>从起点走到了终点。</summary>
        public bool Cleared { get { return clearedAt >= 0 && From < 0; } }

        /// <summary>通关录像；还没通关、从检查点开始的返回 null。中途退出重进过的不算（录像只认一次进场）。</summary>
        public LevelProof Proof()
        {
            if (!Cleared || joinedTwice) return null;
            return new LevelProof { LevelHash = Level.Hash(), Unit = unit, TickHz = Host.Rules.TickHz, JoinTick = joinTick, Inputs = inputs.ToArray(), Counts = counts.ToArray() };
        }
    }
}
