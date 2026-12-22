// 车队第三轮：阵型（STN-R97.2“阵型”；细节设计第三节第 5 条，STN-R100 确认：间距两半径 + 2 米、格子只在选阵型时分一次、跟随中开火不追、普通机器人也能用）。
// 四种：纵队、横排、楔形、围一圈。选中一群、点指令条上的阵型按钮：这一群跟着下指令的那个人（开着车就是那辆车），每台在队长身边占一个格。
// 格子在点按钮那一刻按“谁离哪个格近”分一次（AssignFormations），之后不换；队长转弯，格子跟着转。队长的朝向：开着车是车头，走路是走的方向（站着不动就是上一次的）。
// 每台追自己的格（够近了就配合队长的速度走）；遇到敌人够得着就打，不追出去；下“移动”时按阵型排在目的地；攻击、巡逻、维修就散了阵型。
// 指令照旧走 CRobotOrder（阵型的四种是 RobotOrderKind 里的四个值，目标是队长）；装了核心的车（CarBots.cs）的“想往哪去”同样由这里算，再按车头开。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        /// <summary>是不是阵型的指令（纵队、横排、楔形、围一圈）。</summary>
        public static bool IsFormation(RobotOrderKind k) { return k >= RobotOrderKind.Column && k <= RobotOrderKind.Ring; }

        /// <summary>这一 tick 刚点了阵型的（ApplyCommands 收完指令后一起分格）。</summary>
        readonly List<int> formNew = new List<int>();

        /// <summary>
        /// 阵型里第 k 格（一共 n 格）在队长车头坐标里的位置（x 朝前、z 朝左）。d0：队长到第一格（队长半径 + 最大一台的半径 + FormationGap），s：相邻两格（两倍最大半径 + FormationGap）。
        /// 纵队一个接一个排在后面；横排左右一字排开、队长在中间；楔形人字形左右交替往后斜排；围一圈围在队长四周，圈的大小按台数定（相邻两格隔 s，从正后方起）。
        /// </summary>
        public static Vec2 FormationSlot(RobotOrderKind shape, int k, int n, float d0, float s)
        {
            int side = k % 2 == 0 ? 1 : -1; float d = d0 + (k / 2) * s;
            switch (shape)
            {
                case RobotOrderKind.Column: return new Vec2(-(d0 + k * s), 0f);
                case RobotOrderKind.Line: return new Vec2(0f, side * d);
                case RobotOrderKind.Wedge: return new Vec2(-d * Diag, side * d * Diag);
                default:
                {
                    float r = n > 1 ? Math.Max(d0, s / (2f * (float)Math.Sin(Math.PI / n))) : d0, a = (float)Math.PI + TwoPi * k / Math.Max(1, n);
                    return new Vec2(r * (float)Math.Cos(a), r * (float)Math.Sin(a));
                }
            }
        }
        const float Diag = 0.70710678f, TwoPi = 6.28318548f;

        /// <summary>队长 l 此刻朝哪：开着车（蓝图载具）是车头；走着的人是走的方向；站着不动就是 was（上一次的）。</summary>
        float LeaderHeading(int l, float was)
        {
            if (Rules.Units[E[l].Unit].Vehicle != null) return E[l].M.Facing;
            Vec2 v = E[l].M.Vel;
            return v.LenSq > LeaderMovingSpeed * LeaderMovingSpeed ? (float)Math.Atan2(v.Z, v.X) : was;
        }
        const float LeaderMovingSpeed = 0.5f;   // 走得比这快（米每秒）才算在往那边走（占位）

        /// <summary>点了阵型的那几台分格：按队长、阵型分组；格子从近到远，每格给还没分到的里离它最近的那一台（细节设计“按谁离哪个格近分配一次”）。</summary>
        void AssignFormations()
        {
            var group = new List<int>();
            for (int a = 0; a < formNew.Count; a++)
            {
                int first = formNew[a];
                if (first < 0) continue;
                int leader = E[first].FormLeader; byte shape = E[first].FormShape;
                group.Clear();
                for (int b = a; b < formNew.Count; b++)
                {
                    int u = formNew[b];
                    if (u >= 0 && E[u].FormLeader == leader && E[u].FormShape == shape) { group.Add(u); formNew[b] = -1; }
                }
                if (!ValidTarget(leader)) continue;
                float maxR = 0f; foreach (int u in group) maxR = Math.Max(maxR, Rules.Units[E[u].Unit].Radius);
                float gap = Rules.FormationGap, d0 = Rules.Units[E[leader].Unit].Radius + maxR + gap, s = 2f * maxR + gap;
                float heading = LeaderHeading(leader, E[leader].M.Facing);
                int n = group.Count;
                var left = new List<int>(group);
                for (int k = 0; k < n; k++)
                {
                    Vec2 local = FormationSlot((RobotOrderKind)shape, k, n, d0, s), at = E[leader].M.Pos + local.Turned(heading);
                    int best = 0;
                    for (int j = 1; j < left.Count; j++) if ((E[left[j]].M.Pos - at).LenSq < (E[left[best]].M.Pos - at).LenSq) best = j;
                    int u = left[best]; left.RemoveAt(best);
                    E[u].FormOffset = local; E[u].FormHeading = heading;
                }
            }
            formNew.Clear();
        }

        /// <summary>i 在阵型里、跟着活着的队长（跟随指令）：跟着阵型走、够得着就打，不追出去。</summary>
        bool HoldingFormation(int i) { return E[i].FormShape != 0 && E[i].Order == RobotOrderKind.Follow && ValidTarget(E[i].FormLeader); }

        /// <summary>
        /// 在阵型里的 i 这一步想往哪去（长度 0 到 1，乘自己的速度）：离自己的格远就朝格走（寻路）；够近了就配合队长的速度走。队长的朝向每一步更新（格子跟着转）。
        /// </summary>
        Vec2 FormationDesired(int i, UnitDef def)
        {
            int l = E[i].FormLeader;
            E[i].FormHeading = LeaderHeading(l, E[i].FormHeading);
            Vec2 slot = E[l].M.Pos + E[i].FormOffset.Turned(E[i].FormHeading);
            if (Toward(i, slot).LenSq > Rules.RobotArriveDist * Rules.RobotArriveDist) return SteerTo(i, slot);
            Vec2 pace = E[l].M.Vel * (1f / Math.Max(0.1f, def.Speed));
            return pace.LenSq > 1f ? pace.Normalized : pace;
        }

        /// <summary>阵型里的 i 下了“移动”：目的地按阵型排开（以队长到目的地的方向为前方）。</summary>
        Vec2 FormationGoal(int i, Vec2 goal)
        {
            int l = E[i].FormLeader;
            float heading = ValidTarget(l) && (goal - E[l].M.Pos).LenSq > 1e-4f ? (float)Math.Atan2(goal.Z - E[l].M.Pos.Z, goal.X - E[l].M.Pos.X) : E[i].FormHeading;
            return goal + E[i].FormOffset.Turned(heading);
        }
    }
}
