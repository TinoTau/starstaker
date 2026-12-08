// 线上协议（二进制，小端）。服务器与客户端共用这一份编解码。
using System;
using System.Collections.Generic;
using System.Text;

namespace StarStaker.Sim.Net
{
    /// <summary>收到的消息不符合协议（太短、太长、编号越界、次序不对）。读的一方一律抛它，不猜、不截断、不跳过。</summary>
    public sealed class ProtocolException : Exception
    {
        public ProtocolException(string message) : base(message) { }
    }

    public static class Proto
    {
        public const byte Version = 17;
        // 客户端 -> 服务器
        public const byte CHello = 1, CInput = 2, CPing = 3, CLeave = 4, CJoin = 5;
        // 建立不可靠通道的信令（由传输层处理，不进入对局逻辑）：消息体是 u16 长度 + SDP 文本
        public const byte CRtcOffer = 6, SRtcAnswer = 8;
        // 服务器 -> 客户端
        public const byte SWelcome = 1, SSnapshot = 2, STerrain = 3, SPong = 4, SRemoved = 5, SFull = 6, SEvents = 7, SReject = 9;
        /// <summary>SReject 的原因：握手或入场请求被拒绝，服务器不会再回别的。消息体是 u8 原因 + u8 服务器的协议版本（这两个字节的位置不随版本变）。</summary>
        public const byte RejectVersion = 1, RejectUnit = 2, RejectSide = 3, RejectMalformed = 4;
        public const byte SideAuto = 255, SideSpectator = 254;
        public const byte TierNone = 255;
        /// <summary>实体编号在线上是 u16。最后两个值有专门的含义，所以一场对局最多 65534 个实体。</summary>
        public const int NoEntity = 0xFFFF, BeamSweep = 0xFFFE, MaxEntities = 0xFFFE;
        /// <summary>
        /// 一条消息最长这么多字节：服务器的发送缓冲、客户端的接收缓冲都按它分配，这是唯一的定义。
        /// 快照按距离裁剪后远小于它；唯一可能超过它的是地形位图，由 STerrain 分片发送（每片不超过 TerrainChunkBytes）。
        /// </summary>
        public const int MaxMessage = 60000;
        public const int TerrainChunkBytes = 32000;
        public const int MaxNameChars = 16;
        // 实体标志位（u16，高 8 位空着）。FBeam：正在发射激光，这一行后面多一个 u16 是照着的目标（NoEntity 为没照到人，BeamSweep 为横扫）
        public const int FAlive = 1, FGolden = 2, FSafe = 4, FDodge = 8, FHidden = 16, FBeam = 32, FStagger = 64, FWindup = 128;
        /// <summary>实体种类的个数：快照里每个种类一段，按 EntityKind 的次序。</summary>
        public static readonly int KindCount = Enum.GetValues(typeof(EntityKind)).Length;

        /// <summary>
        /// 玩家运动状态（MotorState 的全部字段）在线上的唯一写法；ReadMotor 是唯一读法。服务器写快照、客户端读快照都调这两个函数。
        /// 计时器按线上宽度截断：超过宽度的值在客户端读出来与服务器不同，校正时会被当作“预测不一致”。
        /// </summary>
        public static void WriteMotor(ref W w, in MotorState m)
        {
            w.F32(m.Pos.X); w.F32(m.Pos.Z); w.F32(m.Vel.X); w.F32(m.Vel.Z); w.F32(m.Facing);
            w.U16(m.DodgeCd); w.U8(m.InvulnLeft); w.U8(m.DashLeft); w.U8(m.AttackCd); w.U16(m.SafeLeft);
            w.F32(m.DashDir.X); w.F32(m.DashDir.Z); w.U8(m.Heat);
            w.U8(m.StallLeft); w.U16(m.LungeCd); w.F32(m.DashSpeed); w.U8(m.Ammo);
            w.F32(m.Y); w.F32(m.VelY); w.F32(m.PeakY); w.U8(m.Flight); w.U8(m.HangLeft); w.U8((m.DashFloat ? 1 : 0) | (m.Hover ? 2 : 0) | (m.FlipInvert ? 4 : 0)); w.F32(m.DashVelY);
            w.U8(m.StaggerLeft); w.U8(m.PendStagger); w.U32(m.PendStaggerSeq); w.U8(m.ChargeTicks);
            w.U8((m.Momentum & 3) | (m.LastAct << 2)); w.U8(Math.Min(255, m.ChainLeft));
            w.U8(m.WindLeft); w.U8((m.WindHeavy ? 1 : 0) | (m.WindLungeTarget ? 2 : 0) | (m.Bursting ? 4 : 0)); w.U8(m.WindLunge); w.F32(m.WindLungePitch); w.U8(m.BurstLeft); w.U8(m.GlideLeft);
        }

