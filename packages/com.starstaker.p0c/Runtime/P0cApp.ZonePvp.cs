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

        /// <summary>连接地址里产区 PvP 的那一段（RoomQuery）。</summary>
        string ZonePvpQuery() { return "&zone=" + zone.Slot + "&side=" + pvpSide + "&foe=" + OpponentProfiles.All[pvpFoe].Name + "&party=" + pvpParty + PvpRosterQuery() + (pvpTestNear ? "&set=Pve.PvpTestLandingDist=25" : ""); }

        /// <summary>运输船去向面板里产区 PvP 的那一块。</summary>
        void ZonePvpMenu()
        {
            if (Time.realtimeSinceStartup - pvpListAt > 15f) { pvpListAt = Time.realtimeSinceStartup; StartCoroutine(LoadColony()); WorksAsk("GET", "/robots", "", null); }
            GUILayout.Space(6);
            GUILayout.Label(T("ZONE PvP (test period: the other side is bots)", "产区 PvP（测试期：对面是代打）"), big);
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
            pvpTestNear = GUILayout.Toggle(pvpTestNear, (pvpTestNear ? T("[ON] ", "【开】") : T("[off] ", "【关】")) + T("test: when attacking, land 25 m from the fortress", "测试：进攻时落在堡垒外 25 米"), GUI.skin.button, GUILayout.Height(28));   // 画成按钮、前面写【开】【关】：默认的小勾太不显眼
            PvpRosterMenu();   // 编组：带哪些自己的机器人（P0cApp.RobotWorks.cs）
            if (GUILayout.Button(T("DEFEND MY ZONE vs bots", "我守：代打来打我的产区"), GUILayout.Height(36))) { pvpSide = "def"; FlyToZone(ZoneId.None, "pvp"); }
            // 进攻的是别人的产区（TPL-R87：不打自己的）。测试期没有别人的产区时，让服务器生成一个假想玩家的（/colony/test-rival，带 --test-data 才有）
            var others = new System.Collections.Generic.List<ZoneId>(colonyOther);
            others.Sort((a, b) => a.Planet != b.Planet ? a.Planet.CompareTo(b.Planet) : a.Number.CompareTo(b.Number));
            foreach (var slot in others)
                if (GUILayout.Button(T("ATTACK zone ", "我攻：打别人的产区 ") + slot, GUILayout.Height(34))) { pvpSide = "att"; FlyToZone(slot, "pvp"); }
            if (others.Count == 0 && GUILayout.Button(T("make another player's zone to attack (test)", "生成一个别的玩家的产区来打（测试用）"), GUILayout.Height(34)))
                StartCoroutine(Http("POST", "/colony/test-rival?" + IdentityQuery(), made => { pvpMsg = ""; pvpListAt = -100f; }, why => { pvpMsg = why; }));
            if (pvpMsg.Length > 0) GUILayout.Label(pvpMsg, small);
            GUILayout.Label(T("a zone with no outer wall standing cannot be fought over; the damage is saved; win an attack and the zone is yours", "外墙一段都不剩的产区开不了；打完损伤存进产区；我攻打赢了产区归你"), small);
        }

        /// <summary>对局里左上角那几行（PveHud）：攻守、决战、外墙、船。</summary>
        void ZonePvpRows(ref float y, int leftSec)
        {
            var rules = core.Rules; var pv = core.Pve;
            Row(24f, ref y, 220f, T("zone PvP", "产区 PvP"), (PvpDefending ? T("defending", "守方") : T("attacking", "进攻方")) + "  " + rules.Landform);
            Row(24f, ref y, 220f, T("showdown", "决战"), pv.Phase == PvePhase.None ? T("waiting", "等人到齐") : leftSec > 0 ? T("in ", "还有 ") + Clock(leftSec) : T("NOW ", "不能复活 ") + Clock(PvpShowdownLeft()) + T(" left", " 后守方赢"));
            int standing, total; PvpWalls(out standing, out total);
            Row(24f, ref y, 220f, T("outer walls", "外墙"), standing + " / " + total + T(" standing", " 段立着"));
            Row(24f, ref y, 220f, PvpDefending ? T("their ship", "对方的船") : T("our ship", "我们的船"), Mathf.CeilToInt(PvpShip01() * 100f) + "%");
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

        /// <summary>进攻方运输船的血（0 到 1；找不到就是被打掉了）。</summary>
        float PvpShip01()
        {
            for (int id = 0; id < core.EntityCount; id++) { RemoteEntity e; if (core.GetRemote(id, clockMs, out e) && e.Unit == MatchRuleSet.UnitShip) return e.Shield01; }
            return 0f;
        }

        /// <summary>打完那一行字：我这一方赢了没有、怎么分出来的。</summary>
        string ZonePvpResult()
        {
            bool defendersWon = core.Pve.Phase == PvePhase.Won, mine = defendersWon == PvpDefending;
            int standing, total; PvpWalls(out standing, out total);
            string how = defendersWon ? (PvpShip01() <= 0f ? T("the attackers' ship was destroyed", "进攻方的运输船被打掉了") : T("the attackers were wiped out or ran out of time in the showdown", "决战里进攻方被全灭，或者到点没拿下"))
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
            bool defendersWon = core.Pve.Phase == PvePhase.Won, real = zone != null && zone.Slot.Valid && pveZone;
            var r = new Rect(w * 0.5f - 290f, h * 0.3f + 66f, 580f, 22f);
            if (!real) { GUI.Label(r, T("built-in fortress: nothing is saved", "内置的堡垒：什么都不存"), inkCentre); return; }
            if (defendersWon || PvpDefending)
            {
                GUI.Label(r, defendersWon ? T("the zone stays with its landlord; the damage is saved", "产区还是地主的；损伤存进了产区")
                    : T("test period: bots do not take the zone over; it is still yours, the damage is saved", "测试期：代打不接管，产区还是你的；损伤存进了产区"), inkCentre);
                return;
            }
            if (pvpAbandoned) { GUI.Label(r, T("you gave the zone up: it has no owner now", "你放弃了接管：这块产区现在没有主人"), inkCentre); return; }
            GUI.Label(r, T("zone ", "产区 ") + zone.Slot + T(" is yours now, damage and all", " 现在归你了（连同打出来的损伤）") + (pvpAfterMsg.Length > 0 ? "  " + pvpAfterMsg : ""), inkCentre);
            if (GUI.Button(new Rect(w * 0.5f - 150f, h * 0.3f + 92f, 300f, 30f), T("give it up (the zone becomes unowned)", "放弃接管（产区变成无主）")))
                StartCoroutine(Http("POST", "/colony/pvp-abandon?" + IdentityQuery() + "&planet=" + zone.Slot.PlanetName + "&number=" + zone.Slot.Number,
                    ok => { pvpAbandoned = true; pvpListAt = -100f; }, why => { pvpAfterMsg = T("(too late to give it up)", "（过了时限，放弃不了）"); }));
        }

        /// <summary>对局里的两个按钮：投运兵舱到脚下；守方从车间出兵。决战以后没有（运兵舱作废）。</summary>
        void ZonePvpButtons(float w, float h)
        {
            var pv = core.Pve;
            ZonePvpSpawnPick(w, h);
            if (!ZonePvpMatch || core.Entity < 0 || pv.Phase != PvePhase.Swarm || pv.TicksLeft <= 0) return;
            // 两个按钮的下沿在 h-342：不压按键提示框上面那行“拖框、双击：选机器人”（h-322；r453 在 Unity 里看到压住了）
            string left = T("  (charges ", "（还能投 ") + pv.PodWaiting + T(")", " 次）");
            if (GUI.Button(new Rect(w - 276f, h - 420f, 264f, 36f), T("drop a pod here (B)", "把运兵舱投到我脚下（B）") + left)) podHereTap = true;
            if (PvpDefending && GUI.Button(new Rect(w - 276f, h - 378f, 264f, 36f), T("robots walk out of the workshop", "机器人从车间走出来") + left)) podWorkshopTap = true;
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

        /// <summary>每帧（ReadInput）：把按钮按下的那一下发出去。</summary>
        void ZonePvpSend()
        {
            if (!podHereTap && !podWorkshopTap) return;
            if (ZonePvpMatch && core.Entity >= 0) { int n = core.WriteBeacon(sendBuf, podWorkshopTap ? Simulation.FromWorkshop : core.Predicted.Pos); NetSend(sendBuf, n); }
            podHereTap = podWorkshopTap = false;
        }
    }
}
