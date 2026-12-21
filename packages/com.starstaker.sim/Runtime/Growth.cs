// 局内成长（V0.27.1，PVE-73 起）：肉鸽三个维度的等级与元素（GDD-04）、五种副武器（GDD-03）、素材清单（PVE-75）。
// 这是 Simulation 的另一半：全部是确定性的对局状态，由规则集里的数据（GrowthRules）驱动；伤害一律走 Simulation.Damage 那一条管线。
// 没有开成长的规则集（GrowthRules.Enabled 为假）里这些状态都不分配，下面的函数一个也不会被调到。
using System;

namespace StarStaker.Sim
{
    /// <summary>场上的一个副武器实体：还没炸的三角雷、一团烟、一只真眼、一面屏障、一座能量站。它们不是单位：不进空间网格，不被索敌，不挡路。</summary>
    public struct FieldObject
    {
        public SecondaryKind Kind;
        public int Id;             // 这一局里不重复的编号（从 1 起）：机器人、怪物用它记住自己在打哪一个
        public int Owner;          // 放它的玩家（实体编号）
        public byte Faction;
        public byte Room;          // 在哪个房间（放它的人当时所在的房间，跟着走的就是跟着的那个实体的房间）
        public Vec2 Pos; public float Y;
        public float Facing;       // 屏障朝哪边
        public float Radius;       // 三角雷：爆炸半径；烟：散开之后的半径；真眼：侦测范围；能量站：触碰范围；屏障：弯曲时的半径（平直为 0）
        public float Width, Arc;   // 屏障：宽度（弧长）与弯过的角度（弧度；0 为平直，2π 为一整圈）
        public float Hp, MaxHp;    // 真眼、屏障、能量站的护盾
        public int BornTick, ArmTick, DieTick; // DieTick：到这个 tick 结束（三角雷爆炸，别的消失）；ArmTick：烟到这个 tick 散到最大
        public Trait Traits;       // 放出时主人身上生效的套装效果（GDD-03；见 Secondary.cs）
        public ObjFlags Flags;     // 套装效果落在它身上的性质：通用的规则（挡不挡、打不打得坏、看不看得见）只认这些标志
        public float Body;         // 有实体的东西的半径（巨大化的三角雷）；0 为没有实体
        public float Gravity;      // 大于 0：这么大范围里的敌对单位被轻微吸过来（三角雷 B2）
        public int CarrierPlus1;   // 跟着哪个实体走（编号加 1；0 为不跟）：每个 tick 挪到它身前 Ahead 米处
        public float Ahead;
        public Trait Credit;       // 它造成的伤害额外记在这些效果名下（分裂出来的子雷记在“分裂”上）
        public float Lift;         // 它的身体中心离 Y（地面，或跟着的那个实体的脚底）多高：打得中的实体按空间里的一个球判定
        public float Linger;       // 迷彩云：离开之后迷彩再留这么多秒（烟雾弹 B4）
        public uint SeenBy;        // 隐形的实体：已经被哪些阵营的真眼发现过（按阵营的位；发现后永久显形，GDD-03-R012.2）
        public int AspectSet;      // 它的行为由哪一组“效果”决定（Simulation.aspectSets 的序号）
        public int Uses;           // 能量站还能触发几次
        public uint Touched;       // 能量站：哪些席位的玩家已经领过（按席位的位）
        public uint ClaimedOnce;   // 能量站：哪些席位的玩家领过至少一次（续杯会清 Touched，这个不清；数据收集用）
        public byte LvRange, LvSpeed, LvTrack; // 放出时主人这把副武器的三个等级
    }

    /// <summary>按装备表里的序号数件数。装备表在对局里会变长（EquipRules.AddItem），它跟着长：没记过的序号是 0 件。</summary>
    public sealed class GearCount
    {
        int[] n = new int[0];
        public int Length { get { return n.Length; } }
        /// <summary>一共几件。</summary>
        public int Total { get; private set; }
        public int this[int item]
        {
            get { return item < n.Length ? n[item] : 0; }
            set { if (item >= n.Length) Array.Resize(ref n, item + 1); Total += value - n[item]; n[item] = value; }
        }
        public void Clear() { n = new int[0]; Total = 0; }
    }