        public static MotorState ReadMotor(ref R r)
        {
            var m = new MotorState();
            m.Pos = new Vec2(r.F32(), r.F32()); m.Vel = new Vec2(r.F32(), r.F32()); m.Facing = r.F32();
            m.DodgeCd = r.U16(); m.InvulnLeft = r.U8(); m.DashLeft = r.U8(); m.AttackCd = r.U8(); m.SafeLeft = r.U16();
            m.DashDir = new Vec2(r.F32(), r.F32()); m.Heat = (byte)r.U8();
            m.StallLeft = r.U8(); m.LungeCd = r.U16(); m.DashSpeed = r.F32(); m.Ammo = (byte)r.U8();
            m.Y = r.F32(); m.VelY = r.F32(); m.PeakY = r.F32(); m.Flight = (byte)r.U8(); m.HangLeft = r.U8();
            int fl = r.U8(); m.DashFloat = (fl & 1) != 0; m.Hover = (fl & 2) != 0; m.FlipInvert = (fl & 4) != 0;
            m.DashVelY = r.F32();
            m.StaggerLeft = r.U8(); m.PendStagger = r.U8(); m.PendStaggerSeq = r.U32(); m.ChargeTicks = r.U8();
            int mo = r.U8(); m.Momentum = (byte)(mo & 3); m.LastAct = (byte)(mo >> 2);
            m.ChainLeft = r.U8();
            m.WindLeft = r.U8();
            int wf = r.U8(); m.WindHeavy = (wf & 1) != 0; m.WindLungeTarget = (wf & 2) != 0; m.Bursting = (wf & 4) != 0;
            m.WindLunge = (byte)r.U8(); m.WindLungePitch = r.F32(); m.BurstLeft = r.U8(); m.GlideLeft = r.U8();
            return m;
        }

        // ------------------------------------------------------------------ 规则集的身份：名字 + MatchParams
        // 握手里只发这些；客户端用服务器开局时的同一个函数（MatchRuleSet.Create）造出规则集，不再逐个字段抄。

        public static void WriteRuleSet(ref W w, MatchRuleSet rules)
        {
            var p = rules.Params;
            w.Str(rules.Name);
            w.U32((uint)p.Seed); w.U16(p.Monsters); w.U8(p.DynamicJoin ? 1 : 0); w.F32(p.LagCompMaxMs); w.F32(p.RoundSec); w.U16(p.RoundsPerTerrain);
        }

        /// <summary>名字不认识时 MatchRuleSet.Create 报错（服务器与客户端不是同一版代码）。</summary>
        public static MatchRuleSet ReadRuleSet(ref R r)
        {
            string name = r.Str();
            var p = new MatchParams();
            p.Seed = (int)r.U32(); p.Monsters = r.U16(); p.DynamicJoin = r.U8() != 0; p.LagCompMaxMs = r.F32(); p.RoundSec = r.F32(); p.RoundsPerTerrain = r.U16();
            return MatchRuleSet.Create(name, p);
        }

        // ------------------------------------------------------------------ 地形位图：唯一会超过一条消息长度的内容，只在这里分片
        // 768 米的场地约 22 万字节。每片是 u8 模板序号、u16 格子边数、u32 总字节数、u32 这一片的起点、u16 这一片的字节数，然后是数据。
        // 走可靠通道，按次序到；收齐最后一片才算完整。

