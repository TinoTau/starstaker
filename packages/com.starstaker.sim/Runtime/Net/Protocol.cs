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
        public const byte Version = 84;   // v84 PvE 快照里多了正在修的建筑的位掩码（头上画维修标志，ARC-R328）；v83 快照头里多了开着的门的位掩码（有堡垒的局，ARC-R305）；堡垒蓝图多了门零件；v82 PvE 画面里每栋多一个字节：攻击组件展开了几成（ARC-R300）；v81 堡垒墙上换成载具的攻击组件、去掉占位炮台（武器编号往前挪了一位，堡垒蓝图多了攻击组件，ARC-R298）；v68 运动状态的开关字节里多了降落伞（ARC-R245），长度不变；v69 对局里造载具（CBuildVehicle、SVehicleDef，ARC-R250）；v70 变形键与 VehicleTransform 事件（ARC-R270）；v80 去掉 v79 那个字节（ARC-R294 取消了火箭跳以后一段时间不摔），火箭跳在空中被挡就不再算火箭跳；v79 运动状态多一个字节：火箭跳以后不摔的剩余 tick（ARC-R290）；v78 实体标志里多了降落伞、火箭跳、火箭冲刺、断电四位（别人的车也看得见，ARC-R289），长度不变；v77 零件种类 swing（来回摆的机构，ARC-R260）；v76 变形后锯齿强化、伸缩杆伸开后的形态不再判成散架（ARC-R285，两边定型要一致）；v75 浮空载具的火箭是空中冲刺（ARC-R284，预测要一致）；v74 火箭跳（运动状态的开关字节里多了一位，ARC-R283），火箭冲刺按支数、朝推的方向（ARC-R281、R282）；v73 零件种类 rocket、fan（火箭冲刺、风扇，ARC-R266、R267）；v72 载具耗电（运动状态的开关字节里多了断电，长度不变，ARC-R274）；v71 载具的攻击组件（零件种类 cannon、laser、saw、cage，VehicleFire、VehicleCage 事件，ARC-R269）
        // 客户端 -> 服务器
        public const byte CHello = 1, CInput = 2, CPing = 3, CLeave = 4, CJoin = 5, CBeacon = 7, CUseElement = 8, CDropElement = 9, CWear = 10, CRobotOrder = 11, CSpawn = 13 /* 选出生点（SQD-11）：u8 己方出生点的序号 */, CDropGear = 12 /* 把背包里的一件装备扔在脚下：u16 装备清单里的序号 */, CBuildVehicle = 14 /* 造一辆自己存过的载具（ARC-R250）：Text 载具的编号（16 位十六进制） */; // CRobotOrder（GDD-06-R012）：u8 指令（RobotOrderKind）、u8 机器人个数（0 表示己方全部）、各 u16 实体号、f32 X、f32 Z（移动的终点、巡逻的另一端、维修的地点）、u16 目标实体号加 1（0 表示没有；攻击、跟随用）。 // CDropElement：u8 维度，把带着的那个元素扔在脚下（PVE-88）。 CBeacon：f32 X、f32 Z，把己方的信标（运兵舱落点）放到那里（PvE，GDD-06-R037）；CUseElement：u8 维度、u8 目标（0 主武器 1 副武器），用掉带着的那个肉鸽元素（GDD-04-R010.2）
        // 建立不可靠通道的信令（由传输层处理，不进入对局逻辑）：消息体是 u16 长度 + SDP 文本
        public const byte CRtcOffer = 6, SRtcAnswer = 8;
        // 服务器 -> 客户端
        public const byte SWelcome = 1, SSnapshot = 2, STerrain = 3, SPong = 4, SRemoved = 5, SFull = 6, SEvents = 7, SReject = 9, SLandform = 10, SGear = 11, SBag = 12 /* 背包里的装备变了（扔了、捡了）：u16 件数、各一段装备文本 */, SVehicleDef = 13 /* 这一局多了一种载具单位（ARC-R250）：u16 单位编号、Text 蓝图文本；客户端用同一个 AddVehicleUnit 加，编号必须一样 */;
        /// <summary>SReject 的原因：握手或入场请求被拒绝，服务器不会再回别的。消息体是 u8 原因 + u8 服务器的协议版本（这两个字节的位置不随版本变）。</summary>
        public const byte RejectVersion = 1, RejectSide = 3, RejectMalformed = 4, RejectInProgress = 5; // 2 原来是“机体不合法”：机体不再由客户端指定（v42）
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
        // 第 8 到 10 位是体型（SizeShift）。载具与降落伞（ARC-R289：别人的车也看得见）：FChute 打着降落伞；FRocketUp 火箭跳正往上冲；FRocketDash 火箭冲刺当中（开着车）；FNoPower 开着的车断了电
        public const int FChute = 1 << 11, FRocketUp = 1 << 12, FRocketDash = 1 << 13, FNoPower = 1 << 14;
        /// <summary>标志的第 8 至 10 位：体型缩小了几档（0 没缩，7 缩到最小；肉鸽范围 6 级）。</summary>
        public const int SizeShift = 8, SizeSteps = 7;
        public const float SizeMin = 0.69f; // 7 档对应的体型倍数：体积 1/3 的立方根
        /// <summary>
        /// 快照里按种类分段的实体种类个数：有身体的三种（玩家、机器人、怪物），按 EntityKind 的次序。
        /// 建筑（EntityKind.Structure，排在它们后面）不在其中：它不会动，耐久在对局状态段里（WritePve）。
        /// </summary>
        public static readonly int KindCount = (int)EntityKind.Structure;

        /// <summary>
        /// 玩家运动状态（MotorState 的全部字段）在线上的唯一写法；ReadMotor 是唯一读法。服务器写快照、客户端读快照都调这两个函数。
        /// 计时器按线上宽度截断：超过宽度的值在客户端读出来与服务器不同，校正时会被当作“预测不一致”。
        /// </summary>
        public static void WriteMotor(ref W w, in MotorState m)
        {
            w.U8(m.Room); w.F32(m.Pos.X); w.F32(m.Pos.Z); w.F32(m.Vel.X); w.F32(m.Vel.Z); w.F32(m.Facing);
            w.U16(m.DodgeCd); w.U8(m.InvulnLeft); w.U8(m.DashLeft); w.U8(m.AttackCd); w.U16(m.SafeLeft);
            w.F32(m.DashDir.X); w.F32(m.DashDir.Z); w.U8(m.Heat);
            w.U8(m.StallLeft); w.U16(m.LungeCd); w.F32(m.DashSpeed); w.U8(m.Ammo);
            w.F32(m.Y); w.F32(m.VelY); w.F32(m.PeakY); w.U8(m.Flight); w.U8(m.HangLeft); w.U8((m.DashFloat ? 1 : 0) | (m.Hover ? 2 : 0) | (m.FlipInvert ? 4 : 0) | ((m.Warps & MotorState.WarpMask) << 3)); w.F32(m.DashVelY);
            w.U8(m.StaggerLeft); w.U8(m.PendStagger); w.U32(m.PendStaggerSeq); w.U8(m.ChargeTicks);
            w.U8((m.Momentum & 3) | (m.LastAct << 2)); w.U8(Math.Min(255, m.ChainLeft));
            w.U8(m.WindLeft); w.U8((m.WindHeavy ? 1 : 0) | (m.WindLungeTarget ? 2 : 0) | (m.Bursting ? 4 : 0) | (m.Chute ? 8 : 0) | (m.NoPower ? 16 : 0) | (m.RocketJump ? 32 : 0)); w.U8(m.WindLunge); w.F32(m.WindLungePitch); w.U8(m.BurstLeft); w.U8(m.GlideLeft);
            w.U8(m.RogSpeed); w.U8(m.AttrSpeed); w.U8(m.FlaskLeft); w.U8(m.FlaskCharges); w.U8(m.SpinLeft); w.U8(m.Slow);
        }

        public static MotorState ReadMotor(ref R r)
        {
            var m = new MotorState();
            m.Room = (byte)r.U8(); m.Pos = new Vec2(r.F32(), r.F32()); m.Vel = new Vec2(r.F32(), r.F32()); m.Facing = r.F32();
            m.DodgeCd = r.U16(); m.InvulnLeft = r.U8(); m.DashLeft = r.U8(); m.AttackCd = r.U8(); m.SafeLeft = r.U16();
            m.DashDir = new Vec2(r.F32(), r.F32()); m.Heat = (byte)r.U8();
            m.StallLeft = r.U8(); m.LungeCd = r.U16(); m.DashSpeed = r.F32(); m.Ammo = (byte)r.U8();
            m.Y = r.F32(); m.VelY = r.F32(); m.PeakY = r.F32(); m.Flight = (byte)r.U8(); m.HangLeft = r.U8();
            int fl = r.U8(); m.DashFloat = (fl & 1) != 0; m.Hover = (fl & 2) != 0; m.FlipInvert = (fl & 4) != 0; m.Warps = (byte)((fl >> 3) & MotorState.WarpMask);
            m.DashVelY = r.F32();
            m.StaggerLeft = r.U8(); m.PendStagger = r.U8(); m.PendStaggerSeq = r.U32(); m.ChargeTicks = r.U8();
            int mo = r.U8(); m.Momentum = (byte)(mo & 3); m.LastAct = (byte)(mo >> 2);
            m.ChainLeft = r.U8();
            m.WindLeft = r.U8();
            int wf = r.U8(); m.WindHeavy = (wf & 1) != 0; m.WindLungeTarget = (wf & 2) != 0; m.Bursting = (wf & 4) != 0; m.Chute = (wf & 8) != 0; m.NoPower = (wf & 16) != 0; m.RocketJump = (wf & 32) != 0;
            m.WindLunge = (byte)r.U8(); m.WindLungePitch = r.F32(); m.BurstLeft = r.U8(); m.GlideLeft = r.U8();
            m.RogSpeed = (byte)r.U8(); m.AttrSpeed = (byte)r.U8(); m.FlaskLeft = (byte)r.U8(); m.FlaskCharges = (byte)r.U8(); m.SpinLeft = (byte)r.U8(); m.Slow = (byte)r.U8();
            return m;
        }

        // ------------------------------------------------------------------ 规则集的身份：名字 + MatchParams
        // 握手里只发这些；客户端用服务器开局时的同一个函数（MatchRuleSet.Create）造出规则集，不再逐个字段抄。

        public static void WriteRuleSet(ref W w, MatchRuleSet rules)
        {
            var p = rules.Params;
            w.Str(rules.Name);
            w.U32((uint)p.Seed); w.U16(p.Monsters); w.U8(p.DynamicJoin ? 1 : 0); w.F32(p.LagCompMaxMs); w.F32(p.RoundSec); w.U16(p.RoundsPerTerrain);
            w.U8((int)p.Landform); w.U32((uint)p.TerrainSeed); w.U8(p.CivLevel); w.U8(p.Party);
            if (p.Tuning.Length > 255) throw new InvalidOperationException(p.Tuning.Length + " tuning entries do not fit the welcome message (at most 255)");
            w.U8(p.Tuning.Length); for (int k = 0; k < p.Tuning.Length; k++) w.Str(p.Tuning[k]);
        }

        /// <summary>名字不认识时 MatchRuleSet.Create 报错（服务器与客户端不是同一版代码）。</summary>
        public static MatchRuleSet ReadRuleSet(ref R r)
        {
            string name = r.Str();
            var p = new MatchParams();
            p.Seed = (int)r.U32(); p.Monsters = r.U16(); p.DynamicJoin = r.U8() != 0; p.LagCompMaxMs = r.F32(); p.RoundSec = r.F32(); p.RoundsPerTerrain = r.U16();
            int landform = r.U8();
            if (!Enum.IsDefined(typeof(Landform), (byte)landform)) throw new ProtocolException("welcome names landform " + landform + ", which this client does not know");
            p.Landform = (Landform)landform; p.TerrainSeed = (int)r.U32(); p.CivLevel = r.U8(); p.Party = r.U8();
            p.Tuning = new string[r.U8()]; for (int k = 0; k < p.Tuning.Length; k++) p.Tuning[k] = r.Str();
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

        // ------------------------------------------------------------------ 由地貌生成的地形：不传高度数据，只传“是哪一张”与当前水位
        // SLandform：u8 地貌、f32 边长、u32 种子、f32 水位、u32 堡垒还在的建筑（Terrain.FortBuildingMask，位掩码）。有建筑被毁时同样重发这一条。
        // （原）SLandform：u8 地貌、f32 边长、u32 种子、f32 水位。客户端用同一段生成代码（Terrain.LoadLandform）造出逐位相同的高度场；
        // 水位变化（潮汐、暴雨）时服务器重发这一条，客户端只改水位。

        public static void WriteLandform(ref W w, MatchRuleSet rules, Terrain t)
        {
            w.U8(SLandform); w.U8((int)rules.Landform); w.F32(rules.ArenaSize); w.U32((uint)rules.TerrainSeed); w.F32(t.WaterLevel); w.U32((uint)(t.HasFort ? t.FortBuildingMask : 0));
        }

        public static LandformHeader ReadLandform(ref R r)
        {
            var h = new LandformHeader();
            h.Landform = r.U8(); h.Size = r.F32(); h.Seed = (int)r.U32(); h.WaterLevel = r.F32(); h.FortBuildings = (int)r.U32();
            return h;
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
        // 位置按场地边长量化成 u16（768 米场地约 1.2 厘米一格），高度按厘米量化成 u16（零点偏移 100 米，见 QHeight）；超出范围的贴到边上。

        static int QPos(float v, float arenaSize)
        {
            if (float.IsNaN(v)) throw new InvalidOperationException("snapshot: a position is NaN");
            float q = v * (65535f / arenaSize);
            return q <= 0f ? 0 : q >= 65535f ? 65535 : (int)q;
        }

        static float DPos(int q, float arenaSize) { return q * (arenaSize / 65535f); }

        /// <summary>高度按厘米量化成 u16，零点在 HeightBiasCm：能表示 -100 米到 555 米（河床、海底在 0 以下）。超出范围的贴到边上。</summary>
        public const int HeightBiasCm = 10000;

        static int QHeight(float y)
        {
            if (float.IsNaN(y)) throw new InvalidOperationException("snapshot: a height is NaN");
            double q = Math.Floor(y * 100f) + HeightBiasCm;
            return q <= 0 ? 0 : q >= 65535 ? 65535 : (int)q;
        }

        static float DHeight(int q) { return (q - HeightBiasCm) * 0.01f; }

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
                w.U8(fw.FocusSec > 0f ? (int)Math.Min(255f, 255f * sim.FocusShown(viewer) / (fw.FocusSec * rules.TickHz)) : 0); // 激光聚焦进度
                w.F32(sim.E[viewer].Shield); w.U8(sim.E[viewer].Alive ? 1 : 0);
                w.U16(sim.E[viewer].Alive ? 0 : Math.Min(65535, Math.Max(0, sim.E[viewer].RespawnTick - sim.Tick)));
            }
            else { w.U32(0); w.U32(0); w.U8(0); }

            w.U16(sim.RoundIndex); w.U16(sim.RoundTicksLeft);
            int tt = sim.TicksUntilTerrainChange;
            w.U32(tt < 0 ? 0xFFFFFFFFu : (uint)tt); w.U8(sim.TerrainIndex);
            // v65 内部关卡：全队开到的检查点（加 1，0 是起点）、按下停止按钮的人（加 1，0 是还没有）——中途进来的人靠它知道进度（ARC-R190、R201）
            // v66：停止按钮的保护罩还在不在（终点区里有没有守卫，ARC-R206）
            if (rules.Inner.Enabled) { w.U8(sim.InnerCheckpoint + 1); w.U16(sim.InnerClearedBy < 0 ? 0 : sim.InnerClearedBy + 1); w.U8(sim.InnerCoverUp ? 1 : 0); }
            // v83 堡垒的门（ARC-R305）：开着的门的位掩码。有堡垒的局才有；客户端按它开关门，预测走同一份方块体
            if (rules.HasFortress) w.U32((uint)sim.Terrain.FortDoorOpen);
            // v67 从外面闯进内部世界（ARC-R210、R212、R214）：正在入口旁边倒计时的人与此刻在里面的人，一人一行——实体编号、饼图走了几成（0 到 255）、在哪一栋里面（加 1，0 是不在）
            if (rules.Infiltration.Mode != InfiltrationMode.None)
            {
                int n = 0;
                for (int q = 0; q < sim.InnerAway.Length; q++) if (sim.InnerAway[q] >= 0 || sim.InfiltrateAt[q] >= 0) n++;
                w.U8(n);
                for (int q = 0; q < sim.InnerAway.Length; q++)
                {
                    if (sim.InnerAway[q] < 0 && sim.InfiltrateAt[q] < 0) continue;
                    w.U16(sim.SlotEntity[q]); w.U8((int)Math.Round(255f * sim.InfiltrateProgress01(q))); w.U8(sim.InnerAway[q] + 1);
                }
            }

            bool[] vis = viewerFaction >= 0 ? sim.Vis[viewerFaction] : null;
            int eyeRoom = viewer >= 0 ? sim.E[viewer].M.Room : Terrain.MainRoom; // 远近按看的人所在的房间量；别的房间里的一律算远
            var shape = sim.Terrain.ShapeOf(eyeRoom);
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
                        bool near = viewer >= 0 && sim.E[i].M.Room == eyeRoom && shape.Delta(eye, sim.E[i].M.Pos).LenSq <= near2;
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
                    if (viewer >= 0 && sim.Proj[p].Owner != viewer && sim.Proj[p].Lock != viewer && (sim.Proj[p].Room != eyeRoom || shape.Delta(eye, sim.Proj[p].Pos).LenSq > near2) && !sim.TracerShownTo(p, viewer)) continue;
                    w.U16(sim.Proj[p].Id); w.U8(sim.Proj[p].Room);
                    w.U16(QPos(sim.Proj[p].Pos.X, rules.ArenaSize)); w.U16(QPos(sim.Proj[p].Pos.Z, rules.ArenaSize)); w.U16(QHeight(sim.Proj[p].Y));
                    float a = (float)Math.Atan2(sim.Proj[p].Vel.Z, sim.Proj[p].Vel.X); if (a < 0) a += 6.28318548f;
                    w.U16((int)(a * (65536f / 6.28318548f)) & 0xFFFF);
                    w.U8(sim.Proj[p].Weapon); w.U16(sim.Proj[p].Owner); w.U16(sim.Proj[p].Lock >= 0 ? sim.Proj[p].Lock : NoEntity);
                    n++;
                }
                w.PatchU16(countAt, n);
            }

            if (events != null) WriteEvents(ref w, events, viewer, rules.ArenaSize); else w.U16(0);
            if (rules.Inner.Enabled) WriteMech(ref w, sim);
            if (rules.Pve.Active)
            {
                bool full = turn % rules.Pve.StateEverySnapshots == 0;
                WritePve(ref w, sim, full);
                if (full && sim.GrowthOn) WriteGrowth(ref w, sim, viewer);
            }
            else if (sim.GrowthOn)
            {
                // 开了局内成长的 PvP 对局（协议 38 起）：没有 PvE 对局状态段，成长段自己带一个“这一次带不带”的字节，节奏与 PvE 相同
                bool full = turn % rules.Pve.StateEverySnapshots == 0;
                w.U8(full ? 1 : 0);
                if (full) WriteGrowth(ref w, sim, viewer);
            }
        }

        // ------------------------------------------------------------------ PvE 对局状态段：只有开了 PvE 对局的规则集的快照带它，在事件段后面
        // u8 这一次带不带（每 StateEverySnapshots 次快照带一次）。带的时候：
        //   u8 阶段（PvePhase）、u16 剩余 tick、u16 在场小怪、u16 击杀的土著、u8 已出场的精英、u8 捕获的能源动物、u8 在场的机器人、u8 车间里待发的；
        //   8 × u8 象限耐久（0 到 255）；u16 u16 信标位置；
        //   u8 地貌事件标志（1 飓风 2 暴雨已发生 4 顶已破 8 沙脊连通）、u8 沙虫阶段（ZoneStage）、u16 u16 事件位置（飓风中心；沙虫的虫头）；
        //   u16 首领实体（不在场为 NoEntity）、u16 首领血量（0 到 65535）、u8 部位数、每个部位 u8（高 2 位：阶段；低 6 位：这一阶段的进度 0 到 63）；
        //   u8 能源动物数、每只 u16 实体 + u8 捕获进度（0 到 255）。
        public const int ZoneHurricane = 1, ZoneFlooded = 2, ZoneRoofBroken = 4, ZoneLandBridges = 8;

        // 内部关卡的机关（协议 52；箱子也带三个 f32：它的位置）：u8 件数；每件 u8 状态；受控的平台再带 u32：它在这一个 tick 的轨迹时间；钥匙再带三个 f32：它此刻在哪。没有机关的关卡件数为 0。
        static void WriteMech(ref W w, Simulation sim)
        {
            var parts = sim.Terrain.Mech;
            int n = parts == null ? 0 : parts.Length;
            w.U8(n);
            for (int k = 0; k < n; k++)
            {
                w.U8(sim.MechState[k]);
                if (parts[k].Kind == MechKind.Platform) w.U32((uint)sim.Terrain.MoverPhase(parts[k].Mover, sim.Tick));
                if (parts[k].Kind == MechKind.Seesaw) { w.U32((uint)sim.Terrain.MoverPhase(parts[k].Mover, sim.Tick)); w.U32((uint)sim.Terrain.MoverPhase(parts[k].Mover2, sim.Tick)); }
                if (parts[k].Kind == MechKind.Shooter) { float[] shots = sim.Terrain.ShotsOf(k); for (int a = 0; a < Terrain.ShotSlots; a++) w.F32(shots[a]); }
                if (parts[k].Kind == MechKind.Key) { w.F32(sim.KeyAt[k].X); w.F32(sim.KeyAt[k].Y); w.F32(sim.KeyAt[k].Z); }
                if (parts[k].Kind == MechKind.Crate) { var c = sim.Terrain.FreePos[parts[k].Mover]; w.F32(c.X); w.F32(c.Y); w.F32(c.Z); }
            }
        }

        /// <summary>读机关的状态并套到客户端自己的地形上（门开没开、平台走到哪），这样预测与服务器用的是同一份。tick：这张快照的 tick。</summary>
        public static void ReadMech(ref R r, Terrain t, int tick, ref byte[] state, ref Vec3[] keyAt)
        {
            int n = r.U8();
            if (n == 0) return;
            if (t == null || t.Mech == null || t.Mech.Length != n) throw new InvalidOperationException("the snapshot carries " + n + " mechanism parts but this client's level has " + (t == null || t.Mech == null ? 0 : t.Mech.Length));
            if (state == null || state.Length != n) { state = new byte[n]; keyAt = new Vec3[n]; }
            int doors = 0;
            for (int k = 0; k < n; k++)
            {
                state[k] = (byte)r.U8();
                if (t.Mech[k].Kind == MechKind.Door && state[k] != 0) doors |= 1 << k;
                if (t.Mech[k].Kind == MechKind.Platform)
                {
                    int phase = (int)r.U32(); bool on = state[k] != 0;
                    int rate = t.Mech[k].Return ? (on ? 1 : -1) : (on ? 1 : 0);   // 与 Simulation.StepMech 同一条规则
                    var d = t.Drive[t.Mech[k].Mover];
                    // 只在与自己推算的不一样时才改：一样的话不动它，免得把“上一个 tick 在哪”冲掉
                    if (d.Rate != rate || t.MoverPhase(t.Mech[k].Mover, tick) != phase) t.SetMoverDrive(t.Mech[k].Mover, phase, tick, rate, rate);
                }
                if (t.Mech[k].Kind == MechKind.Seesaw)
                {
                    // 跷跷板的两头：状态减 1 是这一头的速率，另一头相反（与 Simulation.StepMech 同一条规则）
                    int ph1 = (int)r.U32(), ph2 = (int)r.U32(), rate = state[k] - 1;
                    if (t.Drive[t.Mech[k].Mover].Rate != rate || t.MoverPhase(t.Mech[k].Mover, tick) != ph1) t.SetMoverDrive(t.Mech[k].Mover, ph1, tick, rate, rate);
                    if (t.Drive[t.Mech[k].Mover2].Rate != -rate || t.MoverPhase(t.Mech[k].Mover2, tick) != ph2) t.SetMoverDrive(t.Mech[k].Mover2, ph2, tick, -rate, -rate);
                }
                if (t.Mech[k].Kind == MechKind.Shooter) { float[] shots = t.ShotsOf(k); for (int a = 0; a < Terrain.ShotSlots; a++) shots[a] = r.F32(); }
                if (t.Mech[k].Kind == MechKind.Key) keyAt[k] = new Vec3(r.F32(), r.F32(), r.F32());
                if (t.Mech[k].Kind == MechKind.Crate) t.SetFree(t.Mech[k].Mover, new Vec3(r.F32(), r.F32(), r.F32()));   // 箱子回到服务器说的位置；之后把还没确认的输入重放一遍（ClientCore）
            }
            t.SetDoorsOpen(doors);
            int zones = 0;
            for (int k = 0; k < t.Mech.Length; k++) if (t.Mech[k].IsZone && state[k] != 0) zones |= 1 << k;
            t.ZonesOn = zones;
        }

        static void WritePve(ref W w, Simulation sim, bool full)
        {
            w.U8(full ? 1 : 0);
            if (!full) return;
            var rules = sim.Rules;
            int f = rules.Pve.Defenders, robots = 0;
            for (int i = sim.Pods[f].First; i < sim.Pods[f].First + rules.Pods.TotalUnits; i++) if (sim.E[i].Alive) robots++;
            w.U8((int)sim.Phase); w.U16(sim.MatchTicksLeft); w.U16(sim.MonstersAlive); w.U16(Math.Min(65535, sim.NativeKills));
            w.U8(sim.ElitesSpawned); w.U8(Math.Min(255, sim.AnimalsCaptured)); w.U8(robots); w.U8(sim.Pods[f].Waiting);
            float octFull = rules.Units[MatchRuleSet.UnitFortBuilding].MaxShield;
            w.U8(sim.Terrain.FortBuildings);   // 外墙有几栋由围墙的蓝图决定，不是固定的八个
            for (int k = 0; k < sim.Terrain.FortBuildings; k++) { w.U8((int)Math.Ceiling(255f * sim.E[sim.FortBuildingEntity(k)].Shield / octFull)); w.U8((int)sim.FortDown[k]); w.U8((int)Math.Round(255f * sim.FortArmDeploy01(k))); }
            w.U32((uint)sim.FortRepairMask);   // 正在修的建筑（ARC-R328）
            w.U16((int)Math.Min(65535f, sim.PowerSupply)); w.U16((int)Math.Min(65535f, sim.PowerDemand));
            w.U16(QPos(sim.Beacon[f].X, rules.ArenaSize)); w.U16(QPos(sim.Beacon[f].Z, rules.ArenaSize));
            w.U8((sim.HurricaneOn ? ZoneHurricane : 0) | (sim.Flooded ? ZoneFlooded : 0) | (sim.RoofBroken ? ZoneRoofBroken : 0) | (sim.LandBridges ? ZoneLandBridges : 0));
            w.U8((int)sim.WormStage);
            Vec2 at = sim.HurricaneOn ? sim.HurricanePos : new Vec2(sim.WormHeadX, sim.WormCentreX);
            w.U16(QPos(at.X, rules.ArenaSize)); w.U16(QPos(at.Z, rules.ArenaSize));
            int boss = sim.BossEntity;
            bool bossHere = sim.E[boss].Alive;
            var bossDef = rules.Units[sim.E[boss].Unit];
            float bossFull = sim.MaxShieldOf(boss); // 首领的护盾随人数变（PVE-97）
            w.U16(bossHere ? boss : NoEntity); w.U16(bossHere ? (int)(65535f * sim.E[boss].Shield / bossFull) : 0);
            w.U8(bossDef.Parts.Length);
            for (int k = 0; k < bossDef.Parts.Length; k++)
            {
                var st = sim.Parts[boss][k];
                float done = st.Stage == PartState.Intact ? st.BreakDamage / (bossDef.Parts[k].BreakFraction * bossFull)
                           : st.Stage == PartState.Broken && bossDef.Parts[k].SeverFraction > 0f ? st.SeverDamage / (bossDef.Parts[k].SeverFraction * bossFull) : 0f;
                w.U8((st.Stage << 6) | (int)Math.Min(63f, 63f * done));
            }
            int countAt = w.N; w.U8(0);
            int n = 0;
            for (int i = sim.AnimalFirst; i < sim.AnimalFirst + sim.AnimalSlots; i++)
            {
                float prog = sim.AnimalProgress(i);
                if (prog < 0f) continue;
                w.U16(i); w.U8((int)Math.Min(255f, 255f * prog));
                n++;
            }
            w.B[countAt] = (byte)n;
        }

        // ------------------------------------------------------------------ 局内成长段：开了成长的规则集里，跟在带内容的 PvE 对局状态段后面（同样每秒 5 次）
        //   u8 带不带观看者自己的成长状态（观战时不带）。带的时候：u8 副武器（255 为没有）、u8 现有次数、u16 离下一次充好还有多少 tick（0 为没在充）、
        //     3 × u8 主武器三个维度的等级、3 × u8 副武器的、u8 带着的元素（按维度的位）、u16 能量站增益还剩多少 tick；
        //   u8 地上的元素数，每个 u8 房间、u16 X、u16 Z、u8 维度；
        //   u8 场上的副武器实体数，每个 u8 种类、u16 性质（ObjFlags）、u8 阵营、u8 房间、u16 X、u16 Z、u8 朝向、u16 半径（厘米；烟是此刻散到的半径）、u8 护盾比例、u16 宽度（厘米）、u8 弯过的角度（255 为一整圈）、
        //     u16 还剩多少 tick（三角雷：离爆炸；别的：离消失；65535 为不会自己消失）；
        //   u8 素材种数，每种 u16 这一局掉了多少份。

        static void WriteGrowth(ref W w, Simulation sim, int viewer)
        {
            var rules = sim.Rules;
            int q = viewer >= 0 ? sim.SlotOf[viewer] : -1;
            w.U8(q >= 0 ? 1 : 0);
            if (q >= 0)
            {
                w.U8(sim.SecKind[q] < 0 ? 255 : sim.SecKind[q]); w.U8(sim.SecCharges[q]);
                w.U16(sim.SecReadyTick[q] == 0 ? 0 : Math.Min(65535, Math.Max(1, sim.SecReadyTick[q] - sim.Tick)));
                for (int d = 0; d < Rog.Dims; d++) w.U8(sim.RogMain[q][d]);
                for (int d = 0; d < Rog.Dims; d++) w.U8(sim.RogSec[q][d]);
                int carry = 0;
                for (int d = 0; d < Rog.Dims; d++) if (sim.Carry[q][d]) carry |= 1 << d;
                w.U8(carry);
                w.U16(Math.Min(65535, Math.Max(0, sim.BuffUntilTick[q] - sim.Tick)));
                // 自己的装备属性（五种）、能不能在这里换装、换装冷却还剩多少 tick、身上三种状态各还剩多少 tick（0 为没有）
                for (int a = 0; a < Attr.Count; a++) w.U8(sim.Attrs[q][a]);
                w.U8(sim.CanSwitchHere(viewer) ? 1 : 0);
                w.U16(Math.Min(65535, Math.Max(0, sim.SwitchReadyTick[q] - sim.Tick)));
                for (int k = 0; k < (int)StatusKind.Count; k++) w.U16(Math.Min(65535, Math.Max(0, sim.Status[k][viewer].UntilTick - sim.Tick)));
            }
            w.U8(sim.PickupCount);
            for (int k = 0; k < sim.PickupCount; k++)
            {
                w.U8(sim.Pickups[k].Room); w.U16(QPos(sim.Pickups[k].Pos.X, rules.ArenaSize)); w.U16(QPos(sim.Pickups[k].Pos.Z, rules.ArenaSize)); w.U8(sim.Pickups[k].Dim);
                // v39：素材带这一堆的份数，装备带清单里的序号
                if (sim.Pickups[k].Dim == Pickup.Gear) w.U16(sim.Pickups[k].Item);
                else if (sim.Pickups[k].IsMaterial) w.U8(sim.Pickups[k].Count);
            }
            // 敌方隐形、还没被自己一方的真眼发现过的实体不下发（GDD-03-R012.2）
            // 例外：正在拉着这名玩家的引力雷，即使他看不见也下发（标上 Unseen，客户端不画）——他的移动预测要用它，否则被拉动只能靠校正，画面一顿一顿（用户 2026-12-10：引力是持续牵引）
            int vf = viewer >= 0 ? sim.E[viewer].Faction : -1, shown = 0;
            for (int k = 0; k < sim.ObjectCount; k++) if (sim.ObjectSentTo(viewer, vf, in sim.Objects[k])) shown++;
            w.U8(shown);
            for (int k = 0; k < sim.ObjectCount; k++)
            {
                var o = sim.Objects[k];
                if (!sim.ObjectSentTo(viewer, vf, in o)) continue;
                if (!sim.ObjectVisibleTo(vf, in o)) o.Flags |= ObjFlags.Unseen;
                float fa = o.Facing % 6.28318548f; if (fa < 0) fa += 6.28318548f;
                float radius = o.Kind == SecondaryKind.Smoke ? sim.SmokeRadius(in o) : o.Radius;
                int end = o.DieTick;
                w.U8((int)o.Kind); w.U16((int)o.Flags); w.U8(o.Faction); w.U8(o.Room); w.U16(QPos(o.Pos.X, rules.ArenaSize)); w.U16(QPos(o.Pos.Z, rules.ArenaSize));
                w.U8((int)(fa * (256f / 6.28318548f)) & 255); w.U16((int)Math.Min(65535f, radius * 100f));
                w.U8(o.MaxHp > 0f ? (int)Math.Ceiling(255f * Math.Max(0f, o.Hp) / o.MaxHp) : 0);
                w.U16((int)Math.Min(65535f, o.Width * 100f)); w.U8((int)Math.Round(255f * o.Arc / 6.28318548f));
                w.U16(end == int.MaxValue ? 65535 : Math.Min(65534, Math.Max(0, end - sim.Tick)));
                // 实体半径、引力范围、身体中心离地多高，各 u8、单位 0.1 米：客户端预测玩家被掩体挡住、被引力拉动要用前两项，画头顶的真眼用第三项
                w.U8((int)Math.Min(255f, (float)Math.Round(o.Body * 10f))); w.U8((int)Math.Min(255f, (float)Math.Round(o.Gravity * 10f))); w.U8((int)Math.Min(255f, (float)Math.Round(o.Lift * 10f)));
                // 放它的那个人用的机体：残影照着这个模型画（ROG-07）。主人不在了记 255
                w.U8(o.Owner >= 0 && o.Owner < sim.Count ? sim.E[o.Owner].Unit : 255);
                // 它立在多高（厘米，带符号）：有顶面的物理掩体，客户端要用它预测“站上去”（ARC-R104）
                w.U16((ushort)(short)Math.Max(-32768f, Math.Min(32767f, (float)Math.Round(o.Y * 100f))));
            }
            // v40：自己背包里的素材（谁捡归谁，没有全队合计，EQP-65）；观战的没有背包，全是 0
            int vq = viewer >= 0 ? sim.SlotOf[viewer] : -1;
            w.U8(sim.Rules.Materials.Length);
            for (int k = 0; k < sim.Rules.Materials.Length; k++) w.U16(vq >= 0 ? Math.Min(65535, sim.MaterialsOf[vq][k]) : 0);
            // v43：自己还剩几个肉鸽升级道具；战术小队的目标（每方的船、占旗的累计、离决战还有多久）
            w.U8(vq >= 0 && sim.UpgradeItems != null ? Math.Min(255, sim.UpgradeItems[vq]) : 0);
            bool squad = rules.Squad.Active;
            w.U8(squad ? 1 : 0);
            if (squad)
            {
                int hz = rules.TickHz;
                w.U8(sim.ShipEntity.Length);
                for (int f = 0; f < sim.ShipEntity.Length; f++)
                {
                    int ship = sim.ShipEntity[f];
                    w.U16(ship >= 0 ? ship : NoEntity);
                    w.U8(ship >= 0 && sim.E[ship].Alive ? (int)Math.Ceiling(255f * sim.E[ship].Shield / sim.MaxShieldOf(ship)) : 0);
                    w.U16(Math.Min(65535, sim.FlagHeldTicks[f] / hz));
                }
                w.U8(sim.FlagHolder >= 0 ? sim.FlagHolder : 255);
                w.U16(QPos(sim.FlagPos.X, rules.ArenaSize)); w.U16(QPos(sim.FlagPos.Z, rules.ArenaSize));
                w.U8(sim.Showdown ? 1 : 0);
                w.U16(Math.Min(65535, (sim.TicksToShowdown + hz - 1) / hz));
                // v45：分出胜负了没有、谁赢、怎么赢的（结算画面用；中途进来的人也看得到）
                w.U8(sim.Ended && sim.Winner >= 0 ? sim.Winner : 255); w.U8((int)sim.WonBy);
                // v46：看的人那一方的出生点在哪、他自己选的是第几个（SQD-11）；观战的没有
                var pts = vf >= 0 && vf < sim.SquadSpawns.Length ? sim.SquadSpawns[vf] : null;
                w.U8(pts != null ? pts.Length : 0);
                if (pts != null) { for (int k = 0; k < pts.Length; k++) { w.U16(QPos(pts[k].X, rules.ArenaSize)); w.U16(QPos(pts[k].Z, rules.ArenaSize)); } w.U8(vq >= 0 ? sim.SpawnChoice[vq] : 0); }
            }
        }

        /// <summary>读局内成长段（紧跟在带内容的 PvE 对局状态段后面，只有开了成长的规则集有）。</summary>
        public static void ReadGrowth(ref R r, float arenaSize, ref GrowthView v)
        {
            v.Own = r.U8() != 0;
            if (v.Main == null) { v.Main = new int[Rog.Dims]; v.Sec = new int[Rog.Dims]; v.Carry = new bool[Rog.Dims]; }
            if (v.Own)
            {
                int kind = r.U8();
                v.SecKind = kind == 255 ? -1 : kind; v.Charges = r.U8(); v.ReadyTicks = r.U16();
                for (int d = 0; d < Rog.Dims; d++) v.Main[d] = r.U8();
                for (int d = 0; d < Rog.Dims; d++) v.Sec[d] = r.U8();
                int carry = r.U8();
                for (int d = 0; d < Rog.Dims; d++) v.Carry[d] = (carry & (1 << d)) != 0;
                v.BuffTicks = r.U16();
                if (v.Attrs == null) { v.Attrs = new int[Attr.Count]; v.StatusTicks = new int[(int)StatusKind.Count]; }
                for (int a = 0; a < Attr.Count; a++) v.Attrs[a] = r.U8();
                v.CanSwitch = r.U8() != 0; v.SwitchTicks = r.U16();
                for (int k = 0; k < (int)StatusKind.Count; k++) v.StatusTicks[k] = r.U16();
            }
            v.Pickups = r.U8();
            if (v.PickupPos == null || v.PickupPos.Length < v.Pickups) { v.PickupPos = new Vec2[Math.Max(16, v.Pickups)]; v.PickupRoom = new byte[v.PickupPos.Length]; v.PickupDim = new byte[v.PickupPos.Length]; v.PickupExtra = new ushort[v.PickupPos.Length]; }
            for (int k = 0; k < v.Pickups; k++)
            {
                v.PickupRoom[k] = (byte)r.U8(); v.PickupPos[k] = new Vec2(DPos(r.U16(), arenaSize), DPos(r.U16(), arenaSize)); v.PickupDim[k] = (byte)r.U8();
                v.PickupExtra[k] = v.PickupDim[k] == Pickup.Gear ? (ushort)r.U16() : v.PickupDim[k] >= Pickup.MaterialBase ? (ushort)r.U8() : (ushort)1;
            }
            v.Objects = r.U8();
            if (v.Obj == null || v.Obj.Length < v.Objects) v.Obj = new ObjectView[Math.Max(16, v.Objects)];
            for (int k = 0; k < v.Objects; k++)
            {
                var o = new ObjectView();
                int kind = r.U8();
                // 场上实体的种类：五种副武器，加上不是副武器的那些（残影）。在 Unity 里试玩时发现原来只认到能量站，残影一出现客户端就报协议错误
                if (!Enum.IsDefined(typeof(SecondaryKind), (byte)kind)) throw new ProtocolException("growth state names field object kind " + kind + ", which this client does not know");
                o.Kind = (SecondaryKind)kind; o.Flags = (ObjFlags)r.U16(); o.Faction = r.U8(); o.Room = r.U8();
                o.Pos = new Vec2(DPos(r.U16(), arenaSize), DPos(r.U16(), arenaSize));
                o.Facing = r.U8() * (6.28318548f / 256f); o.Radius = r.U16() * 0.01f; o.Hp01 = r.U8() / 255f;
                o.Width = r.U16() * 0.01f; o.Arc = r.U8() * (6.28318548f / 255f); o.TicksLeft = r.U16();
                o.Body = r.U8() * 0.1f; o.Gravity = r.U8() * 0.1f; o.Lift = r.U8() * 0.1f;
                o.OwnerUnit = r.U8();
                o.Y = (short)r.U16() * 0.01f;
                v.Obj[k] = o;
            }
            int mats = r.U8();
            if (v.Materials == null || v.Materials.Length != mats) v.Materials = new int[mats];
            for (int k = 0; k < mats; k++) v.Materials[k] = r.U16();
            v.UpgradeItems = r.U8();
            v.Squad = r.U8() != 0;
            if (v.Squad)
            {
                int factions = r.U8();
                if (v.Ship == null || v.Ship.Length != factions) { v.Ship = new int[factions]; v.Ship01 = new float[factions]; v.FlagHeldSec = new int[factions]; }
                for (int f = 0; f < factions; f++) { int ship = r.U16(); v.Ship[f] = ship == NoEntity ? -1 : ship; v.Ship01[f] = r.U8() / 255f; v.FlagHeldSec[f] = r.U16(); }
                int holder = r.U8(); v.FlagHolder = holder == 255 ? -1 : holder;
                v.FlagPos = new Vec2(DPos(r.U16(), arenaSize), DPos(r.U16(), arenaSize));
                v.Showdown = r.U8() != 0; v.ShowdownInSec = r.U16();
                int winner = r.U8(); v.SquadWinner = winner == 255 ? -1 : winner; v.SquadWonBy = (WinReason)r.U8();
                int spawns = r.U8();
                if (v.SpawnPoints == null || v.SpawnPoints.Length != spawns) v.SpawnPoints = new Vec2[spawns];
                for (int k = 0; k < spawns; k++) v.SpawnPoints[k] = new Vec2(DPos(r.U16(), arenaSize), DPos(r.U16(), arenaSize));
                v.SpawnChoice = spawns > 0 ? r.U8() : 0;
            }
            v.Seen = true;
        }

        /// <summary>读 PvE 对局状态段。这一次没带内容时 v 原样不动，返回 false。</summary>
        public static bool ReadPve(ref R r, float arenaSize, ref PveView v)
        {
            if (r.U8() == 0) return false;
            v.Phase = (PvePhase)r.U8(); v.TicksLeft = r.U16(); v.Monsters = r.U16(); v.Kills = r.U16();
            v.Elites = r.U8(); v.Captured = r.U8(); v.Robots = r.U8(); v.PodWaiting = r.U8();
            int walls = r.U8();
            if (v.FortBuilding01 == null || v.FortBuilding01.Length != walls) { v.FortBuilding01 = new float[walls]; v.FortDown = new BuildingDown[walls]; v.FortArmDeploy01 = new float[walls]; }
            for (int k = 0; k < walls; k++) { v.FortBuilding01[k] = r.U8() / 255f; v.FortDown[k] = (BuildingDown)r.U8(); v.FortArmDeploy01[k] = r.U8() / 255f; }
            v.FortRepairing = (int)r.U32();
            v.PowerSupply = r.U16(); v.PowerDemand = r.U16();
            v.Beacon = new Vec2(DPos(r.U16(), arenaSize), DPos(r.U16(), arenaSize));
            int flags = r.U8();
            v.Hurricane = (flags & ZoneHurricane) != 0; v.Flooded = (flags & ZoneFlooded) != 0; v.RoofBroken = (flags & ZoneRoofBroken) != 0; v.LandBridges = (flags & ZoneLandBridges) != 0;
            v.Worm = (ZoneStage)r.U8();
            v.ZonePos = new Vec2(DPos(r.U16(), arenaSize), DPos(r.U16(), arenaSize));
            int boss = r.U16();
            v.Boss = boss == NoEntity ? -1 : boss; v.Boss01 = r.U16() / 65535f;
            int parts = r.U8();
            if (v.PartStage == null || v.PartStage.Length != parts) { v.PartStage = new byte[parts]; v.Part01 = new float[parts]; }
            for (int k = 0; k < parts; k++) { int b = r.U8(); v.PartStage[k] = (byte)(b >> 6); v.Part01[k] = (b & 63) / 63f; }
            v.Animals = r.U8();
            if (v.AnimalId == null || v.AnimalId.Length < v.Animals) { v.AnimalId = new int[v.Animals]; v.Animal01 = new float[v.Animals]; }
            for (int k = 0; k < v.Animals; k++) { v.AnimalId[k] = r.U16(); v.Animal01[k] = r.U8() / 255f; }
            v.Seen = true;
            return true;
        }

        static readonly int[] NoInfiltration = new int[0]; static readonly float[] NoProgress = new float[0];
        /// <summary>inner：这一局是不是内部关卡；infiltration：这一局能不能从外面闯进内部世界（都是规则集说了算，写的一边按同一条件多写）。</summary>
        public static SnapshotHeader ReadSnapshotHeader(ref R r, bool inner = false, bool infiltration = false, bool fortress = false)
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
            h.InnerCheckpoint = -1; h.InnerClearedBy = -1; h.InnerCoverUp = false;
            if (inner) { h.InnerCheckpoint = r.U8() - 1; h.InnerClearedBy = r.U16() - 1; h.InnerCoverUp = r.U8() != 0; }
            if (fortress) h.FortDoors = (int)r.U32();
            h.InfEntity = NoInfiltration; h.InfProgress = NoProgress; h.InfBuilding = NoInfiltration;
            if (infiltration)
            {
                int n = r.U8();
                h.InfEntity = new int[n]; h.InfProgress = new float[n]; h.InfBuilding = new int[n];
                for (int k = 0; k < n; k++) { h.InfEntity[k] = r.U16(); h.InfProgress[k] = r.U8() / 255f; h.InfBuilding[k] = r.U8() - 1; }
            }
            return h;
        }

        /// <summary>
        /// 一个实体在快照里的一行：u16 编号、u16 标志、u8 单位、u8 阵营、u8 房间（隐形的为 0）、u16 X、u16 Z、u16 高度、u8 朝向、u8 护盾比例；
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
            if (!hidden && sim.E[i].M.Chute) flags |= FChute;
            if (!hidden && sim.E[i].M.RocketJump && sim.E[i].M.VelY > 0f) flags |= FRocketUp;
            if (!hidden && sim.E[i].M.DashLeft > 0 && sim.IsDriving(i)) flags |= FRocketDash;
            if (!hidden && sim.E[i].M.NoPower) flags |= FNoPower;
            if (!hidden) flags |= Math.Min(SizeSteps, Math.Max(0, (int)Math.Round((1f - sim.SizeOf(i)) / (1f - SizeMin) * SizeSteps))) << SizeShift;
            w.U16(i); w.U16(flags); w.U8(sim.E[i].Unit); w.U8(sim.E[i].Faction); w.U8(hidden ? 0 : sim.E[i].M.Room);
            w.U16(hidden ? 0 : QPos(sim.E[i].M.Pos.X, rules.ArenaSize)); w.U16(hidden ? 0 : QPos(sim.E[i].M.Pos.Z, rules.ArenaSize));
            w.U16(QHeight(hidden ? 0f : sim.E[i].M.Y));
            float fa = sim.E[i].M.Facing % 6.28318548f; if (fa < 0) fa += 6.28318548f;
            w.U8(hidden ? 0 : (int)(fa * (256f / 6.28318548f)) & 255);
            w.U8(hidden ? 0 : (int)Math.Min(255f, 255f * sim.E[i].Shield / sim.MaxShieldOf(i)));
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
                Size = 1f - ((flags >> SizeShift) & 7) / (float)SizeSteps * (1f - SizeMin),
                Chute = (flags & FChute) != 0, RocketUp = (flags & FRocketUp) != 0, RocketDash = (flags & FRocketDash) != 0, NoPower = (flags & FNoPower) != 0,
            };
            e.Unit = r.U8(); e.Faction = r.U8(); e.Room = r.U8();
            e.Pos = new Vec2(DPos(r.U16(), arenaSize), DPos(r.U16(), arenaSize));
            e.Y = DHeight(r.U16());
            e.Facing = r.U8() * (6.28318548f / 256f);
            e.Shield01 = r.U8() / 255f;
            if ((flags & FBeam) != 0) { int bt = r.U16(); e.Beam = true; e.BeamTarget = bt == NoEntity ? -1 : bt == BeamSweep ? -2 : bt; }
            if (kind == EntityKind.Player) { e.Kills = r.U16(); e.Deaths = r.U16(); e.RoundKills = r.U16(); }
            return e;
        }

        /// <summary>弹道的一行：u16 编号、u8 房间、u16 X、u16 Z、u16 高度、u16 方向、u8 武器、u16 发射者、u16 锁定的目标（NoEntity 为未锁定）。</summary>
        public static WireProjectile ReadProjectile(ref R r, float arenaSize)
        {
            var p = new WireProjectile();
            p.Id = r.U16(); p.Room = r.U8();
            p.Pos = new Vec2(DPos(r.U16(), arenaSize), DPos(r.U16(), arenaSize));
            p.Y = DHeight(r.U16());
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
        public int InnerCheckpoint, InnerClearedBy;   // 内部关卡（v65）：全队开到的检查点（-1 起点）、按下停止按钮的人（-1 还没有）
        public bool InnerCoverUp;                     // v66：停止按钮的保护罩还在（终点区里有守卫，ARC-R206）
        /// <summary>v67：正在入口旁边倒计时、或此刻在内部世界里的人（ARC-R210、R212）：实体、饼图走了几成（0 到 1）、在哪一栋里面（-1 不在）。</summary>
        public int[] InfEntity; public float[] InfProgress; public int[] InfBuilding;
        public int FortDoors;   // 开着的门（ARC-R305）；没有堡垒的局为 0
    }

    /// <summary>客户端眼里的 PvE 对局状态（Proto.ReadPve 填）：画对局时钟、堡垒象限、首领部位、地貌事件、能源动物的进度用。</summary>
    public struct PveView
    {
        public bool Seen;                 // 收到过至少一次
        public PvePhase Phase; public int TicksLeft, Monsters, Kills, Elites, Captured, Robots, PodWaiting;
        public float[] FortBuilding01;          // 每栋建筑的耐久比例；0 为已毁
        public BuildingDown[] FortDown;         // 每栋建筑不工作的原因（被毁、断电、被渗透）
        public float[] FortArmDeploy01;         // 每栋上的攻击组件展开了几成（0 收着、1 展开完；ARC-R300）
        public int FortRepairing;               // 正在修的建筑（位掩码；头上画维修标志，ARC-R328）
        public int PowerSupply, PowerDemand;    // 此刻的供电与耗电
        public Vec2 Beacon;
        public bool Hurricane, Flooded, RoofBroken, LandBridges; public ZoneStage Worm; public Vec2 ZonePos; // ZonePos：飓风中心；沙虫时 X 是虫头、Z 是这一轮那一段的中点（都是 x 坐标）
        public int Boss; public float Boss01; // 首领的实体（不在场为 -1）与血量比例
        public byte[] PartStage; public float[] Part01; // 首领各部位：PartState 的阶段，与这一阶段的进度
        public int Animals; public int[] AnimalId; public float[] Animal01;
    }

    /// <summary>场上的一个副武器实体在客户端眼里的样子（Proto.ReadGrowth 填）。</summary>
    public struct ObjectView
    {
        public SecondaryKind Kind; public ObjFlags Flags; public int Faction; public int Room; public Vec2 Pos;
        public float Facing, Radius, Hp01, Width, Arc;
        public float Y;                   // 它立在多高（精度 1 厘米）
        public float Body, Gravity, Lift; // 实体半径、引力范围、身体中心离地多高（精度 0.1 米）
        public int OwnerUnit;             // 放它的人用的机体（255 为不知道）：残影照着画
        public int TicksLeft;             // 三角雷：离爆炸；别的：离消失；65535 为不会自己消失
    }

    /// <summary>客户端眼里的局内成长（Proto.ReadGrowth 填）：自己的副武器与肉鸽等级、地上的元素、场上的副武器实体、这一局的素材清单。</summary>
    public struct GrowthView
    {
        public bool Seen, Own;
        public int SecKind, Charges, ReadyTicks, BuffTicks;   // SecKind：-1 为没带副武器
        public int[] Main, Sec; public bool[] Carry;          // 按维度（Rog.Range、Speed、Track）
        public int Pickups; public Vec2[] PickupPos; public byte[] PickupRoom; public byte[] PickupDim;
        public ushort[] PickupExtra;                          // 素材：这一堆的份数；装备：装备清单里的序号；其余为 1
        public int Objects; public ObjectView[] Obj;
        public int[] Materials;           // 自己背包里的素材，按 MatchRuleSet.Materials 的序号
        public int[] Attrs;               // 自己的五种装备属性各几级（按 Attr 的次序）
        public int UpgradeItems;          // 自己还剩几个肉鸽升级道具（战术小队开局发 15 个，SQD-02）
        // 战术小队的目标（SQD-03 至 05）：每方的船是哪个实体、还剩多少；每方占旗累计了几秒、此刻谁在占；是否已进入决战、还有几秒
        public bool Squad; public int[] Ship; public float[] Ship01; public int[] FlagHeldSec; public int FlagHolder; public Vec2 FlagPos; public bool Showdown; public int ShowdownInSec;
        public Vec2[] SpawnPoints; public int SpawnChoice; // 己方的出生点、自己选的是第几个（SQD-11）
        public int SquadWinner; public WinReason SquadWonBy; // 战术小队分出胜负之后：哪一方赢、怎么赢的；还没结束时 SquadWinner 为 -1（要在读到 Squad 之后才有意义）
        public bool CanSwitch; public int SwitchTicks; // 站的地方能不能换装；换装冷却还剩多少 tick
        public int[] StatusTicks;         // 自己身上的状态各还剩多少 tick（按 StatusKind 的次序；0 为没有）
    }

    public struct TerrainChunk { public int TemplateIndex, GridN; public bool Complete; }

    public struct LandformHeader { public int Landform, Seed, FortBuildings; public float Size, WaterLevel; } // FortBuildings：堡垒还在的外墙（没有堡垒为 0）

    public struct WireProjectile { public int Id, Room, Weapon, Owner, Lock; public Vec2 Pos; public float Y, Angle; }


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
        /// <summary>长文本：u16 字节数 + UTF-8（整身装备的文本超过 255 字节）。</summary>
        public void Text(string s)
        {
            var b = Encoding.UTF8.GetBytes(s);
            if (b.Length > 65535) throw new InvalidOperationException("text of " + b.Length + " bytes does not fit a u16-length string");
            U16(b.Length); Bytes(b, 0, b.Length);
        }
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
        public string Text() { int n = U16(); Need(n); var s = Encoding.UTF8.GetString(B, N, n); N += n; return s; }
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
