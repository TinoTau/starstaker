// 载具和机器人留在产区上（对局模版 5f-3）。
//   TPL-R17：“玩家离开时自己搭建的东西也就在产区上，载具和机器人回到车间附近，没有位置就找最近的空间”；
//   TPL-R37：真的留在产区上——下一局 PvE 一开始就在场，机器人算进 50 台名额；
//   TPL-R41：每局 PvE 打完都留（占领对局只在占领成功时留；守自己产区的 PvE 不论输赢）；下一局都满血；
//            没有那种车间或者车间成了废墟，“最近的空地”从指挥室算，连指挥室也没有就从出生点算。
// 打完时这一段给出留下来的机器人有哪些（兵种），服务器存进那一号产区；下一局开局时宿主把它们登记回来、这一段摆到车间旁边。载具走停车场（ZoneGarage.cs，TPL-R43 至 R47）。
// 留下来的只记“是什么”，不记位置、血量、强化：位置是“回到车间旁边”，血量是满的。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    /// <summary>
    /// 一号产区上留着的（对局模版 5f-3、停车场，TPL-R37、R41、R43 至 R47、R50）：机器人（兵种的名字）；载具（蓝图文字，按造出来的先后）；
    /// 车位上该停的是第几台载具（-1 没有）、是不是地主最后开过的那台；机器人车间门口展示位上站的模特（最后造或摆的那一种机器人的名字，null 没有）。
    /// 服务器存、打完时宿主交出来、开局时宿主摆回去，都是这一份。
    /// </summary>
    public sealed class ZoneKeeps
    {
        public string[] Robots = new string[0], Vehicles = new string[0];
        public int Shown = -1; public bool ShownByLandlord;
        public string RobotShown;
    }

    public sealed partial class Simulation
    {
        /// <summary>
        /// 打完时留在产区上的机器人（兵种，按实体先后）：守方此刻活着的、已经发舱还在路上的、车间里造好还没发舱的——都是付过钱的（TPL-R32、R33）。
        /// 被打掉的、被挤掉的不在里面。不是 PvE、守方没有机器人：空的。
        /// </summary>
        public int[] KeptRobotUnits()
        {
            var list = new List<int>();
            if (!Rules.Pve.Warehouse) return list.ToArray();   // 产区 PvP 的机器人是临时的（另一类，TPL-R34），不留在产区上
            int f = Rules.Pve.Defenders;
            if (!Rules.Factions[f].HasPods) return list.ToArray();
            var pr = Rules.Pods;
            for (int i = Pods[f].First; i < Pods[f].First + pr.TotalUnits; i++) if (E[i].Alive || podOf[i] != 0) list.Add(E[i].Unit);
            // 车间里造好、还在等凑满一舱的：发舱时的兵种按舱的次序（ProducePods）
            for (int k = 0; k < Pods[f].Waiting && list.Count < pr.TotalUnits; k++) list.Add(pr.PodUnitDefs[Pods[f].PodsUsed % pr.PodUnitDefs.Length]);
            return list.ToArray();
        }

        /// <summary>
        /// 开局时把上一局留下来的机器人摆回来（宿主在有人进来之前调）：放到机器人车间门口，挤不下就往外找最近的空地；
        /// 满血（TPL-R41“都满血”）。机器人占守方的名额（TPL-R37“算进 50 台名额”），多出来的不摆。载具收进停车场（ZoneGarage.cs）。
        /// 留下来的机器人归产区，没有付钱的人（TPL-R41“队友建的、造的、摆的都归这个产区”）。
        /// </summary>
        public void PlaceKept(int[] robotUnits)
        {
            if (!Rules.Pve.Warehouse) return;   // 只在 PvE 对局里摆：对局之外机器人收着（TPL-R49），游历时只有展示位上的模特；产区 PvP 里也收着（两类机器人不混用，TPL-R79）
            int f = Rules.Pve.Defenders;
            var taken = new List<Vec3>();   // 已经摆下的（x、z、半径）：一个挨一个，不叠在一起
            if (Rules.Factions[f].HasPods && robotUnits != null)
            {
                var pr = Rules.Pods;
                int n = Math.Min(robotUnits.Length, pr.TotalUnits);
                for (int k = 0; k < n; k++)
                {
                    int unit = robotUnits[k];
                    if (Array.IndexOf(pr.PodUnitDefs, unit) < 0) continue;   // 这一局用不了的兵种（规则改过）：不摆
                    int i = Pods[f].First + k;
                    float r = Rules.Units[unit].Radius;
                    Vec2 at = KeepSpot(FacilityKind.Workshop, r, taken);
                    Spawn(i, EntityKind.Robot, f, (short)unit, Terrain.MainRoom, at, true);
                    EnhanceRobot(i, 0);
                    robotBorn[i] = Tick; robotPayer[i] = 0;
                    E[i].OrderPos = at;   // 在车间旁边待命
                }
            }
        }

        /// <summary>
        /// 留下来的东西（半径 radius）回到哪：那种车间（kind）还立着就是它的门口；没有那种车间或成了废墟，从指挥室算；连指挥室也没有，从守方的出生点算（TPL-R41）。
        /// 那一点放不下（被挡住、和已经摆下的叠在一起），往外一圈一圈找最近的空地。
        /// </summary>
        Vec2 KeepSpot(FacilityKind kind, float radius, List<Vec3> taken)
        {
            int b = Terrain.StandingFacility(kind);
            if (b < 0) b = Terrain.StandingFacility(FacilityKind.Command);
            Vec2 from;   // 车间、指挥室都是屋子，里面进不去（FortRoomKeepsOut）：从它外面挨着的那一圈找起
            if (b >= 0) WorkshopDoor(b, radius, out from);
            else from = Rules.Factions[Rules.Pve.Defenders].Spawn;
            Vec2 at = NearestFree(from, radius, taken);
            taken.Add(new Vec3(at.X, at.Z, radius));
            return at;
        }

        /// <summary>
        /// 离 from 最近的一处放得下半径 radius 的空地（不被地形、建筑、深水、陡坡挡住，不在哪一座功能设施的外包范围里——屋子里面进不去，不出产区，
        /// 不和 taken 里已经摆下的叠在一起；taken 为 null 是没有）：从 from 起每圈往外 1 米找。找不到返回 from。
        /// “最近的空地”只有这一处：留下来的机器人回车间旁、落点被压住的机器人、涨水漫过的单位回岸上（原来另有一段 Shore，r436 并进来）都用它。
        /// 随机散开的（运兵舱、首领小队、驻军）用 FindFree。
        /// </summary>
        public Vec2 NearestFree(Vec2 from, float radius, List<Vec3> taken = null)
        {
            float edge = Rules.SpawnEdgeMargin;
            for (int ring = 0; ring <= (int)Rules.ArenaSize; ring++)
            {
                int around = ring == 0 ? 1 : 8 * ring;
                for (int k = 0; k < around; k++)
                {
                    double a = 2.0 * Math.PI * k / around;
                    var p = new Vec2(from.X + ring * (float)Math.Cos(a), from.Z + ring * (float)Math.Sin(a));
                    if (p.X < edge || p.Z < edge || p.X > Rules.ArenaSize - edge || p.Z > Rules.ArenaSize - edge) continue;
                    if (Terrain.CircleBlocked(Terrain.MainRoom, p.X, p.Z, radius) || InsideABuilding(p, radius)) continue;
                    bool clear = true;
                    if (taken != null) foreach (var t in taken) { float dx = t.X - p.X, dz = t.Y - p.Z, gap = t.Z + radius; if (dx * dx + dz * dz < gap * gap) { clear = false; break; } }
                    if (clear) return p;
                }
            }
            return from;
        }

        bool InsideABuilding(Vec2 p, float radius)
        {
            if (!Terrain.HasFort) return false;
            foreach (var u in Terrain.Fort.Units)   // 只看功能设施（都是屋子）：外墙一段围一圈，外包范围会把整座堡垒的里面都包进去
                if (u.Class == PartClass.Facility && p.X > u.Min.X - radius && p.X < u.Max.X + radius && p.Z > u.Min.Z - radius && p.Z < u.Max.Z + radius) return true;
            return false;
        }
    }
}
