// 局内成长的规则数值（V0.27.1，PVE-73 起）：肉鸽三个维度（GDD-04）、五种副武器（GDD-03）、素材掉落（PVE-25、46）。
// 逻辑在 Growth.cs（Simulation 的另一半）；这里只有数据。除了写明规则编号的几项，其余全部是占位（PVE-37 的做法：先做出一版，试玩后再调）。
// 这一版没有的：套装效果（A2、A4、B2、B4，要等装备系统）、6 级的特殊效果（缩小、残影、死斗、永久标靶）、元素的丢弃与存箱（GDD-04-R010.3）、
// 局外自带的肉鸽等级（GDD-05-R005）、充能的“次数等级”“速度等级”属性（GDD-03-R002.2，装备词条）。
using System;

namespace StarStaker.Sim
{
    /// <summary>五种副武器（GDD-03）。数值就是线上传输的编号。</summary>
    public enum SecondaryKind : byte { Mine = 0, Smoke = 1, Eye = 2, Barrier = 3, Station = 4, /* 以下不是副武器，只是场上实体的种类 */ Afterimage = 5 }

    /// <summary>肉鸽的三个维度（GDD-04-R001.1）。近战的“追踪”是吸能，远程的是自动瞄准（R002.1）。</summary>
    public static class Rog
    {
        public const int Range = 0, Speed = 1, Track = 2, Dims = 3;
        public static readonly string[] Names = { "range", "speed", "track" };
    }

    /// <summary>三角雷：扔出去，落地后过一小段引信爆炸（GDD-03-R004：范围加爆炸范围、速度缩短落地引信、追踪加投掷距离）。伤害与爆炸半径在武器表的 tri-mine 里。</summary>
    public sealed class MineRules
    {
        public float ChargeSec = 30f; public int Capacity = 1;   // GDD-03-R001
        public float ThrowDist = 9f;          // 占位：落点离自己这么远
        public float ThrowPerTrack = 0.2f;    // 占位：每级追踪远这么大比例
        public float FlightSec = 0.4f;        // 占位：在空中飞多久
        public float FuseSec = 1.2f;          // 占位：落地后的引信
        public float FusePerSpeed = 0.2f;     // 占位：每级速度短这么多秒
        public float FuseMinSec = 0.2f;
        public float BlastPerRange = 0.15f;   // 占位：每级范围，爆炸半径大这么大比例
    }

    /// <summary>烟雾弹：遮挡普通视野（GDD-03-R009.1）。范围扩大、速度加快扩散、追踪延长持续（R009.4）。</summary>
    public sealed class SmokeRules
    {
        public float ChargeSec = 30f; public int Capacity = 1;   // GDD-03-R001
        public float ThrowDist = 8f;
        public float Radius = 6f;             // 占位：散开之后的半径
        public float RadiusPerRange = 0.12f;
        public float SpreadSec = 2f;          // 占位：从落点散开到最大要这么久
        public float SpreadPerSpeed = 0.25f;  // 每级速度快这么大比例
        public float LifeSec = 10f;           // 占位
        public float LifePerTrack = 2f;       // 每级追踪多这么多秒
        public float SeeDist = 0f;            // 隔着烟多近以内仍看得见。规则库只写“遮挡普通视野”（GDD-03-R009.1），没有贴近可见的说法：0。此前的 2.5 米是 Claude 自己加的，已去掉
    }

    /// <summary>真眼：部署后隐形，提供视野、看穿烟雾（GDD-03-R012）。范围提高侦测范围；追踪使目标离开范围后仍被标记 10 到 30 秒（R012.3）。</summary>
    public sealed class EyeRules
    {
        public float ChargeSec = 60f; public int Capacity = 2;   // GDD-03-R001
        public int MaxDeployed = 2;           // GDD-03-R015（原为 2，最终值待战场面积确定）
        public float ThrowDist = 8f;
        public float Radius = 18f;            // 占位：侦测范围
        public float RadiusPerRange = 0.12f;
        public float ShieldFraction = 0.2f;   // GDD-03-R012.1：护盾为主人最大护盾的 20%
        public float MarkMinSec = 10f, MarkMaxSec = 30f; // GDD-03-R012.3：追踪 1 级 10 秒，满级 30 秒，中间线性
        public float RefundMinSec = 10f, RefundMaxSec = 30f; // GDD-03-R012.3：速度使被摧毁时减少冷却 10 到 30 秒（1 级 10 秒，满级 30 秒，中间线性；0 级不减）
        public float AttachedShieldFraction = 0.2f; // 附着在敌人身上的子眼的护盾：主人最大护盾的这么多（占位：规则库只给了普通真眼的 20%，子眼照此）
    }

