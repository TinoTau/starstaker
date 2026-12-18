// 空间站在客户端的那一半（V0.27.5）：画圆环中心的轮毂；界面上写出自己在哪一间房。银行、拍卖行、机库离站的界面到后面几步加在这里。
using StarStaker.Sim;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        /// <summary>这一局是不是空间站。</summary>
        bool InStation { get { return core.Rules != null && core.Rules.Name == StationLayout.Name; } }

        bool stationLeaveOpen;           // 离站的去向面板开着

        /// <summary>每帧：画轮毂、推进器、辐条和各房间的摆设（只在空间站里）。</summary>
        void RenderStation()
        {
            ArenaView.FactionShift = InStation ? 1 : 0;
            if (!InStation) return;
            view.DrawStationStars();
            view.DrawStationCore();
            view.DrawStationProps();
            view.DrawStationCageGates();
            view.DrawStationShell(viewMode == 0);
        }

        /// <summary>自己够得着的那件功能物件（StationProps.All 的序号）；没有是 -1。</summary>
        int StationNear { get { return core.Entity < 0 ? -1 : StationProps.UsableNear(core.Predicted.Pos, StationProps.Reach); } }

        /// <summary>
        /// 空间站里的按键：交互键 G——站在运输船跟前打开或关上去向的面板（STN-R06、R30：没有挂到别的房间的玩法都在机库的运输船这里选）；
        /// 站在储物箱跟前打开换装备的界面（STN-R26）。别的功能物件到后面几步接。
        /// </summary>
        void StationKeys(UnityEngine.InputSystem.Keyboard kb)
        {
            if (podsOpen && kb.escapeKey.wasPressedThisFrame) { podsOpen = false; return; }   // 编组的面板：Esc 回到运输船的面板
            if ((stationLeaveOpen || worksOpen) && kb.escapeKey.wasPressedThisFrame) { stationLeaveOpen = false; worksOpen = false; return; }
            if (!kb.gKey.wasPressedThisFrame) return;
            int near = StationNear;
            if (near >= 0 && StationProps.All[near].Use == StationUse.Ship) stationLeaveOpen = !stationLeaveOpen;
            else if (near >= 0 && StationProps.All[near].Use == StationUse.RobotWorks) ToggleRobotWorks();   // 机器人制造中心（P0cApp.RobotWorks.cs）
            else if (near >= 0 && StationProps.All[near].Use == StationUse.Storage && !InStationCage) gearOpen = !gearOpen;   // 储物箱：G 打开换装备的界面（交互键和对局里一样是 G，STN-R26）
        }

        /// <summary>去向的面板开着：自己在空间站里、站在运输船跟前、按过 G。走开了就关。面板本身就是原来大厅的那张玩法表（Menu）。</summary>
        bool ShipBoardOpen
        {
            get
            {
                if (!stationLeaveOpen) return false;
                if (podsOpen) return false;   // 编组运兵舱的面板盖在上面（P0cApp.RobotPods.cs）：这时不画去向的面板
                int near = phase == Phase.Playing && InStation ? StationNear : -1;
                if (near < 0 || StationProps.All[near].Use != StationUse.Ship) { stationLeaveOpen = false; return false; }
                return true;
            }
        }

        /// <summary>进空间站（STN-R30）：进游戏、打完一局回来、断线后重进，都是它。出现在指挥室。</summary>
        void GoStation()
        {
            int keep = mode;
            mode = System.Array.IndexOf(ModeKeys, "station"); playingLevel = null; joinMsg = ""; stationLeaveOpen = false; landedSlot = ZoneId.None; landAt = new Vector2(-1f, -1f);
            Connect();
            mode = keep;
        }

        /// <summary>在空间站里从去向面板选了要去的地方：先存战绩、断开空间站（不在空间站里时什么都不做）。</summary>
        void LeaveStationQuietly()
        {
            if (phase != Phase.Playing || !InStation) return;
            stationLeaveOpen = false; SaveStats(); NetClose(); phase = Phase.Menu; status = "";
        }

        /// <summary>
        /// 空间站的提示与面板：走到功能物件跟前，屏幕下方提示能做什么；离站的去向面板（回大厅、去自己的产区、在自己的产区开 PvE 对局——占位）。
        /// 返回 true：这一帧已经离开了这一局（调用的人不要再画了）。
        /// </summary>
        bool StationPanels(float w, float h)
        {
            ClayStyles();
            int near = StationNear;
            if (near < 0) stationLeaveOpen = false;   // 走开了，面板就关
            if (!stationLeaveOpen) podsOpen = false;
            if (podsOpen) { PodsPanel(w, h); return false; }
            if (near < 0 || StationProps.All[near].Use != StationUse.RobotWorks) worksOpen = false;
            if (worksOpen) { RobotWorksPanel(w, h); return false; }
            if (near >= 0 && !stationLeaveOpen)
            {
                string tip;
                switch (StationProps.All[near].Use)
                {
                    case StationUse.Ship: tip = T("G: transport ship (choose where to play)", "G：运输船（选去哪里玩）"); break;
                    case StationUse.Storage: tip = InStationCage ? "" : T("storage box: G changes your gear", "储物箱：按 G 换装备"); break;
                    case StationUse.Bank: tip = T("bank counter: not open yet", "银行柜台：还没开张"); break;
                    case StationUse.Auction: tip = T("auction house: not open yet", "拍卖行：还没开张"); break;
                    case StationUse.StarMap: tip = T("star map: not ready yet", "星图：还没接上"); break;
                    case StationUse.Forge: tip = T("gear forge: not open yet", "装备制造中心：还没开张"); break;
                    default: tip = T("G: robot works", "G：机器人制造中心"); break;
                }
                var r = new Rect(w * 0.5f - 220f, h - 190f, 440f, 30f);
                if (tip.Length > 0) { Panel(r); GUI.Label(r, tip, inkCentre); }
            }
            return false;
        }

        /// <summary>自己此刻在八角笼里（是红方或蓝方）：这时候界面照八角笼的来（顶上写回合与倒计时）。</summary>
        bool InStationCage { get { return InStation && core.Faction != StationLayout.Visitors; } }

        /// <summary>自己是访客、正站在公共大厅里：这时候就是在场边观战（ARE-08），屏幕上一直开着计分牌。</summary>
        bool StationSpectating
        {
            get
            {
                int ring, room;
                return InStation && !InStationCage && core.Entity >= 0 && StationLayout.RoomAt(core.Predicted.Pos, out ring, out room) && StationLayout.KindOf(ring, room) == StationRoomKind.Hall;
            }
        }

        /// <summary>被移出笼子的人（访客 + 金边）画大一半（ARE-22）。</summary>
        float StationBodyScale(int faction, bool golden) { return InStation && faction == StationLayout.Visitors && golden ? 1.5f : 1f; }

        /// <summary>界面顶上正中那块面板里写什么：自己在哪一间房（两圈之间的通道里写“通道”）。空间站没有回合，顶上原来写回合的地方写这个。</summary>
        string StationTop()
        {
            int ring, room;
            string where = StationLayout.RoomAt(core.Predicted.Pos, out ring, out room)
                ? T(StationLayout.NameOf(StationLayout.KindOf(ring, room), false), StationLayout.NameOf(StationLayout.KindOf(ring, room), true))
                : T("passage", "通道");
            return T("station: ", "空间站：") + where;
        }
    }
}
