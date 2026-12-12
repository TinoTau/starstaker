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
        Unseen = 1024,      // 只在下发给客户端的那一份上：这名玩家看不见它（隐形、没被他一方的真眼发现），发给他只是为了预测自己被它的引力拉动，客户端不画
        Hittable = 512,     // 敌方看得见它的时候，攻击打得中它（真眼、能量站）：挡下那一击并扣它的护盾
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
        public float CoverTopHeight = 1.0f;    // 占位。所有模式都一样（ARC-R120，用户 2026-12-12 15:59：“外部世界的屏障和掩体也要改高度设定，允许跳上巨大化的三角雷”）。原注释：有实体半径的物理掩体的顶面离它脚下多高；0 为没有顶面（无限高）。内部世界里给一个跳得上去的高度（ARC-R104）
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
        public float OverheadHeight = 2.6f;    // 占位：头顶的真眼的中心离主人脚底多高。站在地上挥剑够不着（差 1.8 米，够得着的是 1.2 米），跳起 0.6 米以上才够得着（用户 2026-12-10）
        public float GroundEyeHeight = 0.5f;   // 占位：扔在地上的真眼、能量站的中心离地多高
        public float MeleeVerticalReach = 1.2f; // 占位：近战够得着“出手高度”上下这么多米以内的实体
        public float OverheadRespawnSec = 60f; // 占位：头顶的真眼被打掉之后过这么久重新生成（规则库没写；取一次真眼充能的时间）
    }

    public sealed partial class Simulation
    {
        /// <summary>每个席位此刻生效的套装效果；能量站增益带着的效果（保留首个增益的特性，GDD-03-R022.1）；存酒保存下来、等下一次有效命中才继续的增益时长（tick）。</summary>
        public Trait[] SecTraits, BuffTraits;
        public int[] BuffSaved;
        /// <summary>每个席位此刻的增益是谁的能量站给的（实体）：增益上的套装效果起作用时，表现记在他名下。</summary>
        public int[] BuffOwner;
        /// <summary>每个实体（玩家，或带副武器的精英、首领）头顶的两只真眼（A2 可见的、A4 隐形的）被打掉之后，什么时候重新生成。</summary>
        public int[][] OverheadReadyTick;
        /// <summary>精英与首领带的副武器（PVE-107）：每个实体带哪一种（-1 不带）、生效的套装效果、下一次什么时候能用。玩家的在席位上（SecKind 等）。</summary>
        public sbyte[] NpcSecKind; public Trait[] NpcSecTraits; public int[] NpcSecReadyTick;
        int npcSecCount;

        /// <summary>实体 e 的副武器此刻带着哪些套装效果：玩家看席位，精英与首领看它自己。</summary>
        Trait TraitsOf(int e) { int q = SlotOf[e]; return q >= 0 ? SecTraits[q] : NpcSecTraits[e]; }

        // ------------------------------------------------------------------ 效果（Aspect）
        abstract class Aspect
        {
            /// <summary>实体放出时：改它身上的数据。按“基础在前、Trait 按位从低到高”的次序调用，后面的可以改前面定下的。</summary>
            public virtual void Deploy(Simulation s, ref FieldObject o) { }
            /// <summary>每个 tick。返回真表示它已经把这个实体移除了。</summary>
            public virtual bool Tick(Simulation s, int k) { return false; }
            /// <summary>实体到时间结束时（已经从场上取下）。</summary>
            public virtual void End(Simulation s, in FieldObject o) { }
            /// <summary>实体被打坏时（已经从场上取下）。到时间自己结束的不算。</summary>
            public virtual void Destroyed(Simulation s, in FieldObject o) { }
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
                o.Pos = s.ThrowPoint(o.Room, from, s.E[o.Owner].M.Y, Dir(o.Facing), m.ThrowDist * (1f + m.ThrowPerTrack * o.LvTrack));
                o.Radius = s.Rules.Weapons[MatchRuleSet.WeaponTriMine].BlastRadius * (1f + m.BlastPerRange * o.LvRange);
                o.DieTick = s.Tick + s.Ticks(m.FlightSec) + s.Ticks(Math.Max(m.FuseMinSec, m.FuseSec - m.FusePerSpeed * o.LvSpeed));
            }
            public override void End(Simulation s, in FieldObject o)
            {
                if ((o.Flags & ObjFlags.NoBlast) != 0) return;
                var w = s.Rules.Weapons[MatchRuleSet.WeaponTriMine];
                s.creditOwner = o.Owner; s.creditTraits = o.Traits | o.Credit;
                s.BlastAt(o.Room, o.Owner, o.Faction, s.Terrain.Band(o.Y), w, w.Damage, o.Radius, 0, 0, o.Pos, o.Y);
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
                    var child = new FieldObject { Kind = SecondaryKind.Mine, Owner = o.Owner, Faction = o.Faction, Room = o.Room, Facing = a, BornTick = s.Tick, LvRange = o.LvRange, LvSpeed = o.LvSpeed, LvTrack = o.LvTrack, Credit = Trait.MineSplit };
                    child.Pos = s.ThrowPoint(child.Room, o.Pos, o.Y, Dir(a), n.SplitRing);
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
                o.Pos = s.ThrowPoint(o.Room, s.E[o.Owner].M.Pos, s.E[o.Owner].M.Y, Dir(o.Facing), m.ThrowDist);
                o.Radius = m.Radius * (1f + m.RadiusPerRange * o.LvRange);
                o.ArmTick = s.Tick + Math.Max(1, s.Ticks(m.SpreadSec / (1f + m.SpreadPerSpeed * o.LvSpeed)));
                o.DieTick = s.Tick + s.Ticks(m.LifeSec + m.LifePerTrack * o.LvTrack);
            }
        }

        /// <summary>云里的每个身体。onlyHostile：只算释放者的敌对方；onlyFriends：只算释放者一方。</summary>
        delegate void InCloud(Simulation s, int k, int e);
        static void ForEachInside(Simulation s, int k, bool onlyHostile, bool onlyFriends, InCloud act)
        {
            bool smoke = s.Objects[k].Kind == SecondaryKind.Smoke;
            float r2 = s.Objects[k].Radius * s.Objects[k].Radius;
            for (int e = 0; e < s.Count; e++)
            {
                if (!s.Body(e) || s.E[e].M.Room != s.Objects[k].Room) continue;
                if (smoke ? !s.InSmoke(in s.Objects[k], s.E[e].M.Pos) : Vec2.DistSq(s.E[e].M.Pos, s.Objects[k].Pos) > r2) continue;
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
            var o = new FieldObject { Kind = SecondaryKind.Eye, Owner = owner, Faction = s.E[owner].Faction, Room = s.E[owner].M.Room, Pos = s.E[owner].M.Pos, BornTick = s.Tick, DieTick = int.MaxValue, Radius = eye.Radius, Flags = flags | ObjFlags.Uncounted | ObjFlags.WithCarrier | ObjFlags.Hittable, Lift = s.Rules.Growth.SetNumbers.OverheadHeight, // 浮在头顶、有实体和护盾：要跳起来近战、专门抬枪瞄准，或者用范围伤害才打得到
                CarrierPlus1 = owner + 1 };
            o.Hp = o.MaxHp = s.MaxShieldOf(owner) * eye.ShieldFraction;
            s.AddObject(o, mark | s.Thrown(s.TraitsOf(owner)), false);
        }

        /// <summary>A2：在主人头顶生成永久可见的真眼，随主人移动（R013.1）。</summary>
        sealed class EyeOverhead : Aspect
        {
            public override bool OnThrown { get { return false; } }
            public override void Wearer(Simulation s, int player) { if (!HasChild(s, player, Trait.EyeOverhead) && s.Tick >= s.OverheadReadyTick[player][0]) SpawnEye(s, player, Trait.EyeOverhead, ObjFlags.None); }
            public override void Destroyed(Simulation s, in FieldObject o) { s.OverheadReadyTick[o.Owner][0] = s.Tick + s.Ticks(s.Rules.Growth.SetNumbers.OverheadRespawnSec); }
        }

        /// <summary>A4：一只隐形的真眼，不占普通部署额度，无肉鸽加成（R013.2），直接浮在主人头顶、随主人移动（EQP-19，用户 2026-12-10）。</summary>
        sealed class EyeRoaming : Aspect
        {
            public override bool OnThrown { get { return false; } }
            public override void Wearer(Simulation s, int player) { if (!HasChild(s, player, Trait.EyeRoaming) && s.Tick >= s.OverheadReadyTick[player][1]) SpawnEye(s, player, Trait.EyeRoaming, ObjFlags.Hidden); }
            public override void Destroyed(Simulation s, in FieldObject o) { s.OverheadReadyTick[o.Owner][1] = s.Tick + s.Ticks(s.Rules.Growth.SetNumbers.OverheadRespawnSec); }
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
            /// <summary>被摧毁：按“速度”等级减少主人正在走的那次充能 10 到 30 秒（R012.3）。</summary>
            public override void Destroyed(Simulation s, in FieldObject o)
            {
                var m = s.Rules.Growth.Eye; int q = s.SlotOf[o.Owner];
                if (o.LvSpeed == 0 || q < 0 || s.SecReadyTick[q] == 0) return;
                float sec = GrowthRules.Stepped(o.LvSpeed, s.Rules.Growth.SecMax, 0f, m.RefundMinSec, m.RefundMaxSec);
                s.SecReadyTick[q] = Math.Max(s.Tick + 1, s.SecReadyTick[q] - s.Ticks(sec));
            }
            static bool Counted(in FieldObject x, int owner) { return x.Kind == SecondaryKind.Eye && x.Owner == owner && (x.Flags & ObjFlags.Uncounted) == 0; }
            public override void Deploy(Simulation s, ref FieldObject o)
            {
                var m = s.Rules.Growth.Eye;
                o.Pos = s.ThrowPoint(o.Room, s.E[o.Owner].M.Pos, s.E[o.Owner].M.Y, Dir(o.Facing), m.ThrowDist);
                o.Radius = m.Radius * (1f + m.RadiusPerRange * o.LvRange);
                o.Hp = o.MaxHp = s.MaxShieldOf(o.Owner) * m.ShieldFraction;
                o.Flags |= ObjFlags.Hidden | ObjFlags.Hittable; // 真眼隐形（R012.2）；被敌方真眼发现之后打得中
                o.Lift = s.Rules.Growth.SetNumbers.GroundEyeHeight;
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
                    if (!s.E[p].Alive || !s.E[p].Deployed || s.E[p].M.Room != s.Objects[k].Room || s.Rules.IsHostile(s.Objects[k].Faction, s.E[p].Faction) || (s.Objects[k].Touched & (1u << q)) != 0) continue;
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
                o.Pos = s.ThrowPoint(o.Room, s.E[o.Owner].M.Pos, s.E[o.Owner].M.Y, Dir(o.Facing), m.Ahead);
                o.Radius = m.TouchRadius * (1f + m.TouchPerRange * o.LvRange);
                o.Hp = o.MaxHp = s.MaxShieldOf(o.Owner) * m.ShieldFraction;
                o.Flags |= ObjFlags.Hittable; o.Lift = s.Rules.Growth.SetNumbers.GroundEyeHeight;
                o.Uses = m.Uses;
                if (m.RespawnPoint)
                {
                    // 临时复活点（ARC-R109）：没有时间限制；一人一座，放新的旧的就没了（把复活点往前挪）
                    for (int k = 0; k < s.ObjectCount; k++) if (s.Objects[k].Kind == SecondaryKind.Station && s.Objects[k].Owner == o.Owner) { s.RemoveObject(k); k--; }
                    return;
                }
                o.DieTick = s.Tick + s.Ticks(GrowthRules.Linear(o.LvSpeed, g.SecMax, m.LifeMinSec, m.LifeMaxSec));
            }

            /// <summary>触碰：获得全部肉鸽 +1（R019.2）；可触发 6 次，每名玩家一次（R019.3）。增益带着这座站的套装效果；已有增益时叠加时长、保留首个增益的特性（R022.1）。</summary>
            public override bool Tick(Simulation s, int k)
            {
                var g = s.Rules.Growth;
                if (g.Station.RespawnPoint) return false;   // 临时复活点：碰它不给任何东西
                float r2 = s.Objects[k].Radius * s.Objects[k].Radius;
                for (int q = 0; q < s.SlotEntity.Length && s.Objects[k].Uses > 0; q++)
                {
                    int p = s.SlotEntity[q];
                    if (!s.E[p].Alive || !s.E[p].Deployed || s.E[p].M.Room != s.Objects[k].Room || s.Rules.IsHostile(s.Objects[k].Faction, s.E[p].Faction) || (s.Objects[k].Touched & (1u << q)) != 0) continue;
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
        static readonly Aspect[] BaseAspect = { new MineBase(), new SmokeBase(), new EyeBase(), new BarrierBase(), new StationBase(), new AfterimageBase() }; // 按 SecondaryKind 的次序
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
            o.Y = Terrain.FloorBelow(o.Room, o.Pos.X, o.Pos.Z, E[o.Owner].M.Y);
            o.Id = ++nextObjectId;
            CreditEach(o.Owner, traits, 0, 0f);
            if (ObjectCount == Objects.Length) RemoveObject(0); // 满了：最旧的消失
            Objects[ObjectCount++] = o;
            CountObjects();
        }

        // ------------------------------------------------------------------ 换装
        /// <summary>
        /// 给一名玩家换上副武器 secondary（-1 为不带）与它的 A 套 setA 件、B 套 setB 件。切换之前的套装增益随切换消失，副武器的实体也直接消失
        /// （EQP-58，用户 2026-12-10：“切换之前的套装增益随着切换消失，副武器实体也直接消失”；取代 GDD-05-R009.2、R009.3 的“增益与毒素保留”）；
        /// 新的副武器充能是满的（假设：规则库没写换上之后的充能）。
        /// “只能在堡垒里换”（GDD-05-R008）由调用它的一层管，这里不管；目前只有测试与自动对局在开局时调它，客户端还没有换装的操作。
        /// </summary>
        public void Equip(int player, int secondary, int setA, int setB)
        {
            int q = SlotOf[player];
            if (RogMain == null || q < 0) throw new InvalidOperationException("Equip needs a player in a match with the growth line on");
            if (secondary < -1 || secondary > (int)SecondaryKind.Station) throw new ArgumentException("secondary " + secondary + " is not -1 (none) or one of 0 to " + (int)SecondaryKind.Station);
            Trait traits = secondary >= 0 ? Rules.Growth.TraitsFor((SecondaryKind)secondary, setA, setB) : Trait.None;
            RequireImplemented(traits);
            DropSecondaryEffects(player);
            SecKind[q] = secondary; SecTraits[q] = traits;
            SecCharges[q] = secondary >= 0 ? SecCapacity(q) : 0; SecReadyTick[q] = 0;
        }

        /// <summary>
        /// 这名玩家的副武器与套装留在场上的东西全部消失（EQP-58）：他放的实体（雷、烟、眼、屏障、能量站），和由他而起、还挂在任何单位身上的状态
        /// （毒素、附着的子眼、迷彩：`StatusDef.FromSecondary`，且记着“释放者是他”的）。主武器肉鸽效果留下的状态（缩小、死斗、标靶）不动。
        /// </summary>
        void DropSecondaryEffects(int player)
        {
            for (int k = ObjectCount - 1; k >= 0; k--)
                if (k < ObjectCount && Objects[k].Owner == player) RemoveObject(k);
            if (Status == null) return;
            for (int kind = 0; kind < Status.Length; kind++)
            {
                if (statusActive[kind] == 0 || !Rules.Growth.Statuses[kind].FromSecondary) continue;
                for (int e = 0; e < Count; e++) if (Status[kind][e].UntilTick != 0 && Status[kind][e].Owner == player) ClearStatus(e, (StatusKind)kind);
            }
        }

        // ------------------------------------------------------------------ 精英与首领的副武器（PVE-107、EQP-09）
        static readonly int[][] NpcSetChoices = { new[] { 0, 0 }, new[] { 2, 0 }, new[] { 4, 0 }, new[] { 0, 2 }, new[] { 0, 4 }, new[] { 2, 2 }, new[] { 2, 4 }, new[] { 4, 2 } };
        static readonly SecondaryKind[] NpcSecChoices = { SecondaryKind.Mine, SecondaryKind.Smoke, SecondaryKind.Eye, SecondaryKind.Barrier }; // 真眼加回来了（用户 2026-12-11“精英真眼加回去”，取代 PVE-112 的“先移除”）；能量站的增益是给玩家席位的，土著还用不了

        /// <summary>
        /// 精英或首领登场时：到了带副武器的文明等级，就随机带一种副武器和一组随机的套装件数（搭配这种副武器）。小怪不带。
        /// </summary>
        void GiveNpcSecondary(int e)
        {
            NpcSecKind[e] = -1; NpcSecTraits[e] = Trait.None; NpcSecReadyTick[e] = 0;
            OverheadReadyTick[e][0] = OverheadReadyTick[e][1] = 0;
            var p = Rules.Pve;
            if (RogMain == null || p.CivLevel < p.NpcSecondaryFromCiv) return;
            if (E[e].Unit != p.NativeElite && E[e].Unit != p.NativeBoss) return;
            var kind = NpcSecChoices[growthRng.Range(0, NpcSecChoices.Length)];
            var set = NpcSetChoices[growthRng.Range(0, NpcSetChoices.Length)];
            NpcSecKind[e] = (sbyte)kind; NpcSecTraits[e] = Rules.Growth.TraitsFor(kind, set[0], set[1]);
            npcSecCount++;
        }

        /// <summary>带副武器的精英、首领：手上有目标、副武器充好了、时机合适就用（时机与代打玩家相同）；有等着遥控的雷、炸得到人就引爆。</summary>
        void NpcSecondary(int i, int target)
        {
            var g = Rules.Growth; var p = Rules.Pve;
            var kind = (SecondaryKind)NpcSecKind[i];
            for (int k = 0; k < ObjectCount; k++)
            {
                if (Objects[k].Owner != i || (Objects[k].Flags & ObjFlags.Remote) == 0) continue;
                if ((Objects[k].Flags & ObjFlags.NoBlast) == 0 && NearestHostile(Objects[k].Room, Objects[k].Pos, Objects[k].Radius, E[i].Faction, -1) >= 0) Objects[k].DieTick = Tick;
                return; // 遥控的还在场：不扔新的
            }
            if (Tick < NpcSecReadyTick[i] || E[i].M.StaggerLeft > 0) return;
            Vec2 to = E[target].M.Pos - E[i].M.Pos;
            float dist = to.Len;
            bool use;
            switch (kind)
            {
                case SecondaryKind.Mine: use = dist <= g.Mine.ThrowDist + Rules.Weapons[MatchRuleSet.WeaponTriMine].BlastRadius; break;
                case SecondaryKind.Smoke: use = dist <= g.Smoke.ThrowDist + g.Smoke.Radius; break;
                case SecondaryKind.Barrier: use = dist <= p.NpcBarrierWithin; break;
                default: use = true; break;
            }
            if (!use) return;
            int lv = Math.Min(g.SecMax, p.NativeRog);
            var o = new FieldObject { Kind = kind, Owner = i, Faction = E[i].Faction, Room = E[i].M.Room, Facing = dist > 0.01f ? (float)Math.Atan2(to.Z, to.X) : E[i].M.Facing, BornTick = Tick, DieTick = int.MaxValue, LvRange = (byte)lv, LvSpeed = (byte)lv, LvTrack = (byte)lv };
            AddObject(o, Thrown(NpcSecTraits[i]), true);
            NpcSecReadyTick[i] = Tick + Ticks(g.ChargeSec(kind)); // 一次充能，用了就重新充
            Emit(MatchEventType.SecondaryUsed, i, (int)kind, Objects[ObjectCount - 1].Pos);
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
                Kind = kind, Owner = i, Faction = E[i].Faction, Room = E[i].M.Room, Facing = E[i].M.Facing, BornTick = Tick, DieTick = int.MaxValue,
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
            if (npcSecCount == 0) return;
            for (int e = 0; e < Count; e++)
            {
                if (NpcSecKind[e] < 0 || NpcSecTraits[e] == Trait.None || !E[e].Alive || !E[e].Deployed) continue;
                var aspects = aspectSets[AspectSetOf((SecondaryKind)NpcSecKind[e], NpcSecTraits[e])];
                for (int a = 1; a < aspects.Length; a++) aspects[a].Wearer(this, e);
            }
        }

        void StepObjects()
        {
            for (int k = ObjectCount - 1; k >= 0; k--)
            {
                // 上一个实体结束时（三角雷爆炸）可能连带打掉了别的实体，场上的个数变少了：越过去，不去碰已经不在的位置
                if (k >= ObjectCount) continue;
                var aspects = aspectSets[Objects[k].AspectSet];
                bool removed = false;
                if (Objects[k].CarrierPlus1 > 0)
                {
                    // 跟着一个实体走的（跟随的屏障、头顶的真眼）：挪到它身前；它不在了，标了 WithCarrier 的跟着消失，别的留在原地
                    int c = Objects[k].CarrierPlus1 - 1;
                    if (E[c].Alive && E[c].Deployed)
                    {
                        Objects[k].Room = E[c].M.Room; Objects[k].Facing = E[c].M.Facing;
                        Objects[k].Pos = E[c].M.Pos + Dir(Objects[k].Facing) * Objects[k].Ahead;
                        Objects[k].Y = Objects[k].Lift > 0f && Objects[k].Ahead == 0f ? E[c].M.Y : Terrain.FieldHeight(Objects[k].Pos.X, Objects[k].Pos.Z); // 浮在头顶的跟着主人的高度（跳、飞）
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

        /// <summary>引力（三角雷 B2）：范围内的敌对机器人、怪物每个 tick 被拉近一点；挤不动的（首领）不受影响。玩家被吸引走 MotorField.Apply（客户端预测用同一段）。</summary>
        void PullHostiles(in FieldObject o)
        {
            float pull = Rules.Growth.SetNumbers.GravityPull * Dt, r2 = o.Gravity * o.Gravity;
            for (int j = 0; j < Count; j++)
            {
                // 守卫（ARC-R118，用户 2026-12-12 15:43：“小怪精英守卫被拉得最远，首领守卫拉得近”）：挤不动的首领当守卫时也拉得动，只是拉不远
                if (!Body(j) || E[j].M.Room != o.Room || E[j].Kind == EntityKind.Player || !Rules.IsHostile(o.Faction, E[j].Faction) || (Rules.Units[E[j].Unit].Immovable && !E[j].Posted)) continue;
                Vec2 d = o.Pos - E[j].M.Pos;
                float d2 = d.LenSq;
                if (d2 > r2 || d2 < 0.25f) continue;
                if (E[j].Posted)
                {
                    E[j].PulledTick = Tick;
                    // 拉到离岗位最远多远：这一步会让它超出去，就不拉了
                    float limit = Rules.Units[E[j].Unit].Immovable ? Rules.Inner.GuardPullNear : Rules.Inner.GuardPullFar;
                    Vec2 next = E[j].M.Pos + d * (pull / (float)Math.Sqrt(d2));
                    if (PostDistSq(j, next) > limit * limit && PostDistSq(j, next) > PostDistSq(j, E[j].M.Pos)) continue;
                }
                TryNudge(j, d * (pull / (float)Math.Sqrt(d2)), Rules.Units[E[j].Unit].Radius);
                CreditSpecial(o.Owner, Trait.MineStealth, Dt);
            }
        }

        // ------------------------------------------------------------------ 通用规则：挡攻击、挡移动
        /// <summary>实体 o 挡不挡 faction 一方：敌方一律挡（屏障的本职，GDD-03-R016.2）；物理掩体连友方也挡，除非它对友方放行（R018.1、R018.2）。</summary>
        bool Stops(in FieldObject o, int faction) { return ObjectShape.Stops(Rules, faction, o.Faction, o.Flags); }

        /// <summary>线段 a→b 有没有穿过实体 o 的形状：屏障是它的折线；有实体半径的（巨大化的三角雷）是一个圆。别的没有形状。</summary>
        bool Crosses(in FieldObject o, Vec2 a, Vec2 b)
        {
            return ObjectShape.Crosses(Rules, o.Kind, o.Pos, o.Facing, o.Width, o.Arc, o.Body, a, b);
        }

        /// <summary>
        /// room 号房间里 attackerFaction 一方从 a 到 b 的这一击有没有被场上的实体挡下。挡下的话伤害记在它的护盾上（打不坏的不记），打空了它消失。
        /// </summary>
        /// <summary>同下，没有具体的出手者（陷阱、测试里直接问“这一方的一击会不会被挡”）。</summary>
        public bool ObjectStops(int room, int attackerFaction, Vec2 a, Vec2 b, float damage) { return ObjectStops(room, attackerFaction, -1, a, b, damage); }

        public bool ObjectStops(int room, int attackerFaction, int shooter, Vec2 a, Vec2 b, float damage)
        {
            // 不知道高度的调用：按“从一个身体中心到另一个身体中心”的高度算（离地 SightHeight），头顶的真眼不会被这样的一击碰到；
            // 屏障、掩体的高度不看（不知道这一击真正的高度）
            float ya = Terrain.FieldHeight(a.X, a.Z) + Rules.SightHeight, yb = Terrain.FieldHeight(b.X, b.Z) + Rules.SightHeight;
            return ObjectStops(room, attackerFaction, shooter, a, ya, b, yb, damage, false);
        }

        /// <summary>同上，带这一击两端的高度：打得中的实体（真眼、能量站）是空间里的一个球，要高度也对上才打得中。</summary>
        public bool ObjectStops(int room, int attackerFaction, int shooter, Vec2 a, float ya, Vec2 b, float yb, float damage) { return ObjectStops(room, attackerFaction, shooter, a, ya, b, yb, damage, true); }

        bool ObjectStops(int room, int attackerFaction, int shooter, Vec2 a, float ya, Vec2 b, float yb, float damage, bool heights)
        {
            if (attackerFaction < 0 || !AnyStoppers) return false;
            for (int k = 0; k < ObjectCount; k++)
            {
                if (Objects[k].Room != room) continue; // 别的房间里的实体挡不到这一击
                // 打得中的实体（真眼、能量站）：敌方的、这一方看得见的，这一击穿过它的身体就打在它上面
                if ((Objects[k].Flags & ObjFlags.Hittable) != 0 && Objects[k].Kind != SecondaryKind.Barrier && Rules.IsHostile(attackerFaction, Objects[k].Faction)
                    && ObjectVisibleTo(attackerFaction, in Objects[k]) && SegSphere(a, ya, b, yb, Objects[k].Pos, Objects[k].Y + Objects[k].Lift, Rules.Growth.ObjectBodyRadius))
                {
                    HitObject(k, damage);
                    return true;
                }
                if (!Crosses(in Objects[k], a, b)) continue;
                // 屏障、掩体有高度（ARC-R116）：这一击整段从它上面过去，碰不到它
                if (heights && !ObjectShape.HeightReaches(Objects[k].Y, ObjectShape.TopOf(Rules, Objects[k].Kind, Objects[k].Y, Objects[k].Body), ya, yb)) continue;
                if (!Stops(in Objects[k], attackerFaction)) { if ((Objects[k].Flags & ObjFlags.FriendPass) != 0) CreditSpecial(Objects[k].Owner, Trait.BarrierFriendPass, 1f); continue; }
                CreditEach(Objects[k].Owner, Objects[k].Traits, 2, damage);
                HitObject(k, damage);
                return true;
            }
            return HitAttachedEye(room, attackerFaction, shooter, a, b, damage);
        }

        static bool SegSphere(Vec2 a, float ya, Vec2 b, float yb, Vec2 c, float yc, float r) { return ObjectShape.SegSphere(a, ya, b, yb, c, yc, r); }

        /// <summary>近战的范围攻击打敌方实体（真眼、能量站）：只要高度够得着（用户 2026-12-10：“近战横扫只要高度够就可以”），与单体近战同一个纵向范围。</summary>
        void AreaObjects(int attacker, Vec2 from, float fromY, Vec2 dir, float reach, float arcCos, float amount)
        {
            int f = E[attacker].Faction;
            for (int k = ObjectCount - 1; k >= 0; k--)
            {
                if (k >= ObjectCount) continue;
                if (Objects[k].Room != E[attacker].M.Room || (Objects[k].Flags & ObjFlags.Hittable) == 0 || !Rules.IsHostile(f, Objects[k].Faction) || !ObjectVisibleTo(f, in Objects[k])) continue;
                Vec2 d = Objects[k].Pos - from;
                float len = d.Len;
                if (len > reach + Rules.Growth.ObjectBodyRadius) continue;
                if (arcCos > -1f && len > 0.3f && (d.X * dir.X + d.Z * dir.Z) / len < arcCos) continue;
                if (Math.Abs(Objects[k].Y + Objects[k].Lift - (fromY + Rules.SightHeight)) > Rules.Growth.SetNumbers.MeleeVerticalReach) continue;
                HitObject(k, amount);
            }
        }

        /// <summary>激光重击的横扫打敌方实体：按光束实际扫过的高度算（EQP-45：默认的光束没那么粗，头顶的真眼要抬枪瞄准才扫得到）。</summary>
        void SweepObjects(int attacker, Vec2 from, float fromY, Vec2 dir, WeaponDef w, float amount, float rmul, float pitch)
        {
            int f = E[attacker].Faction;
            for (int k = ObjectCount - 1; k >= 0; k--)
            {
                if (k >= ObjectCount) continue;
                if (Objects[k].Room != E[attacker].M.Room || (Objects[k].Flags & ObjFlags.Hittable) == 0 || !Rules.IsHostile(f, Objects[k].Faction) || !ObjectVisibleTo(f, in Objects[k])) continue;
                Vec2 d = Objects[k].Pos - from;
                float len = d.Len;
                // 光束在那个距离上扫过的高度（抬枪就高）与实体差多少：光束的粗细随范围等级放大
                if (len > w.SweepRange * rmul + Rules.Growth.ObjectBodyRadius || Math.Abs(Objects[k].Y + Objects[k].Lift - (fromY + (float)Math.Tan(pitch) * len)) > w.SweepBeamHalf * rmul + Rules.Growth.ObjectBodyRadius * 0.5f) continue;
                if (len > w.SweepPointBlank && (d.X * dir.X + d.Z * dir.Z) / len < w.SweepCos) continue;
                HitObject(k, amount);
            }
        }

        /// <summary>
        /// 玩家自己抬枪瞄准（不是自动俯仰）时，枪口这条线上有没有打得中的敌方实体（真眼、能量站）。有的话这一枪就是冲它去的：
        /// 不再吸附到旁边的身体目标上，让弹道（或光束）照直打过去。
        /// </summary>
        bool AimsAtObject(int attacker, Vec2 dir, float pitch, float range)
        {
            if (blockerCount == 0) return false;
            int f = E[attacker].Faction;
            float cp = (float)Math.Cos(pitch), y0 = E[attacker].M.Y + Rules.SightHeight;
            Vec2 a = E[attacker].M.Pos, b = a + dir * (range * cp);
            float yb = y0 + (float)Math.Sin(pitch) * range;
            for (int k = 0; k < ObjectCount; k++)
                if (Objects[k].Room == E[attacker].M.Room && (Objects[k].Flags & ObjFlags.Hittable) != 0 && Rules.IsHostile(f, Objects[k].Faction) && ObjectVisibleTo(f, in Objects[k])
                    && SegSphere(a, y0, b, yb, Objects[k].Pos, Objects[k].Y + Objects[k].Lift, Rules.Growth.ObjectBodyRadius)) return true;
            return false;
        }

        /// <summary>范围伤害炸到的实体（真眼、能量站；爆炸不问看不看得见）：球心在爆炸半径加它的身体半径以内。比例伤害按它的护盾上限算。</summary>
        void BlastObjects(int room, int faction, WeaponDef w, float amount, float radius, Vec2 at, float y)
        {
            float reach = radius + Rules.Growth.ObjectBodyRadius;
            for (int k = ObjectCount - 1; k >= 0; k--)
            {
                if (Objects[k].Room != room || (Objects[k].Flags & ObjFlags.Hittable) == 0 || !Rules.IsHostile(faction, Objects[k].Faction)) continue;
                float dy = Objects[k].Y + Objects[k].Lift - y;
                if (Vec2.DistSq(at, Objects[k].Pos) + dy * dy > reach * reach) continue;
                HitObject(k, w.MaxShieldFraction > 0f ? Objects[k].MaxHp * w.MaxShieldFraction : amount);
            }
        }

        /// <summary>这一刻会影响玩家移动的实体（物理掩体、引力雷），给玩家的运动用；没有时为空。</summary>
        public readonly MotorField Field = new MotorField();
        void BuildField()
        {
            Field.Clear();
            if (RogMain == null) return;
            for (int k = 0; k < ObjectCount; k++)
                Field.Add(new Obstacle { Kind = Objects[k].Kind, Flags = Objects[k].Flags, Faction = Objects[k].Faction, Room = Objects[k].Room, Pos = Objects[k].Pos, Facing = Objects[k].Facing, Width = Objects[k].Width, Arc = Objects[k].Arc, Body = Objects[k].Body, Gravity = Objects[k].Gravity, Y = Objects[k].Y, Lift = Objects[k].Lift, Top = ObjectShape.TopOf(Rules, Objects[k].Kind, Objects[k].Y, Objects[k].Body) });
        }

        /// <summary>机器人、怪物这一步（from → 现在的位置）有没有撞上物理掩体：撞上就退回原处。玩家的移动走 MotorField.Apply（客户端预测用同一段）。</summary>
        void SolidBlocksMove(int i, Vec2 from)
        {
            for (int k = 0; k < ObjectCount; k++)
            {
                if (Objects[k].Room != E[i].M.Room || (Objects[k].Flags & ObjFlags.Solid) == 0 || !Stops(in Objects[k], E[i].Faction)) continue;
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
            if (Rules.Inner.Enabled && IsDriving(e)) return true;   // 开着车：护盾就是车的血量，不会自己回（ARC-R95）
            if (HasEffect(e, StatusEffect.NoRegen)) return true;
            int q = SlotOf[e];
            if (q < 0 || Tick >= BuffUntilTick[q]) return false;
            return (BuffTraits[q] & Trait.StationPoisonWine) != 0 && (BuffTraits[q] & Trait.StationImmortal) == 0;
        }
    }
}
