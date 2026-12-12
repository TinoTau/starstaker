// 角色身上的状态（V0.27.2；毒素、光学迷彩、附着的真眼；传播规则 GDD-04-R012 至 R017）。
//
// 结构与 Secondary.cs 是同一个思路：
//   1. 一种状态是什么，是数据：GrowthRules.Statuses 表里的一行（StatusDef）——它有哪些作用（StatusEffect）、对玩家和对别的单位各持续多久、怎么传播、被什么清掉。
//   2. 谁身上有什么，是一张表：Status[种类][实体]（StatusState）——到什么时候、是谁那一方放的、会不会传染、带多大的范围。
//   3. 通用规则只读“作用”：禁止恢复看 NoRegen，看不看得见看 Hidden、Revealed、Sight。它们不问这是哪一种状态、从哪个套装来的。
//   4. 传播只有一份代码（StepStatuses）：按表里写的方式（身体接触、进入范围）传给释放者的敌对方（R012.4），已感染的不刷新（R013.2），到期可再感染（R013.3），
//      不限代数与总数（R013.4），当个 tick 新感染的下个 tick 才能传出去（R017 的“零时间递归”）。
// 加一种新状态：在 StatusKind 里加一个名字、在 GrowthRules.Statuses 里加一行；要新的作用就在 StatusEffect 里加一位，并在读它的那条通用规则里用上。
using System;

namespace StarStaker.Sim
{
    public enum StatusKind { Poison = 0, Cloak = 1, EyeTag = 2, Shrunk = 3, Duel = 4, Mark = 5, Count = 6 }

    /// <summary>状态的作用。通用规则只看这些。</summary>
    [Flags]
    public enum StatusEffect
    {
        None = 0,
        NoRegen = 1,   // 禁止护盾恢复（毒素，GDD-03-R010.1；机器人的维修恢复同样禁止，GDD-04-R016——维修恢复本身还没有做）
        Hidden = 2,    // 对敌方不可见（光学迷彩，R011.1），除非在敌方真眼的侦测范围里，或刚攻击、受击而短暂显形（R011.3）
        Revealed = 4,  // 对释放者一方始终可见（附着的真眼）
        Sight = 8,     // 给释放者一方提供它周围的视野（附着的真眼）
        Small = 16,    // 体型缩小（范围 6 级）；缩到多小在 StatusState.Value 里（体积比例）
        Slow = 32,     // 移动变慢（死斗）
        Marked = 64,   // 被标靶：标记它的人每开一枪都有一发派生弹道追过来
    }

    public enum SpreadBy { None = 0, Touch = 1, Range = 2 }

    /// <summary>状态表的一行。</summary>
    public sealed class StatusDef
    {
        public string Name;
        public bool FromSecondary;          // 由副武器及其套装带来的状态（毒素、迷彩、附着的子眼）：释放者换装时随之消失（EQP-58）。主武器肉鸽效果的状态不是
        public StatusEffect Effects;
        public float PlayerSec, OtherSec;   // 落在玩家身上、落在机器人与怪物身上各持续多久（GDD-04-R014：机器人为玩家的 1/4；怪物规则库没写，按机器人算，假设）
        public SpreadBy Spread;             // 带“会传染”的实例怎么传：身体接触，或别人进入它的范围（R012.2）
        public float TouchGap;              // 身体接触：两个身体之间不超过这么远算碰到（占位）
        public bool ClearedBySmoke;         // 进入烟雾即清除（附着的真眼，GDD-03-R009.2、R014.2）
        public Trait SpreadTrait;           // 传染出去的每一例记在释放者的哪个套装效果名下（数据收集）
        public float RevealSec;             // Hidden：在云内攻击或受击后显形这么久（R011.3“短暂”，占位）
    }

    /// <summary>一个实体身上的一种状态。UntilTick 不大于当前 tick 即没有。</summary>
    public struct StatusState
    {
        public int UntilTick, SinceTick;
        public int Owner;        // 最初的释放者（实体；他死了传播链也不断，GDD-04-R015.2）
        public byte Faction;     // 释放者的阵营：只在它的敌对方之间传播，作用（视野）也归这一方
        public bool Contagious;
        public float Radius;     // 带范围的状态（附着的真眼）：侦测范围
        public int Root;         // 这条传播链最初那一次的事件编号（R017）
        public int InsideTick;   // 迷彩：最近一次还在云里的 tick
        public int RevealUntil;  // 迷彩：到这个 tick 为止显形
        public float Value;      // 缩小：现在的体积是原来的多少（1/3 至 1）
        public float Hp;         // 附着的真眼：还剩多少护盾（GDD-03-R014.3：显形时可被摧毁）
    }