    /// <summary>
    /// 地上的一件东西：肉鸽元素、血瓶的充能、素材、装备（EQP-60、PVE-128：道具和装备都能直接扔在地上，怪物素材也是掉在地上的实物）。走到跟前就捡起来。
    /// </summary>
    public struct Pickup
    {
        public const byte FlaskCharge = 3;   // Dim 的取值：0 到 2 是肉鸽元素的三种，3 是血瓶的一次充能
        public const byte Coins = 4;         // 一堆钱（ARC-R345）：有多少看 Item；不占背包，走过去就捡
        public const byte MaterialBase = 16; // Dim = MaterialBase + 素材序号（MatchRuleSet.Materials）
        public const byte Gear = 255;        // 一件装备：哪一件看 Item（装备清单里的序号）
        public byte Room;        // 在哪个房间（掉它、扔它的那个实体的房间）
        public Vec2 Pos; public byte Dim; public int DieTick;
        public byte HolderPlus1; // 玩家扔下的：扔它的那个席位（编号加 1）在走开之前不会把它又捡回去；0 为怪物掉的
        /// <summary>
        /// 只归一方捡的元素（产区 PvP 里对方的机器人被打掉时掉的，TPL-R85“只能己方捡，己方每个人都能捡一次，这是鼓励玩家抱团的软机制”）：
        /// SidePlus1 是那一方的阵营编号加 1（0 是谁都能捡、捡了就没了）；Taken 是已经捡过它的席位（按位）。那一方在场的人都捡过了，或者到时间了，才消失。
        /// </summary>
        public byte SidePlus1; public uint Taken;
        public byte Count;       // 同一种素材掉在近处叠成一堆：这一堆有几份（其余种类恒为 1）
        public ushort Item;      // 装备：装备清单里的序号；一堆钱：有多少
        public bool IsMaterial { get { return IsMaterialDim(Dim); } }
        public static bool IsMaterialDim(int dim) { return dim >= MaterialBase && dim != Gear; }
        public int Material { get { return Dim - MaterialBase; } }
        /// <summary>这一种掉落在快照里附带的数占几个字节（唯一的一处，协议的写和读都问它）：装备的序号、一堆钱的数额 2 个，素材一堆的份数 1 个，其余没有。</summary>
        public static int ExtraBytes(byte dim) { return dim == Gear || dim == Coins ? 2 : dim >= MaterialBase ? 1 : 0; }
        /// <summary>附带的那个数：装备是清单里的序号，一堆钱是数额，素材是这一堆的份数，其余恒为 1。</summary>
        public ushort Extra { get { int b = ExtraBytes(Dim); return b == 2 ? Item : b == 1 ? Count : (ushort)1; } }
    }

    /// <summary>屏障的形状（唯一的一处）：服务器判定“这一击有没有穿过屏障”与客户端画它，用的是同一组线段。</summary>
    public static class BarrierShape
    {
        public static int Segments(float arc, BarrierRules rules) { return arc <= 0f ? 1 : rules.Segments; }
        /// <summary>弯曲的屏障的半径：弧长除以角度，但不小于 SurroundMinRadius。</summary>
        public static float Radius(float width, float arc, BarrierRules rules) { return arc <= 0f ? 0f : Math.Max(width / arc, rules.SurroundMinRadius); }

        /// <summary>第 k 段的两个端点。pos 是屏障正中的那一点，facing 是它朝外的方向。</summary>
        public static void Segment(Vec2 pos, float facing, float width, float arc, BarrierRules rules, int k, out Vec2 a, out Vec2 b)
        {
            float cf = (float)Math.Cos(facing), sf = (float)Math.Sin(facing);
            if (arc <= 0f)
            {
                var perp = new Vec2(-sf, cf);
                a = pos - perp * (width * 0.5f); b = pos + perp * (width * 0.5f);
                return;
            }
            float rb = Radius(width, arc, rules);
            var c = new Vec2(pos.X - cf * rb, pos.Z - sf * rb);
            int n = rules.Segments;
            float a0 = facing - arc * 0.5f + arc * k / n, a1 = facing - arc * 0.5f + arc * (k + 1) / n;
            a = new Vec2(c.X + (float)Math.Cos(a0) * rb, c.Z + (float)Math.Sin(a0) * rb);
            b = new Vec2(c.X + (float)Math.Cos(a1) * rb, c.Z + (float)Math.Sin(a1) * rb);
        }

