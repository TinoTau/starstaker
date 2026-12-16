// 协议读出来的各种视图、读写用的 W 与 R、网络档位（2026-12-14 原样拆出：代码文件不超过 500 行）
using System;
using System.Collections.Generic;
using System.Text;

namespace StarStaker.Sim.Net
{
    /// <summary>快照开头的固定部分：服务器 tick、对观看者输入的确认、他自己角色的完整状态、回合与地形时钟。</summary>
    public struct SnapshotHeader
    {
        public int Tick; public uint Ack, AckTime;
        public bool Own;                 // 后面带不带自己角色的状态（观战时不带）
        public MotorState Motor; public float Focus01, Shield; public bool Alive; public int RespawnTicks, Faction;   // Faction：自己此刻的阵营（v114）
        public int RoundIndex, RoundTicksLeft, TerrainTicksLeft, TerrainIndex;
        public int InnerCheckpoint, InnerClearedBy;   // 内部关卡（v65）：全队开到的检查点（-1 起点）、按下停止按钮的人（-1 还没有）
        public bool InnerCoverUp;                     // v66：停止按钮的保护罩还在（终点区里有守卫，ARC-R206）
        /// <summary>v67：正在入口旁边倒计时、或此刻在内部世界里的人（ARC-R210、R212）：实体、饼图走了几成（0 到 1）、在哪一栋里面（-1 不在）。</summary>
        public int[] InfEntity; public float[] InfProgress; public int[] InfBuilding;
        /// <summary>正在光柱里站着的人（ARC-R417）：实体编号、站了几成、第几处光柱、站的是不是上面那一头。没有堡垒的局是 null。</summary>
        public int[] ColEntity; public float[] ColProgress; public int[] ColAt; public bool[] ColFromTop; public bool[] ColAsk;   // ColAsk：正等着他选（ARC-R425）
        public int FortDoors;   // 开着的门（ARC-R305）；没有堡垒的局为 0
        public float[] FortFloat01;   // 每件浮空组件剩几成耐久（按 Terrain.FortFloatPart 的序号，ARC-R416）
        public float[] FortLift; public int FortFloatsGone;   // 空中堡垒：每个浮空组抬了多高、被打掉的浮空组件（ARC-R403、R409）；没有堡垒的局为 null、0
    }

    /// <summary>客户端眼里的 PvE 对局状态（Proto.ReadPve 填）：画对局时钟、堡垒象限、首领部位、地貌事件、能源动物的进度用。</summary>
    public struct PveView
    {
        public bool Seen;                 // 收到过至少一次
        public PvePhase Phase; public int TicksLeft, Monsters, Kills, Elites, Captured, Robots, PodWaiting;
        public float[] FortBuilding01;          // 每栋建筑的耐久比例；0 为已毁
        public BuildingDown[] FortDown;         // 每栋建筑不工作的原因（被毁、断电、被渗透）
        public float[] FortArmDeploy01;         // 每栋上的攻击组件展开了几成（0 收着、1 展开完；ARC-R300）
        public int Portals;                     // 指挥室里能用的传送门（位掩码，第 k 位是第 k 扇，绑第 k 个载具名额；ARC-R30）
        public BuildingSet FortRepairing;        // 正在修的建筑（头上画维修标志，ARC-R328）
        public int PowerSupply, PowerDemand;    // 此刻的供电与耗电
        public Vec2 Beacon;
        public bool Hurricane, Flooded, RoofBroken, LandBridges; public ZoneStage Worm; public Vec2 ZonePos; // ZonePos：飓风中心；沙虫时 X 是虫头、Z 是这一轮那一段的中点（都是 x 坐标）
        public int Boss; public float Boss01; // 首领的实体（不在场为 -1）与血量比例
        public int Bars; public int[] BarIndex, BarId; public float[] Bar01;   // 在场的每一只首领各一条血条（ARC-R508）：小队里排第几、实体、血量比例
        public byte[] PartStage; // 首领各部位：PartState 的阶段（破坏到几成不下发，ARC-R510）
        /// <summary>在场的每一只首领（v101，ARC-R452）：实体、姿势（BossTick 那个 tick 时的）、各部位的阶段（每个部位两位）。每张快照都更新。</summary>
        public int Bosses, BossTick; public int[] BossId; public BossPose[] BossPose; public int[] BossStages;
        public int Grows; public int[] GrowId; public float[] Grow01; public int[] GrowHits, GrowNeed;   // 正在读条变身的首领（ARC-R475）：实体、读条走了几成、挨了几次、要几次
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
        public ushort[] PickupExtra;                          // 素材：这一堆的份数；装备：装备清单里的序号；一堆钱：数额；其余为 1
        public int Objects; public ObjectView[] Obj;
        public int[] Materials;           // 自己背包里的素材，按 MatchRuleSet.Materials 的序号
        public int[] Stored;              // 自己存进指挥室储物箱的素材（ARC-R363），同样的序号
        public int Coins;                 // 自己这一局捡到的货币（ARC-R345）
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

    public struct LandformHeader { public int Landform, Seed; public BuildingSet FortBuildings; public float Size, WaterLevel; } // FortBuildings：堡垒还在的外墙（没有堡垒为 0）

    public struct WireProjectile { public int Id, Room, Weapon, Owner, Lock; public Vec2 Pos; public float Y, Angle; }


    /// <summary>写消息。写出缓冲之外时报错并说明原因，不悄悄截断。</summary>
    public struct W
    {
        public byte[] B; public int N;
        public W(byte[] buf) { B = buf; N = 0; }
        void Room(int n) { if (N + n > B.Length) throw new InvalidOperationException("message does not fit its " + B.Length + "-byte buffer (type " + (N > 0 ? B[0].ToString() : "?") + ", " + N + " bytes written, " + n + " more needed)"); }
        public void U8(int v) { Room(1); B[N++] = (byte)v; }
        public void U16(int v) { Room(2); B[N++] = (byte)v; B[N++] = (byte)(v >> 8); }
        /// <summary>哪几栋（BuildingSet）：一个字节说有几个 32 位的字，后面跟着这几个字（只发到最后一个不是 0 的）。</summary>
        public void Buildings(BuildingSet s) { int n = s.UsedWords; U8(n); for (int i = 0; i < n; i++) U32(s.Word(i)); }
        public void U32(uint v) { Room(4); B[N++] = (byte)v; B[N++] = (byte)(v >> 8); B[N++] = (byte)(v >> 16); B[N++] = (byte)(v >> 24); }
        public void F32(float v) { U32((uint)BitConverter.SingleToInt32Bits(v)); }
        public void Bytes(byte[] src, int offset, int len) { Room(len); Buffer.BlockCopy(src, offset, B, N, len); N += len; }
        /// <summary>回填先前占位的 u16（段的个数）。</summary>
        public void PatchU16(int at, int v) { B[at] = (byte)v; B[at + 1] = (byte)(v >> 8); }
        /// <summary>回填先前占位的 u8。</summary>
        public void PatchU8(int at, int v) { B[at] = (byte)v; }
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
        public BuildingSet Buildings()
        {
            int n = U8();
            if (n > BuildingSet.Words) throw new ProtocolException("a set of buildings has at most " + BuildingSet.Words + " words; this one says " + n);
            var s = BuildingSet.None;
            for (int i = 0; i < n; i++) s = s.WithWord(i, U32());
            return s;
        }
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
