// 模拟对外的接口形状：指令（TDD-05 A6）、事件流（A8）、伤害管线阶段（A4）、胜负判定器（A3）。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    /// <summary>机器人五种 RTS 指令（GDD-06-R012.1）。</summary>
    public enum RobotOrderKind : byte { Move = 0, Attack = 1, Follow = 2, Patrol = 3, Repair = 4 }

    /// <summary>
    /// 一个 tick 的玩家输入。字段就是线上传输的量化值：客户端预测和服务器用完全相同的数，结果逐位一致。
    /// </summary>
    public interface IPlayTap { void Joined(int tick, int entity, int unit); void Input(int tick, int entity, InputCmd input); }

    public struct InputCmd
    {
        public sbyte MoveX, MoveZ; // -127..127
        public ushort Aim;         // 0..65535 对应 0..2π
        public byte Buttons;
        public byte Lunge;         // 近战出手时希望突进的距离，单位 0.05 米；由客户端按画面上的目标算出，服务器限制在武器上限内
        public sbyte MoveY;        // 纵向：正为升空，负为下降或俯冲。MOBA 视角来自升降键，第一、第三人称来自朝视线方向移动的纵向分量（ARN-20）
        public sbyte Pitch;        // 瞄准的俯仰角，±127 对应 ±90 度；PitchAuto 表示由服务器朝瞄中的目标自动取（MOBA 视角）
        public sbyte LungePitch;   // 空中突进的俯仰角，±127 对应 ±90 度：空中突进直接允许纵向移动（ARN-28）；在地面上无效
        public const byte Light = 1, Heavy = 2, Dodge = 4, Jump = 8, LungeTarget = 16, Secondary = 32, Flask = 64, Transform = 128; // LungeTarget：客户端出手时画面上有突进目标；Secondary：使用副武器（朝瞄准方向）；Flask：喝一口血瓶；Transform：开着车时按下，全车的运动机构开、关一次（变形，ARC-R270）
        public const sbyte PitchAuto = -128;
        public bool AutoPitch { get { return Pitch == PitchAuto; } }
        public float PitchRad { get { return Pitch == PitchAuto ? 0f : Pitch * (1.57079637f / 127f); } }
        public float Vert { get { return MoveY <= -127 ? -1f : MoveY / 127f; } }
        public float LungePitchRad { get { return LungePitch * (1.57079637f / 127f); } }
        public InputCmd WithLungePitch(float rad)
        {
            var c = this;
            c.LungePitch = (sbyte)Math.Round(Math.Max(-1f, Math.Min(1f, rad / 1.57079637f)) * 127f);
            return c;
        }
        /// <summary>同一条输入去掉所有操作（不移动、不升降、不按键），只留朝向与俯仰：对局结束之后服务器与客户端的预测都这样执行输入。</summary>
        public InputCmd Idle() { var c = this; c.MoveX = 0; c.MoveZ = 0; c.MoveY = 0; c.Buttons = 0; c.Lunge = 0; return c; }
        public InputCmd WithVertical(float moveY, float pitchRad, bool autoPitch)
        {
            var c = this;
            c.MoveY = (sbyte)Math.Round(Math.Max(-1f, Math.Min(1f, moveY)) * 127f);
            c.Pitch = autoPitch ? PitchAuto : (sbyte)Math.Round(Math.Max(-1f, Math.Min(1f, pitchRad / 1.57079637f)) * 127f);
            return c;
        }
        public const float LungeUnit = 0.05f;
        const float AimScale = 6.28318548f / 65536f;

        public static InputCmd From(Vec2 move, float aimRad, byte buttons) { return From(move, aimRad, buttons, 0f); }

        public static InputCmd From(Vec2 move, float aimRad, byte buttons, float lungeMeters)
        {
            float l = move.Len;
            if (l > 1f) move = move * (1f / l);
            float a = aimRad % 6.28318548f;
            if (a < 0) a += 6.28318548f;
            return new InputCmd
            {
                MoveX = (sbyte)Math.Round(move.X * 127f), MoveZ = (sbyte)Math.Round(move.Z * 127f),
                Aim = (ushort)((int)(a / AimScale) & 0xFFFF), Buttons = buttons,
                Lunge = (byte)Math.Max(0, Math.Min(255, (int)(lungeMeters / LungeUnit))), Pitch = PitchAuto,
            };
        }
        public Vec2 Move
        {
            get
            {
                var v = new Vec2(MoveX / 127f, MoveZ / 127f);
                float l = v.Len;
                return l > 1f ? v * (1f / l) : v;
            }
        }
        public float AimRad { get { return Aim * AimScale; } }
    }

    /// <summary>玩家与 AI 共用的唯一写入口。AI 不得绕过它改写战斗状态。</summary>
    public interface ICommandSink
    {
        /// <summary>seq 为客户端输入序号，clientTimeMs 原样带回，用于测量延迟；viewTick 是客户端当时画面显示的服务器 tick（用于延迟补偿），不需要时传负数。</summary>
        void SubmitInput(int entity, InputCmd input, uint seq, uint clientTimeMs, float viewTick);
        /// <summary>robot = -1 表示该阵营全部机器人。冲突时以服务器最后收到的有效指令为准（GDD-06-R012.2）。</summary>
        void SubmitRobotOrder(int faction, int robot, RobotOrderKind kind, Vec2 pos, Vec2 pos2, int target);
        void SubmitDeployPod(int faction, Vec2 pos, Vec2 rally);
        /// <summary>用掉带着的一个肉鸽元素，给主武器或副武器的那个维度升一级（GDD-04-R010.2）。没带着、已满级时什么也不发生。</summary>
        void SubmitUseElement(int entity, int dim, bool onSecondary);
        /// <summary>把带着的一个肉鸽元素扔在脚下，给别人捡（GDD-04-R010.3、PVE-88）。没带着时什么也不发生。</summary>
        void SubmitDropElement(int entity, int dim);
        /// <summary>把背包里的一件装备扔在脚下：item 是装备清单里的序号。</summary>
        void SubmitDropGear(int entity, int item);
        /// <summary>把背包里的一种素材整堆扔在脚下：material 是素材序号。</summary>
        void SubmitDropMaterial(int entity, int material);
        /// <summary>交互键（ARC-R375）：在指挥室里，站在储物箱旁是存素材，站在传送门上是传送。</summary>
        void SubmitInteract(int entity);
        /// <summary>游历时站在空中堡垒的光柱图案里选一样（ARC-R425）：choice 是 Simulation.ColumnEnter（进堡垒内部）或 ColumnInfiltrate（渗透）。</summary>
        void SubmitColumnChoice(int entity, int choice);
        /// <summary>选出生点（战术小队、双船，SQD-11）：point 是己方出生点的序号，下一次出生时生效。</summary>
        void SubmitSpawnChoice(int entity, int point);
    }

    /// <summary>东西捡不起来、扔不下去的原因（MatchEventType.LootRefused 的 C）。</summary>
    public enum LootRefusal { PackFull = 0, GroundFull = 1 }

    public enum MatchEventType : byte
    {
        Kill = 0, Respawn = 1, PodCalled = 2, PodLanded = 3, PodRefused = 4, MatchEnd = 5, Hit = 6, RoundStart = 7, TerrainChanged = 8, Removed = 9, Joined = 10, Left = 11, Explode = 12, Stagger = 13, Finisher = 14,
        // ---- PvE 对局（V0.26.9）----
        PartBroken = 15,     // 部位被破坏：A=造成者 B=单位 C=部位序号 D=掉落的材料（255 为不掉） X、Z=部位的位置
        PartSevered = 16,    // 部位断裂：同上
        MaterialDrop = 17,   // 掉落材料（内容是占位，PVE-25）：A=得到的人 B=来自哪个单位 C=材料序号 D=部位序号
        PvePhase = 18,       // 对局进入新的一段：A=PvePhase B=数量（精英来了几只） C=单位（首领、精英的实体，没有为 0）
        FortBuildingDestroyed = 19,// 堡垒的一个象限被毁：A=造成者 B=象限编号
        AnimalAppeared = 20, // 能源动物出现：A=它的实体 B=等级（0 低 1 高）
        AnimalCaptured = 21, // 被捕获：A=玩家 B=它的实体 C=等级
        AnimalLeft = 22,     // 没人抓到，离开了：A=它的实体
        ZoneEvent = 23,      // 地貌的招牌事件：A=ZoneEvent B=阶段（ZoneStage） X、Z=位置 V=范围（米）
        Displaced = 24,      // 被飓风吹走、被洪水冲走：A=实体 B=ZoneEvent X、Z=目的地
        BeaconPlaced = 25,   // 信标换了位置：A=阵营 X、Z=位置
        // ---- 局内成长（V0.27.1）----
        ElementDropped = 26, // 地上掉了一个肉鸽元素：A=维度 X、Z=位置
        ElementTaken = 27,   // 被捡走：A=玩家 B=维度
        RogueLevel = 28,     // 用元素升了一级：A=玩家 B=维度 C=升到几级 D=1 为副武器
        SecondaryUsed = 29,  // 用了副武器：A=玩家 B=SecondaryKind X、Z=落点
        StationBuff = 30,    // 从能量站领到增益：A=玩家
        LootDropped = 31,    // 地上多了一堆素材或一件装备：A=扔它的玩家（怪物掉的为 -1） B=Pickup.Dim C=素材序号或装备清单里的序号 X、Z=位置
        LootTaken = 32,      // 素材或装备被捡走：A=玩家 B=Pickup.Dim C=素材的份数，或装备清单里的序号
        LootRefused = 33,    // 捡不起来或扔不下去：A=玩家 B=Pickup.Dim C=原因（LootRefusal）
        LootSettled = 34,    // 对局结束，地上没捡的素材与装备结算了（EQP-65）：A=1 送进地主的仓库、0 消失 B=装备件数 C=素材份数
        InnerCheckpoint = 38, // 内部关卡：有人开启了一个检查点（全队共享，ARC-R190）。A=碰到的玩家 B=检查点的编号
        MechChanged = 40,     // 一件机关的状态变了。A=它在机关清单里的编号 B=新状态（1：通、开、走；0：断、关、停）
        InnerEnter = 41,      // 有人从外面闯进了一栋建筑的内部世界（入口倒计时到了，ARC-R210）：A=玩家 B=建筑编号 X、Z=入口。服务器看它开里面的房间；身体留在外面（ARC-R212、R214）
        VehicleBuilt = 43,    // 一辆载具开始在堡垒车间组装（ARC-R250、R252、R258）：A=载具这个实体 B=它的单位 C=组装要几个 tick（之后才坐得进去） X、Z=它在哪。客户端放组装动画
        VehicleTransform = 45, // 开着的车开始变形（ARC-R270：全车的运动机构一起从关到开、或从开到关）：A=开车的玩家 B=变完之后的单位 C=要几个 tick。客户端按机构真的动过去来画
        VehicleFire = 46,      // 车上的一件攻击组件开火（ARC-R269 各自瞄准、轮流开火）：A=开车的玩家 B=那件零件在蓝图里的下标 C=打的目标实体。激光炮出手即中（客户端画一道光），火炮另有弹道
        VehicleCage = 47,      // 铁笼（ARC-R268）：A=开车的玩家 B=那件零件的下标 C=0 扔出去（前摇开始）、1 落下套住了、2 落下没套住 D=套的那只动物；X、Z 是落点
        VehicleRefused = 44,  // 造不了（ARC-R251 至 R255）：A=玩家 B=原因（VehicleRefusal）
        BossHit = 52,         // 卡肉的那一下（ARC-R458、R496）：玩家的近战、载具的锯齿打中了巨大化的首领。A=出手的玩家 B=首领 C=部位序号加 1（0 为没打在部位上） D=出手的人停几个 tick P=打中处的高度（厘米） V=伤害 X、Z=打中处。所有人都收得到（画迸出来的碎屑）
        BossGrow = 51,        // 首领的巨大化（ARC-R475）：A=首领 B=0 开始读条（C=打断要几次）、1 巨大化了、2 被打断了（C=打断它的玩家）
        Stored = 49,          // 把背包里的素材存进了指挥室的储物箱（ARC-R363）：A=玩家 C=存了几份
        PortalUsed = 50,      // 从指挥室的传送门到了载具旁（ARC-R30）：A=玩家 B=第几扇（载具名额） X、Z=落在哪
        CommandRoomDoor = 48, // 守方玩家进、出指挥室的室内（ARC-R354）：A=玩家 B=1 进去、0 出来（出来时得到无敌，ARC-R356） X、Z=他到了哪
        InnerReturn = 42,     // 在里面的人出来了，回到入口（ARC-R212）：A=玩家 B=建筑编号 C=1 那一栋就此被渗透（ARC-R07、R12） X、Z=入口
        InnerCleared = 39,    // 内部关卡：有人到了终点（每人第一次各报一次，ARC-R188）。A=玩家 B=他失败过几次 C=1 是第一个到的（关卡就此通关） V=他从进来到碰到终点的秒数（ARC-R191、R195） D=1 是一路上房间里只有他一个人（单人速通）
        Showdown = 35,       // 战术小队进入 20 分钟决战：之后玩家不能复活（SQD-05）
        RobotJumpTooFar = 37, // 玩家指挥机器人过水、一跳够不着对岸：机器人原地跳一下、落回原处（PVE-137；不给玩家文字提醒）：A=机器人 B=它的滞空等级 X、Z=位置
        RobotRepair = 53,    // 产区 PvP：带修理包的自有机器人被打掉、原地修起来（Pve.Roster.cs）：A=机器人 B=它还剩几个修理包
        RobotJumped = 36,    // 机器人起跳过水（PVE-132）：A=机器人 B=它的滞空等级 X、Z=起跳的位置
    } // Stagger：A=来源 B=目标 V=硬直秒数（0 表示目标免疫或已在硬直中）； // Explode：A=出手者 X、Z=位置 P=高度（厘米） V=半径

    /// <summary>一次伤害结算的结果。</summary>
    public enum HitVerdict : byte { Hit = 0, Dodged = 1, SafeZone = 2, Blocked = 3, TargetGone = 4 } // Blocked：锁定的弹道被掩体挡住；TargetGone：目标已死亡或离场

    public struct MatchEvent
    {
        public int Tick;
        public MatchEventType Type;
        public int A, B; // Kill/Hit：A=来源 B=目标；Pod*：A=阵营 B=数量或拒绝原因；MatchEnd：A=获胜阵营；RoundStart：A=回合序号；TerrainChanged：A=模板序号；Removed/Joined/Left：A=实体
        public int C, D; // Hit：C=来源的输入序号 D=HitVerdict
        public int P;    // Hit：弹道编号；近战为 0
        public float X, Z, V; // Hit：V=实际伤害
    }

    /// <summary>地貌事件的阶段（MatchEventType.ZoneEvent 的 B）。</summary>
    public enum ZoneStage : byte { Warning = 0, Start = 1, End = 2 }

    public interface IEventSink { void OnEvent(in MatchEvent e); }

    /// <summary>事件流的默认消费者：按类型计数，并保留最近的事件（供计分牌、回放等读取）。</summary>
    public sealed class EventLog : IEventSink
    {
        /// <summary>事件类型的个数：按类型计数的数组都按它分配，新增事件类型不用回来改长度。</summary>
        public static readonly int TypeCount = Enum.GetValues(typeof(MatchEventType)).Length;
        public readonly int[] CountByType = new int[TypeCount];
        public readonly List<MatchEvent> Recent = new List<MatchEvent>(1024);
        public int Capacity = 4096;
        public void OnEvent(in MatchEvent e)
        {
            CountByType[(int)e.Type]++;
            if (Recent.Count >= Capacity) Recent.RemoveRange(0, Capacity / 2);
            Recent.Add(e);
        }
    }

    public struct DamageCtx
    {
        public int Source;        // 可为 -1（来源已不存在）
        public int SourceFaction;
        public int SourceBand;    // 出手时出手者所在的高度分带（Terrain.Band）
        public int Target;
        public float Amount;
        public DamageClass Class;
        public DamageFlags Flags;
        public int Part;          // 打中的部位（目标单位定义里的序号）；-1 为没有打在部位上
        public bool Cancelled;
        public HitVerdict Verdict;
    }

    public interface IDamageStage { void Apply(Simulation s, ref DamageCtx c); }

    /// <summary>阵营关系：只打敌对阵营。</summary>
    public sealed class HostilityStage : IDamageStage
    {
        public void Apply(Simulation s, ref DamageCtx c)
        {
            // 没有阵营的来源（-1）是环境：沙虫、落石、飓风不分敌我（WLD-76）
            if (c.SourceFaction >= 0 && !s.Rules.IsHostile(c.SourceFaction, s.E[c.Target].Faction)) c.Cancelled = true;
        }
    }

    /// <summary>
    /// 高度分带（WLD-80、86）：崖顶的地面单位打不到谷底的目标，反过来也一样；飞行中的单位不受限（Simulation.BandOf 对它们返回 0）。
    /// 分带是地形上的数据（Terrain.Band），没有分带的地图上这一步什么都不做。结果记为“被挡住”。
    /// </summary>
    public sealed class LevelBandStage : IDamageStage
    {
        public void Apply(Simulation s, ref DamageCtx c)
        {
            if (Terrain.BandsApart(c.SourceBand, s.BandOf(c.Target))) { c.Cancelled = true; c.Verdict = HitVerdict.Blocked; }
        }
    }

    /// <summary>闪避无敌（GDD-01-R005.2）与安全区无敌（ARE-04、ARE-18）。</summary>
    public sealed class InvulnerabilityStage : IDamageStage
    {
        public void Apply(Simulation s, ref DamageCtx c)
        {
            if (s.E[c.Target].M.InvulnLeft > 0) { c.Cancelled = true; c.Verdict = HitVerdict.Dodged; }
            else if (s.E[c.Target].M.SafeLeft > 0) { c.Cancelled = true; c.Verdict = HitVerdict.SafeZone; }
        }
    }

    /// <summary>打已经被破坏（或断裂）的部位有伤害加成（PVE-93，用户 2026-12-10）：任何单位、任何部位都一样，倍率在 Pve.BrokenPartDamageMul。</summary>
    public sealed class BrokenPartStage : IDamageStage
    {
        public void Apply(Simulation s, ref DamageCtx c)
        {
            if (s.BossOpen(c.Target)) c.Amount *= s.Rules.Units[s.E[c.Target].Unit].Body.OpeningMul;   // 收招是破绽（BOSS-P04）：这时打中哪里都有加成
            if (c.Part < 0) return;
            if (s.Parts[c.Target][c.Part].Stage >= PartState.Broken) c.Amount *= s.Rules.Pve.BrokenPartDamageMul;
        }
    }

    /// <summary>单次伤害上限（GDD-01-R009.1、R009.2）。带 BypassSingleHitCap 标记的来源跳过（EXP-15）。</summary>
    public sealed class SingleHitCapStage : IDamageStage
    {
        public void Apply(Simulation s, ref DamageCtx c)
        {
            if ((c.Flags & DamageFlags.BypassSingleHitCap) != 0) return;
            float max = s.MaxShieldOf(c.Target);
            float cap;
            if (c.Class == DamageClass.Melee) cap = s.Rules.MeleeCapFraction * max;
            else if (c.Class == DamageClass.Ranged) cap = s.Rules.RangedCapFraction * max;
            else return;
            if (c.Amount > cap) c.Amount = cap;
        }
    }

    public interface IWinEvaluator
    {
        /// <summary>返回获胜阵营；尚无结果返回 -1。</summary>
        int Evaluate(Simulation s);
    }

    /// <summary>无胜负（公共八角笼，ARE-01）。</summary>
    public sealed class NoWinner : IWinEvaluator { public int Evaluate(Simulation s) { return -1; } }

    /// <summary>累计击杀数先到目标者胜。</summary>
    public sealed class KillTargetWinner : IWinEvaluator
    {
        public int Evaluate(Simulation s)
        {
            if (s.Rules.KillTarget <= 0) return -1;
            for (int f = 0; f < s.Rules.Factions.Length; f++)
                if (s.FactionKills[f] >= s.Rules.KillTarget) return f;
            return -1;
        }
    }

    public static class WinEvaluators
    {
        /// <summary>战术小队：规则里写的几种胜利方式（SquadRules.WinConditions），按次序合在一起。</summary>
        public static IWinEvaluator Squad(string conditions)
        {
            var names = conditions.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (names.Length == 0) throw new ArgumentException("Squad.WinConditions names no win condition");
            var parts = new IWinEvaluator[names.Length];
            for (int k = 0; k < names.Length; k++)
            {
                string n = names[k].Trim();
                if (n != "ship" && n != "flag" && n != "showdown") throw new ArgumentException("Squad.WinConditions: '" + n + "' is not ship, flag or showdown");
                parts[k] = Create(n);
            }
            return new AnyWinner(parts);
        }

        public static IWinEvaluator Create(string name)
        {
            switch (name)
            {
                case "none": return new NoWinner();
                case "kills": return new KillTargetWinner();
                case "ship": return new ShipWinner();
                case "flag": return new FlagWinner();
                case "showdown": return new LastStandingWinner();
                default: throw new ArgumentException("unknown win evaluator: " + name);
            }
        }
    }
}