        /// <summary>线段 p→q 有没有穿过这面屏障。</summary>
        public static bool Crossed(Vec2 pos, float facing, float width, float arc, BarrierRules rules, Vec2 p, Vec2 q)
        {
            int n = Segments(arc, rules);
            for (int k = 0; k < n; k++)
            {
                Vec2 a, b;
                Segment(pos, facing, width, arc, rules, k, out a, out b);
                if (SegSeg(p, q, a, b)) return true;
            }
            return false;
        }

        static float Cross(Vec2 o, Vec2 a, Vec2 b) { return (a.X - o.X) * (b.Z - o.Z) - (a.Z - o.Z) * (b.X - o.X); }
        static bool SegSeg(Vec2 p, Vec2 q, Vec2 a, Vec2 b)
        {
            float d1 = Cross(a, b, p), d2 = Cross(a, b, q), d3 = Cross(p, q, a), d4 = Cross(p, q, b);
            // 屏障这一段的端点算在内：正好从两段的接缝上穿过也算被挡
            return ((d1 > 0f && d2 < 0f) || (d1 < 0f && d2 > 0f)) && ((d3 >= 0f && d4 <= 0f) || (d3 <= 0f && d4 >= 0f));
        }
    }

    /// <summary>屏障（GDD-03-R016.2）：敌方的近战隔着屏障打过来，这一击由屏障吃掉。弹道在飞行途中另判（Simulation.StepProjectiles）。排在无敌之后：被闪避掉的攻击不消耗屏障。</summary>
    public sealed class BarrierStage : IDamageStage
    {
        public void Apply(Simulation s, ref DamageCtx c)
        {
            if (c.Class != DamageClass.Melee || c.Source < 0 || s.E[c.Target].Kind == EntityKind.Structure) return;
            if (s.ObjectStops(s.E[c.Source].M.Room, c.SourceFaction, c.Source, s.E[c.Source].M.Pos, s.E[c.Source].M.Y + s.Rules.SightHeight, s.E[c.Target].M.Pos, s.E[c.Target].M.Y + s.Rules.SightHeight, c.Amount)) { c.Cancelled = true; c.Verdict = HitVerdict.Blocked; }
        }
    }

    public sealed partial class Simulation
    {
        /// <summary>这一局有没有局内成长。</summary>
        public bool GrowthOn { get { return RogMain != null; } }
        // ---- 每个席位的成长状态（按席位编号；没开成长时都是 null）----
        public byte[][] RogMain, RogSec;     // [席位][维度]：主武器、副武器的肉鸽等级（不含能量站的临时 +1）
        public bool[][] Carry;               // [席位][维度]：带着一个还没用的元素（GDD-04-R010.1：每种最多带 1 个）
        public int[] SecKind;                // 带的副武器（SecondaryKind 的数值；-1 为没有）
        public int[] SecCharges, SecReadyTick; // 现有次数；下一次充好的 tick（0 为没在充）
        public int[] BuffUntilTick;          // 能量站的增益到哪个 tick 为止
        int[] secLockTick;
        // ---- 场上的东西 ----
        public FieldObject[] Objects; public int ObjectCount; // 按放出的先后排列
        public Pickup[] Pickups; public int PickupCount;
        public int ElementsDropped;          // 这一局已经掉了多少个元素（上限见 GrowthRules.MaxElements，PVE-83）
        /// <summary>每名玩家（席位）背包里的素材，按素材序号：谁捡归谁，没有全队的合计（EQP-65）。</summary>
        public int[][] MaterialsOf;
        /// <summary>每名玩家（席位）这一局捡到的货币（ARC-R345）：谁捡归谁，不占背包，结算时进他的钱包。</summary>
        public int[] CoinsOf;
        /// <summary>对局结束、守方胜、产区有主人时地上没捡的钱：送给地主（和没捡的素材同一条规矩，EQP-65.6、ARC-R319）。</summary>
        public int LandlordCoins;
        /// <summary>对局结束、没送给地主的那些没捡的钱：消失了多少（不悄悄吞掉）。</summary>
        public int CoinsVanished;
        /// <summary>地上放满了、连同种的堆都没有时丢掉的素材份数（不悄悄吞掉：数据收集读它）。</summary>
        public int MaterialsLost;
        /// <summary>
        /// 每名玩家（席位）的装备，按装备表（Rules.Equip.Catalogue）里的序号各有几件。Bag 是他的仓库（TPL-R150、R151：进对局只带身上穿的那一身，别的留在仓库里——
        /// 只有站在储物箱跟前才换得上、拿得出来；身上穿的也算在里面）；Pack 是背包里带着的（占背包的格子，EQP-65）：在地上捡到的，和在储物箱跟前从仓库拿出来的。
        /// 在野外能扔的只有背包里的。BagSerial 每变一次加 1（服务器据此重发）。
        /// </summary>
        public GearCount[] Bag, Pack; public int[] BagSerial;
        /// <summary>对局结束、守方胜时，地上没捡的素材与装备直接送进地主的仓库（EQP-65）：这里是送去了多少。仓库本身和堡垒一起做。</summary>
        public int[] LandlordMaterials; public GearCount LandlordGear;
        /// <summary>对局结束、守方没赢时，地上没捡的素材份数与装备件数：都消失了（EQP-65）。</summary>
        public int LootVanished;

