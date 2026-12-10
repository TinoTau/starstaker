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

    /// <summary>地上的一个肉鸽元素。</summary>
    public struct Pickup
    {
        public const byte FlaskCharge = 3; // Dim 的第四种取值：不是肉鸽元素，是血瓶的一次充能
        public Vec2 Pos; public byte Dim; public int DieTick;
        public byte HolderPlus1; // 玩家扔下的：扔它的那个席位（编号加 1）在走开之前不会把它又捡回去；0 为怪物掉的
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
            if (s.ObjectStops(c.SourceFaction, c.Source, s.E[c.Source].M.Pos, s.E[c.Target].M.Pos, c.Amount)) { c.Cancelled = true; c.Verdict = HitVerdict.Blocked; }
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
        /// <summary>这一局掉了多少份素材，按 MatchRuleSet.Materials 的序号（PVE-75：只结算并显示，不入库）。</summary>
        public int[] MaterialTally;
        int smokeCount, barrierCount, eyeCount, nextObjectId, blockerCount, solidCount;
        int[] markUntil; bool anyMarks;      // 真眼的标记（GDD-03-R012.3）：实体到哪个 tick 为止仍对守方可见
        Rng growthRng;                       // 掉落用自己的随机数：不打乱对局别处的随机序列

        void InitGrowth()
        {
            var g = Rules.Growth;
            int slots = SlotEntity.Length;
            if (g.DefaultSecondary < -1 || g.DefaultSecondary > (int)SecondaryKind.Station) throw new ArgumentException("Growth.DefaultSecondary " + g.DefaultSecondary + " is not -1 (none) or one of 0 to " + (int)SecondaryKind.Station);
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
                SecKind[q] = g.DefaultSecondary;
                SecTraits[q] = g.DefaultSecondary >= 0 ? g.TraitsFor((SecondaryKind)g.DefaultSecondary, g.SetA, g.SetB) : Trait.None;
                RequireImplemented(SecTraits[q]);
            }
            for (int q = 0; q < slots; q++) SecCharges[q] = SecKind[q] >= 0 ? SecCapacity(q) : 0;
            Objects = new FieldObject[g.MaxObjects];
            Pickups = new Pickup[g.MaxPickups];
            MaterialTally = new int[Rules.Materials.Length];
            markUntil = new int[Count];
            InitStatus();
            Worn = new Loadout[slots]; SwitchReadyTick = new int[slots];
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
            if (q < 0 || !E[entity].Deployed || !Carry[q][dim]) return;
            byte[] lv = onSecondary ? RogSec[q] : RogMain[q];
            if (lv[dim] >= (onSecondary ? Rules.Growth.SecMax : Rules.Growth.MainMax)) return; // 已经满级：元素留着
            lv[dim]++; Carry[q][dim] = false;
            if (Events != null) { var e = new MatchEvent { Tick = Tick, Type = MatchEventType.RogueLevel, A = entity, B = dim, C = lv[dim], D = onSecondary ? 1 : 0, X = E[entity].M.Pos.X, Z = E[entity].M.Pos.Z }; Events.OnEvent(in e); }
        }

        /// <summary>把带着的一个元素扔在脚下给别人（PVE-88）。不算进这一局的掉落上限：它本来就是已经掉出来的。</summary>
        void DiscardElement(int entity, int dim)
        {
            if (RogMain == null || (uint)entity >= (uint)Count || (uint)dim >= Rog.Dims) return;
            int q = SlotOf[entity];
            if (q < 0 || !E[entity].Deployed || !E[entity].Alive || !Carry[q][dim] || PickupCount == Pickups.Length) return;
            Carry[q][dim] = false;
            Pickups[PickupCount++] = new Pickup { Pos = E[entity].M.Pos, Dim = (byte)dim, DieTick = Tick + Ticks(Rules.Growth.ElementLifeSec), HolderPlus1 = (byte)(q + 1) };
            Emit(MatchEventType.ElementDropped, dim, entity, E[entity].M.Pos);
        }

        /// <summary>地上掉一个血瓶的充能（小怪有概率掉，EQP-33）。不占肉鸽元素的掉落上限。</summary>
        void DropFlaskCharge(Vec2 at)
        {
            if (PickupCount == Pickups.Length) return;
            Pickups[PickupCount++] = new Pickup { Pos = at, Dim = Pickup.FlaskCharge, DieTick = Tick + Ticks(Rules.Growth.ElementLifeSec) };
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

        void DropElement(Vec2 at, bool paced)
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
            Pickups[PickupCount++] = new Pickup { Pos = at, Dim = dim, DieTick = Tick + Ticks(Rules.Growth.ElementLifeSec) };
            Emit(MatchEventType.ElementDropped, dim, 0, at);
        }

        void DropMaterial(int source, int target, int material)
        {
            MaterialTally[material]++;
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
            Vec2 at = E[target].M.Pos;
            if (E[target].Unit == Rules.Pve.NativeElite)
            {
                for (int k = 0; k < g.EliteElements; k++) DropElement(k == 0 ? at : new Vec2(at.X + growthRng.Range(-g.DropSpread, g.DropSpread), at.Z + growthRng.Range(-g.DropSpread, g.DropSpread)), false);
                for (int k = 0; k < g.EliteRareDrops; k++) DropMaterial(source, target, MatchRuleSet.MatCore);
                for (int k = 0; k < g.Flask.EliteDrops; k++) DropFlaskCharge(new Vec2(at.X + growthRng.Range(-g.DropSpread, g.DropSpread), at.Z + growthRng.Range(-g.DropSpread, g.DropSpread)));
                return;
            }
            if (growthRng.Next01() < g.ElementDropChance) DropElement(at, true);
            if (g.Flask.DropChance > 0f && growthRng.Next01() < g.Flask.DropChance) DropFlaskCharge(at);
            if (growthRng.Next01() < g.CommonDropChance) DropMaterial(source, target, MatchRuleSet.MatHide);
            if (growthRng.Next01() < g.RareDropChance) DropMaterial(source, target, MatchRuleSet.MatCore);
        }

        /// <summary>吸能（近战的追踪维度，GDD-04-R002.1）：造成的伤害按比例回到自己的护盾。</summary>
        /// <summary>土著此刻的肉鸽等级（三个维度相同；不是土著、或 1、2 级文明为 0）。玩家的见 MainLevel。</summary>
        int NativeRog(int i) { return RogMain != null && E[i].Kind == EntityKind.Monster && E[i].Faction == Rules.WildFaction ? Rules.Pve.NativeRog : 0; }

        void Lifesteal(int source, float dealt)
        {
            int lv = E[source].Kind == EntityKind.Player ? MainLevel(source, Rog.Track) : NativeRog(source);
            if (lv <= 0 || !E[source].Alive) return;
            float max = MaxShieldOf(source);
            E[source].Shield = Math.Min(max, E[source].Shield + dealt * Rules.Growth.LifestealPerLevel * lv);
        }

        // ------------------------------------------------------------------ 副武器（GDD-03）
        /// <summary>从 from 朝 dir 扔出 dist 远：落在路上最后一处没被挡住的地方。</summary>
        Vec2 ThrowPoint(Vec2 from, Vec2 dir, float dist)
        {
            const float step = 0.5f, clear = 0.3f;
            Vec2 at = from;
            for (float d = step; d <= dist + 1e-3f; d += step)
            {
                var p = from + dir * d;
                if (p.X < clear || p.Z < clear || p.X > Rules.ArenaSize - clear || p.Z > Rules.ArenaSize - clear || Terrain.CircleBlocked(p.X, p.Z, clear)) break;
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
                if (Objects[k].Kind != SecondaryKind.Barrier && Objects[k].Kind != SecondaryKind.Station) continue;
                if ((Objects[k].Flags & ObjFlags.Indestructible) != 0) continue; // 打不坏的不去打（假设：规则库没有写土著对不可破坏屏障的反应）
                if (!Rules.IsHostile(E[i].Faction, Objects[k].Faction)) continue;
                float d = Vec2.DistSq(p, Objects[k].Pos);
                if (d >= best || (smokeCount > 0 && SmokeHides(E[i].Faction, p, Objects[k].Pos))) continue;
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
                if (Objects[k].Kind == SecondaryKind.Barrier && BarrierShape.Crossed(Objects[k].Pos, Objects[k].Facing, Objects[k].Width, Objects[k].Arc, Rules.Growth.Barrier, smoke.Pos, p)) return false;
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

        /// <summary>from 看 to 是不是被烟挡着（faction 一方的眼光）。烟只挡视线，不挡子弹和刀：看不见的地方照样打得到。</summary>
        public bool SmokeBlocksSight(int faction, Vec2 from, Vec2 to) { return smokeCount > 0 && SmokeHides(faction, from, to); }

        bool SmokeHides(int faction, Vec2 from, Vec2 to)
        {
            var sm = Rules.Growth.Smoke;
            if (Vec2.DistSq(from, to) <= sm.SeeDist * sm.SeeDist) return false;
            bool hidden = false;
            for (int k = 0; k < ObjectCount && !hidden; k++)
                if (Objects[k].Kind == SecondaryKind.Smoke && SmokeCuts(in Objects[k], from, to)) hidden = true;
            if (!hidden) return false;
            for (int k = 0; k < ObjectCount; k++)
                if (Objects[k].Kind == SecondaryKind.Eye && faction >= 0 && !Rules.IsHostile(faction, Objects[k].Faction) && Vec2.DistSq(Objects[k].Pos, to) <= Objects[k].Radius * Objects[k].Radius) return false;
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
                    if (cellOf[t] < 0 || Vec2.DistSq(Objects[k].Pos, E[t].M.Pos) > r2) continue;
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
                if (holder >= 0 && (!E[SlotEntity[holder]].Alive || Vec2.DistSq(E[SlotEntity[holder]].M.Pos, Pickups[k].Pos) > pr2)) Pickups[k].HolderPlus1 = 0; // 扔的人走开了：之后他也可以再捡
                for (int q = 0; q < SlotEntity.Length && !gone; q++)
                {
                    int p = SlotEntity[q];
                    if (q == Pickups[k].HolderPlus1 - 1) continue;
                    if (!E[p].Alive || !E[p].Deployed || Vec2.DistSq(E[p].M.Pos, Pickups[k].Pos) > pr2) continue;
                    if (Pickups[k].Dim == Pickup.FlaskCharge)
                    {
                        // 血瓶的充能：走过去就加一次；满了的人捡不起来，留给别人
                        if (E[p].M.FlaskCharges >= g.Flask.Charges) continue;
                        E[p].M.FlaskCharges++; gone = true;
                        Emit(MatchEventType.ElementTaken, p, Pickups[k].Dim, Pickups[k].Pos);
                        continue;
                    }
                    if (Carry[q][Pickups[k].Dim]) continue;
                    Carry[q][Pickups[k].Dim] = true; gone = true;
                    Emit(MatchEventType.ElementTaken, p, Pickups[k].Dim, Pickups[k].Pos);
                }
                if (gone) Pickups[k] = Pickups[--PickupCount];
            }
        }
    }
}