    public sealed partial class Simulation
    {
        /// <summary>Status[种类][实体]。只在开了成长线的对局里有。</summary>
        public StatusState[][] Status;
        readonly int[] statusActive = new int[(int)StatusKind.Count];
        int statusActiveTotal; // 开局以来一共得上过多少次状态（只增不减）：用来看“这一下有没有新得上”
        int nextStatusRoot;

        void InitStatus()
        {
            if (Rules.Growth.Statuses.Length != (int)StatusKind.Count) throw new ArgumentException("Growth.Statuses must have one row per StatusKind (" + (int)StatusKind.Count + "), it has " + Rules.Growth.Statuses.Length);
            Status = new StatusState[(int)StatusKind.Count][];
            for (int k = 0; k < Status.Length; k++) Status[k] = new StatusState[E.Length];
        }

        public bool HasStatus(int e, StatusKind kind) { return Status != null && Tick < Status[(int)kind][e].UntilTick; }

        /// <summary>实体 e 身上此刻有没有带某个作用的状态。</summary>
        bool HasEffect(int e, StatusEffect effect)
        {
            if (Status == null) return false;
            for (int k = 0; k < Status.Length; k++)
                if (statusActive[k] > 0 && Tick < Status[k][e].UntilTick && (Rules.Growth.Statuses[k].Effects & effect) != 0) return true;
            return false;
        }

        /// <summary>
        /// 让实体 e 得上一种状态。已经有的不刷新（GDD-04-R013.2），返回假；sec 小于 0 时按表里对这类目标的时长。
        /// root 为 0 表示这是一条新的传播链。
        /// </summary>
        public bool Afflict(int e, StatusKind kind, int faction, int owner, bool contagious, float radius, int root, float sec)
        {
            ref StatusState st = ref Status[(int)kind][e];
            if (Tick < st.UntilTick) return false;
            var def = Rules.Growth.Statuses[(int)kind];
            if (sec < 0f) sec = E[e].Kind == EntityKind.Player ? def.PlayerSec : def.OtherSec;
            st = new StatusState { UntilTick = Tick + Math.Max(1, Ticks(sec)), SinceTick = Tick, Owner = owner, Faction = (byte)faction, Contagious = contagious, Radius = radius, Root = root != 0 ? root : ++nextStatusRoot, InsideTick = Tick };
            if (kind == StatusKind.EyeTag) st.Hp = (owner >= 0 ? MaxShieldOf(owner) : 0f) * Rules.Growth.Eye.AttachedShieldFraction;
            statusActive[(int)kind]++; statusActiveTotal++;
            return true;
        }

        /// <summary>
        /// 附着的真眼可被摧毁（GDD-03-R014.3）：携带者站在自己一方真眼的侦测范围里时，子眼显形；这时他的友方朝他打的一击（平时会穿过队友）打在子眼上，
        /// 扣它的护盾，打空即摧毁。返回这一击有没有被子眼吃掉。
        /// </summary>
        /// <summary>
        /// 这一击（a 到 b）穿过一个身上挂着敌方子眼的己方单位：先打在那只眼上（用户 2026-12-11：“MOBA 模式下都应该先打眼”）。
        /// shooter 是出手的人：自己头上的那只不算——这一击从自己身上出发，必然“穿过”自己，算进去的话他的每一枪、每一刀都被自己头上的眼吃掉，
        /// 而眼被打掉后马上又会被附着上，结果是带着眼的人谁也打不死（2026-12-11 实测双方带真眼 B 套时步枪、榴弹 0 击杀）。自己头上的眼要靠队友打掉，或者进烟雾清除。
        /// </summary>
        bool HitAttachedEye(int room, int attackerFaction, int shooter, Vec2 a, Vec2 b, float damage)
        {
            if (Status == null || statusActive[(int)StatusKind.EyeTag] == 0) return false;
            var tags = Status[(int)StatusKind.EyeTag];
            for (int e = 0; e < Count; e++)
            {
                if (e == shooter || tags[e].UntilTick <= Tick || !Body(e) || E[e].M.Room != room || Rules.IsHostile(attackerFaction, E[e].Faction) || !Rules.IsHostile(attackerFaction, tags[e].Faction)) continue;
                if (!SegCircle(a, b, E[e].M.Pos, Rules.Units[E[e].Unit].Radius) || !EyeSees(attackerFaction, room, E[e].M.Pos)) continue;
                tags[e].Hp -= damage;
                if (tags[e].Hp <= 0f) ClearStatus(e, StatusKind.EyeTag);
                return true;
            }
            return false;
        }