        /// <summary>这名玩家的背包用了几格（EQP-67）：这一局捡到的每件装备一格，每种素材每 MaterialStack（99）份一格，带着的每个肉鸽元素一格。</summary>
        public int PackUsed(int q)
        {
            int n = Pack[q].Total, stack = Rules.Equip.MaterialStack;
            for (int k = 0; k < MaterialsOf[q].Length; k++) n += (MaterialsOf[q][k] + stack - 1) / stack;
            for (int d = 0; d < Rog.Dims; d++) if (Carry[q][d]) n++;
            return n;
        }

        /// <summary>这名玩家的背包还放得下多少份这种素材：没叠满的那一格里剩的，加上空格子能放的。</summary>
        public int MaterialRoom(int q, int material)
        {
            int stack = Rules.Equip.MaterialStack, have = MaterialsOf[q][material];
            int open = ((have + stack - 1) / stack) * stack - have;
            return open + Math.Max(0, Rules.Equip.PackSlots - PackUsed(q)) * stack;
        }
        int smokeCount, barrierCount, eyeCount, nextObjectId, blockerCount, solidCount;
        int[] markUntil; bool anyMarks;      // 真眼的标记（GDD-03-R012.3）：实体到哪个 tick 为止仍对守方可见
        Rng growthRng;                       // 掉落用自己的随机数：不打乱对局别处的随机序列