        /// <summary>写出从 at 开始的一片（整条 STerrain 消息），返回这一片带走了多少字节。</summary>
        public static int WriteTerrainChunk(ref W w, int templateIndex, int gridN, byte[] bits, int at)
        {
            int n = Math.Min(TerrainChunkBytes, bits.Length - at);
            w.U8(STerrain); w.U8(templateIndex); w.U16(gridN); w.U32((uint)bits.Length); w.U32((uint)at); w.U16(n); w.Bytes(bits, at, n);
            return n;
        }

        /// <summary>
        /// 读一片（消息类型字节已经读掉），接到 rx 后面；rxAt 是已经收到多少。这一片接不上前一片时抛 ProtocolException。
        /// 返回的 Complete 为真时 rx 就是完整的位图。
        /// </summary>
        public static TerrainChunk ReadTerrainChunk(ref R r, ref byte[] rx, ref int rxAt)
        {
            var c = new TerrainChunk();
            c.TemplateIndex = r.U8(); c.GridN = r.U16();
            int total = (int)r.U32(), at = (int)r.U32(), len = r.U16();
            if (at == 0) { rx = new byte[total]; rxAt = 0; }
            if (rx == null || rx.Length != total || at != rxAt)
                throw new ProtocolException("terrain chunk at " + at + " of " + total + " does not continue the one before it (expected " + rxAt + ")");
            r.Bytes(rx, at, len);
            rxAt += len;
            c.Complete = rxAt == total;
            return c;
        }

        // ------------------------------------------------------------------ 快照：唯一的写法与读法
        // 服务器（ArenaHost）对每个连接调 WriteSnapshot；客户端（ClientCore）按同样的次序调 ReadSnapshotHeader、ReadEntity、ReadProjectile、ReadEvent。
        // 压测工具量带宽、测试核对内容，用的也是这几个函数，所以量到的、测到的就是真实客户端收到的格式。
        //
        // 快照 = 开头（SnapshotHeader）+ 每个实体种类一段（u16 个数 + 逐行）+ 弹道段（u16 个数 + 逐行）+ 事件段（u16 个数 + 逐条）。
        // 谁写进去（相关性，唯一的一处规则）：
        //   玩家：在场的每人每次都写（计分牌公开，ARE-08）；在观看者迷雾里的只留计分牌内容，不带位置（GDD-01-R013.1）。
        //   机器人、怪物：只写活着的、观看者阵营看得见的，并且轮流写：离观看者不超过 SnapshotNearRange 的每 SnapshotNearEvery 次快照轮到一次，
        //     更远的每 SnapshotFarEvery 次轮到一次（按实体编号错开，每次快照的大小差不多）。观战者没有位置，全部按“远”处理。
        //   弹道：离观看者不超过 SnapshotNearRange 的，以及他自己发出的、锁定他的，每次都写。观战者全收。
        // 位置按场地边长量化成 u16（768 米场地约 1.2 厘米一格），高度按厘米量化成 u16；超出范围的贴到边上。

        static int QPos(float v, float arenaSize)
        {
            if (float.IsNaN(v)) throw new InvalidOperationException("snapshot: a position is NaN");
            float q = v * (65535f / arenaSize);
            return q <= 0f ? 0 : q >= 65535f ? 65535 : (int)q;
        }

        static float DPos(int q, float arenaSize) { return q * (arenaSize / 65535f); }

        static int QHeight(float y)
        {
            if (float.IsNaN(y)) throw new InvalidOperationException("snapshot: a height is NaN");
            float q = y * 100f;
            return q <= 0f ? 0 : q >= 65535f ? 65535 : (int)q;
        }

        /// <summary>事件里的实体编号（或阵营、数量、原因）：-1 表示“没有”，写成 NoEntity。装不下的值直接报错，不截断。</summary>
        static int WireRef(int v)
        {
            if (v < -1 || v >= NoEntity) throw new InvalidOperationException("event field " + v + " does not fit the wire (allowed: -1 to " + (NoEntity - 1) + ")");
            return v < 0 ? NoEntity : v;
        }