    /// <summary>屏障：挡住敌方的攻击，友方的攻击与角色可以通过（GDD-03-R016.2）。范围增大尺寸；速度增加曲率直至全包围；追踪使持续 10 到 30 秒（R016.4）。</summary>
    public sealed class BarrierRules
    {
        public float ChargeSec = 60f; public int Capacity = 1;   // GDD-03-R001
        public float ShieldFraction = 4f;     // GDD-03-R016.1：护盾为主人最大护盾的 400%
        public float Ahead = 2f;              // 占位：立在面前这么远
        public float Width = 6f;              // 占位：宽度（弯曲时是弧长）
        public float Height = 2.5f;           // 占位：屏障有多高（比人高一点）；从它上面整段过去的攻击不挡（ARC-R116）。所有模式都一样（ARC-R120）。0 为没有顶面（无限高）
        public float WidthPerRange = 0.15f;
        public float SurroundMinRadius = 2.5f;// 占位：弯成一圈时半径至少这么大，人站得进去
        public float LifeSec = 8f;            // 占位：没有追踪等级时持续这么久
        public float LifeMinSec = 10f, LifeMaxSec = 30f; // GDD-03-R016.4：追踪 1 级 10 秒，满级 30 秒，中间线性
        public int Segments = 12;             // 弯曲的屏障按这么多段折线判定
    }

    /// <summary>能量站：触碰获得全部肉鸽 +1，不超过上限（GDD-03-R019.2）；可触发 6 次，每名玩家一次，死亡后重置资格（R019.3）。</summary>
    public sealed class StationRules
    {
        public float ChargeSec = 90f; public int Capacity = 1;   // GDD-03-R001
        public bool RespawnPoint;             // 内部世界（ARC-R109）：能量站只是放它的人的临时复活点——不给增益、不会到时间消失；一人一座，放新的旧的就没了
        public float ShieldFraction = 1f;     // GDD-03-R019.1
        public int Uses = 6;                  // GDD-03-R019.3
        public float Ahead = 2f;
        public float TouchRadius = 1.6f;      // 占位
        public float TouchPerRange = 0.15f;
        public float LifeMinSec = 15f, LifeMaxSec = 30f; // GDD-03-R019.4：速度使站持续 15 到 30 秒
        public float BuffMinSec = 15f, BuffMaxSec = 30f; // 同上：追踪使增益持续 15 到 30 秒
    }

    /// <summary>
    /// 血瓶（EQP-33，用户 2026-12-10：魂系游戏的设定）：一个血瓶，默认 3 次充能，没有冷却；喝的时候有前后摇，手感接近魂系，不要怪物猎人那种很长的喝药动作；
    /// 小怪有概率掉落充能次数的道具。除了“3 次、无冷却”，其余数值都是占位。
    /// </summary>
    public sealed class FlaskRules
    {
        public int Charges = 3;              // 开局带几次；也是能攒到的上限
        public float WindupSec = 0.6f;       // 从按下到回上血（前摇）
        public float RecoverSec = 0.35f;     // 回上血之后还要多久才能做别的（后摇）
        public float HealFraction = 0.4f;    // 一口回最大护盾的多少
        public float MoveMul = 0.4f;         // 喝的时候走路的速度是平时的多少（魂系：可以慢慢走，不能跑、不能翻滚、不能出手）
        public float DropChance = 0.02f;     // 小怪死亡时掉一个“充能次数”的概率
        public int EliteDrops = 0;           // 每只精英必掉几个
    }

    public sealed class GrowthRules
    {
        public FlaskRules Flask = new FlaskRules();
        /// <summary>这份规则集有没有局内成长（pve-zone 有）。没有的规则集里下面全部不起作用，八角笼的手感基线不变（PVE-32）。</summary>
        public bool Enabled;
        public int MainMax = 6, SecMax = 5;      // GDD-04-R001.2
        /// <summary>测试用：开局时主武器、副武器三个维度各有这么多级。0 为正常。</summary>
        public int StartMainLevel = 0, StartSecLevel = 0;
        /// <summary>测试用：开局时主武器某一个维度单独有这么多级（与 StartMainLevel 取大的）。用来量“只有一个、两个肉鸽效果时”的战果（PVE-80）。</summary>
        public int StartRange = 0, StartSpeed = 0, StartTrack = 0;

