// AI 作为“虚拟玩家”（TDD-05 A6）：只通过 WorldView 感知（受视野限制），只通过 ICommandSink 行动。
// 三层：指挥（BotCommander）、小队（预留接口）、个体（BotIndividual）。难度参数是数据。
using System;

namespace StarStaker.Sim
{
    /// <summary>某个阵营眼中的世界。看不见的敌人取不到（GDD-01-R013.1）。</summary>
    public sealed class WorldView
    {
        readonly Simulation s;
        public readonly int Faction;
        public WorldView(Simulation sim, int faction) { s = sim; Faction = faction; }
        public int Tick { get { return s.Tick; } }
        public int TickHz { get { return s.Rules.TickHz; } }
        public int EntityCount { get { return s.Count; } }
        public Terrain Terrain { get { return s.Terrain; } }
        public MatchRuleSet Rules { get { return s.Rules; } }
        public bool CanSee(int e) { return (uint)e < (uint)s.Count && s.Vis[Faction][e]; }
        public bool TryGet(int e, out Entity copy)
        {
            if (!CanSee(e)) { copy = default(Entity); return false; }
            copy = s.E[e]; return true;
        }
        public int NearestVisibleHostile(Vec2 p, float range) { return s.NearestHostile(p, range, Faction, Faction); }
        public int PodCharges { get { return Faction < s.Pods.Length ? s.Pods[Faction].Charges : 0; } }
        public int PodUnitsRemaining { get { return Faction < s.Pods.Length ? s.Pods[Faction].Remaining : 0; } }
        public Vec2 SpawnOf(int faction) { return s.Rules.Factions[faction].Spawn; }
        public Vec2 Rally { get { return s.Rally[Faction]; } }
        /// <summary>没有目标时去哪里找：有运兵舱的玩法是集合点，否则是场地中心。</summary>
        public Vec2 Roam { get { return s.Rules.Factions[Faction].HasPods ? s.Rally[Faction] : new Vec2(s.Rules.ArenaSize * 0.5f, s.Rules.ShellWidth > 0f ? s.Rules.ShellWidth * 0.5f : s.Rules.ArenaSize * 0.5f); } }
    }

    public interface IController { void Think(WorldView view, ICommandSink sink); }

    /// <summary>小队层预留：把若干个体编组并分配目标。P0b 不实现。</summary>
    public interface ISquadPlanner { void Plan(WorldView view, ICommandSink sink); }

    /// <summary>机器人玩家的打法参数。全部是占位数据；逻辑里不写数字。</summary>
    public sealed class BotDifficulty
    {
        public float ReactionSec = 0.2f;      // 反应时间：每隔这么久重新找一次目标
        public float DodgeBelowShield = 0.4f; // 护盾低于这个比例且闪避转好就闪避
        public float AimErrorRad = 0.05f;     // 瞄准的随机偏差
        // ---- 走位 ----
        public float ApproachRangeFraction = 0.8f;      // 离目标超过“射程 × 这个比例”就靠近
        public float RetreatRangeFraction = 0.4f;       // 远程武器：离目标不到“射程 × 这个比例”就后退
        public float ComboApproachRangeFraction = 0.7f; // 剑与锤：离目标超过“射程 × 这个比例”就贴上去
        public float FireRangeSlack = 0.5f;             // 不带突进的武器：目标在射程之外这么多米以内也出手
        // ---- 出手 ----
        public float SweepChance = 0.1f;      // 激光：目标在横扫距离内时，每 tick 用横扫的概率
        public float HeavyChance = 0.25f;     // 没有积热机制的武器：每次出手用重击的概率
        // ---- 没有目标时的游走 ----
        public float RoamSpread = 12f;        // 游走点散布在集合点周围这么大的范围内（米）
        public float RoamArriveDist = 4f;     // 离游走点这么近就换下一个（米）
        public float RoamRepickSec = 8f;      // 每隔这么久无论如何换一个游走点
        public float ShellRoamSpread = 30f;   // 圆筒场地：沿内壁一圈方向的散布范围（米）
        public float ShellRoamEdgeMargin = 2f;// 圆筒场地：游走点离两端至少这么远（米）
        // ---- 连招（ComboAi）----
        public int FinishAtMomentum = 2;          // 势能攒到这么多层就放终结技
        public float FinishEarlyChance = 0.25f;   // 只有 1 层时提前放终结技的概率
        public float LightRepeatChance = 0.5f;    // 够不着重击时改用轻击的概率（剑）
        public float DodgeEngageExtra = 4f;       // 目标在“够得着的距离 + 这么多米”以内，用闪避贴上去
        public float ChargedHeavyReachExtra = 1f; // 蓄力武器：目标在“射程 + 这么多米”以内就开始蓄力
        public float ChargeGiveUpExtra = 6f;      // 蓄力中目标跑出“射程 + 这么多米”就松手
    }