        /// <summary>
        /// 给一个观看者写一条快照。viewer：他自己的角色（-1 为观战）；viewerFaction：按哪个阵营的视野裁剪（-1 为观战，看全场，A9）。
        /// events：随快照一起发的本 tick 事件；为 null 时不带事件（事件另走可靠通道）。
        /// </summary>
        public static void WriteSnapshot(ref W w, Simulation sim, int viewer, int viewerFaction, List<MatchEvent> events)
        {
            var rules = sim.Rules;
            w.U8(SSnapshot); w.U32((uint)sim.Tick);
            if (viewer >= 0)
            {
                int q = sim.SlotOf[viewer];
                w.U32(sim.LastSeq[q]); w.U32(sim.LastClientTime[q]); w.U8(1);
                WriteMotor(ref w, in sim.E[viewer].M);
                var fw = rules.Weapons[rules.Units[sim.E[viewer].Unit].Weapon];
                w.U8(fw.FocusSec > 0f ? (int)Math.Min(255f, 255f * sim.E[viewer].FocusTicks / (fw.FocusSec * rules.TickHz)) : 0); // 激光聚焦进度
                w.F32(sim.E[viewer].Shield); w.U8(sim.E[viewer].Alive ? 1 : 0);
                w.U16(sim.E[viewer].Alive ? 0 : Math.Min(65535, Math.Max(0, sim.E[viewer].RespawnTick - sim.Tick)));
            }
            else { w.U32(0); w.U32(0); w.U8(0); }

            w.U16(sim.RoundIndex); w.U16(sim.RoundTicksLeft);
            int tt = sim.TicksUntilTerrainChange;
            w.U32(tt < 0 ? 0xFFFFFFFFu : (uint)tt); w.U8(sim.TerrainIndex);

            bool[] vis = viewerFaction >= 0 ? sim.Vis[viewerFaction] : null;
            var shape = sim.Terrain.Shape;
            Vec2 eye = viewer >= 0 ? sim.E[viewer].M.Pos : new Vec2(0, 0);
            float near2 = rules.SnapshotNearRange * rules.SnapshotNearRange;
            int turn = sim.Tick / rules.SnapshotEveryTicks;

            for (int kind = 0; kind < KindCount; kind++)
            {
                int countAt = w.N; w.U16(0);
                int n = 0;
                if (kind == (int)EntityKind.Player)
                {
                    for (int k = 0; k < sim.SlotEntity.Length; k++)
                    {
                        int i = sim.SlotEntity[k];
                        if (!sim.E[i].Deployed) continue;
                        WriteEntity(ref w, sim, i, sim.E[i].Alive && vis != null && !vis[i]);
                        n++;
                    }
                }
                else
                {
                    for (int i = 0; i < sim.Count; i++)
                    {
                        if ((int)sim.E[i].Kind != kind || !sim.E[i].Alive || !sim.E[i].Deployed) continue;
                        if (vis != null && !vis[i]) continue;
                        bool near = viewer >= 0 && shape.Delta(eye, sim.E[i].M.Pos).LenSq <= near2;
                        if ((turn + i) % (near ? rules.SnapshotNearEvery : rules.SnapshotFarEvery) != 0) continue;
                        WriteEntity(ref w, sim, i, false);
                        n++;
                    }
                }
                w.PatchU16(countAt, n);
            }

            {
                int countAt = w.N; w.U16(0);
                int n = 0;
                for (int p = 0; p < sim.ProjCount; p++)
                {
                    if (viewer >= 0 && sim.Proj[p].Owner != viewer && sim.Proj[p].Lock != viewer && shape.Delta(eye, sim.Proj[p].Pos).LenSq > near2) continue;
                    w.U16(sim.Proj[p].Id);
                    w.U16(QPos(sim.Proj[p].Pos.X, rules.ArenaSize)); w.U16(QPos(sim.Proj[p].Pos.Z, rules.ArenaSize)); w.U16(QHeight(sim.Proj[p].Y));
                    float a = (float)Math.Atan2(sim.Proj[p].Vel.Z, sim.Proj[p].Vel.X); if (a < 0) a += 6.28318548f;
                    w.U16((int)(a * (65536f / 6.28318548f)) & 0xFFFF);
                    w.U8(sim.Proj[p].Weapon); w.U16(sim.Proj[p].Owner); w.U16(sim.Proj[p].Lock >= 0 ? sim.Proj[p].Lock : NoEntity);
                    n++;
                }
                w.PatchU16(countAt, n);
            }

            if (events != null) WriteEvents(ref w, events, viewer, rules.ArenaSize); else w.U16(0);
        }

