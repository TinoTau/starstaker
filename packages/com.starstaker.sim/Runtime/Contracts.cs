// 模拟对外的接口形状：指令（TDD-05 A6）、事件流（A8）、伤害管线阶段（A4）、胜负判定器（A3）。
using System;

namespace StarStaker.Sim
{
    /// <summary>机器人五种 RTS 指令（GDD-06-R012.1）。</summary>
    public enum RobotOrderKind : byte { Move = 0, Attack = 1, Follow = 2, Patrol = 3, Repair = 4 }

    /// <summary>
    /// 一个 tick 的玩家输入。字段就是线上传输的量化值：客户端预测和服务器用完全相同的数，结果逐位一致。
    /// </summary>
    public struct InputCmd
    {
        public sbyte MoveX, MoveZ; // -127..127
        public ushort Aim;         // 0..65535 对应 0..2π
        public byte Buttons;
        public byte Lunge;         // 近战出手时希望突进的距离，单位 0.05 米；由客户端按画面上的目标算出，服务器限制在武器上限内
        public const byte Light = 1, Heavy = 2, Dodge = 4;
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
                Lunge = (byte)Math.Max(0, Math.Min(255, (int)(lungeMeters / LungeUnit))),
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
    }

    public enum MatchEventType : byte { Kill = 0, Respawn = 1, PodCalled = 2, PodLanded = 3, PodRefused = 4, MatchEnd = 5, Hit = 6, RoundStart = 7, TerrainChanged = 8, Removed = 9, Joined = 10, Left = 11 }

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

    public interface IEventSink { void OnEvent(in MatchEvent e); }

    public struct DamageCtx
    {
        public int Source;        // 可为 -1（来源已不存在）
        public int SourceFaction;
        public int Target;
        public float Amount;
        public DamageClass Class;
        public DamageFlags Flags;
        public bool Cancelled;
        public HitVerdict Verdict;
    }

    public interface IDamageStage { void Apply(Simulation s, ref DamageCtx c); }

    /// <summary>阵营关系：只打敌对阵营。</summary>
    public sealed class HostilityStage : IDamageStage
    {
        public void Apply(Simulation s, ref DamageCtx c)
        {
            if (!s.Rules.IsHostile(c.SourceFaction, s.E[c.Target].Faction)) c.Cancelled = true;
        }
    }

    /// <summary>闪避无敌（GDD-01-R005.2）与安全区无敌（ARE-04、ARE-18）。</summary>
    public sealed class InvulnerabilityStage : IDamageStage
    {
        public void Apply(Simulation s, ref DamageCtx c)
        {
            if (s.E[c.Target].InvulnLeft > 0) { c.Cancelled = true; c.Verdict = HitVerdict.Dodged; }
            else if (s.E[c.Target].SafeLeft > 0) { c.Cancelled = true; c.Verdict = HitVerdict.SafeZone; }
        }
    }

    /// <summary>单次伤害上限（GDD-01-R009.1、R009.2）。带 BypassSingleHitCap 标记的来源跳过（EXP-15）。</summary>
    public sealed class SingleHitCapStage : IDamageStage
    {
        public void Apply(Simulation s, ref DamageCtx c)
        {
            if ((c.Flags & DamageFlags.BypassSingleHitCap) != 0) return;
            float max = s.Rules.Units[s.E[c.Target].Unit].MaxShield;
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
        public static IWinEvaluator Create(string name)
        {
            switch (name)
            {
                case "none": return new NoWinner();
                case "kills": return new KillTargetWinner();
                default: throw new ArgumentException("unknown win evaluator: " + name);
            }
        }
    }
}
