// 客户端联网核心（不依赖 Unity）：自己角色的预测与校正、其他单位的插值、命中与闪避的一致性统计。
// Unity 客户端和无头测试客户端用的是同一份代码，所以测试程序量出来的就是玩家会遇到的行为。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim.Net
{
    public sealed class NetMetrics
    {
        public int Inputs, Snapshots;
        public int Corrections, LargeCorrections;       // 预测与服务器不一致的次数（>5 厘米 / >50 厘米）
        public double CorrectionSum, CorrectionMax;
        public readonly List<float> RttMs = new List<float>(4096);      // 输入发出到服务器确认的时间
        public readonly List<float> SnapGapMs = new List<float>(4096);  // 相邻两个快照到达的间隔
        public int RenderSamples, RenderStarved;        // 画面采样次数 / 其中没有新数据可插值（别人会定住）的次数
        public double StarvedMsSum;
        public int ShotDodged, ShotBlocked, ShotGone;  // 我瞄中的出手里：被对方闪避 / 被掩体挡住 / 目标先死了（都会明确告诉玩家，不算争议）
        public int Shots, ShotAgree, ShotClientOnly, ShotServerOnly; // 自己的出手：两边都判中 / 只有客户端看着中 / 只有服务器判中
        public int IncomingAgree, IncomingDisagree, IncomingUnseen, IncomingPhantom; // 飞向自己的弹道：闪避判定一致 / 不一致 / 服务器判了但画面上没碰到 / 画面上碰到但服务器没判
        public int Deaths, Kills;

        public static float Pct(List<float> v, double p)
        {
            if (v.Count == 0) return 0;
            var a = v.ToArray(); Array.Sort(a);
            return a[Math.Min(a.Length - 1, (int)(a.Length * p))];
        }
    }

    public struct RemoteEntity
    {
        public bool Present, Alive, Golden, Safe, Dodging, Hidden;
        public int Faction, Unit, Kills, Deaths, RoundKills;
        public Vec2 Pos; public float Y; public float Facing; public float Shield01;
        public bool Beam; public int BeamTarget;
        public bool Staggered; public bool Windup; // 正在发射激光；BeamTarget 为 -1 表示没照到人
    }

    public struct RemoteProjectile { public int Id, Weapon, Owner; public Vec2 Pos; public float Y; public float Angle; }

    public struct ClientEvent { public MatchEventType Type; public int A, B, D, P; public uint C; public float V; public double TimeMs; }

    public sealed class ClientCore
    {
        // ---- 配置 ----
        public int InterpDelayMs = 66;    // 占位：其他单位的显示延后量（两个快照的间隔）
        public float CorrectionEps = 0.05f;
        /// <summary>敌方弹道按“我的输入生效的那一刻”显示，而不是延后显示。这样看到子弹快到了再闪，和服务器的判定一致。</summary>
        public bool ProjectileLead = true;
        /// <summary>不可靠通道已就绪：每个输入包带上最近的若干条输入，丢了的包由后面的包补上。由使用者在通道打开后置位。</summary>
        public bool Unreliable;
        public int Redundancy = 8;

        // ---- 会话状态 ----
        public bool Welcomed, Full;
        public int Entity = -1, Faction = -1;
        public int RemovedReason;        // 非 0：刚被移出（ARE-21）
        public MatchRuleSet Rules;
        public Terrain Terrain;
        public int TerrainIndex, TerrainVersionSeen;
        public int ServerTick, RoundIndex, RoundTicksLeft, TerrainTicksLeft;
        public ArenaShape Shape = ArenaShape.Flat; // 场地形状（来自服务器）
        public bool Alive; public float Shield; public int RespawnTicks;
        public double OwnSweepUntilMs;        // 自己的激光横扫画到什么时候
        public float Focus01;                 // 激光聚焦进度（来自服务器）
        public double OwnBeamUntilMs; public int OwnBeamTarget = -1; public float OwnBeamPitch; // 自己这次激光出手的显示
        public MotorState Predicted;
        public MotorResult LastResult;
        public readonly NetMetrics M = new NetMetrics();
        public readonly List<ClientEvent> Events = new List<ClientEvent>(); // 由使用者读取后清空
        public const int MaxEntities = 16;

        // ---- 预测历史 ----
        const int Hist = 256;
        readonly InputCmd[] hCmd = new InputCmd[Hist];
        readonly MotorState[] hState = new MotorState[Hist];
        readonly uint[] hSeq = new uint[Hist];
        readonly bool[] hLive = new bool[Hist];
        readonly float[] hView = new float[Hist];
        uint nextSeq = 1;
        uint lastAck;
        float rttAvg;
        int epoch;

        // ---- 插值缓冲 ----
        const int Buf = 64;
        struct Sample { public int Tick; public RemoteEntity E; }
        readonly Sample[][] samples = new Sample[MaxEntities][];
        readonly int[] sampleHead = new int[MaxEntities];
        readonly int[] lastSeenTick = new int[MaxEntities];
        double tickOffsetMs = double.MaxValue; // nowMs - tick*dt 的滑动最小值：估计“这个 tick 最快多久能到”
        double lastSnapAt = -1;
        float dtMs = 1000f / 30f;

        // ---- 弹道 ----
        struct ProjTrack { public int Id, FirstTick, LastTick, Weapon, Owner, Lock; public Vec2 FirstPos, LastPos; public float Y; public float Angle; public bool Touched; }
        readonly List<ProjTrack> projs = new List<ProjTrack>(64);
        readonly Dictionary<int, HitVerdict> visualVerdict = new Dictionary<int, HitVerdict>();
        readonly Dictionary<int, double> visualAt = new Dictionary<int, double>();
        readonly Dictionary<int, double> serverIncoming = new Dictionary<int, double>(); // 服务器已判、画面尚未碰到的弹道

        // ---- 自己出手的预测 ----
        struct Ghost { public float Arc; public bool Area; public float Y, VelY; public int Lock; public uint Seq; public Vec2 Pos, Vel; public double DieAt; public int Hit; public bool Done; public double FiredAt; public bool ServerHit; public int ServerTarget; public bool Melee; }
        readonly List<Ghost> ghosts = new List<Ghost>(32);
        const double ShotTimeoutMs = 2500;

        readonly byte[] sendBuf = new byte[64];

        public ClientCore()
        {
            for (int i = 0; i < MaxEntities; i++) { samples[i] = new Sample[Buf]; lastSeenTick[i] = -1; }
        }

        // ------------------------------------------------------------------ 发送
        public int WriteHello(byte[] dst, int side, int unit, int tier, string name) { return WriteHello(dst, side, unit, tier, name, 0); }

        public int WriteHello(byte[] dst, int side, int unit, int tier, string name, int flight)
        {
            var w = new W(dst);
            w.U8(Proto.CHello); w.U8(Proto.Version); w.U8(side); w.U8(unit); w.U8(tier); w.Str(name); w.U8(flight);
            return w.N;
        }

        public int WriteJoin(byte[] dst, int side, int unit) { return WriteJoin(dst, side, unit, 0); }

        /// <summary>flight：测试用的飞行等级 0..3（没有装备系统之前的开关）。</summary>
        public int WriteJoin(byte[] dst, int side, int unit, int flight)
        {
            var w = new W(dst); w.U8(Proto.CJoin); w.U8(side); w.U8(unit); w.U8(flight);
            RemovedReason = 0;
            return w.N;
        }

        /// <summary>
        /// 每个客户端 tick（30Hz）调用一次：记录输入、立即在本地执行（预测），并写出要发给服务器的消息。
        /// 返回消息长度；不在场或已死亡时返回 0。
        /// </summary>
        public int Tick(double nowMs, Vec2 move, float aimRad, byte buttons, byte[] dst) { return Tick(nowMs, move, aimRad, buttons, dst, 0f, 0f, true); }

        /// <summary>moveY：升降（-1..1）。autoPitch 为真时俯仰由服务器朝瞄中的目标取（MOBA 视角）；否则用 pitchRad（第一、第三人称）。</summary>
        public int Tick(double nowMs, Vec2 move, float aimRad, byte buttons, byte[] dst, float moveY, float pitchRad, bool autoPitch)
        {
            LastResult = default(MotorResult);
            if (!Welcomed || Entity < 0 || Terrain == null) return 0;
            // 近战突进距离：按我此刻画面上的目标算出，写进输入里；服务器执行同一个数，所以不会被纠正
            float lunge = 0f, lungePitch = 0f;
            if (Alive && (buttons & (InputCmd.Light | InputCmd.Heavy)) != 0)
            {
                var lw = Rules.Weapons[Rules.Units[Unit].Weapon];
                if (lw.LungeMax > 0f && Predicted.LungeCd <= 1 && Predicted.SafeLeft <= 1)
                {
                    var ldir = new Vec2((float)Math.Cos(aimRad), (float)Math.Sin(aimRad));
                    int lt = MeleeTargetOnScreen(Predicted.Pos, Predicted.Y, ldir, lw.Range + lw.LungeMax, nowMs);
                    Vec2 tp;
                    lastEntRt = RenderTick(nowMs);
                    // 前方有目标：冲到刚好够得着的位置，不冲过头；没有目标：照常往前冲
                    lunge = lw.LungeMax;
                    if (lt >= 0) buttons |= InputCmd.LungeTarget;
                    if (lt >= 0 && ScreenPos(lt, out tp))
                    {
                        // 空中突进：连同高度差一起冲向目标（ARN-28）。距离按自己所在处的坐标系算（壳体里两人的“上”方向不同）
                        float lv = 0f; RemoteEntity le; bool lst; Vec2 lrel = Shape.Delta(Predicted.Pos, tp); float lrelY = 0f;
                        bool gotLe = GetRemote(lt, lastEntRt, out le, out lst);
                        if (gotLe) Shape.Local(Predicted.Pos, Predicted.Y, le.Pos, le.Y, out lrel, out lrelY);
                        float lh = lrel.Len - lw.Range * 0.6f;
                        if (lh < 0f) lh = 0f;
                        bool airborne = Predicted.Y > Terrain.Ground(Predicted.Pos.X, Predicted.Pos.Z, Rules.Units[Unit].Radius, Predicted.Y) + 0.01f;
                        if (airborne && gotLe) lv = lrelY;
                        lunge = (float)Math.Sqrt(lh * lh + lv * lv);
                        lungePitch = lunge > 1e-3f ? (float)Math.Atan2(lv, lh) : 0f;
                        if (lunge < 0.05f) lunge = 0f; else if (lunge > lw.LungeMax) lunge = lw.LungeMax;
                    }
                }
            }
            var cmd = InputCmd.From(move, aimRad, buttons, lunge).WithVertical(moveY, pitchRad, autoPitch).WithLungePitch(lungePitch);
            uint seq = nextSeq++;
            if (Alive)
            {
                var def = Rules.Units[Unit];
                preFirePos = Predicted.Pos; preFireY = Predicted.Y;
                PlayerMotor.ApplyPending(ref Predicted, seq);
                LastResult = PlayerMotor.Step(ref Predicted, cmd, Terrain, Rules, def, Faction);
                if (LastResult.FiredLight || LastResult.FiredHeavy) PredictShot(seq, nowMs, def, cmd);
            }
            int h = (int)(seq % Hist);
            hCmd[h] = cmd; hState[h] = Predicted; hSeq[h] = seq; hLive[h] = Alive; hView[h] = (float)RenderTick(nowMs);
            M.Inputs++;

            var w = new W(dst);
            int count = Unreliable ? (int)Math.Min((uint)Math.Max(1, Math.Min(Redundancy, 16)), seq) : 1;
            w.U8(Proto.CInput); w.U8(epoch); w.U32((uint)nowMs); w.U32(seq); w.U8(count);
            for (uint q = seq - (uint)(count - 1); q <= seq; q++)
            {
                int i = (int)(q % Hist);
                w.F32(hView[i]);
                w.U8((byte)hCmd[i].MoveX); w.U8((byte)hCmd[i].MoveZ); w.U16(hCmd[i].Aim); w.U8(hCmd[i].Buttons); w.U8(hCmd[i].Lunge); w.U8((byte)hCmd[i].MoveY); w.U8((byte)hCmd[i].Pitch); w.U8((byte)hCmd[i].LungePitch);
            }
            StepGhosts(nowMs);
            return w.N;
        }

        public int Unit;
        Vec2 preFirePos; float preFireY;

        // ------------------------------------------------------------------ 接收
        public void OnMessage(byte[] data, int len, double nowMs)
        {
            if (len < 1) return;
            var r = new R(data, 0, len);
            switch (r.U8())
            {
                case Proto.SWelcome: ReadWelcome(ref r); break;
                case Proto.STerrain:
                {
                    TerrainIndex = r.U8();
                    int n = r.U16();
                    if (Terrain == null || Terrain.N != n) Terrain = new Terrain(n);
                    Terrain.Shape = Shape;
                    if (Shape.Shell) Terrain.CoverHeight = Terrain.RoofTop; // 壳体里的掩体比人高（ARN-30）
                    if (Shape.Sphere) Terrain.LoadSphere(TerrainIndex == 255 ? "open" : "sphere", Rules.Zones); // 球壳的掩体两边用同一段代码生成，不靠传输
                    else Terrain.LoadBits(data, r.N);
                    TerrainVersionSeen++;
                    break;
                }
                case Proto.SSnapshot: if (Welcomed) ReadSnapshot(ref r, nowMs); break; // 不可靠通道上的快照可能比握手先到：握手之前的丢弃
                case Proto.SRemoved: RemovedReason = r.U8(); Entity = -1; Faction = -1; break;
                case Proto.SFull: Full = true; break;
                case Proto.SEvents: if (Welcomed) { r.U32(); ReadEvents(ref r, nowMs); } break;
            }
        }

        void ReadWelcome(ref R r)
        {
            r.U8();
            epoch = r.U8();
            int ent = r.U16(); int fac = r.U8();
            int hz = r.U8(); float size = r.F32(); bool oct = r.U8() != 0;
            float shellCirc = r.F32(), shellWidth = r.F32(), ceiling = r.F32(), sphereRadius = r.F32(); bool sphereOuter = r.U8() != 0;
            bool elastic = r.U8() != 0; float pad = r.F32(); float capMs = r.F32(); float eang = r.F32();
            ServerTick = (int)r.U32();
            string name = r.Str();
            // 数值表（武器、单位）客户端与服务器来自同一份代码；场地参数以服务器为准
            Rules = MatchRuleSet.PublicArena();
            Rules.Name = name; Rules.TickHz = hz; Rules.ArenaSize = size; Rules.Octagon = oct;
            Rules.ShellCirc = shellCirc; Rules.ShellWidth = shellWidth; Rules.Ceiling = ceiling; Rules.SphereRadius = sphereRadius; Rules.SphereOuter = sphereOuter;
            Shape = Rules.MakeShape(); Terrain = null;
            Rules.ElasticHit = elastic; Rules.ElasticPad = pad; Rules.LagCompMaxMs = capMs; Rules.ElasticAngle = eang;
            Rules.Zones.Clear();
            int zn = r.U8();
            for (int i = 0; i < zn; i++)
            {
                var z = new ZoneVolume();
                z.Min = new Vec2(r.F32(), r.F32()); z.Max = new Vec2(r.F32(), r.F32()); z.Flags = (ZoneFlags)r.U8(); z.Owner = r.U8();
                z.Center = new Vec2(r.F32(), r.F32()); z.Radius = r.F32();
                Rules.Zones.Add(z);
            }
            dtMs = 1000f / hz;
            Entity = ent == Proto.NoEntity ? -1 : ent;
            Faction = fac == 255 ? -1 : fac;
            Welcomed = true;
            Alive = false; // 第一个快照到来之前不做预测
            lastAck = 0; nextSeq = 1;
            tickOffsetMs = double.MaxValue;
        }

        void ReadSnapshot(ref R r, double nowMs)
        {
            int tick = (int)r.U32();
            if (M.Snapshots > 0 && tick <= ServerTick) return; // 不可靠传输下可能乱序：旧快照丢弃
            uint ack = r.U32(); uint ackTime = r.U32();
            bool own = r.U8() != 0;
            M.Snapshots++;
            if (lastSnapAt >= 0) M.SnapGapMs.Add((float)(nowMs - lastSnapAt));
            lastSnapAt = nowMs;
            ServerTick = tick;
            // 服务器时间估计：取最小偏移，并缓慢回升以适应时钟漂移
            double off = nowMs - tick * (double)dtMs;
            if (off < tickOffsetMs) tickOffsetMs = off; else tickOffsetMs += 0.02;

            if (own)
            {
                var sv = new MotorState();
                sv.Pos = new Vec2(r.F32(), r.F32()); sv.Vel = new Vec2(r.F32(), r.F32()); sv.Facing = r.F32();
                sv.DodgeCd = r.U16(); sv.InvulnLeft = r.U8(); sv.DashLeft = r.U8(); sv.AttackCd = r.U8(); sv.SafeLeft = r.U16();
                sv.DashDir = new Vec2(r.F32(), r.F32()); sv.Heat = (byte)r.U8();
                sv.StallLeft = r.U8(); sv.LungeCd = r.U16(); sv.DashSpeed = r.F32(); sv.Ammo = (byte)r.U8();
                sv.Y = r.F32(); sv.VelY = r.F32(); sv.PeakY = r.F32(); sv.Flight = (byte)r.U8(); sv.HangLeft = r.U8(); { int fl = r.U8(); sv.DashFloat = (fl & 1) != 0; sv.Hover = (fl & 2) != 0; sv.FlipInvert = (fl & 4) != 0; } sv.DashVelY = r.F32();
                sv.StaggerLeft = r.U8(); sv.PendStagger = r.U8(); sv.PendStaggerSeq = r.U32(); sv.ChargeTicks = r.U8(); { int mo = r.U8(); sv.Momentum = (byte)(mo & 3); sv.LastAct = (byte)(mo >> 2); } sv.ChainLeft = r.U8();
                sv.WindLeft = r.U8(); { int wf = r.U8(); sv.WindHeavy = (wf & 1) != 0; sv.WindLungeTarget = (wf & 2) != 0; sv.Bursting = (wf & 4) != 0; } sv.WindLunge = (byte)r.U8(); sv.WindLungePitch = r.F32(); sv.BurstLeft = r.U8(); sv.GlideLeft = r.U8(); Focus01 = r.U8() / 255f;
                Shield = r.F32();
                bool alive = r.U8() != 0;
                RespawnTicks = r.U16();
                if (Entity >= 0) Reconcile(sv, ack, ackTime, alive, nowMs);
            }
            RoundIndex = r.U16(); RoundTicksLeft = r.U16();
            uint tt = r.U32(); TerrainTicksLeft = tt == 0xFFFFFFFFu ? -1 : (int)tt;
            TerrainIndex = r.U8();

            float qp = Rules.ArenaSize / 65535f;
            int n = r.U8();
            for (int k = 0; k < n; k++)
            {
                int id = r.U8(), flags = r.U8(), fu = r.U8();
                var e = new RemoteEntity
                {
                    Present = true, Alive = (flags & Proto.FAlive) != 0, Golden = (flags & Proto.FGolden) != 0, Safe = (flags & Proto.FSafe) != 0,
                    Dodging = (flags & Proto.FDodge) != 0, Hidden = (flags & Proto.FHidden) != 0, Staggered = (flags & Proto.FStagger) != 0, Windup = (flags & Proto.FWindup) != 0, Faction = fu & 15, Unit = fu >> 4,
                };
                e.Pos = new Vec2(r.U16() * qp, r.U16() * qp);
                e.Y = r.U16() * 0.01f;
                e.Facing = r.U8() * (6.28318548f / 256f);
                e.Shield01 = r.U8() / 255f;
                if ((flags & Proto.FBeam) != 0) { int bt = r.U8(); e.Beam = true; e.BeamTarget = bt == 255 ? -1 : bt == 254 ? -2 : bt; }
                e.Kills = r.U8(); e.Deaths = r.U8(); e.RoundKills = r.U8();
                if (id >= MaxEntities) continue;
                int h = sampleHead[id] = (sampleHead[id] + 1) % Buf;
                samples[id][h] = new Sample { Tick = tick, E = e };
                lastSeenTick[id] = tick;
                if (id == Entity) Unit = e.Unit;
            }

            int pn = r.U8();
            for (int k = 0; k < pn; k++)
            {
                int id = r.U16();
                var pos = new Vec2(r.U16() * qp, r.U16() * qp);
                float projY = r.U16() * 0.01f;
                float ang = r.U16() * (6.28318548f / 65536f);
                int weapon = r.U8(), owner = r.U8(), lockOn = r.U8();
                if (lockOn == 255) lockOn = -1;
                int at = -1;
                for (int i = 0; i < projs.Count; i++) if (projs[i].Id == id) { at = i; break; }
                if (at < 0) projs.Add(new ProjTrack { Id = id, FirstTick = tick, LastTick = tick, FirstPos = pos, LastPos = pos, Y = projY, Angle = ang, Weapon = weapon, Owner = owner, Lock = lockOn });
                else { var t = projs[at]; t.LastTick = tick; t.LastPos = pos; t.Y = projY; t.Angle = ang; projs[at] = t; }
            }

            ReadEvents(ref r, nowMs);
        }

        void ReadEvents(ref R r, double nowMs)
        {
            int en = r.U8();
            for (int k = 0; k < en; k++)
            {
                var e = new ClientEvent { TimeMs = nowMs };
                e.Type = (MatchEventType)r.U8(); e.A = r.U8(); e.B = r.U8(); e.C = r.U32(); e.D = r.U8(); e.P = r.U16(); e.V = r.U16() / 10f;
                Events.Add(e);
                if (e.Type == MatchEventType.Hit) OnHitEvent(e, nowMs);
                else if (e.Type == MatchEventType.Kill) { if (e.A == Entity) M.Kills++; if (e.B == Entity) M.Deaths++; }
            }
        }

        // ------------------------------------------------------------------ 预测校正
        void Reconcile(MotorState sv, uint ack, uint ackTime, bool alive, double nowMs)
        {
            bool wasAlive = Alive;
            Alive = alive;
            if (ack != 0 && ack != lastAck)
            {
                float rtt = (float)(nowMs - ackTime);
                M.RttMs.Add(rtt);
                rttAvg = rttAvg <= 0f ? rtt : rttAvg + (rtt - rttAvg) * 0.1f;
                lastAck = ack;
            }
            if (!alive || ack == 0 || nextSeq - ack > Hist - 2)
            {
                // 死亡、刚入场：直接采用服务器状态
                Predicted = sv;
                return;
            }
            int h = (int)(ack % Hist);
            // 只有“当时活着并且本地执行过”的那条历史才能拿来和服务器比对
            if (wasAlive && hSeq[h] == ack && hLive[h])
            {
                float errY = hState[h].Y - sv.Y;
                float err = (float)Math.Sqrt(Shape.Delta(hState[h].Pos, sv.Pos).LenSq + errY * errY);
                bool timers = hState[h].DodgeCd != sv.DodgeCd || hState[h].AttackCd != sv.AttackCd || hState[h].SafeLeft != sv.SafeLeft || hState[h].Heat != sv.Heat
                           || hState[h].StallLeft != sv.StallLeft || hState[h].LungeCd != sv.LungeCd || hState[h].DashLeft != sv.DashLeft || hState[h].Ammo != sv.Ammo
                           || hState[h].HangLeft != sv.HangLeft || hState[h].Flight != sv.Flight || hState[h].Hover != sv.Hover
                           || hState[h].StaggerLeft != sv.StaggerLeft || hState[h].PendStagger != sv.PendStagger || hState[h].ChargeTicks != sv.ChargeTicks
                           || hState[h].Momentum != sv.Momentum || hState[h].LastAct != sv.LastAct || hState[h].ChainLeft != sv.ChainLeft
                           || hState[h].WindLeft != sv.WindLeft || hState[h].BurstLeft != sv.BurstLeft || hState[h].Bursting != sv.Bursting || hState[h].GlideLeft != sv.GlideLeft;
                if (err <= CorrectionEps && !timers) return; // 预测正确，什么都不用做
                if (err > CorrectionEps)
                {
                    M.Corrections++; M.CorrectionSum += err;
                    if (err > M.CorrectionMax) M.CorrectionMax = err;
                    if (err > 0.5f) M.LargeCorrections++;
                }
            }
            // 回到服务器状态，把尚未确认的输入重放一遍
            var s = sv;
            var def = Rules.Units[Unit];
            for (uint q = ack + 1; q < nextSeq; q++)
            {
                int i = (int)(q % Hist);
                if (hSeq[i] != q) continue;
                PlayerMotor.ApplyPending(ref s, q);
                PlayerMotor.Step(ref s, hCmd[i], Terrain, Rules, def, Faction);
                hState[i] = s; hLive[i] = true;
            }
            Predicted = s;
        }

        // ------------------------------------------------------------------ 插值
        /// <summary>画面此刻应当显示的服务器 tick（带小数）。</summary>
        public double RenderTick(double nowMs)
        {
            if (tickOffsetMs == double.MaxValue) return ServerTick;
            return (nowMs - tickOffsetMs - InterpDelayMs) / dtMs;
        }

        /// <summary>弹道显示用的 tick：开启 ProjectileLead 时是“我现在发出的输入在服务器上生效的那个 tick”。</summary>
        public double ProjectileTick(double nowMs)
        {
            if (!ProjectileLead || tickOffsetMs == double.MaxValue) return RenderTick(nowMs);
            return (nowMs - tickOffsetMs + rttAvg) / dtMs;
        }

        /// <summary>某个单位在画面此刻的状态。返回 false 表示它不在场。</summary>
        public bool GetRemote(int id, double nowMs, out RemoteEntity e) { bool st; return GetRemote(id, RenderTick(nowMs), out e, out st); }

        bool GetRemote(int id, double rt, out RemoteEntity e, out bool starved)
        {
            e = default(RemoteEntity); starved = false;
            if ((uint)id >= MaxEntities || lastSeenTick[id] < 0 || lastSeenTick[id] < ServerTick - 2) return false;
            var buf = samples[id];
            int h = sampleHead[id];
            // 从最新往回找：第一个不晚于 rt 的样本 a，以及它后面的 b
            Sample b = buf[h], a = b;
            if (b.Tick <= rt) { e = b.E; starved = rt - b.Tick > 1.0; return e.Present; } // 没有更新的数据：停在最后一个样本
            for (int k = 1; k < Buf; k++)
            {
                a = buf[(h - k + Buf) % Buf];
                if (!a.E.Present || a.Tick > b.Tick) { e = b.E; return e.Present; }
                if (a.Tick <= rt) break;
                b = a;
            }
            e = b.E;
            if (a.Tick == b.Tick || !a.E.Alive || !b.E.Alive || a.E.Hidden || b.E.Hidden) return e.Present;
            float t = (float)((rt - a.Tick) / (b.Tick - a.Tick));
            if (Shape.Shell)
                {
                    // 壳体：在真实空间里插值（地面坐标在接缝处不连续）
                    V3 wa = Shape.World(a.E.Pos, a.E.Y), wb = Shape.World(b.E.Pos, b.E.Y);
                    if ((wb - wa).Len < 10f) { V3 wm = wa + (wb - wa) * t; Vec2 ip; float iy; Shape.ToChart(wm.X, wm.Y, wm.Z, out ip, out iy); e.Pos = ip; e.Y = iy; }
                }
                else if (Vec2.DistSq(a.E.Pos, b.E.Pos) < 100f) { e.Pos = a.E.Pos + (b.E.Pos - a.E.Pos) * t; e.Y = a.E.Y + (b.E.Y - a.E.Y) * t; } // 瞬移（复活、换地形）不插值
            float df = b.E.Facing - a.E.Facing;
            if (df > 3.14159274f) df -= 6.28318548f; else if (df < -3.14159274f) df += 6.28318548f;
            e.Facing = a.E.Facing + df * t;
            return e.Present;
        }

        /// <summary>每次画面采样调用一次，统计“别人定住”的比例。Unity 客户端每帧调用，无头客户端每 tick 调用。</summary>
        public void SampleRender(double nowMs, double frameMs)
        {
            if (!Welcomed || M.Snapshots < 10) return;
            double rt = RenderTick(nowMs);
            M.RenderSamples++;
            if (rt - ServerTick > 1.0) { M.RenderStarved++; M.StarvedMsSum += frameMs; }
            VisualImpacts(nowMs, rt, ProjectileTick(nowMs));
        }

        public int GetProjectiles(double nowMs, List<RemoteProjectile> dst)
        {
            dst.Clear();
            double rt = ProjectileTick(nowMs);
            lastEntRt = RenderTick(nowMs);
            double newest = (nowMs - tickOffsetMs) / dtMs;
            for (int i = 0; i < projs.Count; i++)
            {
                var p = projs[i];
                // 服务器已经不再报告它（命中或消失）就不再画
                if (rt < p.FirstTick || (ProjectileLead ? newest > p.LastTick + 2.5 : rt > p.LastTick + 1)) continue;
                var pp = ProjPos(p, rt);
                float ang = p.Angle;
                if (p.Lock >= 0) { Vec2 tp; if (ScreenPos(p.Lock, out tp) && Vec2.DistSq(tp, pp) > 0.01f) ang = (float)Math.Atan2(tp.Z - pp.Z, tp.X - pp.X); }
                dst.Add(new RemoteProjectile { Id = p.Id, Weapon = p.Weapon, Owner = p.Owner, Angle = ang, Pos = pp, Y = p.Y });
            }
            return dst.Count;
        }

        /// <summary>画面上某个单位的位置：自己用预测位置，别人用插值位置。</summary>
        bool ScreenPos(int id, out Vec2 pos)
        {
            if (id == Entity) { pos = Predicted.Pos; return Alive; }
            RemoteEntity e; bool st;
            if (GetRemote(id, lastEntRt, out e, out st) && e.Alive && !e.Hidden) { pos = e.Pos; return true; }
            pos = new Vec2(0, 0); return false;
        }
        double lastEntRt;

        Vec2 ProjPos(ProjTrack p, double rt)
        {
            if (p.Lock >= 0)
            {
                // 锁定弹道：从服务器最近一次报告的位置出发，朝目标在画面上的位置追过去，不越过目标
                Vec2 tp;
                if (!ScreenPos(p.Lock, out tp)) return p.LastPos;
                Vec2 to = tp - p.LastPos; float dist = to.Len;
                float adv = Rules.Weapons[p.Weapon].ProjectileSpeed * (float)Math.Max(0.0, (rt - p.LastTick) * dtMs / 1000.0);
                return adv >= dist || dist < 1e-4f ? tp : p.LastPos + to * (adv / dist);
            }
            float speed = Rules.Weapons[p.Weapon].ProjectileSpeed;
            float d = speed * (float)((rt - p.FirstTick) * dtMs / 1000.0);
            return p.FirstPos + new Vec2((float)Math.Cos(p.Angle), (float)Math.Sin(p.Angle)) * d;
        }

        // ------------------------------------------------------------------ 闪避判定一致性（飞向自己的弹道）
        void VisualImpacts(double nowMs, double entRt, double rt)
        {
            lastEntRt = entRt;
            for (int i = projs.Count - 1; i >= 0; i--)
            {
                var p = projs[i];
                if (entRt > p.LastTick + 45) { projs.RemoveAt(i); continue; }
                if (Entity < 0 || !Alive || p.Touched || p.Owner == Entity) continue;
                if (rt < p.FirstTick) continue;
                RemoteEntity owner;
                bool st;
                if (!GetRemote(p.Owner, entRt, out owner, out st) || owner.Faction == Faction) continue;
                float rr = Rules.Units[Unit].Radius + 0.15f;
                // 弹道每帧飞出一两米，必须按“上一帧位置到这一帧位置”的线段判定，否则会穿过去
                // 提前显示时，弹道会飞过服务器最后一次报告的位置，按其射程上限截断
                double maxTick = p.FirstTick + Rules.Weapons[p.Weapon].Range / Rules.Weapons[p.Weapon].ProjectileSpeed * 1000.0 / dtMs;
                double r0 = Math.Max(p.FirstTick, Math.Min(lastImpactRt, rt)), r1 = Math.Min(rt, ProjectileLead ? maxTick : p.LastTick + 1);
                if (r1 < r0) continue;
                if (p.Lock >= 0)
                {
                    if (p.Lock != Entity) continue;
                    if (Vec2.DistSq(ProjPos(p, rt), Predicted.Pos) > rr * rr) continue;
                    goto touched;
                }
                Vec2 pa = ProjPos(p, r0), pb = ProjPos(p, r1), pab = pb - pa;
                float l2 = pab.LenSq;
                float tt = l2 > 1e-8f ? Vec2.Dot(Predicted.Pos - pa, pab) / l2 : 0f;
                if (tt < 0f) tt = 0f; else if (tt > 1f) tt = 1f;
                if (Vec2.DistSq(pa + pab * tt, Predicted.Pos) > rr * rr) continue;
                touched:
                p.Touched = true; projs[i] = p;
                var v = Predicted.InvulnLeft > 0 ? HitVerdict.Dodged : (Predicted.SafeLeft > 0 ? HitVerdict.SafeZone : HitVerdict.Hit);
                double at;
                if (serverIncoming.TryGetValue(p.Id, out at))
                {
                    // 服务器已经判过：现在比较
                    CompareIncoming(p.Id, v);
                    serverIncoming.Remove(p.Id);
                }
                else { visualVerdict[p.Id] = v; visualAt[p.Id] = nowMs; }
            }
            lastImpactRt = rt;
            // 超时清理
            if (visualAt.Count > 0 || serverIncoming.Count > 0) Expire(nowMs);
        }

        double lastImpactRt = double.MaxValue;
        readonly Dictionary<int, HitVerdict> serverVerdict = new Dictionary<int, HitVerdict>();
        readonly List<int> tmpKeys = new List<int>();

        void CompareIncoming(int projId, HitVerdict visual)
        {
            HitVerdict sv;
            if (!serverVerdict.TryGetValue(projId, out sv)) return;
            serverVerdict.Remove(projId);
            if (sv == visual) M.IncomingAgree++; else M.IncomingDisagree++;
        }

        void Expire(double nowMs)
        {
            tmpKeys.Clear();
            foreach (var kv in visualAt) if (nowMs - kv.Value > 1500) tmpKeys.Add(kv.Key);
            for (int i = 0; i < tmpKeys.Count; i++) { visualAt.Remove(tmpKeys[i]); visualVerdict.Remove(tmpKeys[i]); M.IncomingPhantom++; }
            tmpKeys.Clear();
            foreach (var kv in serverIncoming) if (nowMs - kv.Value > 1500) tmpKeys.Add(kv.Key);
            for (int i = 0; i < tmpKeys.Count; i++) { serverIncoming.Remove(tmpKeys[i]); serverVerdict.Remove(tmpKeys[i]); M.IncomingUnseen++; }
        }

        void OnHitEvent(ClientEvent e, double nowMs)
        {
            if (e.B == Entity && e.P != 0 && e.D <= (int)HitVerdict.SafeZone)
            {
                // 别人的弹道打到我：记下服务器的判定，等画面上碰到时比较
                serverVerdict[e.P] = (HitVerdict)e.D;
                HitVerdict v;
                if (visualVerdict.TryGetValue(e.P, out v))
                {
                    visualVerdict.Remove(e.P); visualAt.Remove(e.P);
                    CompareIncoming(e.P, v);
                }
                else serverIncoming[e.P] = nowMs;
            }
            if (e.A == Entity)
            {
                // 我的出手被服务器判中
                for (int i = 0; i < ghosts.Count; i++)
                {
                    if (ghosts[i].Seq != e.C) continue;
                    var g = ghosts[i]; g.ServerHit = true; g.ServerTarget = e.B; ghosts[i] = g;
                    if (e.D == (int)HitVerdict.Dodged) M.ShotDodged++; else if (e.D == (int)HitVerdict.Blocked) M.ShotBlocked++; else if (e.D == (int)HitVerdict.TargetGone) M.ShotGone++;
                    return;
                }
            }
        }

        // ------------------------------------------------------------------ 命中争议（自己的出手）
        void PredictShot(uint seq, double nowMs, UnitDef def, InputCmd cmd)
        {
            var w = Rules.Weapons[def.Weapon];
            var dir = new Vec2((float)Math.Cos(Predicted.Facing), (float)Math.Sin(Predicted.Facing));
            if (w.Hitscan && LastResult.FiredHeavy)
            {
                // 激光横扫：一次打到多人，不做单发的命中预测，只画出横扫，结果以服务器为准
                OwnSweepUntilMs = nowMs + 250.0;
                return;
            }
            M.Shots++;
            var g = new Ghost { Seq = seq, Pos = Predicted.Pos, Y = Predicted.Y + Rules.BodyCenter, FiredAt = nowMs, Hit = -1, ServerTarget = -1, Lock = -1 };
            if (w.Hitscan)
            {
                // 激光：出手即到，按玩家此刻看到的画面判定
                float bp = cmd.AutoPitch ? 0f : cmd.PitchRad;
                g.Melee = true; g.Done = true;
                g.Hit = RayTargetOnScreen(Predicted.Pos, Predicted.Y + Rules.BodyCenter, dir, w.Range, nowMs, cmd.AutoPitch, bp);
                OwnBeamUntilMs = nowMs + 1000.0 * w.CooldownSec + 50.0; OwnBeamTarget = g.Hit; OwnBeamPitch = bp;
            }
            else if (w.ArcGravity > 0f)
            {
                // 榴弹：范围伤害，不做“瞄中了谁”的预测，只画出预测的抛物线
                M.Shots--;
                float ap;
                if (!cmd.AutoPitch) ap = cmd.PitchRad;
                else
                {
                    int at = RayTargetOnScreen(Predicted.Pos, Predicted.Y + Rules.BodyCenter, dir, w.Range, nowMs, true, 0f);
                    RemoteEntity ae; bool ast;
                    ap = at >= 0 && GetRemote(at, RenderTick(nowMs), out ae, out ast)
                        ? Ballistics.LowArc(w.ProjectileSpeed, w.ArcGravity, (float)Math.Sqrt(Vec2.DistSq(ae.Pos, Predicted.Pos)), ae.Y - Predicted.Y) : 0.5236f;
                }
                g.Area = true; g.Arc = w.ArcGravity;
                g.Vel = dir * (w.ProjectileSpeed * (float)Math.Cos(ap)); g.VelY = w.ProjectileSpeed * (float)Math.Sin(ap);
                g.DieAt = nowMs + 6000.0;
            }
            else if (w.ProjectileSpeed <= 0f)
            {
                // 近战：按玩家此刻看到的画面判定
                g.Melee = true; g.Done = true;
                // 与服务器一致：从出手前的位置算，够得着的距离是射程加上这次突进的距离
                g.Hit = MeleeTargetOnScreen(preFirePos, preFireY + LastResult.LungedY, dir, w.Range + LastResult.Lunged, nowMs);
            }
            else
            {
                float pitch = cmd.AutoPitch ? 0f : cmd.PitchRad;
                g.Vel = dir * (w.ProjectileSpeed * (float)Math.Cos(pitch)); g.VelY = w.ProjectileSpeed * (float)Math.Sin(pitch);
                g.DieAt = nowMs + 1000.0 * w.Range / w.ProjectileSpeed;
                if (Rules.ElasticHit)
                {
                    // 与服务器相同的判定：出手这一刻，在我的画面上瞄中了谁
                    g.Lock = RayTargetOnScreen(Predicted.Pos, Predicted.Y + Rules.BodyCenter, dir, w.Range, nowMs, cmd.AutoPitch, pitch);
                    if (g.Lock >= 0) { g.Hit = g.Lock; g.DieAt = nowMs + 2000.0 * w.Range / w.ProjectileSpeed; }
                }
            }
            ghosts.Add(g);
        }

        int RayTargetOnScreen(Vec2 a, float ay, Vec2 dir, float range, double nowMs, bool autoPitch, float pitch)
        {
            float cp = (float)Math.Cos(pitch), sp = (float)Math.Sin(pitch);
            double rt = RenderTick(nowMs);
            int best = -1; float bestT = float.MaxValue;
            for (int id = 0; id < MaxEntities; id++)
            {
                RemoteEntity e; bool st;
                if (id == Entity || !GetRemote(id, rt, out e, out st) || !e.Alive || e.Hidden || e.Faction == Faction) continue;
                // 与服务器的 RayTargetRewound 相同的判定
                float py = e.Y + Rules.BodyCenter, t, off;
                Vec2 h; float hy;
                Shape.Local(a, ay, e.Pos, py, out h, out hy);
                if (autoPitch)
                {
                    t = Vec2.Dot(h, dir);
                    if (t < -0.5f) continue;
                    if (t < 0f) t = 0f;
                    if ((float)Math.Sqrt(h.LenSq + hy * hy) > range) continue;
                    off = (float)Math.Sqrt(Vec2.DistSq(dir * t, h)) / Rules.ElasticTolerance(Rules.Units[e.Unit].Radius, t);
                }
                else
                {
                    t = (h.X * dir.X + h.Z * dir.Z) * cp + hy * sp;
                    if (t < 0f || t > range) continue;
                    float ex = dir.X * cp * t - h.X, ez = dir.Z * cp * t - h.Z, ey = sp * t - hy;
                    off = (float)Math.Sqrt(ex * ex + ez * ez + ey * ey) / Rules.ElasticTolerance(Rules.Units[e.Unit].Radius, t);
                }
                if (off > 1f || off >= bestT || !Terrain.Los(a, ay, e.Pos, py)) continue;
                bestT = off; best = id;
            }
            return best;
        }

        /// <summary>画面显示比服务器晚了多少毫秒；超过弹性命中的上限时，超出部分得不到补偿。</summary>
        public float ViewDelayMs { get { return rttAvg + InterpDelayMs; } }
        public bool ViewDelayOverCap { get { return Rules != null && Rules.ElasticHit && Rules.LagCompMaxMs > 0f && ViewDelayMs > Rules.LagCompMaxMs; } }

        int MeleeTargetOnScreen(Vec2 from, float fromY, Vec2 dir, float range, double nowMs)
        {
            double rt = RenderTick(nowMs);
            int best = -1; float bestD = float.MaxValue;
            for (int id = 0; id < MaxEntities; id++)
            {
                RemoteEntity e; bool st;
                if (id == Entity || !GetRemote(id, rt, out e, out st) || !e.Alive || e.Hidden || e.Faction == Faction) continue;
                Vec2 to; float toY;
                Shape.Local(from, fromY, e.Pos, e.Y, out to, out toY);
                if (Math.Abs(toY) > Rules.MeleeVertical) continue;
                float reach = range + Rules.Units[e.Unit].Radius;
                float d2 = to.LenSq;
                if (d2 > reach * reach || Vec2.Dot(to.Normalized, dir) < 0.5f || !Terrain.Los(from, fromY + Rules.BodyCenter, e.Pos, e.Y + Rules.BodyCenter)) continue;
                if (d2 < bestD) { bestD = d2; best = id; }
            }
            return best;
        }

        void StepGhosts(double nowMs)
        {
            double rt = RenderTick(nowMs);
            float dt = dtMs / 1000f;
            for (int i = ghosts.Count - 1; i >= 0; i--)
            {
                var g = ghosts[i];
                if (!g.Done && g.Lock >= 0)
                {
                    // 锁定的出手：自己的子弹追向目标在画面上的位置
                    RemoteEntity te; bool st2;
                    if (nowMs >= g.DieAt || !GetRemote(g.Lock, rt, out te, out st2) || !te.Alive) g.Done = true;
                    else
                    {
                        Vec2 to; float ty;
                        Shape.Local(g.Pos, g.Y, te.Pos, te.Y + Rules.BodyCenter, out to, out ty);
                        float d = (float)Math.Sqrt(to.LenSq + ty * ty);
                        float sp3 = (float)Math.Sqrt(g.Vel.LenSq + g.VelY * g.VelY), step = sp3 * dt;
                        if (d <= step || d < 1e-4f) { g.Pos = te.Pos; g.Y = te.Y + Rules.BodyCenter; g.Done = true; }
                        else
                        {
                            g.Vel = to * (sp3 / d); g.VelY = ty * (sp3 / d);
                            Vec2 gp; float gy;
                            Shape.FromLocal(g.Pos, g.Y, to * (step / d), ty * (step / d), out gp, out gy);
                            g.Pos = gp; g.Y = gy;
                        }
                    }
                    ghosts[i] = g;
                }
                else if (!g.Done)
                {
                    if (g.Arc > 0f) g.VelY -= g.Arc * Shape.GravityScale(g.Y) * dt;
                    Vec2 a = g.Pos, b; float gya = g.Y, gyb;
                    Shape.FromLocal(a, gya, g.Vel * dt, g.VelY * dt, out b, out gyb);
                    float gym = (gya + gyb) * 0.5f;
                    if (nowMs >= g.DieAt || gyb < 0f || !Terrain.Los(a, gya, b, gyb) || Terrain.BlocksAt(b, gyb)) g.Done = true;
                    else
                    {
                        // 对着画面上的敌人做线段检测
                        Vec2 ab = b - a; float len2 = ab.LenSq;
                        for (int id = 0; id < MaxEntities && !g.Done; id++)
                        {
                            RemoteEntity e; bool st;
                            if (id == Entity || !GetRemote(id, rt, out e, out st) || !e.Alive || e.Hidden || e.Faction == Faction) continue;
                            if (Shape.Shell)
                            {
                                // 壳体：把这一小段弹道换到目标自己的坐标系里再判断
                                Vec2 la, lb; float lay, lby;
                                Shape.Local(e.Pos, e.Y + Rules.BodyCenter, a, gym, out la, out lay);
                                Shape.Local(e.Pos, e.Y + Rules.BodyCenter, b, gym, out lb, out lby);
                                if (Math.Abs((lay + lby) * 0.5f) > Rules.BodyHalf + 0.15f) continue;
                                Vec2 lab = lb - la; float ll = lab.LenSq;
                                float lt2 = ll > 1e-8f ? -Vec2.Dot(la, lab) / ll : 0f;
                                if (lt2 < 0f) lt2 = 0f; else if (lt2 > 1f) lt2 = 1f;
                                float lr = Rules.Units[e.Unit].Radius + 0.15f;
                                if ((la + lab * lt2).LenSq <= lr * lr) { g.Hit = id; g.Done = true; }
                                continue;
                            }
                            if (Math.Abs(e.Y + Rules.BodyCenter - gym) > Rules.BodyHalf + 0.15f) continue;
                            float t = len2 > 1e-8f ? Vec2.Dot(e.Pos - a, ab) / len2 : 0f;
                            if (t < 0f) t = 0f; else if (t > 1f) t = 1f;
                            float rr = Rules.Units[e.Unit].Radius + 0.15f;
                            if (Vec2.DistSq(a + ab * t, e.Pos) <= rr * rr) { g.Hit = id; g.Done = true; }
                        }
                        Shape.Carry(a, b, ref g.Vel, ref g.VelY);
                        g.Pos = b; g.Y = gyb;
                    }
                    ghosts[i] = g;
                }
                if (nowMs - g.FiredAt < ShotTimeoutMs) continue;
                if (g.Area) { ghosts.RemoveAt(i); continue; } // 范围武器不计入“瞄中与否”的统计
                // 结算这次出手
                bool clientHit = g.Hit >= 0;
                if (clientHit && g.ServerHit) M.ShotAgree++;
                else if (clientHit) M.ShotClientOnly++;
                else if (g.ServerHit) M.ShotServerOnly++;
                ghosts.RemoveAt(i);
            }
        }

        /// <summary>自己这次出手在画面上的弹道位置（用于立即显示自己的子弹）。</summary>
        public int GetOwnGhosts(List<Vec2> dst)
        {
            dst.Clear();
            for (int i = 0; i < ghosts.Count; i++) if (!ghosts[i].Done && !ghosts[i].Melee) dst.Add(ghosts[i].Pos);
            return dst.Count;
        }

        /// <summary>同上，另外给出每发子弹的高度。</summary>
        public int GetOwnGhosts(List<Vec2> dst, List<float> heights)
        {
            dst.Clear(); heights.Clear();
            for (int i = 0; i < ghosts.Count; i++) if (!ghosts[i].Done && !ghosts[i].Melee) { dst.Add(ghosts[i].Pos); heights.Add(ghosts[i].Y); }
            return dst.Count;
        }
    }
}
