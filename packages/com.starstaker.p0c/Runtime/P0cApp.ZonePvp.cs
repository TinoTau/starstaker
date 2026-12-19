// 产区 PvP 的入口和界面（设计文档 V0.27.6 第九十九节；测试期对面是代打）。
// 入口：空间站运输船的去向面板里多一块——选对手档案（OpponentProfiles，和自动对局工具同一张表）、每方几个人，
//   “我守”（代打来打我的产区）或“我攻”（打别人的产区；不能打自己的，TPL-R87；测试期可以让服务器生成一个假想玩家的产区）。连的是服务器房间 mode=pvp。
// 界面：左上角写攻守、离决战还有多久、外墙还立着几段、运输船的血；打完写谁赢、怎么赢的；
//   右边按键提示上方有两个按钮（r447 放在右下，压住了技能栏）（考虑手机，TPL-R30）：把运兵舱投到自己脚下（己方单位旁，TPL-R86）、守方让机器人从车间走出来（TPL-R85）。
using StarStaker.Sim;
using StarStaker.Sim.Net;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        string pvpSide = "att";   // 这一局我在哪一方：att 进攻、def 守
        int pvpFoe = 2, pvpParty = 1;   // 对手是哪一档（OpponentProfiles.All 里第几个；默认“熟练”）、每方几个人
        bool pvpTestNear;            // 测试用：进攻时船落在堡垒外 25 米（房间参数 set=，正式开服前和别的 set= 一起关）
        string pvpMsg = "";          // 生成测试产区没成时服务器回的话
        float pvpListAt = -100f;        // 上一次取产区归属名单的时刻（进攻别人的产区要知道哪几号有主人）
        bool podHereTap, podWorkshopTap;   // 这一帧按了“投运兵舱”“从车间出兵”的按钮（ReadInput 里发出去）

        bool ZonePvpMatch { get { return core.Rules != null && core.Rules.Pve.Pvp; } }
        bool PvpDefending { get { return core.Faction == core.Rules.Pve.Defenders; } }
        /// <summary>双船：产区 PvP 那一套上两边都乘船、都没有堡垒的那一种（第一百四十八节）。</summary>
        bool DualShipMatch { get { return ZonePvpMatch && core.Rules.Pve.ShipEachSide; } }
        /// <summary>战术小队：双船那一种再加旗、进场发升级道具、没有机器人（第一百五十五节）。</summary>
        bool SquadMatch { get { return DualShipMatch && core.Rules.Pve.PvpFlag; } }
        /// <summary>我这一方有运兵舱（小队没有）：没有就不画投舱的按钮和提示。</summary>
        bool PvpHasPods { get { int f = core.Faction >= 0 ? core.Faction : 0; return core.Rules != null && f < core.Rules.Factions.Length && core.Rules.Factions[f].HasPods; } }
        /// <summary>我这一方守着堡垒（产区 PvP 的守方）：看得到堡垒建筑那一条、能让机器人从车间走出来。双船里没有这样的一方。</summary>
        bool PvpHoldsFort { get { return PvpDefending && !core.Rules.Pve.ShipEachSide; } }

        /// <summary>连接地址里产区 PvP 的那一段（RoomQuery）。</summary>
        string ZonePvpQuery() { return "&zone=" + zone.Slot + "&side=" + pvpSide + "&foe=" + OpponentProfiles.All[pvpFoe].Name + "&party=" + pvpParty + PvpRosterQuery() + (pvpTestNear ? "&set=Pve.PvpTestLandingDist=25" : ""); }

        /// <summary>运输船去向面板里产区 PvP 的那一块。</summary>
        void ZonePvpMenu()
        {
            GUILayout.Space(6);
            GUILayout.Label(T("ZONE PvP (test period: the other side is bots)", "产区 PvP（测试期：对面是代打）"), big);
            PvpFoeAndParty();
            pvpTestNear = GUILayout.Toggle(pvpTestNear, (pvpTestNear ? T("[ON] ", "【开】") : T("[off] ", "【关】")) + T("test: when attacking, land 25 m from the fortress", "测试：进攻时落在堡垒外 25 米"), GUI.skin.button, GUILayout.Height(28));   // 画成按钮、前面写【开】【关】：默认的小勾太不显眼
            PvpRosterMenu();   // 编组：带哪些自己的机器人（P0cApp.RobotWorks.cs）
            if (GUILayout.Button(T("DEFEND MY ZONE vs bots", "我守：代打来打我的产区"), GUILayout.Height(36))) { pvpSide = "def"; FlyToZone(ZoneId.None, "pvp"); }
            // 进攻的是别人的产区（TPL-R87：不打自己的）。测试期没有别人的产区时，让服务器生成一个假想玩家的（/colony/test-rival，带 --test-data 才有）
            var others = new System.Collections.Generic.List<ZoneId>(colonyOther);
            others.Sort((a, b) => a.Planet != b.Planet ? a.Planet.CompareTo(b.Planet) : a.Number.CompareTo(b.Number));
            int open = 0;
            foreach (var slot in others)
            {
                int hours;
                // 封闭阶段（WLD-106）：刚换了主人的产区一个狂潮周期里不能打，写出来、不给按钮
                if (colonyClosed.TryGetValue(slot, out hours)) { GUILayout.Label(T("zone ", "产区 ") + slot + T(" is closed (it just changed hands): about ", " 封闭中（刚换了主人）：还有约 ") + hours + T(" h", " 小时"), small); continue; }
                open++;
                if (GUILayout.Button(T("ATTACK zone ", "我攻：打别人的产区 ") + slot, GUILayout.Height(34))) { pvpSide = "att"; FlyToZone(slot, "pvp"); }
            }
            if (open == 0 && GUILayout.Button(T("make another player's zone to attack (test)", "生成一个别的玩家的产区来打（测试用）"), GUILayout.Height(34)))
                StartCoroutine(Http("POST", "/colony/test-rival?" + IdentityQuery(), made => { pvpMsg = ""; pvpListAt = -100f; }, why => { pvpMsg = why; }));
            if (pvpMsg.Length > 0) GUILayout.Label(pvpMsg, small);
            GUILayout.Label(T("a zone with no outer wall standing cannot be fought over; the damage is saved; win an attack and the zone is yours", "外墙一段都不剩的产区开不了；打完损伤存进产区；我攻打赢了产区归你"), small);
        }

        /// <summary>对手档案、每方几个人（产区 PvP、双船的入口共用）；顺带隔一阵取一次产区归属名单和自己的机器人仓库。</summary>
        void PvpFoeAndParty()
        {
            if (Time.realtimeSinceStartup - pvpListAt > 15f) { pvpListAt = Time.realtimeSinceStartup; StartCoroutine(LoadColony()); WorksAsk("GET", "/robots", "", null); }
            GUILayout.Label(T("opponent profile", "对手档案"));
            var all = OpponentProfiles.All;
            for (int row = 0; row < all.Length; row += 3)   // 每排三个：六个排一排比面板宽（r447 在 Unity 里看到右端被切掉）
            {
                int n = Mathf.Min(3, all.Length - row); var names = new string[n]; var ids = new int[n];
                for (int k = 0; k < n; k++) { names[k] = T(all[row + k].Name, all[row + k].NameZh); ids[k] = row + k; }
                pvpFoe = Choice(names, ids, pvpFoe);
            }
            GUILayout.Label(T("players a side (bots fill the empty seats on yours)", "每方几个人（己方缺的由代打补）"));
            pvpParty = Choice(new[] { "1v1", "2v2", "3v3", "4v4" }, new[] { 1, 2, 3, 4 }, pvpParty);
        }

        // ---- 双船（第一百四十八节；TPL-R124“双船按产区来，只是排除堡垒建筑的条件……属性只显示数据，包括玩家表现”）----
        /// <summary>连接地址里双船的那一段（RoomQuery）：没有产区、没有攻守。</summary>
        string DualShipQuery() { return "&foe=" + OpponentProfiles.All[pvpFoe].Name + "&party=" + pvpParty + PvpRosterQuery(); }

        /// <summary>玩法表里选了双船时的那一块：说明、对手档案、每方几个人、编组运兵舱。</summary>
        void DualShipMenu()
        {
            // 一行一句：这块面板里的字不折行，写长了右边被切掉（r495 在 Unity 里看到）
            GUILayout.Label(T("DUAL SHIP (test period: the other side is bots)", "双船（测试期：对面是代打）"), big);
            GUILayout.Label(T("a ship and 100 robots in drop pods a side, no fortress", "两边各一艘运输船、100 台机器人，没有堡垒"), small);
            GUILayout.Label(T("win: destroy the enemy ship", "打掉对方的船就赢"), small);
            GUILayout.Label(T("minute 20: showdown, no respawns, wiped out first loses", "20 分钟进决战：不能复活，先被全灭的输"), small);
            GUILayout.Label(T("5 minutes into the showdown: a draw", "决战打满 5 分钟还没分出来：平局"), small);
            PvpFoeAndParty();
            PvpRosterMenu();   // 编组：带哪些自己的机器人（和产区 PvP 同一份）
        }

        // ---- 战术小队（第一百五十五节；TPL-R131“参照双船和归档内容，但需要把肉鸽和套装效果都加上”）----
        /// <summary>连接地址里小队的那一段：对手档案、每方几个人（没有机器人，不带名单）。</summary>
        string SquadQuery() { return "&foe=" + OpponentProfiles.All[pvpFoe].Name + "&party=" + pvpParty; }

        /// <summary>玩法表里选了战术小队时的那一块。</summary>
        void SquadMenu()
        {
            GUILayout.Label(T("TACTICAL SQUAD (test period: the other side is bots)", "战术小队（测试期：对面是代打）"), big);
            GUILayout.Label(T("a transport ship a side, no robots, a flag in the middle", "两边各一艘运输船，没有机器人，中场一面旗"), small);
            GUILayout.Label(T("win: destroy their ship, or hold the flag 10 minutes in total", "打掉对方的船，或累计占旗满 10 分钟就赢"), small);
            GUILayout.Label(T("minute 20: showdown, no respawns; 5 minutes later a draw", "20 分钟进决战：不能复活；再打 5 分钟算平局"), small);
            GUILayout.Label(T("15 roguelike elements each; your gear and its set effects apply", "进场每人 15 个肉鸽元素；穿的装备和套装效果都生效"), small);
            PvpFoeAndParty();
        }

        /// <summary>小队里占旗的时间（秒）：f 方累计占了多久。</summary>
        int FlagSec(int f) { var g = core.Growth; return g.FlagHeldSec != null && f >= 0 && f < g.FlagHeldSec.Length ? g.FlagHeldSec[f] : 0; }

        /// <summary>
        /// 小队：花升级道具的一排按钮（SQD-02；键盘是 1 到 6，这里给按钮，考虑手机）——上排升主武器的范围、速度、追踪，下排升副武器的。还有道具才画；决战以后照样能花。
        /// </summary>
        void SquadItemButtons()
        {
            var g = core.Growth;
            if (!SquadMatch || core.Entity < 0 || !g.Seen || g.UpgradeItems <= 0 || ZonePvpOver) return;
            string[] dims = { T("range", "范围"), T("speed", "速度"), T("track", "追踪") };
            // 标题带底板、够宽（r501 在 Unity 里看到：没有底板时压在深色背景上看不清，244 宽把“6）”截掉了）
            Panel(new Rect(8f, 170f, 340f, 22f));
            GUI.Label(new Rect(14f, 171f, 330f, 20f), T("roguelike elements ", "肉鸽元素 ") + g.UpgradeItems + T(": tap to spend (keys 1-6)", "：点一下升一级（键盘 1 到 6）"), inkBold);
            for (int k = 0; k < 6; k++)
            {
                var r = new Rect(12f + (k % 3) * 82f, 196f + (k / 3) * 28f, 78f, 24f);
                int have = g.Main != null && g.Sec != null ? (k < 3 ? g.Main[k] : g.Sec[k - 3]) : 0;
                Panel(r, Color.white);
                GUI.Label(r, (k < 3 ? T("main ", "主 ") : T("2nd ", "副 ")) + dims[k % 3] + " " + have, inkCentre);
                if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && r.Contains(Event.current.mousePosition))
                {
                    int nb = core.WriteUseElement(gearBuf, k % 3, k >= 3); NetSend(gearBuf, nb);
                    Event.current.Use();
                }
            }
        }

        /// <summary>双船里“我这一方”“对方”（观战的按 0 方看）。</summary>
        int DualMine { get { return core.Faction >= 0 ? core.Faction : core.Rules.Pve.Defenders; } }
        int DualFoe { get { var p = core.Rules.Pve; return DualMine == p.Attackers ? p.Defenders : p.Attackers; } }

        /// <summary>双船左上角那几行：地貌、决战、两艘船的血。</summary>
        void DualShipRows(ref float y, int leftSec)
        {
            var rules = core.Rules; var pv = core.Pve;
            Row(24f, ref y, 220f, SquadMatch ? T("squad", "战术小队") : T("dual ship", "双船"), rules.Landform.ToString());
            Row(24f, ref y, 220f, T("showdown", "决战"), pv.Phase == PvePhase.None ? T("waiting", "等人到齐") : leftSec > 0 ? T("in ", "还有 ") + Clock(leftSec) : T("NOW ", "不能复活 ") + Clock(PvpShowdownLeft()) + T(" left, then a draw", " 后平局"));
            Row(24f, ref y, 220f, T("our ship", "我们的船"), Mathf.CeilToInt(PvpShip01(DualMine) * 100f) + "%");
            Row(24f, ref y, 220f, T("their ship", "对方的船"), Mathf.CeilToInt(PvpShip01(DualFoe) * 100f) + "%");
            // 小队：第五行是旗（双船的第五行是机器人，在 PveHud 里）——我方、对方各累计占了多久，占满多少算赢；此刻谁在占写在后面
            if (SquadMatch)
            {
                var g = core.Growth; int need = Mathf.RoundToInt(rules.Squad.FlagHoldSec);
                Row(24f, ref y, 220f, T("flag", "占旗"), Clock(FlagSec(DualMine)) + " / " + Clock(FlagSec(DualFoe)) + T("  of ", "  满 ") + Clock(need) + (g.FlagHolder == DualMine ? T(" (ours)", " 我方在占") : g.FlagHolder == DualFoe ? T(" (theirs)", " 对方在占") : ""));
            }
        }

        /// <summary>双船打完那一行字：赢、输还是平局，怎么分出来的。</summary>
        string DualShipResult()
        {
            if (core.Pve.Phase == PvePhase.Draw) return T("DRAW: the showdown ran out (or both sides fell together)", "平局：决战到时没分出胜负（或双方同时全灭）");
            bool won = (core.Pve.Phase == PvePhase.Won) == (DualMine == core.Rules.Pve.Defenders);   // 这一套里“守方赢”就是 0 方赢
            bool ship = PvpShip01(won ? DualFoe : DualMine) <= 0f;
            bool flag = SquadMatch && !ship && FlagSec(won ? DualMine : DualFoe) >= Mathf.RoundToInt(core.Rules.Squad.FlagHoldSec);   // 小队：船都在、赢的一方占满了旗
            return won ? T("VICTORY: ", "胜利：") + (ship ? T("their ship was destroyed", "对方的运输船被打掉了") : flag ? T("we held the flag long enough", "我们占旗占满了") : T("they were wiped out in the showdown", "决战里对方被全灭"))
                : T("DEFEAT: ", "失败：") + (ship ? T("our ship was destroyed", "我们的运输船被打掉了") : flag ? T("they held the flag long enough", "对方占旗占满了") : T("we were wiped out in the showdown", "决战里我们被全灭"));
        }

        /// <summary>
        /// 双船打完以后结果下面：没有产区、什么都不存，只显示数据——两艘船各剩多少，和每个玩家的表现（TPL-R124）：哪一方、主武器、击毁（人、机器人、船都算）、倒下几次。
        /// 这些数快照里本来就有（计分牌用的同一份）；看不见的对方玩家没有数，就不列。
        /// </summary>
        void DualShipAfter(float w, float h)
        {
            float top = h * ResultTop;
            GUI.Label(new Rect(w * 0.5f - 290f, top + 66f, 580f, 22f), T("our ship ", "我们的船 ") + Mathf.CeilToInt(PvpShip01(DualMine) * 100f) + T("%    their ship ", "%    对方的船 ") + Mathf.CeilToInt(PvpShip01(DualFoe) * 100f) + "%"
                + (SquadMatch ? T("    flag ", "    占旗 ") + Clock(FlagSec(DualMine)) + " / " + Clock(FlagSec(DualFoe)) : ""), inkCentre);
            GUI.Label(new Rect(w * 0.5f - 290f, top + 90f, 580f, 22f), SquadMatch ? T("no zone is at stake: nothing is saved", "没有产区之争：什么都不存")
                : T("no zone is at stake: nothing is saved but your robots' repair kits and repairs", "没有产区之争：除了机器人用掉的修理包和要修的，什么都不存"), inkCentre);
            var rows = new System.Collections.Generic.List<string>();
            foreach (int f in new[] { DualMine, DualFoe })
                for (int id = 0; id < core.EntityCount; id++)
                {
                    RemoteEntity e;
                    if (!core.GetRemote(id, clockMs, out e) || e.Kind != EntityKind.Player || e.Faction != f) continue;
                    rows.Add((f == DualMine ? T("ours   ", "我方   ") : T("theirs ", "对方   ")) + (id == core.Entity ? T("you", "你") : "#" + id).PadRight(5) + core.Rules.UnitDefAt(e.Unit).Name.PadRight(12)
                        + T("  kills ", "  击毁 ") + e.Kills.ToString().PadLeft(3) + T("   downs ", "   倒下 ") + e.Deaths.ToString().PadLeft(3));
                }
            Panel(new Rect(w * 0.5f - 300f, top + 128f, 600f, 34f + rows.Count * 20f));
            GUI.Label(new Rect(w * 0.5f - 290f, top + 134f, 580f, 20f), T("every player this match", "这一局每个玩家的表现"), inkBold);
            for (int k = 0; k < rows.Count; k++) GUI.Label(new Rect(w * 0.5f - 290f, top + 156f + k * 20f, 580f, 20f), rows[k], ink);
        }

        /// <summary>对局里左上角那几行（PveHud）：攻守、决战、外墙、船。</summary>
        void ZonePvpRows(ref float y, int leftSec)
        {
            var rules = core.Rules; var pv = core.Pve;
            if (DualShipMatch) { DualShipRows(ref y, leftSec); return; }
            Row(24f, ref y, 220f, T("zone PvP", "产区 PvP"), (PvpDefending ? T("defending", "守方") : T("attacking", "进攻方")) + "  " + rules.Landform);
            Row(24f, ref y, 220f, T("showdown", "决战"), pv.Phase == PvePhase.None ? T("waiting", "等人到齐") : leftSec > 0 ? T("in ", "还有 ") + Clock(leftSec) : T("NOW ", "不能复活 ") + Clock(PvpShowdownLeft()) + T(" left", " 后守方赢"));
            int standing, total; PvpWalls(out standing, out total);
            Row(24f, ref y, 220f, T("outer walls", "外墙"), standing + " / " + total + T(" standing", " 段立着"));
            Row(24f, ref y, 220f, PvpDefending ? T("their ship", "对方的船") : T("our ship", "我们的船"), Mathf.CeilToInt(PvpShip01(rules.Pve.Attackers) * 100f) + "%");
        }

        float pvpShowdownAt = -1f;   // 这一局第一次看到“决战开始了”的时刻（本机的钟；服务器不单独下发决战还剩多久）
        /// <summary>决战还剩几秒（到点守方赢，TPL-R99）：从本机第一次看到决战开始算起，是个大概的数。</summary>
        int PvpShowdownLeft()
        {
            if (pvpShowdownAt < 0f) pvpShowdownAt = Time.realtimeSinceStartup;
            return Mathf.Max(0, Mathf.CeilToInt(core.Rules.Pve.PvpShowdownSec - (Time.realtimeSinceStartup - pvpShowdownAt)));
        }

        /// <summary>守方的外墙：还立着几段、一共几段（胜负只看它，TPL-R12）。</summary>
        void PvpWalls(out int standing, out int total)
        {
            standing = total = 0;
            var t = core.Terrain; var pv = core.Pve;
            if (t == null || !t.HasFort || pv.FortBuilding01 == null) return;
            for (int k = 0; k < pv.FortBuilding01.Length && k < t.FortBuildings; k++)
            {
                if (t.Fort.Units[k].Class != PartClass.Wall || t.FortBuildingIsNative(k)) continue;
                total++; if (pv.FortBuilding01[k] > 0f) standing++;
            }
        }

        /// <summary>faction 那一方运输船的血（0 到 1；找不到就是被打掉了）。产区 PvP 只有进攻方有船，双船每方一艘。</summary>
        float PvpShip01(int faction)
        {
            for (int id = 0; id < core.EntityCount; id++) { RemoteEntity e; if (core.GetRemote(id, clockMs, out e) && e.Unit == MatchRuleSet.UnitShip && e.Faction == faction) return e.Shield01; }
            return 0f;
        }

        /// <summary>打完那一行字：我这一方赢了没有、怎么分出来的。</summary>
        string ZonePvpResult()
        {
            if (DualShipMatch) return DualShipResult();
            bool defendersWon = core.Pve.Phase == PvePhase.Won, mine = defendersWon == PvpDefending;
            int standing, total; PvpWalls(out standing, out total);
            string how = defendersWon ? (PvpShip01(core.Rules.Pve.Attackers) <= 0f ? T("the attackers' ship was destroyed", "进攻方的运输船被打掉了") : T("the attackers were wiped out or ran out of time in the showdown", "决战里进攻方被全灭，或者到点没拿下"))
                : (standing == 0 ? T("every outer wall is down", "外墙全部被毁") : T("the defenders were wiped out in the showdown", "决战里守方被全灭"));
            return (mine ? T("VICTORY: ", "胜利：") : T("DEFEAT: ", "失败：")) + how;
        }

        string pvpAfterMsg = "";   // 打完以后放弃接管的回话
        bool pvpAbandoned;

        /// <summary>
        /// 打完以后结果下面的一行和一个按钮（结算，第一百零九节）：损伤存回了产区；我是进攻方并且赢了——这块产区当场归我，
        /// 可以点“放弃接管”（产区变成无主，旧档 D-W10）；守方赢、或者进攻的是代打——产区还是地主的。内置的那一座什么都不存。
        /// </summary>
        void ZonePvpAfter(float w, float h)
        {
            if (DualShipMatch) { DualShipAfter(w, h); return; }
            bool defendersWon = core.Pve.Phase == PvePhase.Won, real = zone != null && zone.Slot.Valid && pveZone;
            var r = new Rect(w * 0.5f - 290f, h * ResultTop + 66f, 580f, 22f);
            if (!real) { GUI.Label(r, T("built-in fortress: nothing is saved", "内置的堡垒：什么都不存"), inkCentre); return; }
            if (defendersWon || PvpDefending)
            {
                GUI.Label(r, defendersWon ? T("the zone stays with its landlord; the damage is saved", "产区还是地主的；损伤存进了产区")
                    : T("test period: bots do not take the zone over; it is still yours, the damage is saved", "测试期：代打不接管，产区还是你的；损伤存进了产区"), inkCentre);
                return;
            }
            if (pvpAbandoned) { GUI.Label(r, T("you gave the zone up: it has no owner now", "你放弃了接管：这块产区现在没有主人"), inkCentre); return; }
            GUI.Label(r, T("zone ", "产区 ") + zone.Slot + T(" is yours now, damage and all", " 现在归你了（连同打出来的损伤）") + (pvpAfterMsg.Length > 0 ? "  " + pvpAfterMsg : ""), inkCentre);
            if (GUI.Button(new Rect(w * 0.5f - 150f, h * ResultTop + 92f, 300f, 30f), T("give it up (the zone becomes unowned)", "放弃接管（产区变成无主）")))
                StartCoroutine(Http("POST", "/colony/pvp-abandon?" + IdentityQuery() + "&planet=" + zone.Slot.PlanetName + "&number=" + zone.Slot.Number,
                    ok => { pvpAbandoned = true; pvpListAt = -100f; }, why => { pvpAfterMsg = T("(too late to give it up)", "（过了时限，放弃不了）"); }));
        }

        /// <summary>对局里的两个按钮：投运兵舱到脚下；守方从车间出兵。决战以后没有（运兵舱作废）。</summary>
        void ZonePvpButtons(float w, float h)
        {
            var pv = core.Pve;
            ZonePvpSpawnPick(w, h);
            SquadItemButtons();
            if (!ZonePvpMatch || !PvpHasPods || core.Entity < 0 || pv.Phase != PvePhase.Swarm || pv.TicksLeft <= 0) return;   // 小队没有运兵舱：没有投舱的按钮
            // 两个按钮的下沿在 h-342：不压按键提示框上面那行“拖框、双击：选机器人”（h-322；r453 在 Unity 里看到压住了）
            string left = T("  (charges ", "（还能投 ") + pv.PodWaiting + T(")", " 次）");
            if (GUI.Button(new Rect(w - 276f, h - 420f, 264f, 36f), T("drop a pod here (B)", "把运兵舱投到我脚下（B）") + left)) podHereTap = true;
            if (PvpHoldsFort && GUI.Button(new Rect(w - 276f, h - 378f, 264f, 36f), T("robots walk out of the workshop", "机器人从车间走出来") + left)) podWorkshopTap = true;
        }

        /// <summary>
        /// 选复活点（TPL-R80“给几个固定的复活点，避免被堵”）：己方有不止一个复活点时（进攻方船边三个），一排按钮“自动、1、2、3”；
        /// 活着时小小一排在左上面板下面，倒下等复活时放大到屏幕中间。和战术小队选出生点同一条消息（CSpawn）；“自动”是去附近对方最少的那个。
        /// </summary>
        void ZonePvpSpawnPick(float w, float h)
        {
            var g = core.Growth;
            if (!ZonePvpMatch || core.Entity < 0 || !g.Seen || g.SpawnPoints == null || g.SpawnPoints.Length < 2) return;
            var pv = core.Pve;
            if (pv.Phase != PvePhase.Swarm || pv.TicksLeft <= 0) return;   // 决战以后不能复活
            bool dead = !core.Alive; int n = g.SpawnPoints.Length + 1;
            float bw = dead ? 110f : 58f, bh = dead ? 36f : 24f, sx = dead ? w * 0.5f - bw * n * 0.5f : 12f, sy = dead ? h * 0.5f + 30f : 142f;
            if (dead) GUI.Label(new Rect(w * 0.5f - 220f, sy - 24f, 440f, 20f), T("choose where to respawn", "选复活点（被堵了就换一个）"), inkCentre);
            for (int k = 0; k < n; k++)
            {
                int point = k == 0 ? -1 : k - 1;
                var r = new Rect(sx + k * bw, sy, bw - 4f, bh);
                Panel(r, point == g.SpawnChoice ? new Color(0.75f, 0.95f, 0.78f) : Color.white);
                GUI.Label(r, k == 0 ? T("auto", "自动") : (dead ? T("point ", "复活点 ") : "") + k, inkCentre);
                if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && r.Contains(Event.current.mousePosition))
                {
                    int nb = core.WriteSpawnChoice(gearBuf, point < 0 ? Simulation.AutoSpawn : point); NetSend(gearBuf, nb);
                    Event.current.Use();
                }
            }
        }

        /// <summary>运兵舱没投出来是为什么（服务器回的原因，Simulation.Refused*）：一种原因一句话——原来不分原因只有一句，按了 B 没反应时看不出是哪一种（r495 在 Unity 里碰到两次）。</summary>
        string PodRefusedWhy(int why)
        {
            switch (why)
            {
                case Simulation.RefusedNoCharge: return T("no pod charge left: wait for the next one", "运兵舱还没充好：等下一次");
                case Simulation.RefusedNoUnits: return T("no robots left to drop", "机器人已经投完了");
                case Simulation.RefusedZone: return T("pods cannot drop inside the fortress walls", "围墙里面不能投运兵舱");
                case Simulation.RefusedBlocked: return T("that spot is blocked (wall, cover, cliff): drop on open ground", "落点被墙、掩体或地形挡住了：换一块空地");
                default: return T("pods drop only next to your own players or robots", "运兵舱要投在己方的人或机器人旁");
            }
        }

        /// <summary>产区 PvP、双船打完了（结算画面出来了）：人不能再动，鼠标放开、点得到 leave；左下的“无敌”也不写了。</summary>
        bool ZonePvpOver { get { if (!ZonePvpMatch) return false; var ph = core.Pve.Phase; return ph == PvePhase.Won || ph == PvePhase.Lost || ph == PvePhase.TimeUp || ph == PvePhase.Draw; } }

        /// <summary>每帧（ReadInput）：把按钮按下的那一下发出去。</summary>
        void ZonePvpSend()
        {
            if (!podHereTap && !podWorkshopTap) return;
            // 人在指挥室、设施屋里时“投到我脚下”投不了（屋里的人不算在场的己方单位）：说一句，不发（2026-12-19 在 Unity 里按了没反应、也没提示）
            if (ZonePvpMatch && podHereTap && !podWorkshopTap && (InCommandRoom || IndoorRoom >= 0)) Feed(T("you are indoors: go out through the door before dropping a pod at your feet", "人在屋里，投不了运兵舱：先从大门出去"));
            else if (ZonePvpMatch && core.Entity >= 0) { int n = core.WriteBeacon(sendBuf, podWorkshopTap ? Simulation.FromWorkshop : core.Predicted.Pos); NetSend(sendBuf, n); }
            podHereTap = podWorkshopTap = false;
        }
    }
}
