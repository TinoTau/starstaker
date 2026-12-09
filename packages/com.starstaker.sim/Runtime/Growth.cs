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
        public int Owner;          // 放它的玩家（实体编号）
        public byte Faction;
        public Vec2 Pos; public float Y;
        public float Facing;       // 屏障朝哪边
        public float Radius;       // 三角雷：爆炸半径；烟：散开之后的半径；真眼：侦测范围；能量站：触碰范围；屏障：弯曲时的半径（平直为 0）
        public float Width, Arc;   // 屏障：宽度（弧长）与弯过的角度（弧度；0 为平直，2π 为一整圈）
        public float Hp, MaxHp;    // 真眼、屏障、能量站的护盾
        public int BornTick, ArmTick, DieTick; // ArmTick：三角雷到这个 tick 爆炸；烟到这个 tick 散到最大
        public int Uses;           // 能量站还能触发几次
        public uint Touched;       // 能量站：哪些席位的玩家已经领过（按席位的位）
        public byte LvRange, LvSpeed, LvTrack; // 放出时主人这把副武器的三个等级
    }

    /// <summary>地上的一个肉鸽元素。</summary>
    public struct Pickup
    {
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
            if (s.BarrierStops(c.SourceFaction, s.E[c.Source].M.Pos, s.E[c.Target].M.Pos, c.Amount)) { c.Cancelled = true; c.Verdict = HitVerdict.Blocked; }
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
        int smokeCount, barrierCount, eyeCount;
        int[] markUntil; bool anyMarks;      // 真眼的标记（GDD-03-R012.3）：实体到哪个 tick 为止仍对守方可见
        Rng growthRng;                       // 掉落用自己的随机数：不打乱对局别处的随机序列

        void InitGrowth()
        {
            var g = Rules.Growth;
            int slots = SlotEntity.Length;
            if (g.DefaultSecondary < -1 || g.DefaultSecondary > (int)SecondaryKind.Station) throw new ArgumentException("Growth.DefaultSecondary " + g.DefaultSecondary + " is not -1 (none) or one of 0 to " + (int)SecondaryKind.Station);
            if (g.StartMainLevel < 0 || g.StartMainLevel > g.MainMax || g.StartSecLevel < 0 || g.StartSecLevel > g.SecMax) throw new ArgumentException("Growth start levels " + g.StartMainLevel + "/" + g.StartSecLevel + " are outside 0 to " + g.MainMax + "/" + g.SecMax);
            RogMain = new byte[slots][]; RogSec = new byte[slots][]; Carry = new bool[slots][];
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
                SecCharges[q] = g.DefaultSecondary >= 0 ? g.Capacity((SecondaryKind)g.DefaultSecondary) : 0;
            }
            Objects = new FieldObject[g.MaxObjects];
            Pickups = new Pickup[g.MaxPickups];
            MaterialTally = new int[Rules.Materials.Length];
            markUntil = new int[Count];
            growthRng = new Rng(Rules.Seed ^ 0x47524F57);
        }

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
            if (E[target].Kind == EntityKind.Player)
            {
                uint bit = 1u << SlotOf[target];
                for (int k = 0; k < ObjectCount; k++) if (Objects[k].Kind == SecondaryKind.Station) Objects[k].Touched &= ~bit;
                return;
            }
            if (E[target].Faction != Rules.WildFaction || target == BossEntity || sourceFaction < 0 || Rules.IsHostile(sourceFaction, Rules.Pve.Defenders)) return;
            var g = Rules.Growth;
            Vec2 at = E[target].M.Pos;
            if (E[target].Unit == Rules.Pve.NativeElite)
            {
                for (int k = 0; k < g.EliteElements; k++) DropElement(k == 0 ? at : new Vec2(at.X + growthRng.Range(-g.DropSpread, g.DropSpread), at.Z + growthRng.Range(-g.DropSpread, g.DropSpread)), false);
                for (int k = 0; k < g.EliteRareDrops; k++) DropMaterial(source, target, MatchRuleSet.MatCore);
                return;
            }
            if (growthRng.Next01() < g.ElementDropChance) DropElement(at, true);
            if (growthRng.Next01() < g.CommonDropChance) DropMaterial(source, target, MatchRuleSet.MatHide);
            if (growthRng.Next01() < g.RareDropChance) DropMaterial(source, target, MatchRuleSet.MatCore);
        }

        /// <summary>吸能（近战的追踪维度，GDD-04-R002.1）：造成的伤害按比例回到自己的护盾。</summary>
        void Lifesteal(int source, float dealt)
        {
            int lv = MainLevel(source, Rog.Track);
            if (lv <= 0 || !E[source].Alive) return;
            float max = Rules.Units[E[source].Unit].MaxShield;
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

        void UseSecondary(int i)
        {
            int q = SlotOf[i];
            var g = Rules.Growth;
            if (Ended || SecKind[q] < 0 || SecCharges[q] <= 0 || Tick < secLockTick[q] || E[i].M.StaggerLeft > 0 || E[i].M.SafeLeft > 0) return;
            var kind = (SecondaryKind)SecKind[q];
            int lr = SecLevel(i, Rog.Range), ls = SecLevel(i, Rog.Speed), lt = SecLevel(i, Rog.Track);
            float facing = E[i].M.Facing;
            var dir = new Vec2((float)Math.Cos(facing), (float)Math.Sin(facing));
            Vec2 pos = E[i].M.Pos;
            float maxShield = Rules.Units[E[i].Unit].MaxShield;
            var o = new FieldObject { Kind = kind, Owner = i, Faction = E[i].Faction, Facing = facing, BornTick = Tick, DieTick = int.MaxValue, LvRange = (byte)lr, LvSpeed = (byte)ls, LvTrack = (byte)lt };
            switch (kind)
            {
                case SecondaryKind.Mine:
                    o.Pos = ThrowPoint(pos, dir, g.Mine.ThrowDist * (1f + g.Mine.ThrowPerTrack * lt));
                    o.Radius = Rules.Weapons[MatchRuleSet.WeaponTriMine].BlastRadius * (1f + g.Mine.BlastPerRange * lr);
                    o.ArmTick = Tick + Ticks(g.Mine.FlightSec) + Ticks(Math.Max(g.Mine.FuseMinSec, g.Mine.FuseSec - g.Mine.FusePerSpeed * ls));
                    break;
                case SecondaryKind.Smoke:
                    o.Pos = ThrowPoint(pos, dir, g.Smoke.ThrowDist);
                    o.Radius = g.Smoke.Radius * (1f + g.Smoke.RadiusPerRange * lr);
                    o.ArmTick = Tick + Math.Max(1, Ticks(g.Smoke.SpreadSec / (1f + g.Smoke.SpreadPerSpeed * ls)));
                    o.DieTick = Tick + Ticks(g.Smoke.LifeSec + g.Smoke.LifePerTrack * lt);
                    break;
                case SecondaryKind.Eye:
                {
                    o.Pos = ThrowPoint(pos, dir, g.Eye.ThrowDist);
                    o.Radius = g.Eye.Radius * (1f + g.Eye.RadiusPerRange * lr);
                    o.Hp = o.MaxHp = maxShield * g.Eye.ShieldFraction;
                    // 同时部署有上限（GDD-03-R015）：超出时最早放的那只消失
                    int mine = 0;
                    for (int k = 0; k < ObjectCount; k++) if (Objects[k].Kind == SecondaryKind.Eye && Objects[k].Owner == i) mine++;
                    for (int k = 0; k < ObjectCount && mine >= g.Eye.MaxDeployed; k++)
                        if (Objects[k].Kind == SecondaryKind.Eye && Objects[k].Owner == i) { RemoveObject(k); k--; mine--; }
                    break;
                }
                case SecondaryKind.Barrier:
                    o.Pos = pos + dir * g.Barrier.Ahead;
                    o.Width = g.Barrier.Width * (1f + g.Barrier.WidthPerRange * lr);
                    o.Arc = 6.2831853f * ls / g.SecMax;
                    o.Radius = BarrierShape.Radius(o.Width, o.Arc, g.Barrier);
                    o.Hp = o.MaxHp = maxShield * g.Barrier.ShieldFraction;
                    o.DieTick = Tick + Ticks(GrowthRules.Stepped(lt, g.SecMax, g.Barrier.LifeSec, g.Barrier.LifeMinSec, g.Barrier.LifeMaxSec));
                    break;
                default:
                    o.Pos = ThrowPoint(pos, dir, g.Station.Ahead);
                    o.Radius = g.Station.TouchRadius * (1f + g.Station.TouchPerRange * lr);
                    o.Hp = o.MaxHp = maxShield * g.Station.ShieldFraction;
                    o.Uses = g.Station.Uses;
                    o.DieTick = Tick + Ticks(GrowthRules.Linear(ls, g.SecMax, g.Station.LifeMinSec, g.Station.LifeMaxSec));
                    break;
            }
            o.Y = Terrain.FieldHeight(o.Pos.X, o.Pos.Z);
            if (ObjectCount == Objects.Length) RemoveObject(0); // 满了：最旧的消失
            Objects[ObjectCount++] = o;
            CountObjects();
            SecCharges[q]--;
            if (SecReadyTick[q] == 0) SecReadyTick[q] = Tick + Ticks(g.ChargeSec(kind)); // 串行充能，释放即开始恢复（GDD-03-R002.1）
            secLockTick[q] = Tick + Ticks(g.SecondaryLockSec);
            Emit(MatchEventType.SecondaryUsed, i, (int)kind, o.Pos);
        }

        void RemoveObject(int k)
        {
            for (int j = k; j < ObjectCount - 1; j++) Objects[j] = Objects[j + 1];
            ObjectCount--;
            CountObjects();
        }

        void CountObjects()
        {
            smokeCount = barrierCount = eyeCount = 0;
            for (int k = 0; k < ObjectCount; k++)
            {
                if (Objects[k].Kind == SecondaryKind.Smoke) smokeCount++;
                else if (Objects[k].Kind == SecondaryKind.Barrier) barrierCount++;
                else if (Objects[k].Kind == SecondaryKind.Eye) eyeCount++;
            }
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
        bool SmokeHides(int faction, Vec2 from, Vec2 to)
        {
            var sm = Rules.Growth.Smoke;
            if (Vec2.DistSq(from, to) <= sm.SeeDist * sm.SeeDist) return false;
            bool hidden = false;
            for (int k = 0; k < ObjectCount && !hidden; k++)
                if (Objects[k].Kind == SecondaryKind.Smoke && SegCircle(from, to, Objects[k].Pos, SmokeRadius(in Objects[k]))) hidden = true;
            if (!hidden) return false;
            for (int k = 0; k < ObjectCount; k++)
                if (Objects[k].Kind == SecondaryKind.Eye && faction >= 0 && !Rules.IsHostile(faction, Objects[k].Faction) && Vec2.DistSq(Objects[k].Pos, to) <= Objects[k].Radius * Objects[k].Radius) return false;
            return true;
        }

        /// <summary>
        /// attackerFaction 一方从 a 到 b 的这一击有没有被屏障挡下（GDD-03-R016.2：只挡敌方的攻击）。挡下的话这一击的伤害记在屏障的护盾上，打空了屏障消失。
        /// </summary>
        public bool BarrierStops(int attackerFaction, Vec2 a, Vec2 b, float damage)
        {
            if (barrierCount == 0 || attackerFaction < 0) return false;
            for (int k = 0; k < ObjectCount; k++)
            {
                if (Objects[k].Kind != SecondaryKind.Barrier || !Rules.IsHostile(attackerFaction, Objects[k].Faction)) continue;
                if (!BarrierShape.Crossed(Objects[k].Pos, Objects[k].Facing, Objects[k].Width, Objects[k].Arc, Rules.Growth.Barrier, a, b)) continue;
                Objects[k].Hp -= damage;
                if (Objects[k].Hp <= 0f) RemoveObject(k);
                return true;
            }
            return false;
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
            anyMarks = false;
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
            // 充能
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                if (SecKind[q] < 0 || SecReadyTick[q] == 0 || Tick < SecReadyTick[q]) continue;
                var kind = (SecondaryKind)SecKind[q];
                SecCharges[q]++;
                SecReadyTick[q] = SecCharges[q] < g.Capacity(kind) ? Tick + Ticks(g.ChargeSec(kind)) : 0;
            }
            // 场上的副武器
            for (int k = ObjectCount - 1; k >= 0; k--)
            {
                var o = Objects[k];
                if (o.Kind == SecondaryKind.Mine)
                {
                    if (Tick < o.ArmTick) continue;
                    RemoveObject(k);
                    var w = Rules.Weapons[MatchRuleSet.WeaponTriMine];
                    BlastAt(o.Owner, o.Faction, Terrain.Band(o.Y), w, w.Damage, o.Radius, 0, 0, o.Pos, o.Y);
                    continue;
                }
                if (Tick >= o.DieTick) { RemoveObject(k); continue; }
                if (o.Kind != SecondaryKind.Station) continue;
                float r2 = o.Radius * o.Radius;
                for (int q = 0; q < SlotEntity.Length && Objects[k].Uses > 0; q++)
                {
                    int p = SlotEntity[q];
                    if (!E[p].Alive || !E[p].Deployed || Rules.IsHostile(o.Faction, E[p].Faction) || (Objects[k].Touched & (1u << q)) != 0) continue;
                    if (Vec2.DistSq(E[p].M.Pos, o.Pos) > r2) continue;
                    Objects[k].Touched |= 1u << q; Objects[k].Uses--;
                    // 重复领取叠加持续时间而非等级（GDD-03-R022.1）
                    BuffUntilTick[q] = Math.Max(BuffUntilTick[q], Tick) + Ticks(GrowthRules.Linear(o.LvTrack, g.SecMax, g.Station.BuffMinSec, g.Station.BuffMaxSec));
                    Emit(MatchEventType.StationBuff, p, 0, o.Pos);
                }
                if (Objects[k].Uses == 0) RemoveObject(k);
            }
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
                    if (!E[p].Alive || !E[p].Deployed || Carry[q][Pickups[k].Dim] || Vec2.DistSq(E[p].M.Pos, Pickups[k].Pos) > pr2) continue;
                    Carry[q][Pickups[k].Dim] = true; gone = true;
                    Emit(MatchEventType.ElementTaken, p, Pickups[k].Dim, Pickups[k].Pos);
                }
                if (gone) Pickups[k] = Pickups[--PickupCount];
            }
        }
    }
}