    /// <summary>个体层：操作一个玩家角色。</summary>
    public sealed class BotIndividual : IController
    {
        readonly int entity;
        readonly BotDifficulty diff;
        readonly Rng rng;
        int target = -1;
        uint seq = 1;
        Vec2 roam;

        public BotIndividual(int entity, BotDifficulty diff, int seed) { this.entity = entity; this.diff = diff; rng = new Rng(seed); }

        public void Think(WorldView v, ICommandSink sink)
        {
            Entity me;
            if (!v.TryGet(entity, out me) || !me.Alive) return;
            var def = v.Rules.Units[me.Unit];
            var w = v.Rules.Weapons[def.Weapon];
            if ((v.Tick + entity) % PlayerMotor.Ticks(diff.ReactionSec, v.TickHz) == 0) target = v.NearestVisibleHostile(me.M.Pos, def.SightRange);

            Vec2 move = new Vec2(0, 0);
            float aim = me.M.Facing;
            byte buttons = 0;
            float lunge = 0f;
            Entity t;
            if (target >= 0 && v.TryGet(target, out t) && t.Alive)
            {
                Vec2 to = v.Terrain.Shape.Delta(me.M.Pos, t.M.Pos);
                float d = to.Len;
                aim = (float)Math.Atan2(to.Z, to.X) + rng.Range(-diff.AimErrorRad, diff.AimErrorRad);
                bool los = v.Terrain.Los(me.M.Pos, t.M.Pos);
                if (d > w.Range * diff.ApproachRangeFraction || !los) move = to.Normalized;
                else if (w.ProjectileSpeed > 0f && d < w.Range * diff.RetreatRangeFraction) move = to.Normalized * -1f;
                bool canLunge = w.LungeMax > 0f && me.M.LungeCd == 0;
                if (w.Momentum)
                {
                    float reach = w.Range + (canLunge ? w.LungeMax : 0f);
                    if (d > w.Range * diff.ComboApproachRangeFraction) move = to.Normalized;
                    buttons |= ComboAi.Pick(diff, w, me.M.LastAct, me.M.Momentum, me.M.DodgeCd, me.M.ChargeTicks, d, reach, los, v.TickHz, rng.Next01());
                    if ((buttons & InputCmd.Light) != 0 && canLunge) { lunge = Math.Min(w.LungeMax, d - w.Range * w.LungeStopRangeFraction); if (lunge < InputCmd.LungeUnit) lunge = 0f; }
                }
                else if (w.SweepRange > 0f && d <= w.SweepRange && los && rng.Next01() < diff.SweepChance) buttons |= InputCmd.Heavy; // 激光横扫：贴近时偶尔用
                else if (d <= w.Range + (canLunge ? w.LungeMax : diff.FireRangeSlack) && los)
                {
                    buttons |= (w.HeatMax > 0 && me.M.Heat >= w.HeatMax) || (w.HeatMax == 0 && w.SweepRange == 0f && rng.Next01() < diff.HeavyChance) ? InputCmd.Heavy : InputCmd.Light;
                    if (canLunge) { lunge = Math.Min(w.LungeMax, d - w.Range * w.LungeStopRangeFraction); if (lunge < InputCmd.LungeUnit) lunge = 0f; }
                }
                if (me.Shield < def.MaxShield * diff.DodgeBelowShield && me.M.DodgeCd == 0) buttons |= InputCmd.Dodge;
            }
            else
            {
                target = -1;
                if (roam.LenSq == 0 || v.Terrain.Shape.Delta(me.M.Pos, roam).LenSq < diff.RoamArriveDist * diff.RoamArriveDist || v.Tick % PlayerMotor.Ticks(diff.RoamRepickSec, v.TickHz) == 0)
                {
                    // 没有目标时朝集合点附近游走
                    Vec2 c = v.Roam;
                    roam = new Vec2(c.X + rng.Range(-diff.RoamSpread, diff.RoamSpread), c.Z + rng.Range(-diff.RoamSpread, diff.RoamSpread));
                    if (v.Terrain.Shape.Sphere) roam = new Vec2(rng.Range(0f, v.Terrain.Shape.Chart), rng.Range(0f, v.Terrain.Shape.Chart)); // 球壳：整个内壁都可以去
                    else if (v.Terrain.Shape.Shell) roam = new Vec2(v.Terrain.Shape.WrapU(c.X + rng.Range(-diff.ShellRoamSpread, diff.ShellRoamSpread)), diff.ShellRoamEdgeMargin + rng.Range(0f, v.Terrain.Shape.Width - 2f * diff.ShellRoamEdgeMargin));
                }
                move = v.Terrain.Shape.Delta(me.M.Pos, roam).Normalized;
                aim = (float)Math.Atan2(move.Z, move.X);
            }
            sink.SubmitInput(entity, InputCmd.From(move, aim, buttons, lunge), seq++, 0, -1f);
        }
    }