        // ---- 肉鸽元素（GDD-04-R010；来源是 PVE-74：小怪概率掉，精英必掉）----
        public float ElementDropChance = 0.05f;  // 占位：每只小怪掉一个元素的概率
        public float RobotElementChance = 0.1f;  // 占位（TPL-R78“具体掉落速度需要经过测试来调整”）：有机器人的 PvP 里，对方的一台机器人被打掉时掉一个元素的概率
        public int EliteElements = 1;            // 每只精英掉这么多个（总数到了上限就不掉）
        /// <summary>一局最多掉这么多个元素（PVE-83）：单人 15 个，够两个 6 级加一个 3 级；每多一个人多 50%。</summary>
        public int MaxElementsSolo = 15;
        public float MaxElementsPerExtraPlayer = 0.5f;
        /// <summary>占位（PROPOSED）：小怪掉的元素按对局进度放出，到首领登场时放完，免得开局几分钟就掉光；精英掉的不受这个节奏限制，只受总数限制。假：不限节奏。</summary>
        public bool PaceElements = true;
        /// <summary>这一局的元素上限：人数不是整数倍时向上取整（2 人 23 个、3 人 30 个、4 人 38 个；取整方向是占位）。</summary>
        public int MaxElements(int party) { return (int)Math.Ceiling(MaxElementsSolo * (1f + MaxElementsPerExtraPlayer * Math.Max(0, party - 1)) - 1e-4f); }
        public float ElementLifeSec = 45f;       // 占位：没人捡，过这么久消失
        public float PickupRadius = 1.6f;        // 占位：走到这么近就捡起来（那一种还没带着的话，GDD-04-R010.1）
        public int MaxPickups = 240;             // 地上同时最多这么多个（素材按堆算；协议里个数是一个字节）。满了：元素不再掉，素材叠到最近的同种那一堆上，装备扔不下去（告诉玩家）
        public float MaterialStackRadius = 4f;   // 占位：同一种素材掉在这么近以内就叠成一堆
        // 素材与装备掉在地上不会消失（EQP-65：“其他占位数值是都不消失”）；对局结束时没捡的按胜负处理（Simulation.SettleLoot）
        public float DropSpread = 1.2f;          // 精英一次掉几个时散开这么大的范围

        // ---- 主武器每一级的效果（数值全部占位；GDD-04-R002.3 是待测项）----
        public float RangePerLevel = 0.08f;      // 范围：射程、近战距离、横扫距离、爆炸半径都大这么大比例
        public float SpeedPerLevel = 0.15f;      // 速度：出手间隔、出手后的停顿、换弹时间都除以（1 + 这么多 × 等级）。0.08 时自动测试里几乎没有效果，调到 0.15（PVE-81）
        public float LifestealPerLevel = 0.08f;  // 追踪（近战＝吸能）：造成伤害的这么大比例回到自己的护盾。0.04 时几乎没有效果，调到 0.08（PVE-81）
        public float AimAssistPerLevel = 0.5f;   // 追踪（远程＝自动瞄准）：瞄准的容许范围放大（1 + 这么多 × 等级）倍

        public float SecondaryLockSec = 0.4f;    // 占位：两次使用副武器之间至少隔这么久（按住不放不会连着扔）
        public float ObjectBodyRadius = 0.8f;    // 占位：机器人、怪物打副武器实体时，把它当成这么大的东西来量够不够得着
        public int MaxObjects = 32;              // 场上同时存在的副武器实体上限；满了最旧的消失

        public SixRules Six = new SixRules();
        public MineRules Mine = new MineRules();
        public SmokeRules Smoke = new SmokeRules();
        public EyeRules Eye = new EyeRules();
        public BarrierRules Barrier = new BarrierRules();
        public StationRules Station = new StationRules();

        // ---- 素材（PVE-75：只结算并显示清单，不入库；内容全部占位，掉落表之后再定，PVE-46）----
        public float CommonDropChance = 0.3f;    // 小怪掉普通素材的概率
        public float RareDropChance = 0.02f;     // 小怪掉高级素材（native-core）的概率（TPL-R19“小怪掉普通素材和少量高级素材”；字段名是旧的叫法）
        public int EliteRareDrops = 1;           // 每只精英掉这么多份高级素材（TPL-R19；字段名是旧的叫法）
        public int BossRareDrops = 1;            // 每只首领倒下时掉这么多份稀有素材（native-heart，TPL-R19；占位）
        // ---- 货币（ARC-R345，用户 2026-12-14：“PVE土著精英和boss掉落在地上一堆钱，玩家经过的时候直接拾取”）：一堆有多少（占位）----
        public int EliteCoins = 20;              // 每只精英掉的一堆
        public int BossCoins = 200;              // 每个首领掉的一堆