        /// <summary>还在来源里面的状态（迷彩云）：每个 tick 续上，离开后再留 lingerSec（没有残留效果时为 0）。</summary>
        void Sustain(int e, StatusKind kind, int faction, int owner, float lingerSec)
        {
            ref StatusState st = ref Status[(int)kind][e];
            int until = Tick + 2 + Ticks(lingerSec);
            if (Tick >= st.UntilTick) { Afflict(e, kind, faction, owner, false, 0f, 0, 0f); st.UntilTick = until; return; }
            st.UntilTick = Math.Max(st.UntilTick, until); st.InsideTick = Tick;
        }

        void ClearStatus(int e, StatusKind kind)
        {
            ref StatusState st = ref Status[(int)kind][e];
            if (st.UntilTick == 0) return;
            st = default(StatusState);
            statusActive[(int)kind]--;
        }

        /// <summary>实体死亡：它身上的状态都清掉（实体的格子会被下一只怪物重用）。</summary>
        void StatusDeath(int e) { for (int k = 0; k < Status.Length; k++) ClearStatus(e, (StatusKind)k); }

        /// <summary>
        /// 实体 e 主动攻击了一下。迷彩：在云里是短暂显形、随后重新隐形（GDD-03-R011.3）；离开云之后靠残留隐形的，攻击即解除（R011.2）。
        /// </summary>
        void StatusOnAttack(int e)
        {
            if (Status == null || statusActive[(int)StatusKind.Cloak] == 0 || !HasStatus(e, StatusKind.Cloak)) return;
            ref StatusState st = ref Status[(int)StatusKind.Cloak][e];
            if (st.InsideTick >= Tick - 1) st.RevealUntil = Tick + Ticks(Rules.Growth.Statuses[(int)StatusKind.Cloak].RevealSec);
            else ClearStatus(e, StatusKind.Cloak);
        }

        /// <summary>实体 e 挨了一下：在云里的短暂显形（R011.3）。</summary>
        void StatusOnHit(int e)
        {
            if (Status == null || statusActive[(int)StatusKind.Cloak] == 0 || !HasStatus(e, StatusKind.Cloak)) return;
            ref StatusState st = ref Status[(int)StatusKind.Cloak][e];
            if (st.InsideTick >= Tick - 1) st.RevealUntil = Tick + Ticks(Rules.Growth.Statuses[(int)StatusKind.Cloak].RevealSec);
        }

        bool InAnySmoke(int room, Vec2 p)
        {
            for (int k = 0; k < ObjectCount; k++)
                if (Objects[k].Room == room && Objects[k].Kind == SecondaryKind.Smoke && InSmoke(in Objects[k], p)) return true;
            return false;
        }

        /// <summary>每个 tick：到期的结束、被烟清掉的清掉、会传染的传出去。</summary>
        void StepStatuses()
        {
            for (int k = 0; k < Status.Length; k++)
            {
                if (statusActive[k] == 0) continue;
                var def = Rules.Growth.Statuses[k];
                var row = Status[k];
                for (int e = 0; e < Count; e++)
                {
                    if (row[e].UntilTick == 0) continue;
                    if (Tick >= row[e].UntilTick || (def.ClearedBySmoke && smokeCount > 0 && InAnySmoke(E[e].M.Room, E[e].M.Pos))) { ClearStatus(e, (StatusKind)k); continue; }
                    if (!row[e].Contagious || def.Spread == SpreadBy.None || row[e].SinceTick >= Tick) continue; // 当个 tick 新得上的，下个 tick 才能传（R017）
                    float mine = Rules.Units[E[e].Unit].Radius;
                    for (int j = 0; j < Count; j++)
                    {
                        if (j == e || row[j].UntilTick > Tick || !Body(j) || E[j].M.Room != E[e].M.Room || !Rules.IsHostile(row[e].Faction, E[j].Faction)) continue; // 只在释放者的敌对方之间传（R012.4）
                        float reach = def.Spread == SpreadBy.Touch ? mine + Rules.Units[E[j].Unit].Radius + def.TouchGap : row[e].Radius;
                        if (Vec2.DistSq(E[e].M.Pos, E[j].M.Pos) > reach * reach) continue;
                        if (row[j].UntilTick != 0) ClearStatus(j, (StatusKind)k); // 刚到期、还没轮到清的：到期即可再感染（R013.3）
                        Afflict(j, (StatusKind)k, row[e].Faction, row[e].Owner, true, row[e].Radius, row[e].Root, -1f);
                        CreditSpecial(row[e].Owner, def.SpreadTrait, 1f);
                    }
                }
            }
        }