    /// <summary>指挥层：投放运兵舱并给全体机器人下达集合点。</summary>
    public sealed class BotCommander : IController
    {
        readonly int anchorEntity; // 以哪个己方角色为投放参照
        readonly Vec2 objective;
        public float ThinkSec = 1f;     // 每隔这么久决策一次（占位）
        public float ReorderSec = 15f;  // 每隔这么久给全体机器人重新下一次集合指令（占位）
        public BotCommander(int anchorEntity, Vec2 objective) { this.anchorEntity = anchorEntity; this.objective = objective; }

        public void Think(WorldView v, ICommandSink sink)
        {
            if (v.Tick % PlayerMotor.Ticks(ThinkSec, v.TickHz) != 0) return;
            Entity a;
            if (v.PodCharges > 0 && v.PodUnitsRemaining > 0 && v.TryGet(anchorEntity, out a) && a.Alive)
                sink.SubmitDeployPod(v.Faction, a.M.Pos, objective);
            if (v.Tick % PlayerMotor.Ticks(ReorderSec, v.TickHz) == 0)
                sink.SubmitRobotOrder(v.Faction, -1, RobotOrderKind.Move, objective, objective, -1);
        }
    }

    /// <summary>
    /// 机器人怎么打连招（GDD-02-R002）：尽量按“闪避→轻击→重击→闪避”攒势能，攒到 2 层以上就反向衔接放终结技。
    /// 服务器上的机器人与联网测试里的机器人共用这一份。
    /// </summary>
    public static class ComboAi
    {
        public static byte Pick(BotDifficulty diff, WeaponDef w, byte lastAct, int momentum, int dodgeCd, int chargeTicks, float d, float reach, bool los, int hz, float roll)
        {
            if (!los) return 0;
            if (w.ChargeMaxSec > 0f)
            {
                // 双手锤：蓄力中够不着就继续按着追，蓄满且够得着才松手
                int full = PlayerMotor.Ticks(w.ChargeMaxSec, hz);
                if (chargeTicks > 0) return (chargeTicks >= full && d <= w.Range) || d > w.Range + diff.ChargeGiveUpExtra ? (byte)0 : InputCmd.Heavy;
            }
            bool heavyOk = w.ChargeMaxSec > 0f ? d <= w.Range + diff.ChargedHeavyReachExtra : d <= w.Range;
            bool lightOk = d <= reach;
            bool wantFinish = momentum >= diff.FinishAtMomentum || (momentum == 1 && roll < diff.FinishEarlyChance);
            switch (lastAct)
            {
                case PlayerMotor.ActDodge:
                    if (wantFinish && heavyOk) return InputCmd.Heavy;       // 闪避后直接重击：终结技
                    return lightOk ? InputCmd.Light : (byte)0;              // 闪避→轻击
                case PlayerMotor.ActLight:
                    if (heavyOk) return InputCmd.Heavy;                     // 轻击→重击
                    if (w.ChargeMaxSec > 0f) return lightOk ? InputCmd.Light : (byte)0; // 锤：够不着就继续用轻击突进追，不站着等
                    return lightOk && roll < diff.LightRepeatChance ? InputCmd.Light : (byte)0;
                case PlayerMotor.ActHeavy:
                    if (!wantFinish && dodgeCd == 0 && d <= reach + diff.DodgeEngageExtra) return InputCmd.Dodge; // 重击→闪避
                    return lightOk ? InputCmd.Light : (byte)0;              // 重击→轻击：有势能就是终结技
                default:
                    if (dodgeCd == 0 && d <= reach + diff.DodgeEngageExtra && d > w.Range) return InputCmd.Dodge; // 用闪避贴上去，开一轮连招
                    return lightOk ? InputCmd.Light : (byte)0;
            }
        }
    }
}
