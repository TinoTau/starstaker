// 空间站与产区之间坐运输船来回（V0.27.5 第十六节，STN-R33 至 R38；WLD-04、48、49、61、62）。第一步：最短的一条路——
// 机库上船 → 过场 → 落在自己产区堡垒外面的空地上（游历）；走回船边按 G → 过场 → 回空间站的指挥室。
// 从空间站直接开主动 PvE 对局：过场之后出现在指挥室里开战；人在自己产区的指挥室里也能开。
// 过场现在只是一块写着字的黑幕加一艘飞过去的方块船（占位，美术以后再做）；宇宙、轨道、选星球是后面几步。
using StarStaker.Sim;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        const float TravelMinSec = 2.5f;   // 占位：过场最短放多久（连得快也不一闪而过，WLD-14 的做法）
        string travelNote;                 // 正在放的过场上写的字；null 是没在放
        float travelStart, travelUntil;

        /// <summary>开始一段过场：从现在起到连上新房间、且至少放满 TravelMinSec 为止。</summary>
        void BeginTravel(string note) { travelNote = note; travelStart = Time.realtimeSinceStartup; travelUntil = travelStart + TravelMinSec; }

        /// <summary>过场还在放（连接中，或者还没放满最短时长）。放完自己收掉。</summary>
        bool Travelling
        {
            get
            {
                if (travelNote == null) return false;
                if (travelJoining) return true;   // 还在取产区的数据（这时候还没开始连）：过场照样放着
                if (phase == Phase.Menu || phase == Phase.Lost) { travelNote = null; return false; }   // 没连上：不挡着出错的提示
                if (phase == Phase.Connecting || Time.realtimeSinceStartup < travelUntil) return true;
                travelNote = null; return false;
            }
        }

        /// <summary>过场的画面：黑幕、一行字、一艘从左飞到右的方块船。</summary>
        void TravelOverlay(float w, float h)
        {
            ClayStyles();
            var old = GUI.color;
            GUI.color = new Color(0.02f, 0.03f, 0.06f, 1f); GUI.DrawTexture(new Rect(0f, 0f, w, h), Texture2D.whiteTexture);
            float t = Mathf.Repeat((Time.realtimeSinceStartup - travelStart) / TravelMinSec, 1f);
            GUI.color = new Color(0.60f, 0.68f, 0.80f, 1f); GUI.DrawTexture(new Rect(w * (0.1f + 0.8f * t) - 30f, h * 0.5f - 8f, 60f, 16f), Texture2D.whiteTexture);
            GUI.color = new Color(0.45f, 0.85f, 1f, 1f); GUI.DrawTexture(new Rect(w * (0.1f + 0.8f * t) - 46f, h * 0.5f - 3f, 14f, 6f), Texture2D.whiteTexture);
            GUI.color = old;
            var r = new Rect(w * 0.5f - 300f, h * 0.5f + 40f, 600f, 34f);
            Panel(r); GUI.Label(r, travelNote, inkCentre);
        }

        /// <summary>
        /// 从空间站的运输船去自己的产区（去向面板最上面的两个按钮）：modeKey 是 visit（落在产区里游历、经营）或 pve（直接开一局主动 PvE，STN-R37）。
        /// 断开空间站，照“我的产区”那条路连（JoinMyZone）。
        /// </summary>
        void FlyToMyZone(string modeKey)
        {
            if (modeKey == "pve" && SummonFirst(PveQuery("&zone=" + (homeSlot.Valid ? homeSlot.ToString() : "mine")))) { stationLeaveOpen = false; return; }   // 有队友：先召集，人还在站里（P0cApp.Summon.cs）
            FlyToZone(ZoneId.None, modeKey);
        }

        /// <summary>去一个有主人的产区。slot：哪一号（在轨道上挑的，可能是别人的——只能游历）；None 是自己选中的那一个（homeSlot，没选过就是最早得到的）。</summary>
        void FlyToZone(ZoneId slot, string modeKey)
        {
            zoneWant = slot; pvpAbandoned = false; pvpAfterMsg = "";
            LeaveStationQuietly();
            if (phase == Phase.Playing) { zonePvpOpen = false; SaveStats(); NetClose(); phase = Phase.Menu; status = ""; }   // 从产区指挥室出发（STN-R113：产区 PvP 也挂在产区指挥台上）：先离开这个产区
            BeginTravel(modeKey == "pvp" ? (pvpSide == "def" ? T("transport ship: back to your zone... into the command room: attackers are coming", "运输船：赶回产区……传送进指挥室：进攻方要来了")
                    : T("transport ship: through subspace... landing on the attackers' ground outside the fortress", "运输船：穿过亚空间……降落在堡垒外的进攻方落点"))
                : modeKey == "pve"
                ? T("transport ship: through subspace to the sky above your zone... teleporting into the command room", "运输船：穿过亚空间，抵达产区上空……传送进指挥室")
                : T("transport ship: leaving the hangar... through subspace... landing in your zone", "运输船：离开机库……穿过亚空间……降落在产区"));
            mode = System.Array.IndexOf(ModeKeys, modeKey); pveZone = true; playingLevel = null; joinMsg = "";
            landedSlot = ZoneId.None;   // 取回产区以后才知道是哪一号（JoinMyZone）
            StartCoroutine(FlyJoin());
        }

        bool travelJoining;   // 去产区：取产区数据的那一小段（取完了开始连，或者没取到回到出错的提示）
        System.Collections.IEnumerator FlyJoin() { travelJoining = true; yield return JoinMyZone(); travelJoining = false; zoneBackNext = -1; backNext = false; }   // 没连上（joinMsg）：别让下一次不相干的连接以为是从游历开的 PvE

        /// <summary>占领无主产区时站在运输船旁（船边按 G 把背包里的素材都投进去，TPL-R20）。</summary>
        bool AtClaimShip { get { return core.Rules != null && core.Rules.Pve.Ship && core.Rules.Pve.Warehouse /* 产区 PvP 的船不收素材 */ && core.Terrain != null && core.Entity >= 0 && core.Alive && core.Terrain.AtShip(core.Predicted.Pos); } }
        // 占领无主产区的那一局（Pve.Ship）：船是场上一个打得着的单位，照单位画（有血条），不画停着的那艘、也没有上船的菜单
        /// <summary>这一局是坐运输船来的（游历产区）：船停在 Terrain.ShipLanding，走回船边或港口才能走（STN-R35）。</summary>
        bool CameByShip { get { return core.Rules != null && core.Rules.ArriveByShip && !core.Rules.Pve.Ship && core.Terrain != null && core.Terrain.ShipLandingKind != ShipLandingKind.None; } }
        /// <summary>自己的那艘船停在哪（STN-R51：各有各的船，只看得到自己的）：低空飞行时自己挑了落点就按挑的，否则是产区自动定的那一处。和服务器用的是同一个函数。</summary>
        ShipSpot MyShip
        {
            get
            {
                if (landNear && landAt.x >= 0f) { Vec2 near = core.Terrain.NearestLanding(new Vec2(landAt.x, landAt.y), StarStaker.Sim.Terrain.TestLandingReach); landAt = new Vector2(near.X, near.Z); landNear = false; }   // 测试开关：到了产区、有了场地才算得出来，算一次
                return core.Terrain.SpotFor(new Vec2(landAt.x, landAt.y), landAt.x >= 0f);
            }
        }
        bool AtZoneShip { get { return CameByShip && core.Entity >= 0 && core.Alive && MyShip.Near(core.Predicted.Pos); } }
        bool AtZonePort { get { return CameByShip && core.Entity >= 0 && core.Alive && core.Terrain.AtPort(core.Predicted.Room, core.Predicted.Pos, core.Predicted.Y); } }

        /// <summary>人在自己产区的指挥室里、没站在储物箱和传送门跟前：可以在这里开一局主动 PvE（STN-R37）。</summary>
        bool CanStartPveHere { get { return CameByShip && pveZone && zone != null && zone.Mine && InCommandRoom && CommandHint() == null; } }   // 每一间指挥室都能开菜单（STN-R79）；第一间里站在储物箱、传送门跟前时 G 是用它们

        /// <summary>每帧：画停在落点的运输船（占位方块，和机库里的一样）。</summary>
        void RenderZoneShip()
        {
            if (!CameByShip || core.Terrain == null) return;
            var ship = MyShip; Vec2 at = ship.Pos;
            float y = ship.Kind == ShipLandingKind.Port ? core.Terrain.FortRooms[core.Terrain.PortRoom].DeckY : GroundY(at.X, at.Z);   // 落在港口：停在高台的台面上
            view.DrawParkedShip(new Vector3(at.X, y, at.Z), ship.Yaw, ship.Kind == ShipLandingKind.Wild);   // 落在沼泽森林里的沾着泥浆和树枝（NPC-34）
        }

        bool zonePveOpen;   // 指挥室里“开启主动 PvE 对局”的选择面板开着
        bool zoneShipOpen;  // 进了运输船：选去哪的面板开着（STN-R40）

        /// <summary>
        /// 产区里的交互键 G：站在运输船边、或在港口里——坐船回空间站（STN-R35、R38）；
        /// 在指挥室里——打开选择面板（STN-R37、R39）：开启主动 PvE 对局，或者管理这个产区（STN-R67.2），面板开着时 1 至 5 选文明等级、Z X C 选代打队友、回车开始、G 或 Esc 关上。
        /// </summary>
        void ZoneShipKeys(UnityEngine.InputSystem.Keyboard kb, bool interact)
        {
            if (zoneDeskHere)   // 管理这个产区的面板（P0cApp.ZoneDesk.cs）：走出指挥室、再按 G、Esc 都关
            {
                if (!CanStartPveHere || interact || EscPressed(kb)) { zoneDeskHere = false; DeskClosed(); }
                return;
            }
            if (zonePvpOpen)   // 产区 PvP 那一块（P0cApp.Consoles.cs，STN-R113）
            {
                if (!CanStartPveHere || interact || EscPressed(kb)) zonePvpOpen = false;
                return;
            }
            if (zonePveOpen)
            {
                if (!CanStartPveHere || interact || EscPressed(kb)) { zonePveOpen = false; return; }
                if (kb == null) return;   // 触屏：面板里的选项点按钮
                if (kb.digit1Key.wasPressedThisFrame) pveCiv = 1; else if (kb.digit2Key.wasPressedThisFrame) pveCiv = 2; else if (kb.digit3Key.wasPressedThisFrame) pveCiv = 3;
                else if (kb.digit4Key.wasPressedThisFrame) pveCiv = 4; else if (kb.digit5Key.wasPressedThisFrame) pveCiv = 5;
                if (kb.zKey.wasPressedThisFrame) pveMates = 0; else if (kb.xKey.wasPressedThisFrame) pveMates = 1; else if (kb.cKey.wasPressedThisFrame) pveMates = 3;
                if (kb.enterKey.wasPressedThisFrame) StartZonePve();
                return;
            }
            if (zoneShipOpen)
            {
                // 在运输船里（STN-R40）：1 低空、2 进入行星轨道、3 快速回到空间站；G 或 Esc 下船
                if (!(AtZoneShip || AtZonePort) || interact || EscPressed(kb)) { zoneShipOpen = false; return; }
                if (kb == null) return;   // 触屏：面板里的选项点按钮
                if (kb.digit1Key.wasPressedThisFrame && landedSlot.Valid) { zoneShipOpen = false; SpaceFromZone(true); return; }
                if (kb.digit2Key.wasPressedThisFrame) { zoneShipOpen = false; SpaceFromZone(); return; }
                if (kb.digit3Key.wasPressedThisFrame) { zoneShipOpen = false; LeaveMatch(); }
                if (kb.digit4Key.wasPressedThisFrame && CanClaimHere) { zoneShipOpen = false; StartCoroutine(ClaimZone()); }
                return;
            }
            if (!interact) return;
            if (AtZoneShip || AtZonePort) zoneShipOpen = true;   // 按 G 是进入运输船，再选去哪（STN-R40）
            else if (CanStartPveHere) zonePveOpen = true;
        }

        /// <summary>从自己产区的游历里开的 PvE：离开时回到哪一种玩法（游历的那个 ModeKeys 序号；-1 不是这样开的）。zoneBackNext 是下一次连接要带上的。</summary>
        int zoneBackMode = -1, zoneBackNext = -1;

        /// <summary>离开从产区游历里开的 PvE（STN-R87）：断开，照原来进游历的那条路回同一个产区（船停在原来的落点）。</summary>
        void BackToZoneVisit()
        {
            int back = zoneBackMode; zoneBackMode = -1;
            SaveStats(); NetClose(); phase = Phase.Menu; status = "";
            BeginTravel(T("back to your zone", "回到自己的产区游历"));
            mode = back; pveCase = 0; playingLevel = null; joinMsg = ""; backNext = true;
            StartCoroutine(FlyJoin());
        }

        /// <summary>从自己产区的指挥室开一局主动 PvE（按面板里选的文明等级、代打队友）：断开游历，照“我的产区开 PvE”那条路连。</summary>
        void StartZonePve()
        {
            zonePveOpen = false; pveCase = 0;
            if (SummonFirst(PveQuery("&zone=" + zone.Slot))) return;   // 有队友：先召集，人还在产区里（P0cApp.Summon.cs）
            zoneBackNext = mode;   // 打完、点 leave：回到这个产区的游历（STN-R87“从自己产区开的 PvE 离开是回产区进行游历”）
            SaveStats(); NetClose(); phase = Phase.Menu; status = "";
            BeginTravel(T("command room: starting a PvE match in your zone", "指挥室：在自己的产区开启主动 PvE 对局"));
            mode = System.Array.IndexOf(ModeKeys, "pve"); pveZone = true; playingLevel = null; joinMsg = "";
            StartCoroutine(FlyJoin());
        }

        /// <summary>屏幕上方正中的一行通知（Notice 设的；登记的回答、被别人占领时的提醒、护盾值已满）。</summary>
        void DrawNotice(float w)
        {
            if (zoneNotice.Length == 0 || Time.realtimeSinceStartup >= zoneNoticeUntil) return;
            float half = Mathf.Min(330f, w * 0.5f - 258f);   // 不伸到右上角的联网数据底下（Unity 第四十七次查看）
            var note = new Rect(w * 0.5f - half, Mathf.Max(70f, topColumnBottom + 44f), half * 2f, 34f);   // 在顶部那一栏和它下面的按钮下面（Unity 第二十五次查看：PvE 里被“兑换建筑”按钮挡住）
            Panel(note); FitLabel(note, zoneNotice, inkCentre);
        }

        /// <summary>产区里的提示与面板：走到船边、在港口里、站在指挥室里能做什么；指挥室里开 PvE 的选择面板。</summary>
        void ZoneShipHud(float w, float h)
        {
            if (!CameByShip) { ClayStyles(); DrawNotice(w); return; }   // 不是坐船来的（PvE 对局等）也写正中那一行通知（“护盾值已满”，STN-R123.2）
            ClayStyles();
            if (groundPlacer != null) { GroundPlaceHud(w, h); return; }
            FriendBuildHud(w, h);   // 在好友的产区里：“帮好友建造”（STN-R72.1）
            if (zoneDeskHere && CanStartPveHere) { if (ZoneDeskGui(w, h)) zoneDeskHere = false; return; }
            if (zonePvpOpen && CanStartPveHere) { ZonePvpConsole(w, h); return; }
            if (zonePveOpen && CanStartPveHere)
            {
                var box = new Rect(w * 0.5f - 230f, h * 0.5f - 120f, 460f, 336f);
                Panel(box);
                GUI.Label(new Rect(box.x, box.y + 8f, box.width, 24f), T("start a PvE match in your zone", "在自己的产区开启主动 PvE 对局"), inkCentre);
                GUI.Label(new Rect(box.x + 20f, box.y + 40f, 200f, 22f), T("civilisation level (keys 1-5)", "文明等级（按 1 至 5）"), ink);
                for (int k = 1; k <= 5; k++)
                    if (GUI.Toggle(new Rect(box.x + 20f + (k - 1) * 84f, box.y + 64f, 80f, 30f), pveCiv == k, (pveCiv == k ? "● " : "") + T("civ ", "文明 ") + k, GUI.skin.button) && pveCiv != k) pveCiv = k;
                GUI.Label(new Rect(box.x + 20f, box.y + 104f, 300f, 22f), T("bot teammates (keys Z X C)", "代打队友（按 Z、X、C）"), ink);
                string[] names = { T("alone", "一个人"), T("1 bot", "1 个代打"), T("3 bots", "3 个代打") }; int[] counts = { 0, 1, 3 };
                for (int k = 0; k < 3; k++)
                    if (GUI.Toggle(new Rect(box.x + 20f + k * 140f, box.y + 128f, 136f, 30f), pveMates == counts[k], (pveMates == counts[k] ? "● " : "") + names[k], GUI.skin.button) && pveMates != counts[k]) pveMates = counts[k];
                if (GUI.Button(new Rect(box.x + 20f, box.y + 180f, 270f, 40f), T("START (Enter)", "开始（回车）"))) StartZonePve();
                if (GUI.Button(new Rect(box.x + 300f, box.y + 180f, 140f, 40f), T("cancel (G / Esc)", "取消（G 或 Esc）"))) zonePveOpen = false;
                // 管理当前这个产区（STN-R67.2“在产区指挥室里只能管理当前产区”）
                if (GUI.Button(new Rect(box.x + 20f, box.y + 230f, 420f, 40f), T("MANAGE THIS ZONE (repair, power, build)", "管理这个产区（维修、供电、建造）"))) OpenZoneDeskHere();
                // 产区 PvP（STN-R113“pve对局和产区PvP 接到……产区指挥台上”）：我守、我攻，和空间站作战台同一块
                if (GUI.Button(new Rect(box.x + 20f, box.y + 278f, 420f, 40f), T("ZONE PvP (defend this zone, or attack another)", "产区 PvP（守这个产区，或者去攻别人的）"))) { zonePveOpen = false; zonePvpOpen = true; }
                return;
            }
            if (zoneShipOpen && (AtZoneShip || AtZonePort))
            {
                bool claim = CanClaimHere;
                var box = new Rect(w * 0.5f - 230f, h * 0.5f - 130f, 460f, claim ? 308f : 260f);
                Panel(box);
                GUI.Label(new Rect(box.x, box.y + 8f, box.width, 24f), T("in the transport ship: where to?", "运输船里：去哪里？"), inkCentre);
                float bx = box.x + 30f, bw = box.width - 60f, by = box.y + 44f;
                // 低空（STN-R40、R49）：自己开着船贴着地表飞，飞越荒野去邻近的产区，找空地或者港口降落。只在木卫三上的产区有（测试场景不在星球上）
                if (!landedSlot.Valid) GUI.Label(new Rect(bx, by, bw, 40f), T("1  low altitude: this test scene is not on a planet", "1  低空：这个测试场景不在星球上"), inkCentre);
                else if (GUI.Button(new Rect(bx, by, bw, 40f), T("1  low altitude: fly over the wilds to a neighbouring zone", "1  低空：自己开船飞越荒野，去邻近的产区"))) { zoneShipOpen = false; SpaceFromZone(true); return; }
                if (GUI.Button(new Rect(bx, by + 48f, bw, 40f), T("2  planetary orbit: fly over the zones and pick one to land on", "2  进入行星轨道：高空飞越多个产区，挑一个降落"))) { zoneShipOpen = false; SpaceFromZone(); return; }
                if (GUI.Button(new Rect(bx, by + 96f, bw, 40f), T("3  back to the space station", "3  快速回到空间站"))) { zoneShipOpen = false; LeaveMatch(); return; }
                // 无主产区（STN-R51）：不能直接占领，在船边向空间站登记
                if (claim && GUI.Button(new Rect(bx, by + 144f, bw, 40f), T("4  register with the station: claim this empty zone", "4  向空间站登记：占领这个无主产区"))) { zoneShipOpen = false; StartCoroutine(ClaimZone()); return; }
                if (GUI.Button(new Rect(bx, by + (claim ? 192f : 144f), bw, 40f), T("leave the ship (G / Esc)", "下船（G 或 Esc）"))) zoneShipOpen = false;
                return;
            }
            DrawNotice(w);
            var mine = MyShip.Kind;
            string where = mine == ShipLandingKind.Port ? T(" (parked on the port deck)", "（停在港口的高台上）")
                : mine == ShipLandingKind.Wild ? T(" (the zone is built up: parked in the swamp at its edge)", "（产区建满了：停在边上的沼泽森林里）") : "";
            string tip = AtZoneShip ? T("G: board the transport ship", "G：进入运输船") + where
                : AtZonePort ? T("port: G boards the transport ship", "港口：G 进入运输船")
                : CanStartPveHere ? T("G: command room menu (start a PvE match, manage this zone)", "G：指挥室菜单（开启主动 PvE 对局、管理这个产区）") : null;
            if (tip == null || LooseCarrying) return;   // 抬着建筑时下面是它的按钮
            var r = TipRect(520f, h);
            Panel(r); GUI.Label(r, tip, inkCentre);
        }
    }
}