        public static SnapshotHeader ReadSnapshotHeader(ref R r)
        {
            var h = new SnapshotHeader();
            h.Tick = (int)r.U32(); h.Ack = r.U32(); h.AckTime = r.U32(); h.Own = r.U8() != 0;
            if (h.Own)
            {
                h.Motor = ReadMotor(ref r);
                h.Focus01 = r.U8() / 255f;
                h.Shield = r.F32();
                h.Alive = r.U8() != 0;
                h.RespawnTicks = r.U16();
            }
            h.RoundIndex = r.U16(); h.RoundTicksLeft = r.U16();
            uint tt = r.U32(); h.TerrainTicksLeft = tt == 0xFFFFFFFFu ? -1 : (int)tt;
            h.TerrainIndex = r.U8();
            return h;
        }

        /// <summary>
        /// 一个实体在快照里的一行：u16 编号、u16 标志、u8 单位、u8 阵营、u16 X、u16 Z、u16 高度、u8 朝向、u8 护盾比例；
        /// 带 FBeam 时多一个 u16 激光目标；玩家再多三个 u16（累计击杀、累计死亡、本回合击杀）。种类不在行里，由它所在的段决定。
        /// hidden：在观看者的迷雾里，只留计分牌要用的内容，位置、高度、朝向、护盾都写 0。
        /// </summary>
        static void WriteEntity(ref W w, Simulation sim, int i, bool hidden)
        {
            var rules = sim.Rules;
            int flags = (sim.E[i].Alive ? FAlive : 0) | (sim.E[i].Golden ? FGolden : 0)
                      | (sim.E[i].M.SafeLeft > 0 ? FSafe : 0) | (sim.E[i].M.InvulnLeft > 0 ? FDodge : 0);
            if (hidden) flags |= FHidden;
            bool beam = !hidden && sim.E[i].Alive && sim.Tick < sim.E[i].BeamUntilTick;
            if (beam) flags |= FBeam;
            if (!hidden && sim.E[i].M.StaggerLeft > 0) flags |= FStagger;
            if (!hidden && (sim.E[i].M.WindLeft > 0 || sim.E[i].M.ChargeTicks > 0)) flags |= FWindup;
            w.U16(i); w.U16(flags); w.U8(sim.E[i].Unit); w.U8(sim.E[i].Faction);
            w.U16(hidden ? 0 : QPos(sim.E[i].M.Pos.X, rules.ArenaSize)); w.U16(hidden ? 0 : QPos(sim.E[i].M.Pos.Z, rules.ArenaSize));
            w.U16(hidden ? 0 : QHeight(sim.E[i].M.Y));
            float fa = sim.E[i].M.Facing % 6.28318548f; if (fa < 0) fa += 6.28318548f;
            w.U8(hidden ? 0 : (int)(fa * (256f / 6.28318548f)) & 255);
            w.U8(hidden ? 0 : (int)(255f * sim.E[i].Shield / rules.Units[sim.E[i].Unit].MaxShield));
            if (beam) w.U16(sim.E[i].BeamTarget == -2 ? BeamSweep : sim.E[i].BeamTarget < 0 ? NoEntity : sim.E[i].BeamTarget);
            if (sim.E[i].Kind == EntityKind.Player) { w.U16(Math.Min(65535, sim.E[i].Kills)); w.U16(Math.Min(65535, sim.E[i].Deaths)); w.U16(Math.Min(65535, sim.E[i].RoundKills)); }
        }

        public static RemoteEntity ReadEntity(ref R r, float arenaSize, EntityKind kind, out int id)
        {
            id = r.U16(); int flags = r.U16();
            var e = new RemoteEntity
            {
                Present = true, Kind = kind, Alive = (flags & FAlive) != 0, Golden = (flags & FGolden) != 0, Safe = (flags & FSafe) != 0,
                Dodging = (flags & FDodge) != 0, Hidden = (flags & FHidden) != 0, Staggered = (flags & FStagger) != 0, Windup = (flags & FWindup) != 0,
            };
            e.Unit = r.U8(); e.Faction = r.U8();
            e.Pos = new Vec2(DPos(r.U16(), arenaSize), DPos(r.U16(), arenaSize));
            e.Y = r.U16() * 0.01f;
            e.Facing = r.U8() * (6.28318548f / 256f);
            e.Shield01 = r.U8() / 255f;
            if ((flags & FBeam) != 0) { int bt = r.U16(); e.Beam = true; e.BeamTarget = bt == NoEntity ? -1 : bt == BeamSweep ? -2 : bt; }
            if (kind == EntityKind.Player) { e.Kills = r.U16(); e.Deaths = r.U16(); e.RoundKills = r.U16(); }
            return e;
        }

