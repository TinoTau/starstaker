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

    /// <summary>
    /// 地上的一件东西：肉鸽元素、血瓶的充能、素材、装备（EQP-60、PVE-128：道具和装备都能直接扔在地上，怪物素材也是掉在地上的实物）。走到跟前就捡起来。
    /// </summary>
    public struct Pickup
    {
        public const byte FlaskCharge = 3;   // Dim 的取值：0 到 2 是肉鸽元素的三种，3 是血瓶的一次充能
        public const byte MaterialBase = 16; // Dim = MaterialBase + 素材序号（MatchRuleSet.Materials）
        public const byte Gear = 255;        // 一件装备：哪一件看 Item（装备清单里的序号）
        public byte Room;        // 在哪个房间（掉它、扔它的那个实体的房间）
        public Vec2 Pos; public byte Dim; public int DieTick;
        public byte HolderPlus1; // 玩家扔下的：扔它的那个席位（编号加 1）在走开之前不会把它又捡回去；0 为怪物掉的
        public byte Count;       // 同一种素材掉在近处叠成一堆：这一堆有几份（其余种类恒为 1）
        public ushort Item;      // 装备：装备清单里的序号
        public bool IsMaterial { get { return Dim >= MaterialBase && Dim != Gear; } }
        public int Material { get { return Dim - MaterialBase; } }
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
        /// <summary>地上放满了、连同种的堆都没有时丢掉的素材份数（不悄悄吞掉：数据收集读它）。</summary>
        public int MaterialsLost;
        /// <summary>
        /// 每名玩家（席位）的装备，按装备清单（Rules.Equip.Catalogue）里的序号各有几件，穿在身上的也算在内。Bag 是带进对局的（仓库做出来之前是测试清单里每件各一件），
        /// Pack 是这一局在地上捡到的、放在背包里的（占背包的格子，EQP-65）。BagSerial 每变一次加 1（服务器据此重发）。
        /// </summary>
        public int[][] Bag, Pack; public int[] BagSerial;
        /// <summary>对局结束、守方胜时，地上没捡的素材与装备直接送进地主的仓库（EQP-65）：这里是送去了多少。仓库本身和堡垒一起做。</summary>
        public int[] LandlordMaterials, LandlordGear;
        /// <summary>对局结束、守方没赢时，地上没捡的素材份数与装备件数：都消失了（EQP-65）。</summary>
        public int LootVanished;

        /// <summary>这名玩家的背包用了几格（EQP-67）：这一局捡到的每件装备一格，每种素材每 MaterialStack（99）份一格，带着的每个肉鸽元素一格。</summary>
        public int PackUsed(int q)
        {
            int n = 0, stack = Rules.Equip.MaterialStack;
            for (int k = 0; k < Pack[q].Length; k++) n += Pack[q][k];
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
            MaterialsOf = new int[slots][];
            Bag = new int[slots][]; Pack = new int[slots][]; BagSerial = new int[slots]; packFullTick = new int[slots];
            LandlordMaterials = new int[Rules.Materials.Length]; LandlordGear = new int[Rules.Equip.Catalogue.Length];
            for (int q = 0; q < slots; q++)
            {
                MaterialsOf[q] = new int[Rules.Materials.Length];
                Pack[q] = new int[Rules.Equip.Catalogue.Length];
                // 仓库与制造做出来之前：每人的背包里清单上的每件各有这么多（EQP-27 的测试清单）
                Bag[q] = new int[Rules.Equip.Catalogue.Length];
                for (int k = 0; k < Bag[q].Length; k++) Bag[q][k] = Rules.Equip.StartBagCount;
            }
            markUntil = new int[Count];
            InitStatus();
            Worn = new Loadout[slots]; SwitchReadyTick = new int[slots];
            if (Rules.Squad.Active) { UpgradeItems = new int[slots]; for (int q = 0; q < slots; q++) UpgradeItems[q] = Rules.Squad.UpgradeItems; }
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

        // ------------------------------------------------------------------ 元素：用掉升一级（GDD-04-R010.2）
        void UseElement(int entity, int dim, bool onSecondary)
        {
            if (RogMain == null || (uint)entity >= (uint)Count || (uint)dim >= Rog.Dims) return;
            int q = SlotOf[entity];
            if (q < 0 || !E[entity].Deployed) return;
            bool carried = Carry[q][dim];
            if (!carried && (UpgradeItems == null || UpgradeItems[q] <= 0)) return;
            byte[] lv = onSecondary ? RogSec[q] : RogMain[q];
            if (lv[dim] >= (onSecondary ? Rules.Growth.SecMax : Rules.Growth.MainMax)) return; // 已经满级：元素、道具都留着
            // 手上有这一种元素就用它；没有就用一个升级道具（战术小队开局发的，不分种类，SQD-02）
            if (carried) { Carry[q][dim] = false; BagSerial[q]++; } else SpendUpgradeItem(q);
            lv[dim]++;
            if (Events != null) { var e = new MatchEvent { Tick = Tick, Type = MatchEventType.RogueLevel, A = entity, B = dim, C = lv[dim], D = onSecondary ? 1 : 0, X = E[entity].M.Pos.X, Z = E[entity].M.Pos.Z }; Events.OnEvent(in e); }
        }

        /// <summary>把带着的一个元素扔在脚下给别人（PVE-88）。不算进这一局的掉落上限：它本来就是已经掉出来的。</summary>
        void DiscardElement(int entity, int dim)
        {
            if (RogMain == null || (uint)entity >= (uint)Count || (uint)dim >= Rog.Dims) return;
            int q = SlotOf[entity];
            if (q < 0 || !E[entity].Deployed || !E[entity].Alive || !Carry[q][dim] || PickupCount == Pickups.Length) return;
            Carry[q][dim] = false; BagSerial[q]++;
            Pickups[PickupCount++] = new Pickup { Room = E[entity].M.Room, Pos = E[entity].M.Pos, Dim = (byte)dim, DieTick = Tick + Ticks(Rules.Growth.ElementLifeSec), HolderPlus1 = (byte)(q + 1), Count = 1 };
            Emit(MatchEventType.ElementDropped, dim, entity, E[entity].M.Pos);
        }

        /// <summary>
        /// 把背包里的一件装备扔在脚下（EQP-60：“道具和装备都允许直接扔在地上，和暗黑系列一样”）。item 是装备清单里的序号。
        /// 背包里没有、正穿在身上的那一件是唯一的一件、地上放满了：不扔。
        /// </summary>
        void DiscardGear(int entity, int item)
        {
            if (Bag == null || (uint)entity >= (uint)Count || (uint)item >= (uint)Rules.Equip.Catalogue.Length) return;
            int q = SlotOf[entity];
            if (q < 0 || !E[entity].Deployed || !E[entity].Alive) return;
            if (Bag[q][item] + Pack[q][item] - (Wearing(q, item) ? 1 : 0) <= 0) return;
            if (PickupCount == Pickups.Length) { Emit(MatchEventType.LootRefused, entity, Pickup.Gear, E[entity].M.Pos, (int)LootRefusal.GroundFull); return; } // 地上放满了：不扔，告诉他
            if (Pack[q][item] > 0) Pack[q][item]--; else Bag[q][item]--; // 先扔这一局捡到的那一件（腾出背包的格子）
            BagSerial[q]++;
            Pickups[PickupCount++] = new Pickup { Room = E[entity].M.Room, Pos = E[entity].M.Pos, Dim = Pickup.Gear, Item = (ushort)item, Count = 1, DieTick = int.MaxValue, HolderPlus1 = (byte)(q + 1) };
            Emit(MatchEventType.LootDropped, entity, Pickup.Gear, E[entity].M.Pos, item);
        }

        /// <summary>把背包里的一种素材整堆扔在脚下（EQP-60：“道具和装备都允许直接扔在地上”；背包满了要腾格子也靠它）。</summary>
        void DiscardMaterial(int entity, int material)
        {
            if (Bag == null || (uint)entity >= (uint)Count || (uint)material >= (uint)Rules.Materials.Length) return;
            int q = SlotOf[entity];
            if (q < 0 || !E[entity].Deployed || !E[entity].Alive || MaterialsOf[q][material] <= 0) return;
            if (PickupCount == Pickups.Length) { Emit(MatchEventType.LootRefused, entity, Pickup.MaterialBase + material, E[entity].M.Pos, (int)LootRefusal.GroundFull); return; }
            int left = MaterialsOf[q][material];
            MaterialsOf[q][material] = 0; BagSerial[q]++;
            // 一堆最多 255 份；多出来的另起一堆（放不下的留在背包里）
            while (left > 0 && PickupCount < Pickups.Length)
            {
                int n = Math.Min(left, byte.MaxValue);
                Pickups[PickupCount++] = new Pickup { Room = E[entity].M.Room, Pos = E[entity].M.Pos, Dim = (byte)(Pickup.MaterialBase + material), Count = (byte)n, DieTick = int.MaxValue, HolderPlus1 = (byte)(q + 1) };
                left -= n;
            }
            MaterialsOf[q][material] = left;
            Emit(MatchEventType.LootDropped, entity, Pickup.MaterialBase + material, E[entity].M.Pos, material);
        }

        /// <summary>这名玩家现在身上穿着清单里的第 item 件吗。</summary>
        bool Wearing(int q, int item)
        {
            if (Worn[q] == null) return false;
            string text = Rules.Equip.Catalogue[item];
            foreach (string worn in Worn[q].ItemTexts()) if (worn == text) return true;
            return false;
        }

        /// <summary>这名玩家的背包里有没有这件装备（按装备的文本写法）。</summary>
        public bool Owns(int player, string itemText)
        {
            int q = player >= 0 && player < SlotOf.Length ? SlotOf[player] : -1;
            int item = Rules.Equip.CatalogueIndex(itemText);
            return Bag != null && q >= 0 && item >= 0 && Bag[q][item] + Pack[q][item] > 0;
        }

        /// <summary>
        /// 一份素材掉在地上（PVE-128）。近处已经有一堆同一种的就叠上去（地上不会铺满一片），否则另起一堆；地上放满了就叠到最近的同种那一堆上，
        /// 连同种的都没有才算丢了（记在 MaterialsLost 里，不悄悄吞掉）。
        /// </summary>
        void DropMaterialAt(int room, Vec2 at, int material)
        {
            var g = Rules.Growth;
            int near = -1, any = -1; float best = g.MaterialStackRadius * g.MaterialStackRadius, bestAny = float.MaxValue;
            for (int k = 0; k < PickupCount; k++)
            {
                if (Pickups[k].Room != room || Pickups[k].Dim != Pickup.MaterialBase + material || Pickups[k].Count == byte.MaxValue || Pickups[k].HolderPlus1 != 0) continue; // 玩家刚扔下的那一堆不往上叠
                float d = Vec2.DistSq(Pickups[k].Pos, at);
                if (d <= best) { best = d; near = k; }
                if (d < bestAny) { bestAny = d; any = k; }
            }
            if (near < 0 && PickupCount == Pickups.Length) near = any;
            if (near >= 0) { Pickups[near].Count++; return; }
            if (PickupCount == Pickups.Length) { MaterialsLost++; return; }
            Pickups[PickupCount++] = new Pickup { Room = (byte)room, Pos = at, Dim = (byte)(Pickup.MaterialBase + material), Count = 1, DieTick = int.MaxValue };
            Emit(MatchEventType.LootDropped, -1, Pickup.MaterialBase + material, at, material);
        }

        /// <summary>背包满了、站在一堆捡不起来的东西上：告诉他一次（每秒最多一次，不刷屏）。</summary>
        void RefusePickup(int q, int player, int dim)
        {
            if (Tick < packFullTick[q]) return;
            packFullTick[q] = Tick + Rules.TickHz;
            Emit(MatchEventType.LootRefused, player, dim, E[player].M.Pos, (int)LootRefusal.PackFull);
        }
        int[] packFullTick;

        /// <summary>
        /// 对局结束时地上没捡的素材与装备（EQP-65）：守方胜（打死首领，或守到时间到——PVE-58 也算守方胜）就直接送进地主的仓库，多人时也一样；
        /// 守方没赢（“没有打下产区”）就都消失。元素与血瓶充能不在此列。
        /// </summary>
        void SettleLoot(bool defendersWon)
        {
            if (Pickups == null) return;
            int materials = 0, gear = 0;
            bool toLandlord = defendersWon && Rules.Pve.HasLandlord;   // 产区没有主人：守方胜也消失（ARC-R319）
            for (int k = PickupCount - 1; k >= 0; k--)
            {
                bool material = Pickups[k].IsMaterial;
                if (!material && Pickups[k].Dim != Pickup.Gear) continue;
                if (material) { materials += Pickups[k].Count; if (toLandlord) LandlordMaterials[Pickups[k].Material] += Pickups[k].Count; }
                else { gear++; if (toLandlord) LandlordGear[Pickups[k].Item]++; }
                Pickups[k] = Pickups[--PickupCount];
            }
            if (!toLandlord) LootVanished += materials + gear;
            if (Events != null) { var e = new MatchEvent { Tick = Tick, Type = MatchEventType.LootSettled, A = toLandlord ? 1 : 0, B = gear, C = materials }; Events.OnEvent(in e); }
        }

        /// <summary>地上掉一个血瓶的充能（小怪有概率掉，EQP-33）。不占肉鸽元素的掉落上限。</summary>
        void DropFlaskCharge(int room, Vec2 at)
        {
            if (PickupCount == Pickups.Length) return;
            Pickups[PickupCount++] = new Pickup { Room = (byte)room, Pos = at, Dim = Pickup.FlaskCharge, Count = 1, DieTick = Tick + Ticks(Rules.Growth.ElementLifeSec) };
        }

        /// <summary>
        /// 血瓶回上血的那一刻：回最大护盾的一部分。身上有“禁止恢复”的状态（烟雾弹套装的毒素）时这一口没有效果，次数照样已经用掉
        /// （EQP-53，用户 2026-12-10：“烟雾弹的毒烟套装应该把血瓶的恢复效果也禁止，也就是使用了没效果，且消耗充能次数”）。
        /// </summary>
        void FlaskHeal(int player)
        {
            float max = MaxShieldOf(player), before = E[player].Shield;
            if (!HasEffect(player, StatusEffect.NoRegen)) E[player].Shield = Math.Min(max, before + max * Rules.Growth.Flask.HealFraction);
            int q = SlotOf[player];
            if (q >= 0) { FlaskUses[q]++; FlaskHealed[q] += E[player].Shield - before; }
        }

        void DropElement(int room, Vec2 at, bool paced)
        {
            var g = Rules.Growth;
            int cap = g.MaxElements(Rules.Pve.Party);
            if (ElementsDropped >= cap) return;
            if (paced && g.PaceElements)
            {
                // 小怪掉的按进度放：到这一刻为止最多放出“上限 × 已过的时间 ÷ 首领登场前的时间”个（向上取整）
                float until = Rules.Pve.MatchSec - Rules.Pve.BossLastSec;
                float frac = until > 0f ? Math.Min(1f, MatchTick * Dt / until) : 1f;
                if (ElementsDropped >= (int)Math.Ceiling(cap * frac)) return;
            }
            if (PickupCount == Pickups.Length) return;
            ElementsDropped++;
            byte dim = (byte)growthRng.Range(0, Rog.Dims);
            Pickups[PickupCount++] = new Pickup { Room = (byte)room, Pos = at, Dim = dim, Count = 1, DieTick = Tick + Ticks(Rules.Growth.ElementLifeSec) };
            Emit(MatchEventType.ElementDropped, dim, 0, at);
        }

        /// <summary>被打死的单位掉一份素材：落在它倒下的地方，谁走过去谁捡，谁捡归谁（PVE-128、EQP-65）。</summary>
        void DropMaterial(int source, int target, int material)
        {
            DropMaterialAt(E[target].M.Room, E[target].M.Pos, material);
            if (Events == null) return;
            var e = new MatchEvent { Tick = Tick, Type = MatchEventType.MaterialDrop, A = source >= 0 && E[source].Kind == EntityKind.Player ? source : -1, B = target, C = material, D = 255, X = E[target].M.Pos.X, Z = E[target].M.Pos.Z };
            Events.OnEvent(in e);
        }

        /// <summary>
        /// 有实体被摧毁时（Die 调它）。玩家死亡：重新获得各座能量站的领取资格（GDD-03-R019.3）。
        /// 守方打死的土著：小怪按概率、精英必定掉肉鸽元素（PVE-74）；按概率掉普通、稀有素材（占位）。环境打死的（沙虫）不掉。首领的掉落在部位上（HitPart）。
        /// </summary>
        void GrowthDeath(int source, int sourceFaction, int target)
        {
            StatusDeath(target);
            if (NpcSecKind[target] >= 0) { NpcSecKind[target] = -1; NpcSecTraits[target] = Trait.None; npcSecCount--; }
            if (E[target].Kind == EntityKind.Player)
            {
                uint bit = 1u << SlotOf[target];
                for (int k = 0; k < ObjectCount; k++) if (Objects[k].Kind == SecondaryKind.Station) Objects[k].Touched &= ~bit;
                BuffDeath(target);
                return;
            }
            if (E[target].Faction != Rules.WildFaction || IsBoss(target) || sourceFaction < 0 || Rules.IsHostile(sourceFaction, Rules.Pve.Defenders)) return;
            var g = Rules.Growth;
            Vec2 at = E[target].M.Pos; int room = E[target].M.Room;
            if (E[target].Unit == Rules.Pve.NativeElite)
            {
                for (int k = 0; k < g.EliteElements; k++) DropElement(room, k == 0 ? at : new Vec2(at.X + growthRng.Range(-g.DropSpread, g.DropSpread), at.Z + growthRng.Range(-g.DropSpread, g.DropSpread)), false);
                for (int k = 0; k < g.EliteRareDrops; k++) DropMaterial(source, target, MatchRuleSet.MatCore);
                for (int k = 0; k < g.Flask.EliteDrops; k++) DropFlaskCharge(room, new Vec2(at.X + growthRng.Range(-g.DropSpread, g.DropSpread), at.Z + growthRng.Range(-g.DropSpread, g.DropSpread)));
                return;
            }
            if (growthRng.Next01() < g.ElementDropChance) DropElement(room, at, true);
            if (g.Flask.DropChance > 0f && growthRng.Next01() < g.Flask.DropChance) DropFlaskCharge(room, at);
            if (growthRng.Next01() < g.CommonDropChance) DropMaterial(source, target, MatchRuleSet.MatHide);
            if (growthRng.Next01() < g.RareDropChance) DropMaterial(source, target, MatchRuleSet.MatCore);
        }

        /// <summary>吸能（近战的追踪维度，GDD-04-R002.1）：造成的伤害按比例回到自己的护盾。</summary>
        /// <summary>土著此刻的肉鸽等级（三个维度相同；不是土著、或 1、2 级文明为 0）。玩家的见 MainLevel。</summary>
        int NativeRog(int i) { return RogMain != null && E[i].Kind == EntityKind.Monster && E[i].Faction == Rules.WildFaction ? Rules.Pve.NativeRog : 0; }

        /// <summary>
        /// 非玩家单位的武器在某个肉鸽维度上的等级：土著三个维度相同（NativeRog）；机器人随机一个维度 3 级，其余 0
        /// （GDD-06-R002.3“机器人随机获得3级肉鸽”；用户 2026-12-11：“是随机一个维度3级”）。
        /// </summary>
        /// <summary>这台机器人带 3 级肉鸽的是哪个维度（Rog.Range、Speed、Track）；还没投放过、或不是机器人返回 -1。</summary>
        public int RobotRogDim(int e) { return robotRog != null && E[e].Kind == EntityKind.Robot ? robotRog[e] - 1 : -1; }

        int NpcRog(int i, int dim)
        {
            if (E[i].Kind == EntityKind.Robot) return robotRog != null && robotRog[i] == dim + 1 ? Rules.RobotRogLevel : 0;
            return NativeRog(i);
        }

        void Lifesteal(int source, float dealt)
        {
            int lv = E[source].Kind == EntityKind.Player ? MainLevel(source, Rog.Track) : NpcRog(source, Rog.Track);
            if (lv <= 0 || !E[source].Alive) return;
            float max = MaxShieldOf(source);
            E[source].Shield = Math.Min(max, E[source].Shield + dealt * Rules.Growth.LifestealPerLevel * lv);
        }

        // ------------------------------------------------------------------ 副武器（GDD-03）
        /// <summary>
        /// 从 from（扔的人脚底在 fromY）朝 dir 扔出 dist 远：落在路上最后一处没被挡住的地方。
        /// 方块体按扔的人所在的那一层来看（离地面多高就按多高）：站在方块体搭的地板上扔，不会因为“地面那一层是地板的内部”而扔不出去。
        /// </summary>
        Vec2 ThrowPoint(int room, Vec2 from, float fromY, Vec2 dir, float dist)
        {
            const float step = 0.5f, clear = 0.3f;
            float above = fromY - Terrain.FieldHeight(from.X, from.Z);
            Vec2 at = from;
            for (float d = step; d <= dist + 1e-3f; d += step)
            {
                var p = from + dir * d;
                if (p.X < clear || p.Z < clear || p.X > Rules.ArenaSize - clear || p.Z > Rules.ArenaSize - clear || Terrain.CircleBlocked(room, p.X, p.Z, clear, Terrain.FieldHeight(p.X, p.Z) + above)) break;
                at = p;
            }
            return at;
        }

        public void RemoveObject(int k)
        {
            if (k < 0 || k >= ObjectCount) throw new InvalidOperationException("RemoveObject(" + k + ") with " + ObjectCount + " objects on the field");
            for (int j = k; j < ObjectCount - 1; j++) Objects[j] = Objects[j + 1];
            ObjectCount--;
            CountObjects();
        }

        void CountObjects()
        {
            smokeCount = barrierCount = eyeCount = blockerCount = solidCount = 0;
            for (int k = 0; k < ObjectCount; k++)
            {
                bool solid = (Objects[k].Flags & ObjFlags.Solid) != 0;
                if (solid) solidCount++;
                if (solid || Objects[k].Kind == SecondaryKind.Barrier || (Objects[k].Flags & ObjFlags.Hittable) != 0) blockerCount++;
                if (Objects[k].Kind == SecondaryKind.Smoke) smokeCount++;
                else if (Objects[k].Kind == SecondaryKind.Barrier) barrierCount++;
                else if (Objects[k].Kind == SecondaryKind.Eye) eyeCount++;
            }
        }

        /// <summary>
        /// 实体 i 该打哪个副武器实体：敌方的、有护盾的（屏障、能量站；真眼隐形，没有敌方真眼发现它就看不见，GDD-03-R012.2；三角雷没有护盾）、
        /// 在它的索敌范围里、没被烟挡住的里面最近的一个，并且要比它手上的单位目标 unitTarget 近。没有返回 -1，并清掉它记着的那一个。
        /// </summary>
        int TargetObject(int i, UnitDef def, int unitTarget)
        {
            Vec2 p = E[i].M.Pos;
            float best = def.AggroRange * def.AggroRange;
            if (unitTarget >= 0) best = Math.Min(best, Vec2.DistSq(p, E[unitTarget].M.Pos));
            int found = -1;
            for (int k = 0; k < ObjectCount; k++)
            {
                if (Objects[k].Room != E[i].M.Room || (Objects[k].Kind != SecondaryKind.Barrier && Objects[k].Kind != SecondaryKind.Station)) continue;
                if ((Objects[k].Flags & ObjFlags.Indestructible) != 0) continue; // 打不坏的不去打（假设：规则库没有写土著对不可破坏屏障的反应）
                if (!Rules.IsHostile(E[i].Faction, Objects[k].Faction)) continue;
                if (E[i].Posted && (E[i].Homing || PostDistSq(i, Objects[k].Pos) > Rules.RobotLeashDist * Rules.RobotLeashDist || PostDistSq(i, p) > Rules.RobotLeashDist * Rules.RobotLeashDist)) continue; // 守卫：追踪距离之外的实体不去打
                float d = Vec2.DistSq(p, Objects[k].Pos);
                if (d >= best || (smokeCount > 0 && SmokeHides(E[i].Faction, E[i].M.Room, p, Objects[k].Pos))) continue;
                best = d; found = k;
            }
            E[i].ObjTarget = found >= 0 ? Objects[found].Id : 0;
            return found;
        }

        /// <summary>副武器实体挨了一下：护盾打空就消失。</summary>
        void HitObject(int k, float damage)
        {
            if ((Objects[k].Flags & ObjFlags.Indestructible) != 0) return;
            Objects[k].Hp -= damage;
            if (Objects[k].Hp > 0f) return;
            var o = Objects[k];
            RemoveObject(k);
            foreach (var a in aspectSets[o.AspectSet]) a.Destroyed(this, in o);
        }

        /// <summary>一团烟此刻散到多大。</summary>
        public float SmokeRadius(in FieldObject o)
        {
            if (Tick >= o.ArmTick) return o.Radius;
            return o.Radius * (Tick - o.BornTick + 1) / (float)(o.ArmTick - o.BornTick + 1);
        }

        static bool SegCircle(Vec2 a, Vec2 b, Vec2 c, float r)
        {
            Vec2 ab = b - a, ac = c - a;
            float l2 = ab.LenSq, t = l2 > 1e-8f ? Vec2.Dot(ac, ab) / l2 : 0f;
            if (t < 0f) t = 0f; else if (t > 1f) t = 1f;
            return Vec2.DistSq(a + ab * t, c) <= r * r;
        }

        /// <summary>
        /// 烟挡不挡得住 faction 一方从 from 看 to（GDD-03-R009.1：遮挡普通视野，不分敌我）：视线穿过一团烟就看不见；
        /// 贴到 SeeDist 以内看得见；to 在 faction 一方的真眼侦测范围里也看得见（R009.3）。机器人、怪物、外墙武器索敌时用它。
        /// </summary>
        /// <summary>有没有需要让攻击停下来看一看的东西：挡攻击的实体、打得中的实体，或者附着在谁身上的真眼。没有的时候弹道不必逐个去查。</summary>
        bool AnyStoppers { get { return blockerCount > 0 || statusActive[(int)StatusKind.EyeTag] > 0; } }

        /// <summary>
        /// 位置 p 在不在这团烟里：在它此刻散到的范围内，而且从烟的中心到 p 没有被屏障隔开（屏障阻挡烟雾扩散，GDD-03-R016.3；谁的屏障都挡）。
        /// 凡是问“在不在烟里”的地方都用它。
        /// </summary>
        public bool InSmoke(in FieldObject smoke, Vec2 p)
        {
            float r = SmokeRadius(in smoke);
            if (Vec2.DistSq(p, smoke.Pos) > r * r) return false;
            if (barrierCount == 0) return true;
            for (int k = 0; k < ObjectCount; k++)
                if (Objects[k].Room == smoke.Room && Objects[k].Kind == SecondaryKind.Barrier && BarrierShape.Crossed(Objects[k].Pos, Objects[k].Facing, Objects[k].Width, Objects[k].Arc, Rules.Growth.Barrier, smoke.Pos, p)) return false;
            return true;
        }

        /// <summary>视线 from→to 有没有穿过这团烟：线段上离烟的中心最近的那一点在烟里（被屏障隔开、烟没有散到的那一边不算）。</summary>
        bool SmokeCuts(in FieldObject smoke, Vec2 from, Vec2 to)
        {
            Vec2 d = to - from;
            float len2 = d.LenSq, t = len2 > 1e-6f ? ((smoke.Pos.X - from.X) * d.X + (smoke.Pos.Z - from.Z) * d.Z) / len2 : 0f;
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            return InSmoke(in smoke, from + d * t);
        }

        /// <summary>room 号房间里 from 看 to 是不是被烟挡着（faction 一方的眼光）。烟只挡视线，不挡子弹和刀：看不见的地方照样打得到。</summary>
        public bool SmokeBlocksSight(int faction, int room, Vec2 from, Vec2 to) { return smokeCount > 0 && SmokeHides(faction, room, from, to); }

        bool SmokeHides(int faction, int room, Vec2 from, Vec2 to)
        {
            var sm = Rules.Growth.Smoke;
            if (Vec2.DistSq(from, to) <= sm.SeeDist * sm.SeeDist) return false;
            bool hidden = false;
            for (int k = 0; k < ObjectCount && !hidden; k++)
                if (Objects[k].Room == room && Objects[k].Kind == SecondaryKind.Smoke && SmokeCuts(in Objects[k], from, to)) hidden = true;
            if (!hidden) return false;
            for (int k = 0; k < ObjectCount; k++)
                if (Objects[k].Room == room && Objects[k].Kind == SecondaryKind.Eye && faction >= 0 && !Rules.IsHostile(faction, Objects[k].Faction) && Vec2.DistSq(Objects[k].Pos, to) <= Objects[k].Radius * Objects[k].Radius) return false;
            return true;
        }

        /// <summary>真眼给它那一方提供视野（GDD-03-R012）；带追踪等级的真眼给范围内的敌人打上标记，离开范围后一段时间内仍看得见（R012.3）。在 UpdateVisibility 的末尾调。</summary>
        void EyeVisibility()
        {
            if (eyeCount == 0 && !anyMarks) return;
            var eye = Rules.Growth.Eye;
            int f = Rules.Pve.Defenders;
            for (int k = 0; k < ObjectCount; k++)
            {
                if (Objects[k].Kind != SecondaryKind.Eye) continue;
                float r2 = Objects[k].Radius * Objects[k].Radius;
                var vis = Vis[Objects[k].Faction];
                int mark = Objects[k].LvTrack > 0 ? Tick + Ticks(GrowthRules.Stepped(Objects[k].LvTrack, Rules.Growth.SecMax, 0f, eye.MarkMinSec, eye.MarkMaxSec)) : 0;
                for (int t = 0; t < Count; t++)
                {
                    if (cellOf[t] < 0 || E[t].M.Room != Objects[k].Room || Vec2.DistSq(Objects[k].Pos, E[t].M.Pos) > r2) continue;
                    vis[t] = true;
                    if (mark > 0 && Objects[k].Faction == f && Rules.IsHostile(f, E[t].Faction)) { markUntil[t] = mark; anyMarks = true; }
                }
            }
            if (!anyMarks) return;
            anyMarks = false; // （下面重新数）
            for (int t = 0; t < Count; t++)
            {
                if (markUntil[t] <= Tick) continue;
                if (cellOf[t] < 0) { markUntil[t] = 0; continue; }
                Vis[f][t] = true; anyMarks = true;
            }
        }

        // ------------------------------------------------------------------ 每个 tick
        void StepGrowth()
        {
            var g = Rules.Growth;
            if (lateBlasts.Count > 0) StepCross();
            // 充能
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                if (SecKind[q] < 0 || SecReadyTick[q] == 0 || Tick < SecReadyTick[q]) continue;
                var kind = (SecondaryKind)SecKind[q];
                SecCharges[q]++;
                SecReadyTick[q] = SecCharges[q] < SecCapacity(q) ? Tick + Ticks(SecChargeSec(q)) : 0;
            }
            StepBuffs();
            StepWearers();
            StepObjects();
            StepStatuses();
            // 地上的元素：过期的消失；走到跟前、那一种还没带着的玩家捡起来
            float pr2 = g.PickupRadius * g.PickupRadius;
            for (int k = PickupCount - 1; k >= 0; k--)
            {
                bool gone = Tick >= Pickups[k].DieTick;
                int holder = Pickups[k].HolderPlus1 - 1;
                if (holder >= 0 && (!E[SlotEntity[holder]].Alive || E[SlotEntity[holder]].M.Room != Pickups[k].Room || Vec2.DistSq(E[SlotEntity[holder]].M.Pos, Pickups[k].Pos) > pr2)) Pickups[k].HolderPlus1 = 0; // 扔的人走开了：之后他也可以再捡
                for (int q = 0; q < SlotEntity.Length && !gone; q++)
                {
                    int p = SlotEntity[q];
                    if (q == Pickups[k].HolderPlus1 - 1) continue;
                    if (!E[p].Alive || !E[p].Deployed || E[p].M.Room != Pickups[k].Room || Vec2.DistSq(E[p].M.Pos, Pickups[k].Pos) > pr2) continue;
                    if (Pickups[k].IsMaterial)
                    {
                        // 素材：归捡的人（EQP-65）；背包放不下的留在地上
                        // 每种每 99 份占一格（EQP-67）：放得下多少捡多少，剩下的留在地上
                        int m = Pickups[k].Material;
                        int take = Math.Min(Pickups[k].Count, MaterialRoom(q, m));
                        if (take <= 0) { RefusePickup(q, p, Pickups[k].Dim); continue; }
                        MaterialsOf[q][m] += take; BagSerial[q]++;
                        Emit(MatchEventType.LootTaken, p, Pickups[k].Dim, Pickups[k].Pos, take);
                        if (take < Pickups[k].Count) { Pickups[k].Count -= (byte)take; RefusePickup(q, p, Pickups[k].Dim); continue; }
                        gone = true;
                        break;
                    }
                    if (Pickups[k].Dim == Pickup.Gear)
                    {
                        if (PackUsed(q) >= Rules.Equip.PackSlots) { RefusePickup(q, p, Pickup.Gear); continue; }
                        Pack[q][Pickups[k].Item]++; BagSerial[q]++; gone = true;
                        Emit(MatchEventType.LootTaken, p, Pickup.Gear, Pickups[k].Pos, Pickups[k].Item);
                        break;
                    }
                    if (Pickups[k].Dim == Pickup.FlaskCharge)
                    {
                        // 血瓶的充能：走过去就加一次；满了的人捡不起来，留给别人
                        if (E[p].M.FlaskCharges >= g.Flask.Charges) continue;
                        E[p].M.FlaskCharges++; gone = true;
                        Emit(MatchEventType.ElementTaken, p, Pickups[k].Dim, Pickups[k].Pos);
                        continue;
                    }
                    if (Carry[q][Pickups[k].Dim]) continue;
                    if (PackUsed(q) >= Rules.Equip.PackSlots) { RefusePickup(q, p, Pickups[k].Dim); continue; } // 元素也占背包的一格（EQP-67）
                    Carry[q][Pickups[k].Dim] = true; BagSerial[q]++; gone = true;
                    Emit(MatchEventType.ElementTaken, p, Pickups[k].Dim, Pickups[k].Pos);
                }
                if (gone) Pickups[k] = Pickups[--PickupCount];
            }
        }
    }
}
