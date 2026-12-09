// 局内成长的规则数值（V0.27.1，PVE-73 起）：肉鸽三个维度（GDD-04）、五种副武器（GDD-03）、素材掉落（PVE-25、46）。
// 逻辑在 Growth.cs（Simulation 的另一半）；这里只有数据。除了写明规则编号的几项，其余全部是占位（PVE-37 的做法：先做出一版，试玩后再调）。
// 这一版没有的：套装效果（A2、A4、B2、B4，要等装备系统）、6 级的特殊效果（缩小、残影、死斗、永久标靶）、元素的丢弃与存箱（GDD-04-R010.3）、
// 局外自带的肉鸽等级（GDD-05-R005）、充能的“次数等级”“速度等级”属性（GDD-03-R002.2，装备词条）。
using System;

namespace StarStaker.Sim
{
    /// <summary>五种副武器（GDD-03）。数值就是线上传输的编号。</summary>
    public enum SecondaryKind : byte { Mine = 0, Smoke = 1, Eye = 2, Barrier = 3, Station = 4 }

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
        public float SeeDist = 2.5f;          // 占位：贴到这么近，隔着烟也看得见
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
    }

    /// <summary>屏障：挡住敌方的攻击，友方的攻击与角色可以通过（GDD-03-R016.2）。范围增大尺寸；速度增加曲率直至全包围；追踪使持续 10 到 30 秒（R016.4）。</summary>
    public sealed class BarrierRules
    {
        public float ChargeSec = 60f; public int Capacity = 1;   // GDD-03-R001
        public float ShieldFraction = 4f;     // GDD-03-R016.1：护盾为主人最大护盾的 400%
        public float Ahead = 2f;              // 占位：立在面前这么远
        public float Width = 6f;              // 占位：宽度（弯曲时是弧长）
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
        public float ShieldFraction = 1f;     // GDD-03-R019.1
        public int Uses = 6;                  // GDD-03-R019.3
        public float Ahead = 2f;
        public float TouchRadius = 1.6f;      // 占位
        public float TouchPerRange = 0.15f;
        public float LifeMinSec = 15f, LifeMaxSec = 30f; // GDD-03-R019.4：速度使站持续 15 到 30 秒
        public float BuffMinSec = 15f, BuffMaxSec = 30f; // 同上：追踪使增益持续 15 到 30 秒
    }

    public sealed class GrowthRules
    {
        /// <summary>这份规则集有没有局内成长（pve-zone 有）。没有的规则集里下面全部不起作用，八角笼的手感基线不变（PVE-32）。</summary>
        public bool Enabled;
        public int MainMax = 6, SecMax = 5;      // GDD-04-R001.2
        /// <summary>这一局所有玩家带的副武器（SecondaryKind 的数值；-1 为不带）。占位：装备系统（GDD-05）做出来之前，由开局的数值覆盖指定。</summary>
        public int DefaultSecondary = -1;
        /// <summary>测试用：开局时主武器、副武器三个维度各有这么多级。0 为正常。</summary>
        public int StartMainLevel = 0, StartSecLevel = 0;
        /// <summary>测试用：开局时主武器某一个维度单独有这么多级（与 StartMainLevel 取大的）。用来量“只有一个、两个肉鸽效果时”的战果（PVE-80）。</summary>
        public int StartRange = 0, StartSpeed = 0, StartTrack = 0;

        // ---- 肉鸽元素（GDD-04-R010；来源是 PVE-74：小怪概率掉，精英必掉）----
        public float ElementDropChance = 0.05f;  // 占位：每只小怪掉一个元素的概率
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
        public int MaxPickups = 48;              // 地上同时最多这么多个；满了就不再掉
        public float DropSpread = 1.2f;          // 精英一次掉几个时散开这么大的范围

        // ---- 主武器每一级的效果（数值全部占位；GDD-04-R002.3 是待测项）----
        public float RangePerLevel = 0.08f;      // 范围：射程、近战距离、横扫距离、爆炸半径都大这么大比例
        public float SpeedPerLevel = 0.15f;      // 速度：出手间隔、出手后的停顿、换弹时间都除以（1 + 这么多 × 等级）。0.08 时自动测试里几乎没有效果，调到 0.15（PVE-81）
        public float LifestealPerLevel = 0.08f;  // 追踪（近战＝吸能）：造成伤害的这么大比例回到自己的护盾。0.04 时几乎没有效果，调到 0.08（PVE-81）
        public float AimAssistPerLevel = 0.5f;   // 追踪（远程＝自动瞄准）：瞄准的容许范围放大（1 + 这么多 × 等级）倍

        public float SecondaryLockSec = 0.4f;    // 占位：两次使用副武器之间至少隔这么久（按住不放不会连着扔）
        public int MaxObjects = 32;              // 场上同时存在的副武器实体上限；满了最旧的消失

        public MineRules Mine = new MineRules();
        public SmokeRules Smoke = new SmokeRules();
        public EyeRules Eye = new EyeRules();
        public BarrierRules Barrier = new BarrierRules();
        public StationRules Station = new StationRules();

        // ---- 素材（PVE-75：只结算并显示清单，不入库；内容全部占位，掉落表之后再定，PVE-46）----
        public float CommonDropChance = 0.3f;    // 小怪掉普通素材的概率
        public float RareDropChance = 0.02f;     // 小怪掉稀有素材的概率（GDD-06-R004.1：PvE 机器人用普通怪物的稀有素材强化）
        public int EliteRareDrops = 1;           // 每只精英掉这么多份稀有素材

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
