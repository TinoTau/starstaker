// PvE 对局里的机器人怎么来、怎么付（对局模版 5e，TPL-R32、R33、R34）。所有 PvE 对局都收素材（仓库带进对局）；PvP 的机器人是另一套规矩（归档 GDD-06），不走这里。
//   TPL-R32：“现在机器人可以从车间自动生产，也可以由玩家直接摆放，摆放时如果机器人数量超过上限就按时间顺序移除最早的一个。
//            机器人自动生产是需要不断消耗材料的。被敌方消灭的机器人素材不返还，被移除的机器人素材全部返还”
//   TPL-R33：摆放的是现有的近战、远程两种占位机器人；用虚影摆放；“机器人车间只是一个自动建造的设施，机器人数量未满上限时自动建造，到了上限停止建造”；
//            车间每出一台扣一次和摆放一样的价钱，素材不够就停产；玩家不能主动移除；上限固定（PvE 守方 50 台）。
// 摆放的那一台走运兵舱落地的同一段（UpdatePods 里的 drops）：RobotSeconds 秒后落在虚影的位置。
using System;
using System.Collections.Generic;
using System.Globalization;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        /// <summary>每台机器人是谁付的钱（席位 + 1；0：没人付）、什么时候定下来的（tick）。按实体编号。</summary>
        int[] robotPayer = new int[0], robotBorn = new int[0];
        /// <summary>
        /// 机器人车间门口展示位上的模特是哪一种机器人（-1：还没有）：最后造或摆的那一种（TPL-R49、R50）。只是模特——不是实体、不占名额、不能操作；
        /// 开局时宿主按产区存着的设好，画面由客户端按它画在展示位上（FortParking 找展示位）。
        /// </summary>
        public int ShowcaseUnit = -1;
        /// <summary>车间造好、还在等发舱的那几台各是谁付的（先造的在前）。</summary>
        readonly List<int> waitingPayers = new List<int>();

        void InitRobotBuild() { robotPayer = new int[Count]; robotBorn = new int[Count]; }

        /// <summary>一台机器人的价钱，按素材的序号（TPL-R32：普通素材 + 机器人核心；TPL-R34：核心用高级素材做）。</summary>
        public static int[] RobotCost(MatchRuleSet rules)
        {
            var cost = new int[rules.Materials.Length];
            cost[MatchRuleSet.MatHide] = rules.Pve.Build.RobotCostCommon; cost[MatchRuleSet.MatCore] = rules.Pve.Build.RobotCostCore;   // 核心用高级素材（TPL-R34）
            return cost;
        }

        /// <summary>
        /// 在 (x, z) 摆一台机器人行不行（不看场上的名额——那只有服务器的模拟知道）：这局能不能建、是不是能摆的兵种、离得够不够近、付不付得起、
        /// 在不在产区里、落点有没有东西挡着、是不是在设施的屋子里。行返回 null。服务器的模拟（PlaceRobot）和客户端的虚影用的是这同一个函数
        ///（原来后三条只在 PlaceRobot 里，虚影不提示，点了才被服务器拒）。
        /// </summary>
        public static string CheckRobot(MatchRuleSet rules, Terrain t, int unit, float x, float z, Vec2 from, int[] funds)
        {
            var b = rules.Pve.Build;
            if (!rules.Pve.Warehouse) return "robots are placed only in PvE matches";
            if (Array.IndexOf(rules.Pods.PodUnitDefs, unit) < 0) return "that is not a robot this match can field";
            float dx = from.X - x, dz = from.Z - z;
            if (dx * dx + dz * dz > b.Reach * b.Reach) return "too far: stand within " + b.Reach.ToString("0", CultureInfo.InvariantCulture) + " m of where it goes";
            string poor = BuiltFort.Short(rules, RobotCost(rules), funds);
            if (poor != null) return poor;
            float edge = rules.SpawnEdgeMargin;
            if (x < edge || z < edge || x > rules.ArenaSize - edge || z > rules.ArenaSize - edge) return "that is outside the zone";
            if (t.CircleBlocked(Terrain.MainRoom, x, z, rules.SpawnClearRadius)) return "something is in the way";
            if (t.FortRoomKeepsOut(Terrain.MainRoom, new Vec2(x, z), rules.SpawnClearRadius)) return "robots cannot be placed inside a building";   // 设施的屋子只有玩家本人进得去（ARC-R354、R358；TPL-R58；审查 D8）
            return null;
        }

        /// <summary>
        /// 玩家 by 在 (x, z) 摆一台机器人（unit：近战或远程）。摆不了返回原因；摆了返回 null：素材从他的仓库扣，RobotSeconds 秒后落地。
        /// 名额满了：先把最早的那一台移除，它的素材全部退给当初付钱的人（TPL-R32）。
        /// </summary>
        public string PlaceRobot(int by, int unit, float x, float z)
        {
            if (!Rules.Pve.Warehouse) return "robots are placed only in PvE matches";
            string who = LivingBuilder(by, "place a robot");
            if (who != null) return who;
            int f = E[by].Faction, q = SlotOf[by];
            if (!Rules.Factions[f].HasPods) return "your side has no robots in this match";
            string why = CheckRobot(Rules, Terrain, unit, x, z, E[by].M.Pos, BuildFundsOf(q));
            if (why != null) return why;
            var pr = Rules.Pods; int first = Pods[f].First, free = -1, fielded = 0;
            for (int i = first; i < first + pr.TotalUnits; i++) { if (E[i].Alive || podOf[i] != 0) fielded++; else if (free < 0) free = i; }
            if (fielded + Pods[f].Waiting >= pr.TotalUnits)
            {
                int oldest = -1;
                for (int i = first; i < first + pr.TotalUnits; i++) if (E[i].Alive && (oldest < 0 || robotBorn[i] < robotBorn[oldest])) oldest = i;
                if (oldest < 0) return "every robot of yours is still on its way: wait until one lands";
                RemoveRobot(oldest);
                free = oldest;
            }
            if (free < 0) return "every robot of yours is still on its way: wait until one lands";
            ChargeBuild(q, RobotCost(Rules), 1);
            E[free].Unit = (short)unit; podSerial++; podOf[free] = podSerial; robotPayer[free] = q + 1; robotBorn[free] = Tick;
            drops.Add(new PendingDrop { Faction = f, LandTick = Tick + Ticks(Rules.Pve.Build.RobotSeconds), Serial = podSerial, N = 1, Pos = new Vec2(x, z), Exact = true });
            ShowcaseUnit = unit;   // 展示位上换成最后摆的这一种（TPL-R50）
            return null;
        }

        /// <summary>
        /// 付钱的人走了（席位 q 空出来，之后可能换人）：他付的机器人、车记成“付钱的人不在这一局的账上”——被挤掉的机器人不退（和上一局留下来的一样，TPL-R42），
        /// 拆掉的车退进产区主人的仓库（TPL-R47）。不能按席位退给后来坐进来的人（代码审查 12-17 第三节）。LeavePlayer 调。
        /// </summary>
        void ForgetPayer(int q)
        {
            int seat = q + 1;
            for (int i = 0; i < robotPayer.Length; i++) if (robotPayer[i] == seat) robotPayer[i] = 0;
            for (int k = 0; k < waitingPayers.Count; k++) if (waitingPayers[k] == seat) waitingPayers[k] = 0;
            for (int k = 0; k < carPayer.Length; k++) if (carPayer[k] == seat) carPayer[k] = 0;
            for (int g = 0; g < garage.Count; g++) if (garage[g].Payer == seat) { var c = garage[g]; c.Payer = 0; garage[g] = c; }
        }

        /// <summary>名额满了被挤掉的那一台：从场上拿走（不算被打倒），它的素材全部退给当初付钱的人（TPL-R32“被移除的机器人素材全部返还”）。</summary>
        void RemoveRobot(int i)
        {
            if (robotPayer[i] > 0) ChargeBuild(robotPayer[i] - 1, RobotCost(Rules), -1);
            robotPayer[i] = 0;
            E[i].Shield = 0f; E[i].Alive = false; E[i].M.Vel = new Vec2(0f, 0f);
        }

        /// <summary>
        /// 车间要出一台（TPL-R32“机器人自动生产是需要不断消耗材料的”）：收和摆放一样的价钱。谁付：在场的守方玩家里按席位先后第一个付得起的。
        /// 付了返回 true（记下是谁付的，等这一台发舱时记到它身上）；没人付得起返回 false——这一台不造（TPL-R33“素材不够就停产”）。所有 PvE 对局都收（TPL-R34）；PvP 不走这里。
        /// </summary>
        bool PayForWorkshopRobot(int f)
        {
            if (!Rules.Pve.Warehouse) return true;
            var cost = RobotCost(Rules);
            bool free = true; foreach (int c in cost) if (c > 0) free = false;
            if (free) { waitingPayers.Add(0); return true; }   // 价钱是 0 的规则集：不用人付
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int e = SlotEntity[q];
                if (e < 0 || E[e].Kind != EntityKind.Player || E[e].Faction != f || !E[e].Deployed) continue;
                if (BuiltFort.Short(Rules, cost, BuildFundsOf(q)) != null) continue;
                ChargeBuild(q, cost, 1); waitingPayers.Add(q + 1);
                return true;
            }
            return false;
        }

        /// <summary>车间的一台发舱了：记下它是谁付的、什么时候定下来的。</summary>
        void RobotLaunched(int i)
        {
            robotBorn[i] = Tick;
            if (Rules.Pve.Active) ShowcaseUnit = E[i].Unit;   // 展示位上换成最后造的这一种（TPL-R50）
            if (!Rules.Pve.Active) return;
            robotPayer[i] = waitingPayers.Count > 0 ? waitingPayers[0] : 0;
            if (waitingPayers.Count > 0) waitingPayers.RemoveAt(0);
        }
    }
}
