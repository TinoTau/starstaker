// 规则集的占位数值表、身份（名字 + MatchParams）与按名字取规则集的唯一入口、数值覆盖（2026-12-14 原样拆出：代码文件不超过 500 行）
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public sealed partial class MatchRuleSet
    {
        // ---------- 占位数值表 ----------
        /// <summary>武器的名字对应的编号（关卡蓝图里写名字）；没有这个名字返回 -1。</summary>
        public static int WeaponNamed(string name)
        {
            var w = DefaultWeapons();
            for (int k = 0; k < w.Length; k++) if (w[k] != null && w[k].Name == name) return k;
            return -1;
        }

        public static WeaponDef[] DefaultWeapons()
        {
            var w = new WeaponDef[WeaponCount];
            w[WeaponSword] = new WeaponDef { Name = "sword",  Class = DamageClass.Melee,  LightArcDeg = 60f /* 轻击是横扫 */, HeavyArcDeg = 20f /* 重击是劈砍：窄（占位） */, Damage = 40f, HeavyDamage = 90f, HeavyCooldownSec = 1.1f, Range = 2.4f, CooldownSec = 0.45f, ProjectileSpeed = 0f,
                                // 连续挥砍时每 0.45 秒前冲 2.5 米、期间不能另外走动：约 5.6 米/秒，快过开火中的枪手，慢过转身就跑的枪手
                                FireStallSec = 0.30f, HeavyStallSec = 0.25f, FireMoveFactor = 0f, LungeMax = 2.5f, LungeCooldownSec = 0f, DodgeDistanceMul = 1.6f, Momentum = true, FinisherDodgeCdSec = 0.5f,
                                WindupSec = 0.12f, HeavyWindupSec = 0.25f, Severs = true };
            w[WeaponRifle] = new WeaponDef { Name = "rifle",  Class = DamageClass.Ranged, Damage = 14f, HeavyDamage = 45f, HeavyCooldownSec = 0.9f, HeatMax = 5, OverheatMultiplier = 1.5f /* EQP-47：用户 2026-12-10“降低重击倍率为1.5”；原为 2 */, DodgeBuffSec = 5f, DodgeBuffMul = 1.5f /* GDD-02-R005.2 的 5 秒；倍率 EQP-47“闪避倍率1.5”，原为 2 */, Range = 16f /* 攻击范围，占位（CMB-07）：约为场地的三分之一 */, CooldownSec = 0.25f, ProjectileSpeed = 60f,
                                // 可以持续扫射；开火期间移速减半；15 发打空或重击之后换弹
                                FireStallSec = 0.35f, HeavyStallSec = 0.35f, FireMoveFactor = 0.5f, MagSize = 15, ReloadSec = 0.9f /* EQP-47：“缩短换弹时间，现在太卡手了”；原为 1.5，新值占位 */,
                                WindupSec = 0.15f, HeavyWindupSec = 0.3f, BurstSkipsWindup = true, BurstMoveFactor = 0.3f, Severs = true };
            w[WeaponClaw] = new WeaponDef { Name = "claw",   Class = DamageClass.Melee,  Damage = 25f, Range = 2.0f, CooldownSec = 0.9f, ProjectileSpeed = 0f };
            w[WeaponBolter] = new WeaponDef { Name = "bolter", Class = DamageClass.Ranged, Damage = 12f, Range = 22f,  CooldownSec = 0.5f, ProjectileSpeed = 45f };
            // 激光枪：每 0.1 秒一次脉冲，起始约 30 点/秒，持续聚焦 3 秒升到 3 倍；持续输出时移速减半（CMB-02）；重击（横扫，GDD-02-R006.3）尚未实现
            w[WeaponLaser] = new WeaponDef { Name = "laser",  Class = DamageClass.Ranged, Damage = 3f, Range = 14f, CooldownSec = 0.1f, ProjectileSpeed = 0f, Hitscan = true, FocusSec = 3f, FocusMaxMul = 3f, FocusGraceSec = 0.5f, MicroTrackMul = 1.5f, SweepPrimeSec = 3f /* 占位：横扫之后要等 1.5 秒才能再出手，留够接上的时间 */,
                                FireStallSec = 0.2f, FireMoveFactor = 0.5f, WindupSec = 0.2f, HeavyWindupSec = 0.35f, BurstSkipsWindup = true, BurstMoveFactor = 0.35f,
                                // 重击为横扫：打到面前扇形里的所有敌人，造成硬直（GDD-02-R006.3）
                                HeavyDamage = 20f, HeavyCooldownSec = 1.5f, HeavyStallSec = 0.4f, StaggerSec = 0.6f, SweepRange = 8f, Severs = true };
            // 榴弹炮：仅有轻击（GDD-02-R007.1）；出手原地停顿（CMB-03）；初速 18 米/秒，最远约 14 米
            w[WeaponGrenade] = new WeaponDef { Name = "grenade", Class = DamageClass.Ranged, Damage = 50f, Range = 16.5f, CooldownSec = 1.2f, ProjectileSpeed = 19.72f /* 同样的仰角落点远五分之一（CMB-24）：初速 18 × √1.2 */, MobaArcDistance = 8.5f /* 实际落点约 7.9 米，与其他视角 75 度高抛的落点一致（CMB-29） */, ArcGravity = 24f, BlastRadius = 2.5f, HighArcBonus = 0.5f,
                                FireStallSec = 0.4f, FireMoveFactor = 0f, WindupSec = 0.25f, WindupMoveFactor = 0.3f, StaggerSec = 0.4f /* 爆炸带冲击：炸到的人硬直（CMB-16） */ };
            // 双手锤：轻击带突进（CMB-20，用户 2026-12-08）；重击长按蓄力，蓄力期间移速 75%，蓄满命中造成硬直（GDD-02-R004）
            w[WeaponHammer] = new WeaponDef { Name = "hammer", Class = DamageClass.Melee, Damage = 70f, HeavyDamage = 135f /* 近战单次伤害上限是护盾的 45%（GDD-01-R009.1），再高也无效 */, HeavyCooldownSec = 0.7f, Range = 3.2f, CooldownSec = 0.55f, ProjectileSpeed = 0f,
                                FireStallSec = 0.35f, HeavyStallSec = 0.4f, FireMoveFactor = 0f, ChargeMaxSec = 1.2f, SpinFromSec = 0.3f, SpinMinSec = 0.6f, SpinMaxSec = 1.5f, StaggerSec = 0.8f, DodgeDistanceMul = 1.3f, Momentum = true, WindupSec = 0.18f,
                                LungeMax = 2.5f, LungeCooldownSec = 0f /* 轻击带突进（CMB-20）；距离与剑相同，占位 */ };
            // ---- 土著的武器（PvE；数值是原型 P1k 给负责人看过的占位：小怪每秒 5、飞行每秒 4、投射每 2 秒 10、精英每秒 25、首领每秒 60）----
            w[WeaponNativeClaw]  = new WeaponDef { Name = "native-claw",  Class = DamageClass.Melee,  Damage = 20f /* PVE-70 */, Range = 1.8f, CooldownSec = 1f, WindupSec = 0.5f /* 前摇（占位，PVE-67）：走开就落空，硬直能打断 */ };
            w[WeaponNativeDart]  = new WeaponDef { Name = "native-dart",  Class = DamageClass.Ranged, Damage = 4f,  Range = 12f,  CooldownSec = 1f, ProjectileSpeed = 30f };
            w[WeaponNativeSling] = new WeaponDef { Name = "native-sling", Class = DamageClass.Ranged, Damage = 10f, Range = 14f,  CooldownSec = 2f, ProjectileSpeed = 30f };
            w[WeaponEliteMaul]   = new WeaponDef { Name = "elite-maul",   Class = DamageClass.Melee,  Damage = 25f, Range = 2.6f, CooldownSec = 1f, WindupSec = 0.6f /* PVE-87：精英与首领同小怪一样有前摇；0.6 秒是占位 */ };
            w[WeaponBossFist]    = new WeaponDef { Name = "boss-fist",    Class = DamageClass.Melee,  Damage = 60f, Range = 5f,   CooldownSec = 1f, WindupSec = 0.8f /* 占位 */ };
            w[WeaponNone]        = new WeaponDef { Name = "none",         Class = DamageClass.Fixed };   // 不出手的单位（建筑、能源动物）
            // 环境造成的伤害（沙虫、飓风拆墙、破顶的落石、首领撤退时的外墙损伤）：数额由事件给，不受单次伤害上限限制
            // 三角雷（GDD-03-R004）：落地后过一小段引信爆炸。基础形态固定造成目标最大护盾 33% 的伤害（GDD-01-R009.3：是 33%，不是 1/3）；爆炸半径是占位
            // 内部世界的射击装置开的武器（ARC-R174、R175、R177）：攻击范围以内有玩家才开火，一发沿地面飞到攻击范围为止；几秒一发是冷却。全部占位
            w[WeaponTrapShooter] = new WeaponDef { Name = "trap-shooter", Class = DamageClass.Fixed, Flags = DamageFlags.BypassSingleHitCap /* 同原来的“环境”伤害 */, Damage = 40f, Range = 15f, CooldownSec = 3f, ProjectileSpeed = 12f };
            // 尖刺、会动的横杆（ARC-R180、R181）：碰上的那一下就扣，一直碰着每隔冷却再扣一下。全部占位
            w[WeaponTrapSpikes]  = new WeaponDef { Name = "trap-spikes", Class = DamageClass.Fixed, Flags = DamageFlags.BypassSingleHitCap, Damage = 60f, CooldownSec = 1f };
            w[WeaponTrapBar]     = new WeaponDef { Name = "trap-bar",    Class = DamageClass.Fixed, Flags = DamageFlags.BypassSingleHitCap, Damage = 60f, CooldownSec = 1f };
            // 载具的攻击组件（ARC-R264、R269、R271）：各自瞄准、轮流开火；冷却就是装弹或冷却的时间。伤害不高（用户 2026-12-13 20:31“伤害不用很高，让用户体验到边开边打就可以了”）。全部占位
            w[WeaponVehicleCannon] = new WeaponDef { Name = "vehicle-cannon", Class = DamageClass.Ranged, Damage = 8f, Range = 18f, CooldownSec = 2f, ProjectileSpeed = 22f };
            w[WeaponVehicleLaser]  = new WeaponDef { Name = "vehicle-laser",  Class = DamageClass.Ranged, Damage = 5f, Range = 15f, CooldownSec = 1.5f };   // 出手即中（画面上是一道光）
            w[WeaponVehicleSaw]    = new WeaponDef { Name = "vehicle-saw",    Class = DamageClass.Melee,  Damage = 6f, CooldownSec = 0.5f, Severs = true, SeverMul = 3f /* 锯齿大幅加快断尾（ARC-R466，占位） */ };                 // 碰着就扣，一直碰着每隔冷却再扣
            w[WeaponVehicleStomp]  = new WeaponDef { Name = "vehicle-stomp",  Class = DamageClass.Fixed };   // 火箭跳落下来砸人（ARC-R283）：伤害按载具大小，VehicleRules.StompDamage
            w[WeaponMarkShot]    = new WeaponDef { Name = "mark-shot", Class = DamageClass.Ranged, Range = 30f, ProjectileSpeed = 40f, Tracer = true }; // 永久标靶的派生弹道（肉鸽远程追踪 6 级）：伤害是目标最大护盾的 1%（SixRules.MarkDamage）；射程、弹速占位
            w[WeaponTriMine]     = new WeaponDef { Name = "tri-mine",     Class = DamageClass.Fixed, MaxShieldFraction = 0.33f, HeavyShieldFraction = 0.10f, StructureShieldFraction = 0.03f, BlastRadius = 5f };
            w[WeaponEnvironment] = new WeaponDef { Name = "environment",  Class = DamageClass.Fixed, Flags = DamageFlags.BypassSingleHitCap };
            return w;
        }

        public static UnitDef[] DefaultUnits()
        {
            var u = new UnitDef[UnitCount];
            u[UnitRifle]       = new UnitDef { Name = "player-rifle", MaxShield = 300f, Speed = 6f,   Radius = 0.45f, SightRange = 40f, AggroRange = 40f, Weapon = WeaponRifle };
            u[UnitSword]       = new UnitDef { Name = "player-sword", MaxShield = 300f, Speed = 6f, Radius = 0.45f, SightRange = 40f, AggroRange = 40f, Weapon = WeaponSword };
            u[UnitMonster]     = new UnitDef { Name = "monster",      MaxShield = 160f, RegenPerSec = 2f, Speed = 4.5f, Radius = 0.6f,  SightRange = 25f, AggroRange = 20f, Weapon = WeaponClaw };
            u[UnitRobotMelee]  = new UnitDef { Name = "robot-melee",  MaxShield = 220f, RegenPerSec = 3f, Speed = 5f,   Radius = 0.55f, SightRange = 30f, AggroRange = 25f, Weapon = WeaponClaw };
            u[UnitRobotRanged] = new UnitDef { Name = "robot-ranged", MaxShield = 180f, RegenPerSec = 3f, Speed = 4.8f, Radius = 0.55f, SightRange = 30f, AggroRange = 28f, Weapon = WeaponBolter };
            u[UnitLaser]       = new UnitDef { Name = "player-laser",   MaxShield = 300f, Speed = 6f, Radius = 0.45f, SightRange = 40f, AggroRange = 40f, Weapon = WeaponLaser };
            u[UnitGrenade]     = new UnitDef { Name = "player-grenade", MaxShield = 300f, Speed = 6f, Radius = 0.45f, SightRange = 40f, AggroRange = 40f, Weapon = WeaponGrenade };
            u[UnitHammer]      = new UnitDef { Name = "player-hammer",  MaxShield = 300f, Speed = 6f, Radius = 0.45f, SightRange = 40f, AggroRange = 40f, Weapon = WeaponHammer };
            // ---- 土著（PvE；血量与移速是原型 P1k 的占位：小怪 60、飞行 40、投射 45、精英 1500、首领 15000）。文明等级不改这张表（PVE-10）----
            u[UnitNativeGrunt]   = new UnitDef { Name = "native-grunt",   MaxShield = 60f,    Speed = 4.5f, Radius = 0.6f, SightRange = 25f, AggroRange = 20f, Weapon = WeaponNativeClaw };
            u[UnitNativeFlyer]   = new UnitDef { Name = "native-flyer",   MaxShield = 40f,    Speed = 6f,   Radius = 0.6f, SightRange = 25f, AggroRange = 20f, Weapon = WeaponNativeDart, FlyHeight = 10f };
            u[UnitNativeShooter] = new UnitDef { Name = "native-shooter", MaxShield = 45f,    Speed = 4.5f, Radius = 0.6f, SightRange = 25f, AggroRange = 20f, Weapon = WeaponNativeSling };
            u[UnitNativeElite]   = new UnitDef { Name = "native-elite",   MaxShield = 1100f /* PVE-90：用户 2026-12-09 22:53“精英血量 1100写进默认值吧”；原为 1500 */,  Speed = 4f,   Radius = 1.2f, SightRange = 30f, AggroRange = 20f, Weapon = WeaponEliteMaul, HuntsPlayers = true, Heavy = true, Height = 3.6f };
            // 精英和没巨大化的首领只比小怪大一倍（ARC-R459：小怪半径 0.6、身高 1.8）；首领先打玩家（ARC-R468，与精英同一个开关 HuntsPlayers）
            u[UnitNativeBoss]    = new UnitDef { Name = "native-chief",   MaxShield = 15000f, Speed = 3f,   Radius = 1.2f, SightRange = 40f, AggroRange = 20f, Weapon = WeaponBossFist, HuntsPlayers = true, Immovable = true, Heavy = true, Height = 3.6f };
            // 巨大化以后的首领（ARC-R461、R462、R464）：方块体、每个部位分别受伤害、动作模组
            u[UnitNativeBossGiant] = new UnitDef { Name = "native-chief-giant", MaxShield = 15000f, Speed = 3f, Radius = 3.2f, SightRange = 40f, AggroRange = 20f, Weapon = WeaponBossFist, HuntsPlayers = true, Immovable = true, Heavy = true, Height = 5f /* 四脚着地（ARC-R462）：背高 4 米半 */, Parts = ChiefParts(), Body = BossBodies.Chief() };
            // 能源动物（SPC-18 至 21）：低级每秒 5 米，走路追得上；高级每秒 9 米，要靠飞行、闪避或移速加成
            u[UnitAnimalLow]     = new UnitDef { Name = "energy-animal",      MaxShield = 100f, Speed = 5f, Radius = 0.6f, SightRange = 25f, Weapon = WeaponNone, Brain = UnitBrain.Animal };
            u[UnitAnimalHigh]    = new UnitDef { Name = "energy-animal-high", MaxShield = 100f, Speed = 9f, Radius = 0.7f, SightRange = 25f, Weapon = WeaponNone, Brain = UnitBrain.Animal };
            // 堡垒的一个象限（PVE-07、08）：2000 耐久，按“20 只小怪（每秒 5）围攻 20 秒”算出；不恢复
            u[UnitFortBuilding]        = new UnitDef { Name = "fortress-building", MaxShield = 16000f /* 由 ApplyFortHealth 按 Pve.FortHealth ÷ 建筑数 改写（ARC-R44）；这里只是没有 PvE 的规则集里的默认值 */, Radius = 1f, Weapon = WeaponNone };
            u[UnitShip]          = new UnitDef { Name = "transport-ship", MaxShield = 30000f /* 占位（SQD-03）：归档没有给运输船的耐久；30000 是自动对局里两边胜率持平、平均 12 分钟一局的值（docs/reports/2026-12-11-02-squad-balance.md） */, Radius = 2.5f, Weapon = WeaponNone, Immovable = true, Brain = UnitBrain.Inert, Structure = true };
            // 内部世界的占位小车（ARC-R99，用户 2026-12-12：“内部世界载具先做一个占位吧……只需要一个能驾驶的小车就可以进行一些验证了”）。数值全是占位。
            // 停着的时候是场上的一个单位（不动、不出手）；玩家坐进去之后，玩家自己就用这个单位（它的护盾就是车的血量）
            u[UnitCar]           = new UnitDef { Name = "inner-car", MaxShield = 400f, Speed = 7f, Radius = 0.9f, SightRange = 40f, AggroRange = 40f, Weapon = WeaponBolter, Brain = UnitBrain.Inert, Height = 1.2f, Drivable = true };
            return u;
        }

        // ---- 首领的部位（PVE-21、22、26；全部占位）----
        public const float PartBreakFraction = 0.06f;  // 破坏：累计伤害达到总血量的 6%（PVE-20 的换算）
        public const float PartSeverFraction = 0.09f;  // 断裂：破坏之后再累计总血量 9% 的可断裂伤害
        public const float PartTripFraction = 0.03f;   // 腿：累计到总血量的 3% 倒地一次（ARC-R473，占位）
        public const float PartSeverLength = 1f / 3f;  // 断裂只断掉约三分之一（PVE-44）
        public const int PartHead = 0, PartChest = 1, PartHandL = 2, PartHandR = 3, PartFootL = 4, PartFootR = 5, PartTail = 6;

        /// <summary>
        /// 部位的体积在它的方块体上（BossBodies.Chief，ARC-R452）；这里是破坏、断裂的规矩。
        /// 巨大化的土著首领（PVE-23），约 9 米高：头、胸壳、双手、双脚只可破坏（手脚是护甲损坏，PVE-26）；尾巴可破坏、可断裂（造型有尾巴，PVE-22）。
        /// 破坏、断裂之后的变化（占位）：头被破坏当场硬直 3 秒；胸壳没有单独的效果（原来的“露出弱点 1.5 倍”已经变成所有部位通用的加成，PVE-93）；每只手破了出手伤害乘 0.8；每只脚破了移速乘 0.8；
        /// 尾巴破坏掉鳞，可断裂；断裂只断一小截、只有视觉变化，不改动作与数值（PVE-44）。可断裂的只有尾巴和翅膀，这个造型没有翅膀。每次破坏、断裂掉一份材料。
        /// </summary>
        static PartDef[] ChiefParts()
        {
            var p = new PartDef[7];
            p[PartHead]  = new PartDef { Name = "head",        BreakFraction = PartBreakFraction, BreakEffect = PartEffect.Stagger,   BreakValue = 3f,   BreakMaterial = MatCrest };
            p[PartChest] = new PartDef { Name = "chest-shell", BreakFraction = PartBreakFraction, BreakMaterial = MatShell };
            p[PartHandL] = new PartDef { Name = "hand-left", TripFraction = PartTripFraction,   BreakFraction = PartBreakFraction, BreakEffect = PartEffect.DamageMul, BreakValue = 0.8f, BreakMaterial = MatClaw };
            p[PartHandR] = new PartDef { Name = "hand-right", TripFraction = PartTripFraction,  BreakFraction = PartBreakFraction, BreakEffect = PartEffect.DamageMul, BreakValue = 0.8f, BreakMaterial = MatClaw };
            p[PartFootL] = new PartDef { Name = "foot-left", TripFraction = PartTripFraction,   BreakFraction = PartBreakFraction, BreakEffect = PartEffect.SpeedMul,  BreakValue = 0.8f, BreakMaterial = MatGreave };
            p[PartFootR] = new PartDef { Name = "foot-right", TripFraction = PartTripFraction,  BreakFraction = PartBreakFraction, BreakEffect = PartEffect.SpeedMul,  BreakValue = 0.8f, BreakMaterial = MatGreave };
            p[PartTail]  = new PartDef { Name = "tail",        BreakFraction = PartBreakFraction, BreakMaterial = MatTailScale,
                                         SeverFraction = PartSeverFraction, SeverLength = PartSeverLength, SeverMaterial = MatTail };
            return p;
        }

        static MatchRuleSet Base(string name, float size)
        {
            return new MatchRuleSet { Name = name, ArenaSize = size, Weapons = DefaultWeapons(), Units = DefaultUnits() };
        }

        // ---------- 规则集的身份：名字 + MatchParams。按名字取规则集只有这一个入口 ----------
        public static readonly string[] Names =
        {
            "public-arena", "shell-arena", "mini-planet", "cylinder-arena", "arena-4v4", "squad-4v4", "dualship-4v4", "solid-yard", "inner-side-test", "inner-puzzle-test", "inner-box-test", "arena-4v4v4v4", "raid-12v4", "zone-4v4", "zone-4v4-200robots", "zone-4v4-400robots", "pve-zone", "pve-zone-400robots", "pve-infiltration-test", "zone-visit", "vehicle-yard", AirFortScene.RuleSet,
        };

        /// <summary>按名字取规则集（各量取默认值）。不认识的名字直接报错。</summary>
        public static MatchRuleSet Create(string name)
        {
            switch (name)
            {
                case "public-arena": return PublicArena();
                case "shell-arena": return SphereArena();
                case "mini-planet": return PlanetArena();
                case "cylinder-arena": return ShellArena();
                case "arena-4v4": return Arena();
                case "squad-4v4": return Squad4v4();
                case "solid-yard": return SolidYard();
                case "inner-side-test": return InnerSideTest();
                case "inner-box-test": return InnerLevel("inner-box-test", "box-test");   // 箱庭的第一张测试关（IW-007）
                case "inner-puzzle-test": return InnerLevel("inner-puzzle-test", "puzzle-test");   // 箱子与能源光束的测试关（ARC-R73、R74）
                case "dualship-4v4": return DualShip4v4();
                case "arena-4v4v4v4": return ArenaFourWay();
                case "raid-12v4": return Raid();
                case "zone-4v4": return ZonePvp();
                case "zone-4v4-200robots": return ZonePvpWorstCase();
                case "zone-4v4-400robots": return ZoneDouble();
                case "pve-zone": return PveZone();
                case "pve-zone-400robots": return PveZoneStress();
                case "pve-infiltration-test": return PveInfiltrationTest();
                case "zone-visit": return ZoneVisit();
                case AirFortScene.RuleSet: return AirFortTest();
                case "vehicle-yard": return VehicleYard();
                default:
                    // 一份登记过的关卡蓝图的规则集（玩家搭的、试玩的）：名字里带着蓝图的名字，所以两端按名字造出来的是同一份。蓝图没登记过会报错
                    if (name.StartsWith(InnerLevelPrefix, StringComparison.Ordinal)) return InnerLevel(name, name.Substring(InnerLevelPrefix.Length));
                    // 试开玩家搭的载具（V1c，ARC-R229、R249）：试验场里多停一辆登记过的载具；名字里带着登记的名字（由内容算出来），两端造出来的是同一份
                    if (name.StartsWith(VehicleYardPrefix, StringComparison.Ordinal)) return VehicleYard(name.Substring(VehicleYardPrefix.Length));
                    throw new ArgumentException("unknown rule set '" + name + "'. Known rule sets: " + string.Join(", ", Names));
            }
        }

        /// <summary>按名字和因局而变的量取规则集。服务器开局与客户端握手用的是这同一个函数。</summary>
        public static MatchRuleSet Create(string name, in MatchParams p)
        {
            var r = Create(name);
            r.Seed = p.Seed; r.Monsters = r.Inner.Enabled ? r.Inner.Guards + r.Inner.Cars : r.Yard.Enabled ? r.Yard.Parks.Length : p.Monsters;   // 内部关卡的敌人数量由关卡蓝图定（守卫），试验场由停着的载具定，不由开局参数定
             r.DynamicJoin = p.DynamicJoin;
            r.LagCompMaxMs = p.LagCompMaxMs; r.RoundSec = p.RoundSec; r.RoundsPerTerrain = p.RoundsPerTerrain;
            r.Landform = p.Landform; r.TerrainSeed = p.TerrainSeed;
            if (r.Yard.Enabled && r.Landform != Landform.Yard) throw new ArgumentException("rule set '" + name + "' is the vehicle yard; its ground is the yard landform, not " + r.Landform);
            if (p.CivLevel < 0 || p.CivLevel >= r.Pve.Civ.Length) throw new ArgumentException("civilisation level " + p.CivLevel + " is not one of 0 to " + (r.Pve.Civ.Length - 1));
            if (p.CivLevel > 0 && !r.Pve.Enabled) throw new ArgumentException("rule set '" + name + "' has no PvE match, so it takes no civilisation level");
            r.Pve.CivLevel = p.CivLevel;
            int seats = r.Factions[r.Pve.Defenders].Players;
            if (p.CivLevel > 0 ? (p.Party < 1 || p.Party > seats) : p.Party != 0)
                throw new ArgumentException(p.CivLevel > 0 ? "a PvE match needs a party of 1 to " + seats + " players, got " + p.Party : "party size " + p.Party + " was given but no PvE match is opened (civilisation level 0)");
            r.Pve.Party = p.Party;
            if (r.Pve.Active) for (int f = 0; f < r.Factions.Length; f++) r.Factions[f].HasPods = true; // 开了对局才有车间与运兵舱
            r.Tuning = p.Tuning ?? new string[0];
            for (int k = 0; k < r.Tuning.Length; k++) ApplyTuning(r, r.Tuning[k]);
            if (r.LandformTerrain) r.ApplyLandform();
            if (r.Pve.Enabled) r.ApplyFortHealth();
            return r;
        }

        /// <summary>
        /// 每栋外墙的耐久（ARC-R44）：堡垒的总耐久（Pve.FortHealth）除以建筑的总数，平均分。建筑数取自围墙的蓝图定型的结果。
        /// 调参（Pve.FortHealth、Pve.Fort.*）套用之后调一次；服务器与客户端走同一个 Create，所以算出来的是同一个数。
        /// </summary>
        /// <summary>单位表里的第 unit 种；编号越界时夹到表的两头（客户端画快照里的东西时用：协议里的编号不该越界，越界也不该崩）。</summary>
        public UnitDef UnitDefAt(int unit) { return Units[Math.Max(0, Math.Min(Units.Length - 1, unit))]; }
        /// <summary>一个单位的身体有多高：自己定了就用自己的（载具），没定的按人的身高。</summary>
        public float HeightOf(UnitDef u) { return u.Height > 0f ? u.Height : BodyHeight; }

        void ApplyFortHealth() { if (Simulation.FortBuildingCount(this) == 0) return; Units[UnitFortBuilding].MaxShield = BuildingHealth.PerBuilding(Pve.FortHealth, Simulation.FortBuildingCount(this)); }

        /// <summary>这一局套用的数值覆盖（MatchParams.Tuning），按套用的次序。</summary>
        public string[] Tuning = new string[0];

        /// <summary>
        /// 套一条数值覆盖，写法是“路径=数值”。路径用点分开，从规则集出发逐级走公开字段：Pve.MatchSec=300、Pve.Fort.HalfSize=30、MaxWalkSlope=1.2。
        /// 走到数组时下一段选元素：有 Name 的（单位、武器）用名字，Units.native-chief.Speed=6、Weapons.rifle.Damage=20；
        /// 按地貌排的表用地貌的名字，Pve.Lands.Canyon.FlyerShare=0.5；别的用序号，Pve.Civ.3.Squads=false。
        /// 数值按字段的类型读（整数、小数、true/false、枚举的名字）。路径或数值不对时报错并说明哪一段不对，不会悄悄忽略。
        /// </summary>
        /// <summary>把调参文件的内容拆成覆盖条目：每行一条“路径=数值”，空行与 # 开头的行跳过，行内 # 之后是注释。只做拆分，对不对由 ApplyTuning 在开局时检查。</summary>
        public static string[] ParseTuning(string text)
        {
            var list = new List<string>();
            foreach (string raw in text.Split('\n'))
            {
                int hash = raw.IndexOf('#');
                string line = (hash >= 0 ? raw.Substring(0, hash) : raw).Trim();
                if (line.Length > 0) list.Add(line.Replace(" ", ""));
            }
            return list.ToArray();
        }

        public static void ApplyTuning(MatchRuleSet rules, string item)
        {
            int eq = item.IndexOf('=');
            if (eq <= 0) throw new ArgumentException("tuning '" + item + "' is not of the form path=value");
            string[] parts = item.Substring(0, eq).Trim().Split('.');
            string text = item.Substring(eq + 1).Trim();
            object o = rules;
            for (int k = 0; k < parts.Length; k++)
            {
                string part = parts[k];
                bool last = k == parts.Length - 1;
                var list = o as Array;
                if (list != null)
                {
                    int at = -1, n;
                    var nameField = list.GetType().GetElementType().GetField("Name");
                    Landform lf;
                    if (nameField != null) { for (int e = 0; e < list.Length; e++) if (list.GetValue(e) != null && (string)nameField.GetValue(list.GetValue(e)) == part) at = e; }
                    else if (int.TryParse(part, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out n)) at = n;
                    else if (Enum.TryParse(part, true, out lf)) at = (int)lf;
                    if (at < 0 || at >= list.Length || list.GetValue(at) == null) throw new ArgumentException("tuning '" + item + "': no element '" + part + "' in that table");
                    if (last) throw new ArgumentException("tuning '" + item + "' stops at a table element; name a field of it");
                    o = list.GetValue(at);
                    continue;
                }
                var field = o.GetType().GetField(part);
                if (field == null || field.IsStatic || field.IsLiteral)
                {
                    var names = new List<string>();
                    foreach (var f in o.GetType().GetFields()) if (!f.IsStatic) names.Add(f.Name);
                    throw new ArgumentException("tuning '" + item + "': " + o.GetType().Name + " has no field '" + part + "'. Its fields: " + string.Join(", ", names));
                }
                if (!last)
                {
                    o = field.GetValue(o);
                    if (o == null || o.GetType().IsValueType || o is string) throw new ArgumentException("tuning '" + item + "': '" + part + "' is a value, not something with fields");
                    continue;
                }
                var t = field.FieldType;
                object value;
                try
                {
                    value = t.IsEnum ? Enum.Parse(t, text, true) : t == typeof(bool) ? (object)bool.Parse(text) : Convert.ChangeType(text, t, System.Globalization.CultureInfo.InvariantCulture);
                }
                catch (Exception ex) when (ex is FormatException || ex is InvalidCastException || ex is OverflowException || ex is ArgumentException)
                {
                    throw new ArgumentException("tuning '" + item + "': '" + text + "' is not a valid " + t.Name + " for " + part);
                }
                if (!(t.IsPrimitive || t.IsEnum || t == typeof(string))) throw new ArgumentException("tuning '" + item + "': '" + part + "' is a " + t.Name + ", only numbers, true/false, named choices and text can be set");
                field.SetValue(o, value);
            }
        }

        /// <summary>这份规则集里因局而变的量的当前值。</summary>
        public MatchParams Params
        {
            get { return new MatchParams { Seed = Seed, Monsters = Monsters, DynamicJoin = DynamicJoin, LagCompMaxMs = LagCompMaxMs, RoundSec = RoundSec, RoundsPerTerrain = RoundsPerTerrain, Landform = Landform, TerrainSeed = TerrainSeed, CivLevel = Pve.CivLevel, Party = Pve.Party, Tuning = Tuning }; }
        }

        /// <summary>
        /// 两份规则集第一处不同的地方（字段路径与两边的值）；完全相同返回 null。逐个公开字段比较，包括武器表、单位表、区域。
        /// 宿主开局时用它确认“按名字和 MatchParams 能原样造出这份规则集”，测试用它确认客户端收到的与服务器的相同。
        /// </summary>
        public static string FirstDifference(MatchRuleSet a, MatchRuleSet b) { return Differ(a, b, "rules"); }

        static string Differ(object a, object b, string path)
        {
            if (a == null || b == null) return a == b ? null : path + ": " + (a == null ? "null" : "set") + " vs " + (b == null ? "null" : "set");
            var t = a.GetType();
            if (t != b.GetType()) return path + ": " + t.Name + " vs " + b.GetType().Name;
            if (t.IsPrimitive || t.IsEnum || t == typeof(string)) return a.Equals(b) ? null : path + ": " + a + " vs " + b;
            var la = a as System.Collections.IEnumerable;
            if (la != null)
            {
                // 数组（含二维）与列表：逐项比较，长度不同也算不同
                var ea = la.GetEnumerator(); var eb = ((System.Collections.IEnumerable)b).GetEnumerator();
                for (int i = 0; ; i++)
                {
                    bool ma = ea.MoveNext(), mb = eb.MoveNext();
                    if (ma != mb) return path + ": different lengths";
                    if (!ma) return null;
                    string d = Differ(ea.Current, eb.Current, path + "[" + i + "]");
                    if (d != null) return d;
                }
            }
            foreach (var f in t.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
            {
                string d = Differ(f.GetValue(a), f.GetValue(b), path + "." + f.Name);
                if (d != null) return d;
            }
            return null;
        }

        /// <summary>
        /// 由地貌决定的量：各阵营的出生点（这张地图的出生点）与飞行高度上限（遗迹限高同八角笼，WLD-23；其余地貌用 Land.FlightCeiling）。
        /// 地貌与种子定下来之后调一次（PveZone 的默认值、Create 带 MatchParams 时）。
        /// </summary>
        void ApplyLandform()
        {
            if (Squad.Active) { PickSquadLandform(); Ceiling = Landform == Landform.Ruins ? OctagonCeiling : Land.FlightCeiling; return; }
            Vec2 spawn = Terrain.LandformSpawn(Landform, ArenaSize, TerrainSeed, Land);
            // 产区里立着玩家落下的那一座（ARC-R316，可以在产区的任何地方）：出生在它的中心，与内置那一座摆在出生点时一样
            if (Forts.IsZone(Pve.Fort.Layout)) spawn = ZoneFort.SpawnPoint(Bake.Run(Forts.Blueprint(Pve.Fort.Layout), new Vec3(0f, 0f, 0f)), ZoneFort.SpawnClear);
            for (int f = 0; f < Factions.Length; f++) Factions[f].Spawn = spawn;
            Ceiling = Landform == Landform.Ruins ? OctagonCeiling : Land.FlightCeiling;
        }

        /// <summary>
        /// 战术小队、双船这一局用哪种地貌（SQD-13）：地形的种子就是对局的种子；从 Squad.Landforms 里按种子挑一种，摆不下船和出生点就顺着表换下一种。
        /// 服务器开局与客户端握手走的是同一个函数（MatchRuleSet.Create），所以两边挑到的是同一种。出生点不动：两方左右各一个，写在规则集里。
        /// </summary>
        void PickSquadLandform()
        {
            TerrainSeed = Seed;
            string[] names = Squad.Landforms.Split(',');
            var kinds = new Landform[names.Length];
            for (int k = 0; k < names.Length; k++)
            {
                Landform lf;
                if (!Enum.TryParse(names[k].Trim(), true, out lf) || !Enum.IsDefined(typeof(Landform), lf)) throw new ArgumentException("Squad.Landforms names '" + names[k] + "'; known: flat, plain, desert, canyon, archipelago, ruins");
                kinds[k] = lf;
            }
            int start = (int)((uint)Seed % (uint)kinds.Length);
            string why = "";
            for (int k = 0; k < kinds.Length; k++)
            {
                Landform = kinds[(start + k) % kinds.Length];
                try { new Terrain(ArenaSize).LoadZone(this); return; }
                catch (InvalidOperationException e) { why += " " + Landform + ": " + e.Message + ";"; }
            }
            throw new ArgumentException("none of the landforms in Squad.Landforms (" + Squad.Landforms + ") can hold the ships and spawn points for seed " + Seed + ":" + why);
        }

        /// <summary>
        /// 主动 PvE 的产区（PVE-02、PVE-05）：768 米，一个玩家阵营最多 4 人、随时加入；怪物是野怪阵营，开局数量由 MatchParams.Monsters 给（默认 0，刷怪在下一步）。
        /// 地形由地貌与种子生成。手感数值全部沿用默认值，也就是八角笼的数值（PVE-32）。
        /// </summary>
        public static MatchRuleSet PveZone()
        {
            var r = Base("pve-zone", 768f);
            r.LandformTerrain = true;
            r.Landform = Landform.Plain; r.TerrainSeed = 1;
            r.WallDensity = 0f;
            r.DynamicJoin = true;
            r.Monsters = 0;
            r.NavCellSize = 2f;
            r.EdgeBuffer = 6f;                  // 占位（PVE-53）
            r.Factions = new[] { new FactionSetup { Players = 4 } };
            // 主动 PvE 对局（PVE-01 起）：文明等级（MatchParams.CivLevel）大于 0 时开。机器人由车间持续生产、每满一舱自动投放（GDD-06-R036、R055）
            r.Pve.Enabled = true;
            var isles = r.Pve.Lands[(int)Landform.Archipelago];   // 群岛只在退潮连通的那一段出地面怪物（WLD-96）：时间窗取自潮汐的数值
            isles.GroundFromSec = r.Land.TideLowSec; isles.GroundUntilSec = r.Land.TideLowSec + r.Land.TideHoldSec;
            r.Pods.TotalUnits = 20;             // PVE-76（用户 2026-12-09 试玩后转正）：20 台。规则库 GDD-06-R001.2 写的是最多 50 台，本来就待产区尺寸测试后复核（CF-09）；这里是占位，规则库未改
            r.Pods.ProduceEverySec = 8f;        // PVE-76：每 8 秒生产一台（原型 P1k 是 2 秒）
            r.Growth.Enabled = true;            // 局内成长：肉鸽、副武器、素材（PVE-73 起）
            r.Pods.StartCharges = 0; r.Pods.MaxCharges = 0; // PvE 没有“次数”：生产满一舱就发
            r.Pods.PodUnitDefs = new[] { UnitRobotMelee, UnitRobotRanged };
            r.ApplyLandform();
            r.ApplyFortHealth();
            return r;
        }
    }
}
