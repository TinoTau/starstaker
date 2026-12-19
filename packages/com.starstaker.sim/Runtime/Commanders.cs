// 指挥层的控制器：代打指挥、机器人指挥、连招（2026-12-14 原样拆出：代码文件不超过 500 行）
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    /// <summary>指挥层（机器人玩家一方）：投放运兵舱，集合点定在 objective。落地后的机器人由 RobotCommander 调度（PVE-122）。</summary>
    public sealed class BotCommander : IController
    {
        readonly int anchorEntity; // 以哪个己方角色为投放参照
        readonly Vec2 objective;
        public float ThinkSec = 1f;     // 每隔这么久决策一次（占位）
        // 产区 PvP（TPL-R116，用户 2026-12-19：“运兵舱的用法按我的设计是连扔三个来包围敌方玩家，只扔一个的话也就是帮忙拆火”）：攒够这么多舱一起投；剩下的不够这么多舱就有几舱投几舱
        public int ZonePush = 3;
        public float ZoneRing = 5f;     // 这几舱落在目标周围一圈，半径这么多（占位）
        public BotCommander(int anchorEntity, Vec2 objective) { this.anchorEntity = anchorEntity; this.objective = objective; }
        /// <summary>不为 null 时：返回 false 的时候不投放（联网房间里这一方有真人，运兵舱留给真人来投）。</summary>
        public Func<bool> Enabled;

        public void Think(WorldView v, ICommandSink sink)
        {
            if (v.Tick % PlayerMotor.Ticks(ThinkSec, v.TickHz) != 0) return;
            if (v.PodCharges <= 0 || v.PodUnitsRemaining <= 0 || (Enabled != null && !Enabled())) return;
            // 产区 PvP：投在哪、落地后去哪由这一方是攻是守定（WorldView.ZonePodSpot），不看参照的那个角色
            Vec2 spot, rally;
            if (v.Rules.Pve.Pvp)
            {
                int push = Math.Min(ZonePush, (v.PodUnitsRemaining + v.Rules.Pods.PodSize - 1) / v.Rules.Pods.PodSize);
                if (v.PodCharges < push || !v.ZonePodSpot(out spot, out rally)) return;
                if (spot.X == Simulation.FromWorkshop.X && spot.Z == Simulation.FromWorkshop.Z) { for (int k = 0; k < push; k++) sink.SubmitDeployPod(v.Faction, spot, rally); return; }   // 守方：从车间出来
                // 进攻方：投放点附近看得见对方的玩家就围着他投，没有就围着投放点投
                Entity foe; int near = v.NearestVisibleHostile(Terrain.MainRoom, spot, v.Rules.Pods.MaxDistFromFriendly - ZoneRing);
                Vec2 centre = near >= 0 && v.TryGet(near, out foe) && foe.Kind == EntityKind.Player ? foe.M.Pos : spot;
                for (int k = 0; k < push; k++)
                {
                    double turn = 2.0 * Math.PI * k / push;
                    sink.SubmitDeployPod(v.Faction, push == 1 ? centre : centre + new Vec2((float)Math.Cos(turn), (float)Math.Sin(turn)) * ZoneRing, rally);
                }
                return;
            }
            // 投放参照：指定的那个角色；没有指定（联网房间：座位上的人随时进出）就用己方此刻任何一名活着的玩家
            int anchor = anchorEntity >= 0 ? anchorEntity : v.AnyAlivePlayer();
            Entity a;
            if (anchor >= 0 && v.TryGet(anchor, out a) && a.Alive) sink.SubmitDeployPod(v.Faction, a.M.Pos, objective);
        }
    }

    /// <summary>
    /// 机器人的自动指挥（PVE-122，用户 2026-12-10：“不管是PVE还是PVP对局，都应该有一个AI指挥，确保机器人在没有收到指令时均匀铺开进行索敌，
    /// 发现对方单位后附近的机器人向其聚拢进行攻击，目标被消灭或者脱离战斗以后机器人继续均匀铺开”）。每一方一个，PvE、PvP 同一份。
    /// 只管玩家没指挥过的机器人（PVE-121）。三件事，按先后：
    /// 1. 外墙正在挨打：全部调到挨打的那格墙外侧，几段同时挨打时各去离自己最近的一段（PVE-124，用户 2026-12-10：“优先保护外墙，如果外墙收到攻击，没有命令的机器人就应该都向外墙移动”）；
    /// 2. 看得见的敌人离某台机器人不到 GatherRange：这台朝它去（移动指令：到了自动交战），同一个敌人最多 GatherMax 台（PVE-125）；正在打的不打扰；
    /// 3. 其余的围绕信标均匀铺开（“围绕信标位置铺开就行”）：各占圆周上均匀的一格，圆的大小随台数变，保持相邻两台相隔约 SpreadSpacing。
    /// </summary>
    public sealed class RobotCommander : IController
    {
        public float ThinkSec = 1f;          // 每隔这么久决策一次（占位）
        public float GatherRange = 60f;      // 看得见的敌人离机器人不到这么远，这台机器人就向它聚拢（占位；用户 2026-12-10：“援助范围变大”，原为 25）
        public float SpreadSpacing = 8f;     // 铺开时相邻两台相隔约这么远（占位）
        public float SpreadMinRadius = 8f;   // 圆的半径不小于这么多（占位）
        public float WallAlarmSec = 5f;      // 外墙最近这么久以内挨过打就算正在挨打（占位）
        public float SlotSlack = 2f;         // 现在的指令地点离该去的那一格不到这么远就不重新下令（占位）
        public float GatherSlack = 4f;       // 聚拢时：现在的指令地点离那个敌人不到这么远就不重新下令（占位；敌人在动，免得每次都重下）
        public int RaidMin = 10;             // 产区 PvP 的守方：没有指令的机器人有这么多台、又“看准了”（WorldView.ShipToRaid）就一起出去打对方的船（占位）
        public float RaidQuietSec = 20f;     // “看准了”里的：外墙这么久没挨打（占位；和代打出去打船的 ZoneRaidQuietSec 同一个数）
        public int GatherMax = 6;            // 同时向同一个敌人聚拢（含已经在打它的）的机器人最多这么多台（占位；PVE-125，用户 2026-12-10：“限制同时向一个敌人聚拢的机器人数量”）

        readonly List<int> robots = new List<int>();
        readonly List<float> angles = new List<float>();
        int[] onFoe = new int[0];            // 这一轮里每个敌人身上已经有几台（按实体编号）

        public void Think(WorldView v, ICommandSink sink)
        {
            if (v.Tick % PlayerMotor.Ticks(ThinkSec, v.TickHz) != 0) return;
            Vec2 centre = v.Beacon;
            // 归自动指挥管的机器人，按绕信标的角度排好（角度相同按编号），依次占圆周上均匀的各格：这样相邻的机器人去相邻的格，不互相穿插
            robots.Clear(); angles.Clear();
            for (int e = 0; e < v.EntityCount; e++)
            {
                Entity r;
                if (!v.TryGet(e, out r) || !r.Alive || r.Kind != EntityKind.Robot || r.Faction != v.Faction || r.PlayerOrdered) continue;
                float a = (float)Math.Atan2(r.M.Pos.Z - centre.Z, r.M.Pos.X - centre.X);
                int at = robots.Count;
                while (at > 0 && angles[at - 1] > a) at--;
                robots.Insert(at, e); angles.Insert(at, a);
            }
            int n = robots.Count;
            // 先数一遍：已经在打某个敌人的机器人占着那个敌人的名额
            if (onFoe.Length < v.EntityCount) onFoe = new int[v.EntityCount];
            Array.Clear(onFoe, 0, onFoe.Length);
            for (int k = 0; k < n; k++) { Entity r; v.TryGet(robots[k], out r); if (r.Target >= 0) onFoe[r.Target]++; }
            int raid = n >= RaidMin ? v.ShipToRaid(RaidQuietSec) : -1;
            float radius = Math.Max(SpreadMinRadius, n * SpreadSpacing / (2f * (float)Math.PI));
            for (int k = 0; k < n; k++)
            {
                Entity r; v.TryGet(robots[k], out r);
                Vec2 want, wall; float slack;
                if (v.WallAlarm(WallAlarmSec, r.M.Pos, out wall)) { want = wall; slack = SlotSlack; }   // 几段同时挨打：去离自己最近的一段
                else
                {
                    if (r.Target >= 0) continue;   // 正在打：不打扰
                    int foe = v.NearestHostileFor(robots[k], GatherRange);
                    if (foe >= 0 && onFoe[foe] < GatherMax) { onFoe[foe]++; Entity f; v.TryGet(foe, out f); want = f.M.Pos; slack = GatherSlack; }   // 名额满了的不去，留在自己的格子上
                    else if (raid >= 0)
                    {
                        Entity ship; v.TryGet(raid, out ship);
                        if (r.Order != RobotOrderKind.Attack || r.OrderTarget != raid) sink.SubmitRobotOrder(v.Faction, robots[k], RobotOrderKind.Attack, ship.M.Pos, ship.M.Pos, raid);
                        continue;
                    }
                    else if (v.Rules.Pve.Pvp && v.SiegeSpot(r.M.Pos, out want)) slack = GatherSlack;   // 产区 PvP 的进攻方：不铺开，去拆最近的一段外墙（GDD-12“产区攻墙”）
                    else
                    {
                        double a = angles[0] + 2.0 * Math.PI * k / n;   // 第一格在排第一的那台机器人自己的方向上：它只需要径向走，整个圆不会无故转动
                        want = centre + new Vec2((float)Math.Cos(a), (float)Math.Sin(a)) * radius; slack = SlotSlack;
                    }
                }
                if (r.Order != RobotOrderKind.Move || Vec2.DistSq(r.OrderPos, want) > slack * slack)
                    sink.SubmitRobotOrder(v.Faction, robots[k], RobotOrderKind.Move, want, want, -1);
            }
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