        /// <summary>弹道的一行：u16 编号、u16 X、u16 Z、u16 高度、u16 方向、u8 武器、u16 发射者、u16 锁定的目标（NoEntity 为未锁定）。</summary>
        public static WireProjectile ReadProjectile(ref R r, float arenaSize)
        {
            var p = new WireProjectile();
            p.Id = r.U16();
            p.Pos = new Vec2(DPos(r.U16(), arenaSize), DPos(r.U16(), arenaSize));
            p.Y = r.U16() * 0.01f;
            p.Angle = r.U16() * (6.28318548f / 65536f);
            p.Weapon = r.U8(); p.Owner = r.U16(); p.Lock = r.U16();
            if (p.Lock == NoEntity) p.Lock = -1;
            return p;
        }

        /// <summary>事件段：u16 个数加逐条事件。命中事件只发给当事人，其余事件公开。返回写了几条。</summary>
        public static int WriteEvents(ref W w, List<MatchEvent> events, int viewer, float arenaSize)
        {
            int countAt = w.N; w.U16(0);
            int n = 0;
            for (int k = 0; k < events.Count; k++)
            {
                if (events[k].Type == MatchEventType.Hit && events[k].A != viewer && events[k].B != viewer) continue;
                if (n == 65535) throw new InvalidOperationException("more than 65535 events in one tick do not fit one message");
                WriteEvent(ref w, events[k], arenaSize);
                n++;
            }
            w.PatchU16(countAt, n);
            return n;
        }

        /// <summary>
        /// 一条事件：u8 类型、u16 A、u16 B、u32 C、u8 D、u16 P、u16 V×10、u16 X、u16 Z。A、B 为 -1（没有）时写 NoEntity。
        /// 位置与实体位置用同一种量化，所以在 768 米的场地上也准确（爆炸的位置就是这里的 X、Z，高度在 P 里，厘米）。
        /// </summary>
        public static void WriteEvent(ref W w, in MatchEvent e, float arenaSize)
        {
            w.U8((int)e.Type); w.U16(WireRef(e.A)); w.U16(WireRef(e.B)); w.U32((uint)e.C); w.U8(e.D); w.U16(e.P); w.U16((int)Math.Min(65535f, e.V * 10f));
            w.U16(QPos(e.X, arenaSize)); w.U16(QPos(e.Z, arenaSize));
        }

        public static ClientEvent ReadEvent(ref R r, float arenaSize)
        {
            var e = new ClientEvent();
            e.Type = (MatchEventType)r.U8(); e.A = r.U16(); e.B = r.U16(); e.C = r.U32(); e.D = r.U8(); e.P = r.U16(); e.V = r.U16() / 10f;
            if (e.A == NoEntity) e.A = -1;
            if (e.B == NoEntity) e.B = -1;
            e.X = DPos(r.U16(), arenaSize); e.Z = DPos(r.U16(), arenaSize);
            return e;
        }
    }

    /// <summary>快照开头的固定部分：服务器 tick、对观看者输入的确认、他自己角色的完整状态、回合与地形时钟。</summary>
    public struct SnapshotHeader
    {
        public int Tick; public uint Ack, AckTime;
        public bool Own;                 // 后面带不带自己角色的状态（观战时不带）
        public MotorState Motor; public float Focus01, Shield; public bool Alive; public int RespawnTicks;
        public int RoundIndex, RoundTicksLeft, TerrainTicksLeft, TerrainIndex;
    }

    public struct TerrainChunk { public int TemplateIndex, GridN; public bool Complete; }