        // ---- 套装（GDD-03 各副武器的 A、B 两套；GDD-05-R010）----
        public SetRules SetNumbers = new SetRules();
        /// <summary>角色身上的状态，按 StatusKind 的次序（Status.cs）。时长：GDD-03-R010.1、R014.1 与 GDD-04-R014（机器人为玩家的 1/4；怪物按机器人算，假设）。</summary>
        public StatusDef[] Statuses =
        {
            new StatusDef { Name = "poison", FromSecondary = true,  Effects = StatusEffect.NoRegen, PlayerSec = 60f, OtherSec = 15f, Spread = SpreadBy.Touch, TouchGap = 0.3f, SpreadTrait = Trait.SmokeContagion },
            new StatusDef { Name = "cloak", FromSecondary = true,   Effects = StatusEffect.Hidden, RevealSec = 1f },
            new StatusDef { Name = "eye-tag", FromSecondary = true, Effects = StatusEffect.Sight | StatusEffect.Revealed, PlayerSec = 15f, OtherSec = 3.75f, Spread = SpreadBy.Range, ClearedBySmoke = true, SpreadTrait = Trait.EyeSpread },
            // ---- 肉鸽 6 级效果落在别人身上的状态（Six.cs）；时长由 SixRules 给 ----
            new StatusDef { Name = "shrunk",  Effects = StatusEffect.Small },                                       // 范围 6 级（GDD-04-R003）
            new StatusDef { Name = "duel",    Effects = StatusEffect.Slow },                                        // 近战追踪 6 级“死斗”（R007）
            new StatusDef { Name = "mark",    Effects = StatusEffect.Marked, PlayerSec = 1e6f, OtherSec = 1e6f, ClearedBySmoke = true }, // 远程追踪 6 级“永久标靶”：死亡或进入烟雾才清（R008.4）
        };
        /// <summary>套装表：哪种副武器、哪一套、几件起效 → 哪个效果。玩家身上生效的效果是件数够了的各行的并集（TraitsFor）。</summary>
        public SetEffect[] Sets =
        {
            new SetEffect { Name = "mine-A2",    Kind = SecondaryKind.Mine,    Set = 0, Pieces = 2, Trait = Trait.MineGiant },        // R005.1、R027
            new SetEffect { Name = "mine-A4",    Kind = SecondaryKind.Mine,    Set = 0, Pieces = 4, Trait = Trait.MineSplit, Measure = "child mines spawned" },        // R005.3、R005.4
            new SetEffect { Name = "mine-B2",    Kind = SecondaryKind.Mine,    Set = 1, Pieces = 2, Trait = Trait.MineStealth, Measure = "seconds hostile units were pulled (summed over units)" },      // R006.1 至 R006.3
            new SetEffect { Name = "mine-B4",    Kind = SecondaryKind.Mine,    Set = 1, Pieces = 4, Trait = Trait.MineRemote, Measure = "manual detonations" },       // R006.4
            new SetEffect { Name = "smoke-A2",   Kind = SecondaryKind.Smoke,   Set = 0, Pieces = 2, Trait = Trait.SmokePoison, Measure = "shield regeneration denied to poisoned units" },      // R010.1
            new SetEffect { Name = "smoke-A4",   Kind = SecondaryKind.Smoke,   Set = 0, Pieces = 4, Trait = Trait.SmokeContagion, Measure = "infections passed on by touch" },   // R010.2
            new SetEffect { Name = "smoke-B2",   Kind = SecondaryKind.Smoke,   Set = 1, Pieces = 2, Trait = Trait.SmokeCloak, Measure = "seconds friendly units were cloaked (summed over units)" },       // R011.1、R011.3
            new SetEffect { Name = "smoke-B4",   Kind = SecondaryKind.Smoke,   Set = 1, Pieces = 4, Trait = Trait.SmokeCloakLinger }, // R011.2
            new SetEffect { Name = "eye-A2",     Kind = SecondaryKind.Eye,     Set = 0, Pieces = 2, Trait = Trait.EyeOverhead },      // R013.1
            new SetEffect { Name = "eye-A4",     Kind = SecondaryKind.Eye,     Set = 0, Pieces = 4, Trait = Trait.EyeRoaming },       // R013.2
            new SetEffect { Name = "eye-B2",     Kind = SecondaryKind.Eye,     Set = 1, Pieces = 2, Trait = Trait.EyeAttach, Measure = "hostile units tagged by an eye" },        // R014.1 至 R014.3
            new SetEffect { Name = "eye-B4",     Kind = SecondaryKind.Eye,     Set = 1, Pieces = 4, Trait = Trait.EyeSpread, Measure = "tags passed on from carrier to carrier" },        // R014.4
            new SetEffect { Name = "barrier-A2", Kind = SecondaryKind.Barrier, Set = 0, Pieces = 2, Trait = Trait.BarrierFollow },    // R017.1
            new SetEffect { Name = "barrier-A4", Kind = SecondaryKind.Barrier, Set = 0, Pieces = 4, Trait = Trait.BarrierShare, Measure = "shield given to friendly players" },     // R017.2
            new SetEffect { Name = "barrier-B2", Kind = SecondaryKind.Barrier, Set = 1, Pieces = 2, Trait = Trait.BarrierSolid },     // R018.1
            new SetEffect { Name = "barrier-B4", Kind = SecondaryKind.Barrier, Set = 1, Pieces = 4, Trait = Trait.BarrierFriendPass, Measure = "friendly attacks let through" },// R018.2
            new SetEffect { Name = "station-A2", Kind = SecondaryKind.Station, Set = 0, Pieces = 2, Trait = Trait.StationRevive, Measure = "instant revives" },    // R020.1 至 R020.3
            new SetEffect { Name = "station-A4", Kind = SecondaryKind.Station, Set = 0, Pieces = 4, Trait = Trait.StationRefill, Measure = "repeat claims of the same station" },    // R021.1
            new SetEffect { Name = "station-B2", Kind = SecondaryKind.Station, Set = 1, Pieces = 2, Trait = Trait.StationPoisonWine, Measure = "shield regeneration denied during the buff" },// R021.2
            new SetEffect { Name = "station-B4", Kind = SecondaryKind.Station, Set = 1, Pieces = 4, Trait = Trait.StationImmortal },  // R021.3
        };

