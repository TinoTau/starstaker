// 空间站在客户端的那一半（V0.27.5）：画圆环中心的轮毂；界面上写出自己在哪一间房。银行、拍卖行、机库离站的界面到后面几步加在这里。
using StarStaker.Sim;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        /// <summary>这一局是不是空间站。</summary>
        bool InStation { get { return core != null && core.Rules != null && core.Rules.Name == StationLayout.Name; } }

        bool stationLeaveOpen;           // 离站的去向面板开着

        /// <summary>每帧：画轮毂、推进器、辐条和各房间的摆设（只在空间站里）。</summary>
        void RenderStation()
        {
            ArenaView.FactionShift = InStation ? 1 : 0;
            if (!InStation) return;
            view.DrawStationStars();
            view.DrawStationCore(viewMode == 0);
            view.DrawStationProps();
            DrawStarMap();   // 指挥室头顶的全息星图（P0cApp.StarMap.cs）
            view.DrawStationCageGates();
            view.DrawStationShell(viewMode == 0);
        }

        /// <summary>自己够得着的那件功能物件（StationProps.All 的序号）；没有是 -1。</summary>
        int StationNear { get { return core.Entity < 0 ? -1 : StationProps.UsableNear(core.Predicted.Pos, StationProps.Reach); } }

        /// <summary>
        /// 一件功能物件在界面上的那几样（StationThings 这张表，一件一行；代码审查 2026-12-20 B7：原来是八个开关、五处各列一遍）：
        /// 触屏功能键上的字（TPL-R136：图案按实际功能来，先用简单的，以后统一美术风格再换）、屏幕下方的提示、用一下做什么。
        /// 有面板的（Panel 不是 null）：用一下是开关它的面板（同时有 Use 的由 Use 决定开不开）；Opened 是刚打开时做的（取数据），Closed 是刚关上时做的（存回去）。
        /// </summary>
        sealed class StationThing
        {
            public string Icon = ""; public System.Func<string> Tip;
            public System.Action Use; public System.Action<float, float> Panel; public System.Action Opened, Closed;
            public System.Func<bool> Usable;   // 不是 null：此刻用不用得了（储物箱在笼子里用不了）
            public bool YieldsToGear;          // 开了装备界面就收起来（两块面板不叠着开）；打开它的时候也把装备界面收起来
        }
        System.Collections.Generic.Dictionary<StationUse, StationThing> stationThings;
        StationUse stationPanel;   // 开着哪一件功能物件的面板（同时只开一块）；None 是没有
        bool gearFromStorage;      // 开着的装备界面是在储物箱跟前按 G 打开的：走开了就关（按背包键开的到哪都能看）
        /// <summary>空间站里开着一块面板：这时点面板上的空白处不出手、鼠标放开（r509：Unity 里看到点空白会开枪）。</summary>
        bool StationPanelOpen { get { return stationPanel != StationUse.None && InStation; } }
        /// <summary>空间站里有要点的界面：开着一块面板，或者在拼装台上拼着（按钮要点得到，鼠标放开、点按钮不出手）。</summary>
        bool StationUiOpen { get { return StationPanelOpen || Assembling || LooseCarrying; } }   // 抬着建筑也算：点地面是挪它，不出手

        System.Collections.Generic.Dictionary<StationUse, StationThing> StationThings()
        {
            if (stationThings != null) return stationThings;
            System.Func<System.Func<string>, StationThing> bench = tip => new StationThing { Icon = "FORGE", Tip = tip, Panel = GearForgePanel, Opened = ForgeOpened, YieldsToGear = true };   // 三张台子同一块面板（P0cApp.GearForge.cs）
            stationThings = new System.Collections.Generic.Dictionary<StationUse, StationThing>
            {
                { StationUse.Ship, new StationThing { Icon = "SHIP", Tip = () => T("G: transport ship (choose where to play)", "G：运输船（选去哪里玩）"), Use = () => stationLeaveOpen = !stationLeaveOpen } },   // 去向的面板（STN-R06、R30）
                { StationUse.Storage, new StationThing { Icon = "GEAR", Tip = () => T("G: storage box (change your gear)", "G：储物箱（换装备）"), Use = () => { gearOpen = !gearOpen; gearFromStorage = gearOpen; }, Usable = () => !InStationCage } },   // 只管换装备（STN-R26）
                { StationUse.Bank, new StationThing { Icon = "BANK", Tip = () => T("G: bank teller (open your bank)", "G：银行职员（打开银行）"), Panel = BankPanel, Opened = BankOpened } },   // P0cApp.Bank.cs
                { StationUse.ZoneDesk, new StationThing { Icon = "ZONE", Tip = () => T("G: zone desk (manage all your zones)", "G：产区管理柜台（管理自己所有的产区）"), Panel = ZoneDeskPanel, Opened = DeskOpened, Closed = DeskClosed } },   // P0cApp.ZoneDesk.cs（STN-R67.2）
                { StationUse.Auction, new StationThing { Icon = "AH", Tip = () => T("G: auctioneer (open the auction house)", "G：拍卖师（打开拍卖行）"), Panel = AuctionPanel, Opened = AuctionOpened } },   // P0cApp.Auction.cs
                { StationUse.Ops, new StationThing { Icon = "OPS", Tip = () => T("G: operations console (PvE in your zone, zone PvP, dual ship)", "G：作战台（产区主动 PvE、产区 PvP、双船）"), Panel = OpsPanel } },   // P0cApp.Consoles.cs（STN-R113）
                { StationUse.Squad, new StationThing { Icon = "SQUAD", Tip = () => T("G: squad terminal (tactical squad)", "G：战术小队报名台"), Panel = SquadPanel, Usable = () => !InStationCage } },   // P0cApp.Consoles.cs（STN-R113）
                { StationUse.StarMap, new StationThing { Tip = () => T("star map overhead: green = worlds you can colonise, white = this station", "星图在头顶：绿色是能殖民的星球，白色是这座空间站") } },
                { StationUse.WeaponBench, bench(() => T("G: main weapon bench (make or dismantle main weapons)", "G：主武器台（造、拆主武器）")) },
                { StationUse.NecklaceBench, bench(() => T("G: necklace bench (make or dismantle necklaces)", "G：项链台（造、拆项链）")) },
                { StationUse.GearBench, bench(() => T("G: gear bench (make or dismantle helmets, armor, gloves, legs, shoes)", "G：装备台（造、拆头盔、护甲、手套、护腿、鞋）")) },
                { StationUse.TrialBox, new StationThing { Icon = "KIT", Tip = () => T("G: trial box (temporary gear, roguelike levels, favourites)", "G：试验箱（领临时装备、点肉鸽等级、收藏）"), Panel = TrialBoxPanel, Opened = TrialOpened, YieldsToGear = true } },   // P0cApp.TrialBox.cs
                { StationUse.RobotWorks, new StationThing { Icon = "MAKE", Tip = () => T("G: assembly gantry (make robots, buy repair kits)", "G：装配架（造机器人、买修理包）"), Panel = RobotWorksPanel, Opened = WorksOpened } },   // P0cApp.RobotWorks.cs
                { StationUse.RobotBox, new StationThing { Icon = "BOX", Tip = () => T("G: robot box (your finished robots)", "G：制造箱（造好的机器人）"), Panel = RobotBoxPanel, Opened = BoxOpened } },   // P0cApp.RobotBox.cs
                { StationUse.PodBay, new StationThing { Icon = "PODS", Tip = () => T("G: empty drop pod (load your pods)", "G：空的运兵舱（编组运兵舱）"), Panel = PodsPanel, Opened = PodsOpened, Closed = PodsClosed } },   // P0cApp.RobotPods.cs
                { StationUse.Assembly, new StationThing { Icon = "BUILD", Tip = () => Assembling ? T("G: stop assembling (everything you put together stays saved)", "G：不拼了（拼好的都存着）") : InLevelRoom ? T("G: assembly pad (build side and box levels)", "G：拼装台（拼横版、箱庭关卡）") : T("G: assembly pad (pick up, turn and stick parts together)", "G：拼装台（举起、旋转、拼上）"), Use = AssemblyToggle } },   // P0cApp.Assembly.cs（STN-R61、R86）
                // 下面四件：P0cApp.StationRooms.cs
                { StationUse.BlueprintEdit, new StationThing { Icon = "EDIT", Tip = () => T("G: blueprint desk (planet and shell levels)", "G：蓝图台（做星球、壳形房间的关卡）"), Use = BlueprintEdit } },
                { StationUse.BlueprintTest, new StationThing { Icon = "TEST", Tip = () => T("G: test rig (try the blueprint you are working on)", "G：试验台（试正在拼、正在编辑的那一份）"), Use = BlueprintTest } },
                { StationUse.Challenge, /* P0cApp.LevelConsole.cs */ new StationThing { Icon = "PLAY", Tip = () => T("G: level console (test your level, challenge others')", "G：操作台（试玩自己的关卡，挑战别人的）"), Panel = ChallengePanel, Opened = ChallengeOpened, Closed = ChallengeClosed } },
                { StationUse.Leisure, new StationThing { Icon = "FUN", Tip = () => T("G: leisure street (mini games)", "G：休闲街（小游戏）"), Use = EnterLeisure } },
            };
            return stationThings;
        }

        /// <summary>跟前够得着、此刻用得了的那件功能物件在表里的那一行；没有是 null。use 返回它是哪一种。</summary>
        StationThing ThingNear(out StationUse use)
        {
            int near = phase == Phase.Playing && InStation ? StationNear : -1; StationThing thing;
            use = near < 0 ? StationUse.None : StationProps.All[near].Use;
            return near >= 0 && StationThings().TryGetValue(use, out thing) && (thing.Usable == null || thing.Usable()) ? thing : null;
        }

        void OpenStationPanel(StationUse use)
        {
            CloseStationPanel();
            var thing = StationThings()[use];
            stationPanel = use; if (thing.YieldsToGear) gearOpen = false;
            if (thing.Opened != null) thing.Opened();
        }
        /// <summary>关上开着的那块面板（点“关上”、再按交互键、Esc、走开）。</summary>
        void CloseStationPanel()
        {
            if (stationPanel == StationUse.None) return;
            var thing = StationThings()[stationPanel]; stationPanel = StationUse.None;
            if (thing.Closed != null) thing.Closed();
        }

        /// <summary>
        /// 空间站里的按键：交互键 G（TPL-R136“G统一为交互键”）——走到功能物件跟前按一下，打开或关上它的界面（StationInteract）。Esc 关掉开着的界面。
        /// </summary>
        void StationKeys(UnityEngine.InputSystem.Keyboard kb, bool interact)
        {
            if ((stationLeaveOpen || StationPanelOpen || gearOpen) && EscPressed(kb)) { stationLeaveOpen = false; CloseStationPanel(); gearOpen = false; return; }   // 装备界面也是 Esc 关（Unity 查看 r528）
            if (interact) StationInteract();
        }

        /// <summary>用一下跟前的那件功能物件（键盘的 G、触屏的功能键（P0cApp.Interact.cs）、点提示条都走这里）：照 StationThings 那张表。</summary>
        void StationInteract()
        {
            StationUse use; var thing = ThingNear(out use);
            if (thing == null) return;
            if (stationPanel == use) CloseStationPanel();
            else if (thing.Use != null) thing.Use();
            else if (thing.Panel != null) OpenStationPanel(use);
        }

        /// <summary>触屏上的功能键写什么；跟前没有能用的东西是空的，不画。</summary>
        string StationIcon { get { StationUse use; var thing = ThingNear(out use); return thing == null ? "" : thing.Icon; } }

        /// <summary>去向的面板开着：自己在空间站里、站在运输船跟前、按过 G。走开了就关。面板本身就是原来大厅的那张玩法表（Menu）。</summary>
        bool ShipBoardOpen
        {
            get
            {
                if (!stationLeaveOpen) return false;
                int near = phase == Phase.Playing && InStation ? StationNear : -1;
                if (near < 0 || StationProps.All[near].Use != StationUse.Ship) { stationLeaveOpen = false; return false; }
                return true;
            }
        }

        /// <summary>进空间站（STN-R30）：进游戏、打完一局回来、断线后重进，都是它。出现在指挥室。</summary>
        void GoStation()
        {
            int keep = mode;
            ReadDevStartRoom();
            mode = System.Array.IndexOf(ModeKeys, "station"); playingLevel = null; joinMsg = ""; stationLeaveOpen = false; landedSlot = ZoneId.None; landAt = new Vector2(-1f, -1f);
            Connect();
            mode = keep; stationRoom = "";   // 出现在哪一间只管这一次（Connect 里已经写进连接地址了）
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
            StationUse use; var thing = ThingNear(out use);
            if (use == StationUse.None) stationLeaveOpen = false;   // 走开了，面板就关
            // 走开了、走到了旁边另一件跟前，或者按背包键开了装备界面（两块面板不叠着开）：开着的那一块关上
            if (StationPanelOpen && (use != stationPanel || (StationThings()[stationPanel].YieldsToGear && gearOpen))) CloseStationPanel();
            if (StationPanelOpen) { StationThings()[stationPanel].Panel(w, h); return false; }
            if (gearOpen && gearFromStorage && use != StationUse.Storage) gearOpen = false;   // 从储物箱打开的装备界面：走开就关
            if (!gearOpen) gearFromStorage = false;
            string tip = thing != null && thing.Tip != null && !stationLeaveOpen && !gearOpen && !accountPanel && !Assembling ? thing.Tip() : "";   // 装备界面开着时不画提示条（原来压在背包下面的字上）；拼着的时候也不画（压在零件库上，屏幕上有“不拼了”）
            var r = TipRect(440f, h);
            if (tip.Length > 0 && ClayButton(r, tip)) StationInteract();   // 提示条点一下等于按 G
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

        /// <summary>游历产区时顶上写的：哪颗星球的第几号、是谁的（自己的写“我的产区”）。</summary>
        string VisitTop()
        {
            if (!landedSlot.Valid) return T("visiting a zone", "游历产区");
            bool loaded = zone != null && zone.Slot == landedSlot;
            string where = ZoneNaming.Shown(landedSlot, loaded ? zone.Name : "", cjkFont != null);   // 地主起了名字的写“名字（标准名字）”（STN-R70）
            return (colonyMine.Contains(landedSlot) || (zone != null && zone.Mine && zone.Slot == landedSlot) ? T("my zone: ", "我的产区：") : T("visiting: ", "游历：")) + where + VisitPowerNote();
        }

        float powerRestartEnd;   // 收到 PowerRestart（P0cApp.Render.cs）：电力系统重启到这一刻（Time.unscaledTime）
        /// <summary>游历时电不够（STN-R119.2“电力不足就显现出来”）：顶上跟一句发多少、用多少、几栋断电（地主关着的不算）。够用的时候什么都不写；重启的那几秒写“电力重启中”。</summary>
        string VisitPowerNote()
        {
            if (Time.unscaledTime < powerRestartEnd) return T("   power restarting", "   电力重启中");   // 重启的几秒里建筑都断电，不是电不够（Unity 第二十一次查看：写成“电力不足”让人误会）
            int dark = 0;
            foreach (var d in core.VisitDown) if ((d & BuildingDown.Unpowered) != 0 && (d & BuildingDown.SwitchedOff) == 0) dark++;
            if (dark == 0) return "";
            return T("   POWER SHORT: " + core.VisitSupply + " for " + core.VisitDemand + ", " + dark + " dark", "   缺电：发 " + core.VisitSupply + " 用 " + core.VisitDemand + "，" + dark + " 栋断电");   // 发电/用电；短一些，不出顶栏（Unity 第二十一次查看：长句溢出、折行）
        }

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
