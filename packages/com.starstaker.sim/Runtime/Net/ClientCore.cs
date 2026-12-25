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
        public int Warps;                               // 被传送装置送走的次数：服务器送的，预测不做，不算在上面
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
        public EntityKind Kind;          // 玩家、机器人还是怪物
        public int Faction, Unit, Kills, Deaths, RoundKills; // 击杀与死亡只有玩家有
        public int Room;                 // 在哪个房间（隐形的为 0，不可信）
        public Vec2 Pos; public float Y; public float Facing; public float Shield01;
        public bool Beam; public int BeamTarget;
        public float Size;               // 体型倍数（1 为正常；被肉鸽范围 6 级缩小时小于 1）
        public bool Staggered; public bool Windup; // 正在发射激光；BeamTarget 为 -1 表示没照到人
        public bool Chute, RocketUp, RocketDash, NoPower;   // 打着降落伞、火箭跳正往上冲、火箭冲刺当中、开着的车断了电（ARC-R289：画别人的车）
        public Lay Lay;   // 车的倒向（STN-R96：别人的车、停着的车翻倒着）
    }

    public struct RemoteProjectile { public int Id, Room, Weapon, Owner; public Vec2 Pos; public float Y; public float Angle; }

    public struct ClientEvent { public MatchEventType Type; public int A, B, D, P; public uint C; public float V, X, Z; public double TimeMs; } // A、B 为 -1 表示“没有”；X、Z 是事件发生的位置（米）

    public sealed partial class ClientCore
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
        /// <summary>非 0：服务器拒绝了握手或入场请求（Proto.Reject*），RejectText 是给人看的原因。握手被拒后服务器不会再发别的，使用者应当停下来把原因显示出来。</summary>
        public int Rejected; public string RejectText = "";
        public int Entity = -1, Faction = -1;
        /// <summary>服务器上的实体总数（握手时给出）。实体编号从 0 到 EntityCount - 1；遍历画面上的单位就按它。</summary>
        public int EntityCount;
        public int RemovedReason;        // 非 0：刚被移出（ARE-21）
        // ---- 装备（SGear）----
        public int BagSeq;                         // 每收到一次“背包变了”加一
        public int PackUsed, PackSlots;            // 背包用了几格、一共几格（EQP-65）
        public string[] PackGear = new string[0];  // 背包里带着的装备（捡到的、从仓库拿出来的、试验箱领的临时装备）：每件一段文本
        public bool[] PackTemp = new bool[0];      // 和 PackGear 一一对应：这一件是不是试验箱领的临时装备（v132）
        public string[] Inventory = new string[0]; // 仓库和背包里的装备，每件一段文本（Loadout.cs 的写法）；背包里的那几件也在 PackGear 里
        readonly System.Collections.Generic.Dictionary<int, string> gearDefs = new System.Collections.Generic.Dictionary<int, string>();
        /// <summary>在场玩家的昵称（SNames，TPL-R177）：实体编号 → 昵称；没登录的（代打）不在里面。</summary>
        public readonly System.Collections.Generic.Dictionary<int, string> Names = new System.Collections.Generic.Dictionary<int, string>();
        /// <summary>服务器发来、界面还没取走的好友提示（SNotice，STN-R63）：种类（Proto.Notice*）、说的是谁。界面取走后清掉。</summary>
        public readonly System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<byte, string>> Notices = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<byte, string>>();
        /// <summary>服务器推来、界面还没取走的聊天（SChat，STN-R170）。界面取走后清掉。</summary>
        public readonly System.Collections.Generic.List<ChatWords> Chats = new System.Collections.Generic.List<ChatWords>();
        /// <summary>这个实体的昵称；不是登录的玩家是 null。</summary>
        public string NameOf(int entity) { string n; return Names.TryGetValue(entity, out n) ? n : null; }
        /// <summary>这一局装备表里第 item 件的文本（地上的装备、事件里的装备都是序号）：清单上的两端都有；清单之外的要等服务器发来定义（SGearDef），还没到返回 null。</summary>
        public string GearText(int item)
        {
            string text;
            return Rules == null || item < 0 ? null : item < Rules.Equip.Catalogue.Length ? Rules.Equip.Catalogue[item] : gearDefs.TryGetValue(item, out text) ? text : null;
        }
        public string Worn = "";          // 此刻穿着的整身装备的文本；空：没有穿过具体的装备
        public WearResult GearResult; public string GearReason = ""; // 最近一次换装的结果与原因
        public int GearSeq;              // 每收到一次回执加一（界面据此刷新）
        public MatchRuleSet Rules;
        public Terrain Terrain;
        /// <summary>内部关卡里每件机关的状态（没有机关时为 null）；画面用。</summary>
        public byte[] MechState;
        /// <summary>每把钥匙此刻在哪（不是钥匙的那几项没有意义）。</summary>
        public Vec3[] MechKeyAt;
        public int TerrainIndex, TerrainVersionSeen;
        public int ServerTick, RoundIndex, RoundTicksLeft, TerrainTicksLeft;
        /// <summary>内部关卡（快照里带的，ARC-R190、R201）：全队开到的检查点（-1 起点）、按下停止按钮的人（-1 还没有）。中途进来的人也一样知道。</summary>
        public int InnerCheckpoint = -1, InnerClearedBy = -1;
        /// <summary>按下停止按钮的是不是我、是谁（昵称）。看着他按下的那一刻记住：他走了以后名字就不在昵称表里了，席位还可能换了人。中途进来的人没看到那一刻，不知道是谁（null）。</summary>
        public bool InnerClearedByMe; public string InnerClearedName; bool innerSawRunning;
        public bool InnerCoverUp;   // 停止按钮的保护罩还在（终点区里有守卫，ARC-R206）
        /// <summary>从外面闯进内部世界（ARC-R210、R212、R214）：正在入口旁边倒计时、或此刻在里面的人——实体、饼图几成、在哪一栋里面（-1 不在）。画饼图和半透明的身体用。</summary>
        public int[] InfEntity = new int[0]; public float[] InfProgress = new float[0]; public int[] InfBuilding = new int[0];
        /// <summary>正在光柱里站着的人（ARC-R417，画人原地升起）：实体编号、站了几成、第几处光柱、站的是不是上面那一头。</summary>
        public int[] ColEntity = new int[0]; public float[] ColProgress = new float[0]; public int[] ColAt = new int[0]; public bool[] ColFromTop = new bool[0]; public bool[] ColAsk = new bool[0];
        RoomTable rooms = RoomTable.Single(ArenaShape.Flat); // 房间表：握手时由规则集造出（MatchRuleSet.MakeRooms，与服务器同一个函数），地形到了交给 Terrain.SetRooms
        /// <summary>自己所在房间的形状（ARC-R155：客户端按自己所在的房间取）。观战的人在 0 号房间。</summary>
        public ArenaShape OwnShape { get { return rooms.Shape(Predicted.Room); } }
        /// <summary>room 号房间的形状。</summary>
        public ArenaShape ShapeOf(int room) { return rooms.Shape(room); }
        /// <summary>这一局的房间表。</summary>
        public RoomTable Rooms { get { return rooms; } }
        public bool Alive; public float Shield; public int RespawnTicks;
        public double OwnSweepUntilMs;        // 自己的激光横扫画到什么时候
        public float Focus01;                 // 激光聚焦进度（来自服务器）
        public double OwnBeamUntilMs; public int OwnBeamTarget = -1; public float OwnBeamPitch; // 自己这次激光出手的显示
        public MotorState Predicted;
        public MotorResult LastResult;
        public readonly NetMetrics M = new NetMetrics();
        /// <summary>PvE 对局的状态（时钟、阶段、象限、首领部位、地貌事件、能源动物）。只有开了 PvE 对局的规则集里有内容（Pve.Seen）。</summary>
        public PveView Pve;
        public GrowthView Growth;
        /// <summary>自己的护盾上限：机体的、组队的倍率、护盾属性等级（随快照下发；还没收到时按没穿装备算）。与 Simulation.MaxShieldOf 同一个算法。</summary>
        public float OwnMaxShield { get { return Rules.Units[Unit].MaxShield * Rules.Pve.PartyShield(Unit) * Rules.Equip.ShieldMul(Growth.Seen && Growth.Own && Growth.Attrs != null && !Rules.Units[Unit].Drivable ? Growth.Attrs[Attr.Shield] : 0); } }   // 开着车：车的血量，不按装备放大（与 Simulation.MaxShield 同一条）
        public readonly List<ClientEvent> Events = new List<ClientEvent>(); // 由使用者读取后清空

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
        Sample[][] samples = new Sample[0][];   // 每个实体一圈样本，握手时按服务器的实体总数分配
        int[] sampleHead = new int[0];
        int[] lastSeenTick = new int[0];
        byte[] terrainRx; int terrainRxAt;      // 正在接收的地形位图（分片到达）
        double tickOffsetMs = double.MaxValue; // nowMs - tick*dt 的滑动最小值：估计“这个 tick 最快多久能到”
        double lastSnapAt = -1;
        float dtMs; // 一个 tick 多少毫秒：握手时按服务器的 tick 频率定

        // ---- 弹道 ----
        struct ProjTrack { public int Id, Room, FirstTick, LastTick, Weapon, Owner, Lock; public Vec2 FirstPos, LastPos; public float Y; public float Angle; public bool Touched; }
        readonly List<ProjTrack> projs = new List<ProjTrack>(64);
        readonly Dictionary<int, HitVerdict> visualVerdict = new Dictionary<int, HitVerdict>();
        readonly Dictionary<int, double> visualAt = new Dictionary<int, double>();
        readonly Dictionary<int, double> serverIncoming = new Dictionary<int, double>(); // 服务器已判、画面尚未碰到的弹道

        // ---- 自己出手的预测 ----
        struct Ghost { public int Room; public float Arc; public bool Area; public float Y, VelY; public int Lock; public uint Seq; public Vec2 Pos, Vel; public double DieAt; public int Hit; public bool Done; public double FiredAt; public bool ServerHit; public int ServerTarget; public bool Melee; }
        readonly List<Ghost> ghosts = new List<Ghost>(32);
        const double ShotTimeoutMs = 2500;
        const float ProjTrackKeepSec = 1.5f; // 服务器不再报告的弹道，记录再留这么久（用来比对闪避判定），然后丢弃

    }
}
