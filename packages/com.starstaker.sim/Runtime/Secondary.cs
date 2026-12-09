// 副武器实体的行为与套装效果（V0.27.2，GDD-03、GDD-05-R010）。
//
// 结构（为什么这样分）：
//   1. 套装效果是数据：GrowthRules.Sets 一张表，每行“哪种副武器、哪一套、几件起效 → 一个 Trait”。玩家身上生效的效果 = 表里件数够了的那些行的并集。
//      4 件自然包含 2 件；A、B 两套混穿（2+2、2+4、4+2）就是两套各自够数的行并在一起，不需要为每种组合单独写规则。
//   2. 每个 Trait 对应一个“效果”对象（Aspect）。它只做两件事：实体放出时改它身上的数据（Deploy：标志、尺寸、时长），以及每个 tick、结束时做自己那一份事（Tick、End）。
//      一种副武器的基础行为也是一个 Aspect（排在最前）。一个实体的行为 = 基础 Aspect + 它带的各个 Trait 的 Aspect，按表里的次序依次作用。
//   3. 通用的规则只认实体身上的数据，不认它是哪种副武器、带了哪个套装：挡不挡攻击与移动看 ObjFlags.Solid、FriendPass 和它有没有形状；打不打得坏看 Indestructible；炸不炸看 NoBlast。
//      所以规则库里写明的组合（三角雷 A2+B2、A2+B4、A4+B2，GDD-03-R007）都是各效果独立作用的结果，代码里没有“如果同时有 A2 和 B4”这样的分支。
// 加一个新效果：在 Trait 里加一位、在 GrowthRules.Sets 里加一行、写一个 Aspect 并登记到 AspectFor。别处不用改。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    /// <summary>套装效果（每种副武器 A、B 两套，各有 2 件、4 件效果，GDD-03）。</summary>
    [Flags]
    public enum Trait : uint
    {
        None = 0,
        MineGiant = 1u << 0, MineSplit = 1u << 1, MineStealth = 1u << 2, MineRemote = 1u << 3,
        SmokePoison = 1u << 4, SmokeContagion = 1u << 5, SmokeCloak = 1u << 6, SmokeCloakLinger = 1u << 7,
        EyeOverhead = 1u << 8, EyeRoaming = 1u << 9, EyeAttach = 1u << 10, EyeSpread = 1u << 11,
        BarrierFollow = 1u << 12, BarrierShare = 1u << 13, BarrierSolid = 1u << 14, BarrierFriendPass = 1u << 15,
        StationRevive = 1u << 16, StationRefill = 1u << 17, StationPoisonWine = 1u << 18, StationImmortal = 1u << 19,
    }

    /// <summary>实体身上的性质。通用规则只看这些。</summary>
    [Flags]
    public enum ObjFlags : ushort
    {
        None = 0,
        NoBlast = 1,        // 结束时不爆炸
        Solid = 2,          // 物理掩体：双方的攻击与（机器人、怪物的）移动都被挡住
        Indestructible = 4, // 打不坏
        Hidden = 8,         // 隐形：敌方看不见，除非被敌方真眼发现
        FriendPass = 16,    // 物理掩体对友方放行：友方的攻击与角色可以通过
        Remote = 32,        // 等主人遥控引爆
        WithCarrier = 64,   // 跟着的那个实体不在了（死亡、离场），它也消失
        Uncounted = 128,    // 不占同时部署的额度（真眼 A2、A4 的眼，GDD-03-R013.2、R024）
        Contagious = 256,   // 它让人得上的状态会传染（烟雾弹 A4、真眼 B4）
    }

    /// <summary>套装表的一行。</summary>
    public sealed class SetEffect
    {
        public string Name;            // 如 mine-A2
        public SecondaryKind Kind;
        public int Set;                // 0：A 套；1：B 套
        public int Pieces;             // 这一套穿够几件起效：2 或 4
        public Trait Trait;
        public string Measure = "";   // 数据收集里这个效果的 special 一栏数的是什么（Perf.cs）；空：没有专门的量
    }

    /// <summary>套装效果里规则库没有给数字的量（占位），与规则库给了数字的量（注明出处）。</summary>
    public sealed class SetRules
    {
        public float GiantRadius = 2.5f;       // 占位：巨大化的三角雷的半径
        public float GiantSec = 10f;           // GDD-03-R005.1：持续 10 秒
        public int SplitCount = 6;             // GDD-03-R005.3：分裂为 6 枚普通子雷
        public float SplitRing = 3.5f;         // 占位：子雷落在母雷周围这么远的一圈上
        public float GravityRadiusMul = 1.2f;  // GDD-03-R006.3：引力范围略大于爆炸范围（“略大”取 1.2 倍，占位）
        public float GravityPull = 1.2f;       // 占位：每秒把范围内的敌对单位拉近这么多米（R006.2“轻微吸引”；强度是待定项 R006.5）
        public float RemoteMaxSec = 30f;       // GDD-03-R006.4：遥控引爆最长等待 30 秒
        public float ShareFraction = 0.25f;    // GDD-03-R017.2：分发当前剩余护盾的 25%
        public float ShareTouch = 1.2f;        // 占位：离屏障这么近算“接触”
        public float WineDurationMul = 2f;     // GDD-03-R021.2、R021.3：增益持续时间翻倍
        public float CloakLingerSec = 10f;     // GDD-03-R011.2：离开云后迷彩附着 10 秒
        public float AttachRadiusMul = 0.5f;   // 占位：附着在敌人身上的子眼，侦测范围是母眼的这么多倍
        public float OverheadHeight = 2.5f;    // 占位：头顶的真眼离地多高（只影响画面）
    }

    public sealed partial class Simulation
    {
        /// <summary>每个席位此刻生效的套装效果；能量站增益带着的效果（保留首个增益的特性，GDD-03-R022.1）；存酒保存下来、等下一次有效命中才继续的增益时长（tick）。</summary>
        public Trait[] SecTraits, BuffTraits;
        public int[] BuffSaved;
        /// <summary>每个席位此刻的增益是谁的能量站给的（实体）：增益上的套装效果起作用时，表现记在他名下。</summary>
        public int[] BuffOwner;

        // ------------------------------------------------------------------ 效果（Aspect）
        abstract class Aspect
        {
            /// <summary>实体放出时：改它身上的数据。按“基础在前、Trait 按位从低到高”的次序调用，后面的可以改前面定下的。</summary>
            public virtual void Deploy(Simulation s, ref FieldObject o) { }
            /// <summary>每个 tick。返回真表示它已经把这个实体移除了。</summary>
            public virtual bool Tick(Simulation s, int k) { return false; }
            /// <summary>实体到时间结束时（已经从场上取下）。</summary>
            public virtual void End(Simulation s, in FieldObject o) { }
            /// <summary>每个 tick，对穿着这个效果、在场的玩家：不靠扔出去的实体起作用的效果用它（头顶的真眼、游走的真眼）。</summary>
            public virtual void Wearer(Simulation s, int player) { }
            /// <summary>这个效果随玩家扔出去的实体走吗。只通过 Wearer 起作用的为假：它自己生成的实体由它自己标上。</summary>
            public virtual bool OnThrown { get { return true; } }
        }

        // ---- 三角雷 ----
        sealed class MineBase : Aspect
        {
            public override void Deploy(Simulation s, ref FieldObject o)
            {
                var m = s.Rules.Growth.Mine;
                Vec2 from = s.E[o.Owner].M.Pos;
                o.Pos = s.ThrowPoint(from, Dir(o.Facing), m.ThrowDist * (1f + m.ThrowPerTrack * o.LvTrack));
                o.Radius = s.Rules.Weapons[MatchRuleSet.WeaponTriMine].BlastRadius * (1f + m.BlastPerRange * o.LvRange);
                o.DieTick = s.Tick + s.Ticks(m.FlightSec) + s.Ticks(Math.Max(m.FuseMinSec, m.FuseSec - m.FusePerSpeed * o.LvSpeed));
            }
            public override void End(Simulation s, in FieldObject o)
            {
                if ((o.Flags & ObjFlags.NoBlast) != 0) return;
                var w = s.Rules.Weapons[MatchRuleSet.WeaponTriMine];
                s.creditOwner = o.Owner; s.creditTraits = o.Traits | o.Credit;
                s.BlastAt(o.Owner, o.Faction, s.Terrain.Band(o.Y), w, w.Damage, o.Radius, 0, 0, o.Pos, o.Y);
                s.creditTraits = Trait.None;
            }
        }

        /// <summary>A2：巨大化为不可破坏的物理掩体，持续 10 秒（R005.1）；没有爆炸伤害，也没有引力（R027）。</summary>
        sealed class MineGiant : Aspect
        {
            public override void Deploy(Simulation s, ref FieldObject o)
            {
                var n = s.Rules.Growth.SetNumbers;
                o.Flags |= ObjFlags.NoBlast | ObjFlags.Solid | ObjFlags.Indestructible;
                o.Body = n.GiantRadius;
                o.DieTick = s.Tick + s.Ticks(n.GiantSec);
            }
        }

        /// <summary>A4：母雷爆炸并分裂为 6 枚普通子雷（R005.3）；子雷继承肉鸽等级，不继承巨大化、隐形、引力（R005.4）。母雷的爆炸不受“巨大化无爆炸”影响（R027 备注）。</summary>
        sealed class MineSplit : Aspect
        {
            public override void Deploy(Simulation s, ref FieldObject o) { o.Flags &= ~ObjFlags.NoBlast; }
            public override void End(Simulation s, in FieldObject o)
            {
                var n = s.Rules.Growth.SetNumbers; var m = s.Rules.Growth.Mine;
                for (int c = 0; c < n.SplitCount; c++)
                {
                    float a = 6.2831853f * c / n.SplitCount;
                    var child = new FieldObject { Kind = SecondaryKind.Mine, Owner = o.Owner, Faction = o.Faction, Facing = a, BornTick = s.Tick, LvRange = o.LvRange, LvSpeed = o.LvSpeed, LvTrack = o.LvTrack, Credit = Trait.MineSplit };
                    child.Pos = s.ThrowPoint(o.Pos, Dir(a), n.SplitRing);
                    child.Radius = o.Radius;
                    child.DieTick = s.Tick + s.Ticks(m.FlightSec) + s.Ticks(Math.Max(m.FuseMinSec, m.FuseSec - m.FusePerSpeed * o.LvSpeed));
                    s.AddObject(child, Trait.None, false); // 普通子雷：只有基础行为，位置与引信已经定好
                }
                s.CreditSpecial(o.Owner, Trait.MineSplit, n.SplitCount);
            }
        }

        /// <summary>B2：隐形（R006.1）；轻微吸引附近的敌对目标，友方不受影响（R006.2）；引力范围略大于爆炸范围（R006.3）。</summary>
        sealed class MineStealth : Aspect
        {
            public override void Deploy(Simulation s, ref FieldObject o)
            {
                o.Flags |= ObjFlags.Hidden;
                o.Gravity = o.Radius * s.Rules.Growth.SetNumbers.GravityRadiusMul;
            }
            public override bool Tick(Simulation s, int k) { s.PullHostiles(in s.Objects[k]); return false; }
        }

        /// <summary>B4：继承 B2 的隐形与引力（4 件本来就包含 2 件），可主动遥控引爆，最长等待 30 秒（R006.4）。</summary>
        sealed class MineRemote : Aspect
        {
            public override void Deploy(Simulation s, ref FieldObject o)
            {
                o.Flags |= ObjFlags.Remote;
                o.DieTick = s.Tick + s.Ticks(s.Rules.Growth.SetNumbers.RemoteMaxSec);
            }
        }

        // ---- 烟雾弹、真眼：这一版只有基础行为；套装效果（毒素、迷彩、附着、繁殖）要先有“状态”和递归传播 ----
        sealed class SmokeBase : Aspect
        {
            public override void Deploy(Simulation s, ref FieldObject o)
            {
                var m = s.Rules.Growth.Smoke;
                o.Pos = s.ThrowPoint(s.E[o.Owner].M.Pos, Dir(o.Facing), m.ThrowDist);
                o.Radius = m.Radius * (1f + m.RadiusPerRange * o.LvRange);
                o.ArmTick = s.Tick + Math.Max(1, s.Ticks(m.SpreadSec / (1f + m.SpreadPerSpeed * o.LvSpeed)));
                o.DieTick = s.Tick + s.Ticks(m.LifeSec + m.LifePerTrack * o.LvTrack);
            }
        }

        /// <summary>云里的每个身体。onlyHostile：只算释放者的敌对方；onlyFriends：只算释放者一方。</summary>
        delegate void InCloud(Simulation s, int k, int e);
        static void ForEachInside(Simulation s, int k, bool onlyHostile, bool onlyFriends, InCloud act)
        {
            float r = s.Objects[k].Kind == SecondaryKind.Smoke ? s.SmokeRadius(in s.Objects[k]) : s.Objects[k].Radius, r2 = r * r;
            for (int e = 0; e < s.Count; e++)
            {
                if (!s.Body(e) || Vec2.DistSq(s.E[e].M.Pos, s.Objects[k].Pos) > r2) continue;
                bool hostile = s.Rules.IsHostile(s.Objects[k].Faction, s.E[e].Faction);
                if ((onlyHostile && !hostile) || (onlyFriends && hostile)) continue;
                act(s, k, e);
            }
        }

        /// <summary>A2 毒素：云里的敌对方中毒，玩家 60 秒、别的 15 秒，禁止护盾恢复，没有直接伤害（R010.1、GDD-04-R014）。会不会传染看实体上的标志（A4）。</summary>
        sealed class SmokePoison : Aspect
        {
            static readonly InCloud Apply = (s, k, e) => s.Afflict(e, StatusKind.Poison, s.Objects[k].Faction, s.Objects[k].Owner, (s.Objects[k].Flags & ObjFlags.Contagious) != 0, 0f, 0, -1f);
            // special：见 RegenDenied（中毒者本该恢复、却没有恢复的护盾）
            public override bool Tick(Simulation s, int k) { ForEachInside(s, k, true, false, Apply); return false; }
        }

        /// <summary>A4：毒素可通过身体接触递归传染（R010.2；传播本身在 StepStatuses）。</summary>
        sealed class SmokeContagion : Aspect
        {
            public override void Deploy(Simulation s, ref FieldObject o) { o.Flags |= ObjFlags.Contagious; }
        }

        /// <summary>B2 光学迷彩云：进入云的己方玩家和机器人隐形，对敌方不生效（R011.1；EQP-18，用户 2026-12-10）。离开之后留多久看实体上的 Linger（B4）。</summary>
        sealed class SmokeCloak : Aspect
        {
            static readonly InCloud Apply = (s, k, e) => { s.Sustain(e, StatusKind.Cloak, s.Objects[k].Faction, s.Objects[k].Owner, s.Objects[k].Linger); s.CreditSpecial(s.Objects[k].Owner, Trait.SmokeCloak, s.Dt); };
            public override bool Tick(Simulation s, int k) { ForEachInside(s, k, false, true, Apply); return false; }
        }

        /// <summary>B4：离开云后迷彩附着 10 秒（R011.2；主动攻击解除在 StatusOnAttack）。</summary>
        sealed class SmokeCloakLinger : Aspect
        {
            public override void Deploy(Simulation s, ref FieldObject o) { o.Linger = s.Rules.Growth.SetNumbers.CloakLingerSec; }
        }

        /// <summary>主人名下、带着某个效果的实体有没有在场。</summary>
        static bool HasChild(Simulation s, int owner, Trait mark)
        {
            for (int k = 0; k < s.ObjectCount; k++) if (s.Objects[k].Owner == owner && (s.Objects[k].Traits & mark) != 0) return true;
            return false;
        }

        /// <summary>套装自己生成的真眼：不占部署额度、没有肉鸽加成（R013.2），带着主人别的、随实体走的真眼效果（混穿时头顶的眼也会附着）。</summary>
        static void SpawnEye(Simulation s, int owner, Trait mark, ObjFlags flags)
        {
            var eye = s.Rules.Growth.Eye;
            var o = new FieldObject { Kind = SecondaryKind.Eye, Owner = owner, Faction = s.E[owner].Faction, Pos = s.E[owner].M.Pos, BornTick = s.Tick, DieTick = int.MaxValue, Radius = eye.Radius, Flags = flags | ObjFlags.Uncounted | ObjFlags.WithCarrier, CarrierPlus1 = owner + 1 };
            o.Hp = o.MaxHp = s.MaxShieldOf(owner) * eye.ShieldFraction;
            s.AddObject(o, mark | s.Thrown(s.SecTraits[s.SlotOf[owner]]), false);
        }

        /// <summary>A2：在主人头顶生成永久可见的真眼，随主人移动（R013.1）。</summary>
        sealed class EyeOverhead : Aspect
        {
            public override bool OnThrown { get { return false; } }
            public override void Wearer(Simulation s, int player) { if (!HasChild(s, player, Trait.EyeOverhead)) SpawnEye(s, player, Trait.EyeOverhead, ObjFlags.None); }
        }

        /// <summary>A4：一只隐形的真眼，不占普通部署额度，无肉鸽加成（R013.2），直接浮在主人头顶、随主人移动（EQP-19，用户 2026-12-10）。</summary>
        sealed class EyeRoaming : Aspect
        {
            public override bool OnThrown { get { return false; } }
            public override void Wearer(Simulation s, int player) { if (!HasChild(s, player, Trait.EyeRoaming)) SpawnEye(s, player, Trait.EyeRoaming, ObjFlags.Hidden); }
        }

        /// <summary>B2：进入侦测范围的敌人身上附着一只子眼，玩家 15 秒、别的 3.75 秒（R014.1、GDD-04-R014）；子眼不占部署额度（R024）。会不会繁殖看实体上的标志（B4）。</summary>
        sealed class EyeAttach : Aspect
        {
            static readonly InCloud Apply = (s, k, e) => { if (s.Afflict(e, StatusKind.EyeTag, s.Objects[k].Faction, s.Objects[k].Owner, (s.Objects[k].Flags & ObjFlags.Contagious) != 0, s.Objects[k].Radius * s.Rules.Growth.SetNumbers.AttachRadiusMul, 0, -1f)) s.CreditSpecial(s.Objects[k].Owner, Trait.EyeAttach, 1f); };
            public override bool Tick(Simulation s, int k) { ForEachInside(s, k, true, false, Apply); return false; }
        }

        /// <summary>B4：附着的子眼递归繁殖——别的敌人进入它的侦测范围也被附着（R014.4；传播本身在 StepStatuses）。</summary>
        sealed class EyeSpread : Aspect
        {
            public override void Deploy(Simulation s, ref FieldObject o) { o.Flags |= ObjFlags.Contagious; }
        }

        sealed class EyeBase : Aspect
        {
            static bool Counted(in FieldObject x, int owner) { return x.Kind == SecondaryKind.Eye && x.Owner == owner && (x.Flags & ObjFlags.Uncounted) == 0; }
            public override void Deploy(Simulation s, ref FieldObject o)
            {
                var m = s.Rules.Growth.Eye;
                o.Pos = s.ThrowPoint(s.E[o.Owner].M.Pos, Dir(o.Facing), m.ThrowDist);
                o.Radius = m.Radius * (1f + m.RadiusPerRange * o.LvRange);
                o.Hp = o.MaxHp = s.MaxShieldOf(o.Owner) * m.ShieldFraction;
                o.Flags |= ObjFlags.Hidden; // 真眼隐形（R012.2）
                // 同时部署有上限（GDD-03-R015）：超出时最早放的那只消失
                int mine = 0;
                for (int k = 0; k < s.ObjectCount; k++) if (Counted(in s.Objects[k], o.Owner)) mine++;
                for (int k = 0; k < s.ObjectCount && mine >= m.MaxDeployed; k++)
                    if (Counted(in s.Objects[k], o.Owner)) { s.RemoveObject(k); k--; mine--; }
            }
        }

        // ---- 屏障 ----
        sealed class BarrierBase : Aspect
        {
            public override void Deploy(Simulation s, ref FieldObject o)
            {
                var g = s.Rules.Growth; var m = g.Barrier;
                o.Pos = s.E[o.Owner].M.Pos + Dir(o.Facing) * m.Ahead;
                o.Width = m.Width * (1f + m.WidthPerRange * o.LvRange);
                o.Arc = 6.2831853f * o.LvSpeed / g.SecMax;
                o.Radius = BarrierShape.Radius(o.Width, o.Arc, m);
                o.Hp = o.MaxHp = s.MaxShieldOf(o.Owner) * m.ShieldFraction;
                o.DieTick = s.Tick + s.Ticks(GrowthRules.Stepped(o.LvTrack, g.SecMax, m.LifeSec, m.LifeMinSec, m.LifeMaxSec));
            }
        }

        /// <summary>A2：屏障跟随施法者移动（R017.1）。移动的屏障碰到障碍或角色不推挤（R018.3）：它只是换了位置。</summary>
        sealed class BarrierFollow : Aspect
        {
            public override void Deploy(Simulation s, ref FieldObject o) { o.CarrierPlus1 = o.Owner + 1; o.Ahead = s.Rules.Growth.Barrier.Ahead; }
        }

        /// <summary>A4：屏障接触友方时分发其当前剩余护盾的 25%，屏障扣除对应量；分发不递归（R017.2）。每名友方玩家一次。</summary>
        sealed class BarrierShare : Aspect
        {
            public override bool Tick(Simulation s, int k)
            {
                var n = s.Rules.Growth.SetNumbers;
                float reach = Math.Max(s.Objects[k].Width * 0.5f, s.Objects[k].Radius) + n.ShareTouch;
                for (int q = 0; q < s.SlotEntity.Length; q++)
                {
                    int p = s.SlotEntity[q];
                    if (!s.E[p].Alive || !s.E[p].Deployed || s.Rules.IsHostile(s.Objects[k].Faction, s.E[p].Faction) || (s.Objects[k].Touched & (1u << q)) != 0) continue;
                    if (Vec2.DistSq(s.E[p].M.Pos, s.Objects[k].Pos) > reach * reach) continue;
                    float give = s.Objects[k].Hp * n.ShareFraction;
                    s.Objects[k].Touched |= 1u << q;
                    s.Objects[k].Hp -= give;
                    float had = s.E[p].Shield;
                    s.E[p].Shield = Math.Min(s.MaxShieldOf(p), s.E[p].Shield + give);
                    s.CreditSpecial(s.Objects[k].Owner, Trait.BarrierShare, s.E[p].Shield - had);
                }
                return false;
            }
        }

        /// <summary>B2：不可破坏的物理掩体，双方角色和攻击均被阻挡（R018.1）。</summary>
        sealed class BarrierSolid : Aspect
        {
            public override void Deploy(Simulation s, ref FieldObject o) { o.Flags |= ObjFlags.Solid | ObjFlags.Indestructible; }
        }

        /// <summary>B4：友方角色和攻击可通过不可破坏屏障（R018.2）。</summary>
        sealed class BarrierFriendPass : Aspect
        {
            public override void Deploy(Simulation s, ref FieldObject o) { o.Flags |= ObjFlags.FriendPass; }
        }

        // ---- 能量站 ----
        sealed class StationBase : Aspect
        {
            public override void Deploy(Simulation s, ref FieldObject o)
            {
                var g = s.Rules.Growth; var m = g.Station;
                o.Pos = s.ThrowPoint(s.E[o.Owner].M.Pos, Dir(o.Facing), m.Ahead);
                o.Radius = m.TouchRadius * (1f + m.TouchPerRange * o.LvRange);
                o.Hp = o.MaxHp = s.MaxShieldOf(o.Owner) * m.ShieldFraction;
                o.Uses = m.Uses;
                o.DieTick = s.Tick + s.Ticks(GrowthRules.Linear(o.LvSpeed, g.SecMax, m.LifeMinSec, m.LifeMaxSec));
            }

            /// <summary>触碰：获得全部肉鸽 +1（R019.2）；可触发 6 次，每名玩家一次（R019.3）。增益带着这座站的套装效果；已有增益时叠加时长、保留首个增益的特性（R022.1）。</summary>
            public override bool Tick(Simulation s, int k)
            {
                var g = s.Rules.Growth;
                float r2 = s.Objects[k].Radius * s.Objects[k].Radius;
                for (int q = 0; q < s.SlotEntity.Length && s.Objects[k].Uses > 0; q++)
                {
                    int p = s.SlotEntity[q];
                    if (!s.E[p].Alive || !s.E[p].Deployed || s.Rules.IsHostile(s.Objects[k].Faction, s.E[p].Faction) || (s.Objects[k].Touched & (1u << q)) != 0) continue;
                    if (Vec2.DistSq(s.E[p].M.Pos, s.Objects[k].Pos) > r2) continue;
                    s.Objects[k].Touched |= 1u << q; s.Objects[k].Uses--;
                    bool running = s.Tick < s.BuffUntilTick[q];
                    if (!running) { s.BuffTraits[q] = s.Objects[k].Traits; s.BuffOwner[q] = s.Objects[k].Owner; }
                    if ((s.Objects[k].ClaimedOnce & (1u << q)) != 0) s.CreditSpecial(s.Objects[k].Owner, Trait.StationRefill, 1f); // 同一座站第二次领：续杯
                    s.Objects[k].ClaimedOnce |= 1u << q;
                    float sec = GrowthRules.Linear(s.Objects[k].LvTrack, g.SecMax, g.Station.BuffMinSec, g.Station.BuffMaxSec);
                    if ((s.BuffTraits[q] & (Trait.StationPoisonWine | Trait.StationImmortal)) != 0) sec *= g.SetNumbers.WineDurationMul; // B2、B4：时长翻倍
                    s.BuffUntilTick[q] = Math.Max(s.BuffUntilTick[q], s.Tick) + s.Ticks(sec);
                    s.BuffSaved[q] = 0;
                    s.Emit(MatchEventType.StationBuff, p, 0, s.Objects[k].Pos);
                }
                if (s.Objects[k].Uses > 0) return false;
                s.RemoveObject(k);
                return true;
            }
        }

        static Vec2 Dir(float facing) { return new Vec2((float)Math.Cos(facing), (float)Math.Sin(facing)); }

        /// <summary>
        /// Trait → 它的效果对象。能量站的四个效果不在这里：它们不改站本身，而是跟着增益落在玩家身上（BuffTraits），在增益的那几处规则里生效（StepBuffs、BuffDeath、RegenBlocked）。
        /// 表里没有登记的效果：玩家带着它开局时直接报错（RequireImplemented），不会悄悄当作没有。
        /// </summary>
        static readonly Dictionary<Trait, Aspect> AspectFor = new Dictionary<Trait, Aspect>
        {
            { Trait.MineGiant, new MineGiant() }, { Trait.MineSplit, new MineSplit() }, { Trait.MineStealth, new MineStealth() }, { Trait.MineRemote, new MineRemote() },
            { Trait.SmokePoison, new SmokePoison() }, { Trait.SmokeContagion, new SmokeContagion() }, { Trait.SmokeCloak, new SmokeCloak() }, { Trait.SmokeCloakLinger, new SmokeCloakLinger() },
            { Trait.EyeOverhead, new EyeOverhead() }, { Trait.EyeRoaming, new EyeRoaming() }, { Trait.EyeAttach, new EyeAttach() }, { Trait.EyeSpread, new EyeSpread() },
            { Trait.BarrierFollow, new BarrierFollow() }, { Trait.BarrierShare, new BarrierShare() }, { Trait.BarrierSolid, new BarrierSolid() }, { Trait.BarrierFriendPass, new BarrierFriendPass() },
        };
        static readonly Aspect[] BaseAspect = { new MineBase(), new SmokeBase(), new EyeBase(), new BarrierBase(), new StationBase() }; // 按 SecondaryKind 的次序
        const Trait OnBuff = Trait.StationRevive | Trait.StationRefill | Trait.StationPoisonWine | Trait.StationImmortal;
        /// <summary>已经实现的套装效果。</summary>
        public static bool Implemented(Trait t) { return AspectFor.ContainsKey(t) || (t & OnBuff) != 0; }

        static void RequireImplemented(Trait traits)
        {
            for (int bit = 0; bit < 32; bit++)
            {
                var t = (Trait)(1u << bit);
                if ((traits & t) != 0 && !Implemented(t)) throw new NotSupportedException("the set effect " + t + " is not implemented yet; pick another secondary weapon or fewer set pieces");
            }
        }

        readonly List<Aspect[]> aspectSets = new List<Aspect[]>();
        readonly Dictionary<ulong, int> aspectSetIndex = new Dictionary<ulong, int>();

        /// <summary>一种副武器加一组套装效果 → 它的效果对象列表（基础在前，Trait 按位从低到高）。同样的组合只建一次。</summary>
        int AspectSetOf(SecondaryKind kind, Trait traits)
        {
            ulong key = ((ulong)kind << 32) | (uint)traits;
            int at;
            if (aspectSetIndex.TryGetValue(key, out at)) return at;
            var list = new List<Aspect> { BaseAspect[(int)kind] };
            for (int bit = 0; bit < 32; bit++)
            {
                Aspect a;
                if ((traits & (Trait)(1u << bit)) != 0 && AspectFor.TryGetValue((Trait)(1u << bit), out a)) list.Add(a);
            }
            aspectSets.Add(list.ToArray());
            aspectSetIndex[key] = aspectSets.Count - 1;
            return aspectSets.Count - 1;
        }

        /// <summary>这组效果里随扔出去的实体走的那些。</summary>
        Trait Thrown(Trait traits)
        {
            Trait t = Trait.None;
            for (int bit = 0; bit < 32; bit++)
            {
                Aspect a;
                var one = (Trait)(1u << bit);
                if ((traits & one) != 0 && (!AspectFor.TryGetValue(one, out a) || a.OnThrown)) t |= one;
            }
            return t;
        }

        /// <summary>
        /// 把一个实体放到场上，让它带的各个效果依次定下它的数据。thrown 为真：是玩家扔出来的，先由这种副武器的基础行为定位置、大小、时长；
        /// 为假：这些已经由调用方定好（分裂出来的子雷、套装生成的真眼），只让套装效果再作用一遍。
        /// </summary>
        void AddObject(FieldObject o, Trait traits, bool thrown)
        {
            o.Traits = traits;
            o.AspectSet = AspectSetOf(o.Kind, traits);
            var aspects = aspectSets[o.AspectSet];
            for (int a = thrown ? 0 : 1; a < aspects.Length; a++) aspects[a].Deploy(this, ref o);
            o.Y = Terrain.FieldHeight(o.Pos.X, o.Pos.Z);
            o.Id = ++nextObjectId;
            CreditEach(o.Owner, traits, 0, 0f);
            if (ObjectCount == Objects.Length) RemoveObject(0); // 满了：最旧的消失
            Objects[ObjectCount++] = o;
            CountObjects();
        }

        // ------------------------------------------------------------------ 换装
        /// <summary>
        /// 给一名玩家换上副武器 secondary（-1 为不带）与它的 A 套 setA 件、B 套 setB 件。换下的副武器留在场上的真眼（含附着在别人身上的）与能量站销毁，
        /// 已经得到的增益与已经散出去的毒素保留（GDD-04-R015.3、GDD-05-R009.2、R009.3）；新的副武器充能是满的（假设：规则库没写换上之后的充能）。
        /// “只能在堡垒里换”（GDD-05-R008）由调用它的一层管，这里不管；目前只有测试与自动对局在开局时调它，客户端还没有换装的操作。
        /// </summary>
        public void Equip(int player, int secondary, int setA, int setB)
        {
            int q = SlotOf[player];
            if (RogMain == null || q < 0) throw new InvalidOperationException("Equip needs a player in a match with the growth line on");
            if (secondary < -1 || secondary > (int)SecondaryKind.Station) throw new ArgumentException("secondary " + secondary + " is not -1 (none) or one of 0 to " + (int)SecondaryKind.Station);
            Trait traits = secondary >= 0 ? Rules.Growth.TraitsFor((SecondaryKind)secondary, setA, setB) : Trait.None;
            RequireImplemented(traits);
            for (int k = ObjectCount - 1; k >= 0; k--)
                if (Objects[k].Owner == player && (Objects[k].Kind == SecondaryKind.Eye || Objects[k].Kind == SecondaryKind.Station)) RemoveObject(k);
            for (int e = 0; e < Count; e++) if (Status[(int)StatusKind.EyeTag][e].UntilTick != 0 && Status[(int)StatusKind.EyeTag][e].Owner == player) ClearStatus(e, StatusKind.EyeTag);
            SecKind[q] = secondary; SecTraits[q] = traits;
            SecCharges[q] = secondary >= 0 ? SecCapacity(q) : 0; SecReadyTick[q] = 0;
        }

        // ------------------------------------------------------------------ 使用副武器
        void UseSecondary(int i)
        {
            int q = SlotOf[i];
            var g = Rules.Growth;
            if (Ended || SecKind[q] < 0 || Tick < secLockTick[q] || E[i].M.StaggerLeft > 0 || E[i].M.SafeLeft > 0) return;
            // 场上有自己的、等着遥控的实体：这一下是引爆它（GDD-03-R006.4），不扔新的
            for (int k = 0; k < ObjectCount; k++)
            {
                if (Objects[k].Owner != i || (Objects[k].Flags & ObjFlags.Remote) == 0) continue;
                Objects[k].DieTick = Tick;
                secLockTick[q] = Tick + Ticks(g.SecondaryLockSec);
                CreditSpecial(i, Trait.MineRemote, 1f);
                return;
            }
            if (SecCharges[q] <= 0) return;
            var kind = (SecondaryKind)SecKind[q];
            var o = new FieldObject
            {
                Kind = kind, Owner = i, Faction = E[i].Faction, Facing = E[i].M.Facing, BornTick = Tick, DieTick = int.MaxValue,
                LvRange = (byte)SecLevel(i, Rog.Range), LvSpeed = (byte)SecLevel(i, Rog.Speed), LvTrack = (byte)SecLevel(i, Rog.Track),
            };
            AddObject(o, Thrown(SecTraits[q]), true);
            SecCharges[q]--; SecondaryUses[q]++;
            if (SecReadyTick[q] == 0) SecReadyTick[q] = Tick + Ticks(SecChargeSec(q)); // 串行充能，释放即开始恢复（GDD-03-R002.1）
            secLockTick[q] = Tick + Ticks(g.SecondaryLockSec);
            Emit(MatchEventType.SecondaryUsed, i, (int)kind, Objects[ObjectCount - 1].Pos);
        }

        // ------------------------------------------------------------------ 每个 tick：场上的实体
        /// <summary>每个 tick：穿着套装、在场的玩家，他身上各个效果的 Wearer。</summary>
        void StepWearers()
        {
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int p = SlotEntity[q];
                if (SecKind[q] < 0 || SecTraits[q] == Trait.None || !E[p].Alive || !E[p].Deployed) continue;
                var aspects = aspectSets[AspectSetOf((SecondaryKind)SecKind[q], SecTraits[q])];
                for (int a = 1; a < aspects.Length; a++) aspects[a].Wearer(this, p);
            }
        }

        void StepObjects()
        {
            for (int k = ObjectCount - 1; k >= 0; k--)
            {
                var aspects = aspectSets[Objects[k].AspectSet];
                bool removed = false;
                if (Objects[k].CarrierPlus1 > 0)
                {
                    // 跟着一个实体走的（跟随的屏障、头顶的真眼）：挪到它身前；它不在了，标了 WithCarrier 的跟着消失，别的留在原地
                    int c = Objects[k].CarrierPlus1 - 1;
                    if (E[c].Alive && E[c].Deployed)
                    {
                        Objects[k].Facing = E[c].M.Facing;
                        Objects[k].Pos = E[c].M.Pos + Dir(Objects[k].Facing) * Objects[k].Ahead;
                        Objects[k].Y = Terrain.FieldHeight(Objects[k].Pos.X, Objects[k].Pos.Z);
                    }
                    else if ((Objects[k].Flags & ObjFlags.WithCarrier) != 0) { RemoveObject(k); continue; }
                }
                for (int a = 0; a < aspects.Length && !removed; a++) removed = aspects[a].Tick(this, k);
                if (removed || Tick < Objects[k].DieTick) continue;
                var o = Objects[k];
                RemoveObject(k);
                for (int a = 0; a < aspects.Length; a++) aspects[a].End(this, in o);
            }
        }

        /// <summary>引力（三角雷 B2）：范围内的敌对机器人、怪物每个 tick 被拉近一点；挤不动的（首领）不受影响。玩家被吸引（R006.2“包括玩家”）要改玩家的运动状态，这一版没有做。</summary>
        void PullHostiles(in FieldObject o)
        {
            float pull = Rules.Growth.SetNumbers.GravityPull * Dt, r2 = o.Gravity * o.Gravity;
            for (int j = 0; j < Count; j++)
            {
                if (!Body(j) || E[j].Kind == EntityKind.Player || !Rules.IsHostile(o.Faction, E[j].Faction) || Rules.Units[E[j].Unit].Immovable) continue;
                Vec2 d = o.Pos - E[j].M.Pos;
                float d2 = d.LenSq;
                if (d2 > r2 || d2 < 0.25f) continue;
                TryNudge(j, d * (pull / (float)Math.Sqrt(d2)), Rules.Units[E[j].Unit].Radius);
                CreditSpecial(o.Owner, Trait.MineStealth, Dt);
            }
        }

        // ------------------------------------------------------------------ 通用规则：挡攻击、挡移动
        /// <summary>实体 o 挡不挡 faction 一方：敌方一律挡（屏障的本职，GDD-03-R016.2）；物理掩体连友方也挡，除非它对友方放行（R018.1、R018.2）。</summary>
        bool Stops(in FieldObject o, int faction)
        {
            if (Rules.IsHostile(faction, o.Faction)) return true;
            return (o.Flags & ObjFlags.Solid) != 0 && (o.Flags & ObjFlags.FriendPass) == 0;
        }

        /// <summary>线段 a→b 有没有穿过实体 o 的形状：屏障是它的折线；有实体半径的（巨大化的三角雷）是一个圆。别的没有形状。</summary>
        bool Crosses(in FieldObject o, Vec2 a, Vec2 b)
        {
            if (o.Kind == SecondaryKind.Barrier) return BarrierShape.Crossed(o.Pos, o.Facing, o.Width, o.Arc, Rules.Growth.Barrier, a, b);
            return o.Body > 0f && SegCircle(a, b, o.Pos, o.Body);
        }

        /// <summary>
        /// attackerFaction 一方从 a 到 b 的这一击有没有被场上的实体挡下。挡下的话伤害记在它的护盾上（打不坏的不记），打空了它消失。
        /// </summary>
        public bool ObjectStops(int attackerFaction, Vec2 a, Vec2 b, float damage)
        {
            if (blockerCount == 0 || attackerFaction < 0) return false;
            for (int k = 0; k < ObjectCount; k++)
            {
                if (!Crosses(in Objects[k], a, b)) continue;
                if (!Stops(in Objects[k], attackerFaction)) { if ((Objects[k].Flags & ObjFlags.FriendPass) != 0) CreditSpecial(Objects[k].Owner, Trait.BarrierFriendPass, 1f); continue; }
                CreditEach(Objects[k].Owner, Objects[k].Traits, 2, damage);
                HitObject(k, damage);
                return true;
            }
            return false;
        }

        /// <summary>机器人、怪物这一步（from → 现在的位置）有没有撞上物理掩体：撞上就退回原处。玩家的移动由客户端预测，这一版物理掩体还不挡玩家（要把实体放进预测里）。</summary>
        void SolidBlocksMove(int i, Vec2 from)
        {
            for (int k = 0; k < ObjectCount; k++)
            {
                if ((Objects[k].Flags & ObjFlags.Solid) == 0 || !Stops(in Objects[k], E[i].Faction)) continue;
                if (Crosses(in Objects[k], from, E[i].M.Pos) || (Objects[k].Body > 0f && Vec2.DistSq(E[i].M.Pos, Objects[k].Pos) < Objects[k].Body * Objects[k].Body)) { E[i].M.Pos = from; return; }
            }
        }

        // ------------------------------------------------------------------ 能量站的增益落在玩家身上的那几条规则
        /// <summary>每个 tick：增益刚结束的玩家——带“续杯”（A4）的可以再次领取还在场的站（R021.1）；增益的特性随之清掉。</summary>
        void StepBuffs()
        {
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                if (BuffTraits[q] == Trait.None || Tick < BuffUntilTick[q] || BuffSaved[q] > 0) continue;
                if ((BuffTraits[q] & Trait.StationRefill) != 0)
                    for (int k = 0; k < ObjectCount; k++) if (Objects[k].Kind == SecondaryKind.Station) Objects[k].Touched &= ~(1u << q);
                BuffTraits[q] = Trait.None;
            }
        }

        /// <summary>
        /// 玩家死亡时：增益期间死亡、带“存酒”（A2）的即时复活（R020.1），剩余的增益时间存起来，等下一次有效命中才继续（R020.2）；
        /// 存着还没继续就又死了：丢失（R020.3）。
        /// </summary>
        void BuffDeath(int player)
        {
            int q = SlotOf[player];
            if (BuffSaved[q] > 0) { BuffSaved[q] = 0; BuffTraits[q] = Trait.None; return; }
            if (Tick >= BuffUntilTick[q] || (BuffTraits[q] & Trait.StationRevive) == 0) return;
            BuffSaved[q] = BuffUntilTick[q] - Tick;
            BuffUntilTick[q] = 0;
            E[player].RespawnTick = Tick + 1;
            CreditSpecial(BuffOwner[q], Trait.StationRevive, 1f);
        }

        /// <summary>玩家打中了敌人：存着的增益从这一刻继续（R020.2）。</summary>
        void BuffOnHit(int player)
        {
            int q = SlotOf[player];
            if (q < 0 || BuffSaved[q] <= 0) return;
            BuffUntilTick[q] = Tick + BuffSaved[q];
            BuffSaved[q] = 0;
        }

        /// <summary>实体 e 这一刻本该恢复、却被禁止了的护盾，记在造成它的效果名下：毒素记在放毒的人的“毒素”上，毒酒记在站主的“毒酒”上。</summary>
        void RegenDenied(int e)
        {
            float max = MaxShieldOf(e);
            if (E[e].Shield >= max) return;
            float would = (E[e].Kind == EntityKind.Player ? max * Rules.Equip.RegenFraction(AttrOf(e, Attr.Regen)) : Rules.Units[E[e].Unit].RegenPerSec) * Dt;
            if (HasStatus(e, StatusKind.Poison)) CreditSpecial(Status[(int)StatusKind.Poison][e].Owner, Trait.SmokePoison, would);
            else if (SlotOf[e] >= 0) CreditSpecial(BuffOwner[SlotOf[e]], Trait.StationPoisonWine, would);
        }

        /// <summary>这个实体此刻禁止自动护盾恢复吗：“毒酒”（B2）的增益期间禁止，“永生之酒”（B4）照常恢复（R021.2、R021.3）。以后的毒素状态也加在这里。</summary>
        bool RegenBlocked(int e)
        {
            if (RogMain == null) return false;
            if (HasEffect(e, StatusEffect.NoRegen)) return true;
            int q = SlotOf[e];
            if (q < 0 || Tick >= BuffUntilTick[q]) return false;
            return (BuffTraits[q] & Trait.StationPoisonWine) != 0 && (BuffTraits[q] & Trait.StationImmortal) == 0;
        }
    }
}