        /// <summary>副武器 kind、A 套穿 a 件、B 套穿 b 件时生效的效果：表里这种副武器、件数够了的各行的并集。套装效果只对当前装备的副武器生效（GDD-05-R010.1）。</summary>
        public Trait TraitsFor(SecondaryKind kind, int a, int b)
        {
            if (a < 0 || b < 0 || a > 4 || b > 4 || a + b > 6) throw new ArgumentException("set pieces A " + a + " and B " + b + " are not possible: each is 0 to 4 and together at most 6");
            Trait t = Trait.None;
            foreach (var e in Sets) if (e.Kind == kind && (e.Set == 0 ? a : b) >= e.Pieces) t |= e.Trait;
            return t;
        }

        public float ChargeSec(SecondaryKind k)
        {
            switch (k)
            {
                case SecondaryKind.Mine: return Mine.ChargeSec;
                case SecondaryKind.Smoke: return Smoke.ChargeSec;
                case SecondaryKind.Eye: return Eye.ChargeSec;
                case SecondaryKind.Barrier: return Barrier.ChargeSec;
                default: return Station.ChargeSec;
            }
        }

        public int Capacity(SecondaryKind k)
        {
            switch (k)
            {
                case SecondaryKind.Mine: return Mine.Capacity;
                case SecondaryKind.Smoke: return Smoke.Capacity;
                case SecondaryKind.Eye: return Eye.Capacity;
                case SecondaryKind.Barrier: return Barrier.Capacity;
                default: return Station.Capacity;
            }
        }

        /// <summary>速度等级 lv 下的出手间隔。0 级原样返回（不做除法），所以没有成长的规则集逐位不变。</summary>
        public float Cooldown(float sec, int lv) { return lv <= 0 ? sec : sec / (1f + SpeedPerLevel * lv); }
        /// <summary>范围等级 lv 下的距离倍率。</summary>
        public float RangeMul(int lv) { return lv <= 0 ? 1f : 1f + RangePerLevel * lv; }
        /// <summary>“1 级是 min，满级是 max，中间线性；0 级是 zero”这种写法的时长（屏障、真眼标记）。</summary>
        public static float Stepped(int lv, int max, float zero, float min, float maxSec) { return lv <= 0 ? zero : max <= 1 ? maxSec : min + (maxSec - min) * (lv - 1) / (max - 1); }
        /// <summary>“0 级是 min，满级是 max，线性”这种写法（能量站）。</summary>
        public static float Linear(int lv, int max, float min, float maxSec) { return min + (maxSec - min) * Math.Min(lv, max) / max; }
    }
}
