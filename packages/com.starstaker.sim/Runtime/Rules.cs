// 对局规则集（TDD-05 A2）：一场对局的规则由数据描述，不按模式写分支。
// 标注“占位”的数值都是 TEST_PENDING 的占位参数，不得写回规则库（P0-PLAN 第三节）。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public enum EntityKind : byte { Player = 0, Robot = 1, Monster = 2 }
    public enum DamageClass : byte { Melee = 0, Ranged = 1, Fixed = 2 }

    /// <summary>攻击来源上的标记（TDD-05 A4）。只由数据授予。</summary>
    [Flags]
    public enum DamageFlags : byte { None = 0, BypassSingleHitCap = 1 }

    public sealed class WeaponDef
    {
        public string Name;
        public DamageClass Class;
        public float Damage;          // 占位（轻击）
        public float HeavyDamage;     // 占位（重击）；0 表示没有重击
        public float HeavyCooldownSec; // 占位
        // ---- 近战与远程的制衡（用户裁决 2026-12-07 第二版，数值均为占位） ----
        // 远程：一边攻击一边被减速，停止攻击后恢复全速；持续扫射需要换弹。
        // 近战：轻击带突进，一边挥剑一边往前冲；闪避距离更长。
        public float FireStallSec;    // 出手后移动受限的时长（轻击）
        public float HeavyStallSec;   // 出手后移动受限的时长（重击）
        public float FireMoveFactor;  // 受限期间的移速倍率：0 为原地停顿，0.5 为减半
        public int MagSize;           // 弹匣容量；打空后换弹。0 为不需要换弹
        public float ReloadSec;       // 换弹用时：这段时间不能出手（可以全速移动）
        public float LungeMax;        // 近战轻击朝瞄准方向突进的距离；0 为不突进
        public float LungeSec = 0.15f;        // 突进用时
        public float LungeCooldownSec;        // 两次突进之间的间隔；0 为每次轻击都突进
        public float DodgeDistanceMul = 1f;   // 闪避距离倍率
        public int HeatMax;           // 轻击积热上限；电磁步枪为 5（GDD-02-R005.1）；0 表示无积热
        public float OverheatMultiplier = 1f; // 过热重击倍率；电磁步枪为 2（GDD-02-R005.1）
        public float Range;           // 占位
        public float CooldownSec;     // 占位
        public float ProjectileSpeed; // 0 表示近战即时命中；占位
        public DamageFlags Flags;
    }

    public sealed class UnitDef
    {
        public string Name;
        public float MaxShield;    // 占位
        public float RegenPerSec;  // 占位
        public float Speed;        // 占位
        public float Radius;       // 占位
        public float SightRange;   // 占位
        public float AggroRange;   // 占位
        public int Weapon;
    }

    /// <summary>运兵舱规则（TDD-05 A13）。默认值来自 GDD-06-R027、R028。</summary>
    public sealed class PodRules
    {
        public int TotalUnits = 100;           // GDD-06-R027
        public int PodSize = 10;               // GDD-06-R027
        public int StartCharges = 2;           // GDD-06-R028
        public int MaxCharges = 5;             // GDD-06-R028
        public float ChargeIntervalSec = 60f;  // GDD-06-R028
        public float DropDelaySec = 3f;        // 用户裁决 2026-12-05
        public float MaxDistFromFriendly = 15f; // 占位：“己方单位附近”的距离
        public int[] PodUnitDefs;              // 每个运兵舱的兵种（GDD-06-R029）；长度不足时循环使用
    }

    [Flags]
    public enum ZoneFlags : byte { None = 0, NoPodDrop = 1, SafeZone = 2 }

    /// <summary>带规则的区域（TDD-05 A11）。P0b 只用到“禁止投放”（堡垒内部，GDD-06-R031）。</summary>
    public struct ZoneVolume
    {
        public Vec2 Min, Max;
        public ZoneFlags Flags;
        public int Owner; // 安全区所属阵营；敌方玩家不能进入（ARE-26）
        public bool Contains(Vec2 p) { return p.X >= Min.X && p.X <= Max.X && p.Z >= Min.Z && p.Z <= Max.Z; }
    }

    public sealed class FactionSetup
    {
        public int Players;         // 玩家席位数
        public bool HasPods;
        public Vec2 Spawn;
    }

    public sealed class MatchRuleSet
    {
        public string Name = "unnamed";
        public int Seed = 1;
        public int TickHz = 30;                    // P0-PLAN：30Hz 权威 tick
        public float ArenaSize = 200f;             // 占位
        public float WallDensity = 0.004f;         // 占位：每格生成墙段的概率
        public FactionSetup[] Factions = new FactionSetup[0];
        /// <summary>阵营关系表（TDD-05 A1）。为空时默认“不同阵营即敌对”。野怪阵营编号 = Factions.Length。</summary>
        public bool[,] Hostile;
        public int Monsters;
        public int MonsterUnit = 2;
        public int PlayerUnit = 0;
        public bool PlayersRespawn = true;
        public float RespawnSec = 5f;              // 占位
        /// <summary>仅用于压测：被摧毁的机器人和怪物在若干秒后重新上场，使场上数量长期维持在峰值。0 为关闭。不是游戏规则。</summary>
        public float StressReviveSec = 0f;
        public float MeleeCapFraction = 0.45f;     // GDD-01-R009.1
        public float RangedCapFraction = 0.375f;   // GDD-01-R009.2
        public float DodgeCooldownSec = 6f;        // GDD-01-R005.1
        public float DodgeInvulnSec = 0.3f;        // GDD-01-R005.2
        public float DodgeSpeed = 14f;             // 占位
        public PodRules Pods = new PodRules();
        public List<ZoneVolume> Zones = new List<ZoneVolume>();
        public int VisibilityEveryTicks = 3;       // 占位：视野 10Hz 更新
        public int SnapshotEveryTicks = 1;         // 占位：每 tick 发快照
        public string WinEvaluator = "none";       // TDD-05 A3
        // ---- 八角笼（V0.25.4–V0.25.6） ----
        public bool Octagon;                       // 场地为八边形
        public bool DynamicJoin;                   // 席位初始为空，玩家随时加入和退出（ARE-02）
        public float SafeInvulnSec = 0f;           // 入场或复活后在安全区内的无敌时限（ARE-18）；0 为无
        public float RoundSec = 0f;                // 回合长度（ARE-06）；0 为不分回合
        public int RoundsPerTerrain = 0;           // 每多少个回合轮换地形（MAP-04）；0 为不轮换
        public string[] TerrainTemplates;          // 地形模板（MAP-02）；为空时用随机墙段
        public bool RemoveOnConsecutiveGolden;     // 连续两回合金边者被移出（ARE-21、ARE-29）
        /// <summary>延迟补偿上限（毫秒）：判定玩家的出手时，把目标回退到出手者当时看到的位置，最多回退这么久。0 为关闭。占位，待 P0c 测试后由用户决定。</summary>
        public float LagCompMaxMs = 0f;
        /// <summary>
        /// 弹性命中（NET-02，用户裁决 2026-12-07）：出手那一刻按出手者看到的画面判定是否瞄中；瞄中则弹道锁定目标并追到它身上，
        /// 目标之后跑开也算命中。闪避优先于命中；弹道到达前被掩体挡住则不算。回退量受 LagCompMaxMs 限制。
        /// </summary>
        public bool ElasticHit;
        public float ElasticPad = 0.6f;            // 占位：瞄准判定在目标半径之外放宽的距离（米）
        public float ElasticAngle = 0.06f;         // 占位：再按距离放宽，每米多放宽这么多米（约 3.4 度）。远处的目标更难点准

        /// <summary>瞄准线离目标多近算瞄中。服务器与客户端共用。</summary>
        public float ElasticTolerance(float targetRadius, float distance) { return targetRadius + ElasticPad + distance * ElasticAngle; }
        /// <summary>玩家之间是否互相挤占。关闭后自己的角色不会因为别人挤过来而被服务器纠正（NET-01）。</summary>
        public bool PlayerBodiesCollide = true;
        public int KillTarget = 0;
        public WeaponDef[] Weapons;
        public UnitDef[] Units;

        public int WildFaction { get { return Factions.Length; } }
        public int FactionCount { get { return Factions.Length + 1; } }

        public bool IsHostile(int a, int b)
        {
            if (Hostile != null) return Hostile[a, b];
            return a != b;
        }

        // ---------- 占位数值表 ----------
        public static WeaponDef[] DefaultWeapons()
        {
            return new[]
            {
                new WeaponDef { Name = "sword",  Class = DamageClass.Melee,  Damage = 40f, HeavyDamage = 90f, HeavyCooldownSec = 1.1f, Range = 2.4f, CooldownSec = 0.45f, ProjectileSpeed = 0f,
                                // 连续挥砍时每 0.45 秒前冲 2.5 米、期间不能另外走动：约 5.6 米/秒，快过开火中的枪手，慢过转身就跑的枪手
                                FireStallSec = 0.30f, HeavyStallSec = 0.25f, FireMoveFactor = 0f, LungeMax = 2.5f, LungeCooldownSec = 0f, DodgeDistanceMul = 1.6f },
                new WeaponDef { Name = "rifle",  Class = DamageClass.Ranged, Damage = 14f, HeavyDamage = 45f, HeavyCooldownSec = 0.9f, HeatMax = 5, OverheatMultiplier = 2f, Range = 28f, CooldownSec = 0.25f, ProjectileSpeed = 60f,
                                // 可以持续扫射；开火期间移速减半；15 发打空或重击之后换弹
                                FireStallSec = 0.35f, HeavyStallSec = 0.35f, FireMoveFactor = 0.5f, MagSize = 15, ReloadSec = 1.5f },
                new WeaponDef { Name = "claw",   Class = DamageClass.Melee,  Damage = 25f, Range = 2.0f, CooldownSec = 0.9f, ProjectileSpeed = 0f },
                new WeaponDef { Name = "bolter", Class = DamageClass.Ranged, Damage = 12f, Range = 22f,  CooldownSec = 0.5f, ProjectileSpeed = 45f },
            };
        }

        public static UnitDef[] DefaultUnits()
        {
            return new[]
            {
                new UnitDef { Name = "player-rifle", MaxShield = 300f, RegenPerSec = 6f, Speed = 6f,   Radius = 0.45f, SightRange = 40f, AggroRange = 40f, Weapon = 1 },
                new UnitDef { Name = "player-sword", MaxShield = 300f, RegenPerSec = 6f, Speed = 6f, Radius = 0.45f, SightRange = 40f, AggroRange = 40f, Weapon = 0 },
                new UnitDef { Name = "monster",      MaxShield = 160f, RegenPerSec = 2f, Speed = 4.5f, Radius = 0.6f,  SightRange = 25f, AggroRange = 20f, Weapon = 2 },
                new UnitDef { Name = "robot-melee",  MaxShield = 220f, RegenPerSec = 3f, Speed = 5f,   Radius = 0.55f, SightRange = 30f, AggroRange = 25f, Weapon = 2 },
                new UnitDef { Name = "robot-ranged", MaxShield = 180f, RegenPerSec = 3f, Speed = 4.8f, Radius = 0.55f, SightRange = 30f, AggroRange = 28f, Weapon = 3 },
            };
        }

        static MatchRuleSet Base(string name, float size)
        {
            return new MatchRuleSet { Name = name, ArenaSize = size, Weapons = DefaultWeapons(), Units = DefaultUnits() };
        }

        /// <summary>产区 PvP：4v4，每方 100 台机器人，按 GDD-06-R027/R028 的正常节奏投放。</summary>
        public static MatchRuleSet ZonePvp(int monsters = 30)
        {
            var r = Base("zone-4v4", 200f);
            r.Factions = new[]
            {
                new FactionSetup { Players = 4, HasPods = true, Spawn = new Vec2(30, 100) },
                new FactionSetup { Players = 4, HasPods = true, Spawn = new Vec2(170, 100) },
            };
            r.Monsters = monsters;
            r.Pods.PodUnitDefs = new[] { 3, 4 };
            return r;
        }

        /// <summary>P0-PLAN 的 P0b 目标场景：4v4＋200 机器人＋怪物。开场即可全部投放，用来测最坏情况。</summary>
        public static MatchRuleSet ZonePvpWorstCase(int monsters = 30)
        {
            var r = ZonePvp(monsters);
            r.Name = "zone-4v4-200robots";
            r.Pods.StartCharges = 10;
            r.Pods.MaxCharges = 10;
            r.Pods.DropDelaySec = 0.5f;
            r.PlayersRespawn = true;
            r.StressReviveSec = 3f;
            return r;
        }

        /// <summary>P0b 用的八角笼开销场景：8 名玩家常驻，随机墙段，不分回合。</summary>
        public static MatchRuleSet Arena()
        {
            var r = Base("arena-4v4", 60f);
            r.WallDensity = 0.002f;
            r.Factions = new[]
            {
                new FactionSetup { Players = 4, Spawn = new Vec2(12, 30) },
                new FactionSetup { Players = 4, Spawn = new Vec2(48, 30) },
            };
            return r;
        }

        /// <summary>
        /// 公共八角笼的完整规则集（V0.25.4–V0.25.6，PRO-01）：红蓝各 4 席、随时进出、10 秒复活、
        /// 安全区 30 秒无敌、180 秒回合、金边、每 10 回合轮换地形。场地尺寸为占位（TEST_PENDING）。
        /// </summary>
        public static MatchRuleSet PublicArena()
        {
            var r = Base("public-arena", 48f);
            r.Octagon = true;
            r.DynamicJoin = true;
            r.WallDensity = 0f;
            r.RespawnSec = 10f;          // ARE-04
            r.SafeInvulnSec = 30f;       // ARE-18
            r.RoundSec = 180f;           // ARE-06
            r.RoundsPerTerrain = 10;     // MAP-04
            r.RemoveOnConsecutiveGolden = true; // ARE-21
            r.ElasticHit = true;         // NET-02
            r.LagCompMaxMs = 350f;       // 占位：弹性命中的回退上限
            r.PlayerBodiesCollide = false; // NET-01
            // 平面模拟只能表达不含高低差的模板；中央高台、沟壑、阶梯平台待有高度后补（MAP-02）
            r.TerrainTemplates = new[] { "staggered", "pillars", "ring" };
            r.Factions = new[]
            {
                new FactionSetup { Players = 4, Spawn = new Vec2(5f, 24f) },   // 红方入口
                new FactionSetup { Players = 4, Spawn = new Vec2(43f, 24f) },  // 蓝方入口
            };
            r.Zones.Add(new ZoneVolume { Min = new Vec2(0f, 19f), Max = new Vec2(8f, 29f), Flags = ZoneFlags.SafeZone, Owner = 0 });
            r.Zones.Add(new ZoneVolume { Min = new Vec2(40f, 19f), Max = new Vec2(48f, 29f), Flags = ZoneFlags.SafeZone, Owner = 1 });
            return r;
        }

        /// <summary>游轮决赛（CRU-03）：4v4v4v4，用来验证多阵营。</summary>
        public static MatchRuleSet ArenaFourWay()
        {
            var r = Base("arena-4v4v4v4", 80f);
            r.WallDensity = 0.002f;
            r.Factions = new[]
            {
                new FactionSetup { Players = 4, Spawn = new Vec2(12, 40) },
                new FactionSetup { Players = 4, Spawn = new Vec2(68, 40) },
                new FactionSetup { Players = 4, Spawn = new Vec2(40, 12) },
                new FactionSetup { Players = 4, Spawn = new Vec2(40, 68) },
            };
            return r;
        }

        /// <summary>团队副本（EXP-30）：三队玩家同阵营，对一队 AI。</summary>
        public static MatchRuleSet Raid()
        {
            var r = Base("raid-12v4", 80f);
            r.WallDensity = 0.002f;
            r.Factions = new[]
            {
                new FactionSetup { Players = 12, Spawn = new Vec2(14, 40) },
                new FactionSetup { Players = 4, Spawn = new Vec2(66, 40) },
            };
            return r;
        }

        /// <summary>超出目标的加压场景：把机器人数量翻倍，看余量。</summary>
        public static MatchRuleSet ZoneDouble()
        {
            var r = ZonePvpWorstCase(60);
            r.Name = "zone-4v4-400robots";
            r.Pods.TotalUnits = 200;
            r.Pods.StartCharges = 20;
            r.Pods.MaxCharges = 20;
            return r;
        }
    }
}