        /// <summary>f 一方的真眼（放在场上的，和附着在别人身上的）看不看得到位置 p。</summary>
        bool EyeSees(int f, int room, Vec2 p)
        {
            for (int k = 0; k < ObjectCount; k++)
                if (Objects[k].Room == room && Objects[k].Kind == SecondaryKind.Eye && !Rules.IsHostile(f, Objects[k].Faction) && Vec2.DistSq(Objects[k].Pos, p) <= Objects[k].Radius * Objects[k].Radius) return true;
            if (statusActive[(int)StatusKind.EyeTag] == 0) return false;
            var tags = Status[(int)StatusKind.EyeTag];
            for (int e = 0; e < Count; e++)
                if (tags[e].UntilTick > Tick && E[e].M.Room == room && !Rules.IsHostile(f, tags[e].Faction) && Vec2.DistSq(E[e].M.Pos, p) <= tags[e].Radius * tags[e].Radius) return true;
            return false;
        }

        /// <summary>状态对视野的作用，在 UpdateVisibility 的末尾（真眼之后）：先加视野（Sight、Revealed），再减（Hidden）。隐形的副武器实体被敌方真眼看到过就永久显形（GDD-03-R012.2）。</summary>
        void StatusVisibility()
        {
            for (int k = 0; k < Status.Length; k++)
            {
                if (statusActive[k] == 0) continue;
                var fx = Rules.Growth.Statuses[k].Effects;
                if ((fx & (StatusEffect.Sight | StatusEffect.Revealed)) == 0) continue;
                var row = Status[k];
                for (int e = 0; e < Count; e++)
                {
                    if (row[e].UntilTick <= Tick || cellOf[e] < 0) continue;
                    var vis = Vis[row[e].Faction];
                    if ((fx & StatusEffect.Revealed) != 0) vis[e] = true;
                    if ((fx & StatusEffect.Sight) == 0) continue;
                    float r2 = row[e].Radius * row[e].Radius;
                    for (int t = 0; t < Count; t++) if (cellOf[t] >= 0 && E[t].M.Room == E[e].M.Room && Vec2.DistSq(E[e].M.Pos, E[t].M.Pos) <= r2) vis[t] = true;
                }
            }
            for (int k = 0; k < Status.Length; k++)
            {
                if (statusActive[k] == 0 || (Rules.Growth.Statuses[k].Effects & StatusEffect.Hidden) == 0) continue;
                var row = Status[k];
                for (int e = 0; e < Count; e++)
                {
                    if (row[e].UntilTick <= Tick || row[e].RevealUntil > Tick) continue;
                    for (int f = 0; f < Vis.Length; f++)
                        if (Vis[f][e] && Rules.IsHostile(f, E[e].Faction) && !EyeSees(f, E[e].M.Room, E[e].M.Pos)) Vis[f][e] = false;
                }
            }
            for (int k = 0; k < ObjectCount; k++)
            {
                if ((Objects[k].Flags & ObjFlags.Hidden) == 0) continue;
                for (int f = 0; f < Vis.Length; f++)
                    if ((Objects[k].SeenBy & (1u << f)) == 0 && Rules.IsHostile(f, Objects[k].Faction) && EyeSees(f, Objects[k].Room, Objects[k].Pos)) Objects[k].SeenBy |= 1u << f;
            }
        }

        /// <summary>这个实体要不要发给 viewer 的客户端：他看得见的都发；看不见的，只有此刻正拉着他（他在它的引力范围附近）的才发。</summary>
        public bool ObjectSentTo(int viewer, int f, in FieldObject o)
        {
            if (ObjectVisibleTo(f, in o)) return true;
            if (o.Gravity <= 0f || viewer < 0 || !E[viewer].Alive || E[viewer].M.Room != o.Room) return false;
            float reach = o.Gravity + 2f;
            return Vec2.DistSq(E[viewer].M.Pos, o.Pos) <= reach * reach;
        }

        /// <summary>f 一方看不看得见这个副武器实体：自己一方的都看得见；敌方隐形的要被真眼发现过。</summary>
        public bool ObjectVisibleTo(int f, in FieldObject o)
        {
            return (o.Flags & ObjFlags.Hidden) == 0 || f < 0 || !Rules.IsHostile(f, o.Faction) || (o.SeenBy & (1u << f)) != 0;
        }
    }
}