        void InitGrowth()
        {
            var g = Rules.Growth;
            int slots = SlotEntity.Length;
            if (g.StartMainLevel < 0 || g.StartMainLevel > g.MainMax || g.StartSecLevel < 0 || g.StartSecLevel > g.SecMax) throw new ArgumentException("Growth start levels " + g.StartMainLevel + "/" + g.StartSecLevel + " are outside 0 to " + g.MainMax + "/" + g.SecMax);
            RogMain = new byte[slots][]; RogSec = new byte[slots][]; Carry = new bool[slots][];
            InitCross(slots);
            SixUses = new int[slots][]; for (int q = 0; q < slots; q++) SixUses[q] = new int[SixEffects.Length];
            SecTraits = new Trait[slots]; BuffTraits = new Trait[slots]; BuffSaved = new int[slots]; BuffOwner = new int[slots]; OverheadReadyTick = new int[E.Length][]; for (int e = 0; e < E.Length; e++) OverheadReadyTick[e] = new int[2];
            NpcSecKind = new sbyte[E.Length]; NpcSecTraits = new Trait[E.Length]; NpcSecReadyTick = new int[E.Length];
            for (int e = 0; e < E.Length; e++) NpcSecKind[e] = -1;
            SecKind = new int[slots]; SecCharges = new int[slots]; SecReadyTick = new int[slots]; BuffUntilTick = new int[slots]; secLockTick = new int[slots];
            for (int q = 0; q < slots; q++)
            {
                RogMain[q] = new byte[Rog.Dims]; RogSec[q] = new byte[Rog.Dims]; Carry[q] = new bool[Rog.Dims];
                for (int d = 0; d < Rog.Dims; d++)
                {
                    int one = d == Rog.Range ? g.StartRange : d == Rog.Speed ? g.StartSpeed : g.StartTrack;
                    if (one < 0 || one > g.MainMax) throw new ArgumentException("Growth start level " + one + " for " + Rog.Names[d] + " is outside 0 to " + g.MainMax);
                    RogMain[q][d] = (byte)Math.Max(g.StartMainLevel, one); RogSec[q][d] = (byte)g.StartSecLevel;
                }
                SecKind[q] = -1; SecTraits[q] = Trait.None; // 开局什么都没穿：副武器、套装、属性都来自穿上的装备（Wear；EQP-60）
            }
            for (int q = 0; q < slots; q++) SecCharges[q] = SecKind[q] >= 0 ? SecCapacity(q) : 0;
            Objects = new FieldObject[g.MaxObjects];
            Pickups = new Pickup[g.MaxPickups];
            MaterialsOf = new int[slots][]; StoredOf = new int[slots][]; CoinsOf = new int[slots]; LandlordCoins = 0; CoinsVanished = 0;
            Bag = new GearCount[slots]; Pack = new GearCount[slots]; BagSerial = new int[slots]; packFullTick = new int[slots];
            LandlordMaterials = new int[Rules.Materials.Length]; LandlordGear = new GearCount();
            for (int q = 0; q < slots; q++)
            {
                MaterialsOf[q] = new int[Rules.Materials.Length]; StoredOf[q] = new int[Rules.Materials.Length];
                Pack[q] = new GearCount(); Bag[q] = new GearCount();
                StockDefault(q);
            }
            markUntil = new int[Count];
            InitStatus();
            Worn = new Loadout[slots]; SwitchReadyTick = new int[slots];
            int startItems = Rules.Pve.PvpUpgradeItems;   // 进场发的升级道具：老的小队那一套，和产区 PvP 那一套上的小队（Pve.PvpUpgradeItems）
            if (startItems > 0) { UpgradeItems = new int[slots]; for (int q = 0; q < slots; q++) UpgradeItems[q] = startItems; }
            InitPerf(slots);
            growthRng = new Rng(Rules.Seed ^ 0x47524F57);
        }

        /// <summary>这个席位的副武器现在的容量与单次充能时间：基础值（GDD-03-R001）经装备的充能次数、充能速度属性换算（R002.2）。</summary>
        public int SecCapacity(int q) { var k = (SecondaryKind)SecKind[q]; return Rules.Equip.Capacity(Rules.Growth.Capacity(k), Attrs[q][Attr.ChargeCount]); }
        public float SecChargeSec(int q) { var k = (SecondaryKind)SecKind[q]; return Rules.Equip.ChargeSec(Rules.Growth.ChargeSec(k), Rules.Growth.Capacity(k), Attrs[q][Attr.ChargeSpeed], Attrs[q][Attr.ChargeCount]); }

        /// <summary>玩家此刻主武器某个维度的等级：自己的等级，能量站的增益期间再加 1，不超过上限（GDD-03-R019.2）。</summary>
        public int MainLevel(int entity, int dim)
        {
            int q = SlotOf[entity];
            if (RogMain == null || q < 0) return 0;
            return Math.Min(Rules.Growth.MainMax, RogMain[q][dim] + (Tick < BuffUntilTick[q] ? 1 : 0));
        }

        public int SecLevel(int entity, int dim)
        {
            int q = SlotOf[entity];
            if (RogSec == null || q < 0) return 0;
            return Math.Min(Rules.Growth.SecMax, RogSec[q][dim] + (Tick < BuffUntilTick[q] ? 1 : 0));
        }

    }
}