    public struct WireProjectile { public int Id, Weapon, Owner, Lock; public Vec2 Pos; public float Y, Angle; }


    /// <summary>写消息。写出缓冲之外时报错并说明原因，不悄悄截断。</summary>
    public struct W
    {
        public byte[] B; public int N;
        public W(byte[] buf) { B = buf; N = 0; }
        void Room(int n) { if (N + n > B.Length) throw new InvalidOperationException("message does not fit its " + B.Length + "-byte buffer (type " + (N > 0 ? B[0].ToString() : "?") + ", " + N + " bytes written, " + n + " more needed)"); }
        public void U8(int v) { Room(1); B[N++] = (byte)v; }
        public void U16(int v) { Room(2); B[N++] = (byte)v; B[N++] = (byte)(v >> 8); }
        public void U32(uint v) { Room(4); B[N++] = (byte)v; B[N++] = (byte)(v >> 8); B[N++] = (byte)(v >> 16); B[N++] = (byte)(v >> 24); }
        public void F32(float v) { U32((uint)BitConverter.SingleToInt32Bits(v)); }
        public void Bytes(byte[] src, int offset, int len) { Room(len); Buffer.BlockCopy(src, offset, B, N, len); N += len; }
        /// <summary>回填先前占位的 u16（段的个数）。</summary>
        public void PatchU16(int at, int v) { B[at] = (byte)v; B[at + 1] = (byte)(v >> 8); }
        /// <summary>短文本：u8 字节数 + UTF-8。超过 255 字节报错（调用方自己决定怎么截短）。</summary>
        public void Str(string s)
        {
            var b = Encoding.UTF8.GetBytes(s);
            if (b.Length > 255) throw new InvalidOperationException("text of " + b.Length + " bytes does not fit a u8-length string: " + s);
            U8(b.Length); Bytes(b, 0, b.Length);
        }
    }

    /// <summary>读消息。每次读之前检查长度，读过头时抛 ProtocolException，说明消息类型、位置与实际长度。</summary>
    public struct R
    {
        public byte[] B; public int N, End; readonly int start;
        public R(byte[] buf, int offset, int len) { B = buf; N = start = offset; End = offset + len; }
        void Need(int n)
        {
            if (N + n > End)
                throw new ProtocolException("message type " + (End > start ? B[start].ToString() : "?") + " is " + (End - start) + " bytes long, but " + n + " more are needed at offset " + (N - start));
        }
        public int U8() { Need(1); return B[N++]; }
        public int U16() { Need(2); int v = B[N] | (B[N + 1] << 8); N += 2; return v; }
        public uint U32() { Need(4); uint v = (uint)(B[N] | (B[N + 1] << 8) | (B[N + 2] << 16) | (B[N + 3] << 24)); N += 4; return v; }
        public float F32() { return BitConverter.Int32BitsToSingle((int)U32()); }
        public string Str() { int n = U8(); Need(n); var s = Encoding.UTF8.GetString(B, N, n); N += n; return s; }
        public void Bytes(byte[] dst, int offset, int len) { Need(len); Buffer.BlockCopy(B, N, dst, offset, len); N += len; }
        /// <summary>一条消息读完后调用：后面还有没读的字节，说明两边对格式的理解不一致。</summary>
        public void Done()
        {
            if (N != End) throw new ProtocolException("message type " + B[start] + " is " + (End - start) + " bytes long, but its content ends at offset " + (N - start));
        }
    }

    /// <summary>P0-PLAN G-P0c 的五档网络条件。延迟按“往返”理解（假设，待用户确认）。</summary>
    public struct NetTier
    {
        public string Name; public float RttMs; public float Loss;
        public static readonly NetTier[] All =
        {
            new NetTier { Name = "T1-20ms-0%",    RttMs = 20f,  Loss = 0f },
            new NetTier { Name = "T2-80ms-0.5%",  RttMs = 80f,  Loss = 0.005f },
            new NetTier { Name = "T3-150ms-1%",   RttMs = 150f, Loss = 0.01f },
            new NetTier { Name = "T4-250ms-3%",   RttMs = 250f, Loss = 0.03f },
            new NetTier { Name = "T5-400ms-5%",   RttMs = 400f, Loss = 0.05f },
        };
    }
}
