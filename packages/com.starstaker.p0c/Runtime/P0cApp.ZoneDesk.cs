// 产区管理面板（STN-R67 第 1 步；STN-R68 银行里原来的“我的产区”一栏并到这里）。同一块面板两个入口：
//   空间站银行里单独的产区管理柜台（StationUse.ZoneDesk）：列出自己所有的产区，左边点一个、右边看它（STN-R67.2“可以管理所有自己的产区”）；
//   产区指挥室里按 G 的那块选择面板上的“管理这个产区”：只有当前这一号（STN-R67.2“在产区指挥室里只能管理当前产区”）。
// 看：地貌、文明等级、外墙几段设施几座、耐久和全修好要多少、自动维修、发电和用电、仓库素材和钱（数都是 ZoneSummary 算的，和服务器同一段）。
// 建造（第 2 步）：柜台里点“建造”，右边换成俯视图上的摆放（P0cApp.ZonePlace.cs）。起名字（STN-R70）：点“改名”。
// 做：修理、开关自动维修（/zone/repair、/zone/autorepair）、标最佳产区（五角星，/friends/best-zone，STN-R64）、从空间站飞过去（和飞去好友的最佳产区同一条路，STN-R65）。
// 界面是占位的（美术以后再定）。
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using UnityEngine;
using UnityEngine.Networking;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        sealed class DeskZone { public ZoneId Slot; public ZoneState State; public ZoneSummary Sum; public string Fail = ""; public float At; /* 这一行是什么时候从服务器拿到的（在建的还要多少秒从那时起往下数） */ public float Polled; public bool Polling; }
        const float DeskLiveSec = 3f;   // 占位：面板开着时隔多久向服务器再要一遍选中的那一号（用电实时更新，STN-R123.1）
        readonly List<DeskZone> deskZones = new List<DeskZone>();
        int deskPick; string deskMsg = "";
        ZoneId deskLast = ZoneId.None;   // 银行柜台上一次选的是哪一号
        bool deskNaming; string deskName = "";   // 正在给选中的产区起名字（STN-R70）：输入框里的字
        ZoneId deskOnly = ZoneId.None;   // 有效：只管这一号（在它的指挥室里打开的）；None：自己所有的产区（银行的柜台）
        bool zoneDeskHere;               // 产区指挥室里的管理面板开着

        void DeskOpened() { deskOnly = ZoneId.None; deskNaming = false; deskPlacer = null; deskPower = false; StartCoroutine(LoadDesk()); }   // 银行柜台的面板刚打开
        void OpenZoneDeskHere() { deskOnly = landedSlot; deskPick = 0; deskNaming = false; deskPlacer = null; deskPower = false; zoneDeskHere = true; zonePveOpen = false; StartCoroutine(LoadDesk()); }

        /// <summary>取一遍：自己名下有哪几号（/colony）、每一号存着的内容（/zone）、标的最佳产区（/friends）。</summary>
        System.Collections.IEnumerator LoadDesk()
        {
            deskMsg = T("asking the station...", "正在向空间站查询……");
            LoadFriends();
            yield return LoadColony();
            var slots = deskOnly.Valid ? new List<ZoneId> { deskOnly } : new List<ZoneId>(myZones);
            var got = new List<DeskZone>();
            foreach (var slot in slots)
            {
                var at = slot;
                yield return Http("GET", "/zone?" + SlotQuery(at), text => got.Add(DeskRow(at, text)), why => got.Add(new DeskZone { Slot = at, Fail = why }));
            }
            // 重开面板还停在上次选的那一号（Unity 查看 r549：每次都回到第一个）；那一号不在了才回到头一个
            if (!deskOnly.Valid && deskPick < deskZones.Count) deskLast = deskZones[deskPick].Slot;
            deskZones.Clear(); deskZones.AddRange(got);
            int last = deskOnly.Valid ? 0 : deskZones.FindIndex(d => d.Slot == deskLast);
            deskPick = Mathf.Max(0, last);
            deskMsg = "";
        }

        DeskZone DeskRow(ZoneId at, string text)
        {
            try { var z = ZoneState.Parse(text); return new DeskZone { Slot = at, State = z, Sum = ZoneSummary.Of(z, ZoneState.Rules(z.Landform, z.Seed)), At = Time.unscaledTime }; }
            catch (Exception e) { return new DeskZone { Slot = at, Fail = e.Message }; }
        }

        /// <summary>
        /// 用电实时更新（STN-R123.1）：面板开着时隔 DeskLiveSec 再要一遍选中的那一号（有房间开着，服务器带上那里此刻的电，ZoneState.Live）。
        /// 人就在这一号里的时候不用等：直接用自己收到的（游历的 SFortPower、对局快照里的电），DeskPowerNow。
        /// </summary>
        void DeskLiveTick(DeskZone dz)
        {
            if (dz.State == null || dz.Polling || Time.unscaledTime - Mathf.Max(dz.At, dz.Polled) < DeskLiveSec) return;
            dz.Polling = true; dz.Polled = Time.unscaledTime;
            StartCoroutine(Http("GET", "/zone?" + SlotQuery(dz.Slot), text =>
            {
                dz.Polling = false;
                var fresh = DeskRow(dz.Slot, text);
                if (fresh.State == null) return;
                int i = deskZones.IndexOf(dz); if (i >= 0) { fresh.Polled = Time.unscaledTime; deskZones[i] = fresh; }
            }, why => dz.Polling = false));
        }
        /// <summary>这一号此刻的发电、用电：人就在里面时用自己收到的（游历的 SFortPower；对局快照里的电），不然是服务器给的那一份。</summary>
        void DeskPowerNow(DeskZone dz, out float supply, out float demand)
        {
            supply = dz.Sum.Supply; demand = dz.Sum.Demand;
            if (phase != Phase.Playing || dz.Slot != landedSlot || !landedSlot.Valid) return;
            if (core.Pve.Seen) { supply = core.Pve.PowerSupply; demand = core.Pve.PowerDemand; }
            else if (core.VisitDown.Length > 0) { supply = core.VisitSupply; demand = core.VisitDemand; }
        }

        /// <summary>
        /// 在建的往下数（STN-R72.2）：服务器给的是拿到那一刻每块零件还要多少秒，面板开着的时候一秒减一次；有零件建成了，面板上的数（几段外墙、发电用电）跟着重算。
        /// 有人在产区里站定帮着建会更快：隔几秒再要一遍的时候跟上（DeskLiveTick）。
        /// </summary>
        void DeskBuildTick(DeskZone dz)
        {
            if (dz.State == null || dz.State.BuildLeft == null) return;
            float dt = Time.unscaledTime - dz.At;
            if (dt < 1f) return;
            dz.At += dt; bool any = false; var left = dz.State.BuildLeft;
            for (int i = 0; i < left.Length; i++) { left[i] = Mathf.Max(0f, left[i] - dt); if (left[i] > 0f) any = true; }
            if (!any) dz.State.BuildLeft = null;
            dz.Sum = ZoneSummary.Of(dz.State, ZoneState.Rules(dz.State.Landform, dz.State.Seed));
        }

        /// <summary>对选中的产区做一件事（修理、切换自动维修）：服务器回新的产区，只换这一行；不成就把它说的原因写在面板上。</summary>
        void DeskPost(DeskZone dz, string path, string query)
        {
            deskMsg = T("...", "……");
            StartCoroutine(Http("POST", path + "?" + SlotQuery(dz.Slot) + query, text =>
            {
                DeskApply(dz, text);
                deskMsg = T("done", "好了");
            }, why => deskMsg = why));
        }

        /// <summary>服务器回了这一号的新样子：换掉这一行；仓库和钱是按人存的（ARC-R314），别的几行也换成新的数（Unity 查看 r549：修完一个，另一个还写着旧的）。</summary>
        DeskZone DeskApply(DeskZone dz, string text)
        {
            int k = deskZones.IndexOf(dz);
            if (k < 0) return dz;
            var now = deskZones[k] = DeskRow(dz.Slot, text);
            for (int o = 0; now.State != null && o < deskZones.Count; o++)
            {
                var other = deskZones[o];
                if (o == k || other.State == null) continue;
                other.State.Materials = now.State.Materials; other.State.Coins = now.State.Coins;
                other.Sum = ZoneSummary.Of(other.State, ZoneState.Rules(other.State.Landform, other.State.Seed));
            }
            return now;
        }

        ZonePlacer deskPlacer;   // 不是 null：面板右边换成了摆放（建造，P0cApp.ZonePlace.cs）
        void DeskBuildOpen(DeskZone dz)
        {
            deskPlacer = new ZonePlacer(); deskPlacer.Set(dz.State); placeMsg = ""; deskNaming = false; deskPower = false;
            StartCoroutine(LoadFortList());   // 自己存过的堡垒：每次打开重取（可能刚在拼装台存了新的）
        }

        /// <summary>地貌的名字（中文界面写中文；表在星系原型里，轨道上的说明用的同一张）。</summary>
        string LandformText(Landform lf) { int k = (int)lf; return k < StarSystemApp.LandNames.Length ? T(StarSystemApp.LandNames[k], StarSystemApp.LandNamesZh[k]) : lf.ToString().ToLowerInvariant(); }

        static string Amount(float v) { return v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture); }
        /// <summary>修理要的素材写成整数，向上取整（STN-R70“不足1的显示1，向上取整”）；账上还是按比例带小数扣（ARC-R333）。</summary>
        static int Whole(float v) { return Mathf.CeilToInt(v - 1e-4f); }
        string DeskName(DeskZone dz) { return ZoneNaming.Shown(dz.Slot, dz.State == null ? "" : dz.State.Name, cjkFont != null); }

        /// <summary>画面板。返回 true：点了“关上”。</summary>
        bool ZoneDeskGui(float w, float h)
        {
            bool all = !deskOnly.Valid;
            float listW = all ? 270f : 0f, bodyW = 640f;
            // 右边那一列功能键（账号、背包、好友）不压面板（Unity 查看 r549：压住了仓库那一行和“飞过去”）：面板放不下正中就往左挪
            float boxW = listW + bodyW + 48f, keysLeft = KeysLeft(w);
            var box = new Rect(Mathf.Max(8f, Mathf.Min(w * 0.5f - boxW * 0.5f, keysLeft - boxW)), 70f, boxW, 430f);
            // 画面窄（Game 视图小）、左挪到头还是放不下：整块面板按比例缩小到放得下（Unity 查看 r549、r553：面板宽过画面、功能键压在面板上）。鼠标跟着同一个变换，点的还是看到的地方
            float fit = Mathf.Min(1f, (keysLeft - 16f) / boxW);
            if (fit >= 1f) return ZoneDeskBody(box, all, listW, bodyW);
            var keep = GUI.matrix; var pivot = new Vector3(box.x, box.y, 0f);
            GUI.matrix = keep * Matrix4x4.TRS(pivot, Quaternion.identity, new Vector3(fit, fit, 1f)) * Matrix4x4.TRS(-pivot, Quaternion.identity, Vector3.one);
            bool close = ZoneDeskBody(box, all, listW, bodyW);
            GUI.matrix = keep;
            return close;
        }

        bool ZoneDeskBody(Rect box, bool all, float listW, float bodyW)
        {
            Panel(box);
            GUI.Label(new Rect(box.x + 16f, box.y + 10f, 400f, 28f), all ? T("ZONE MANAGEMENT: all my zones", "产区管理：我的所有产区") : T("ZONE MANAGEMENT: this zone", "产区管理：当前产区"), inkBig);
            if (ClayButton(new Rect(box.xMax - 96f, box.y + 10f, 80f, 30f), T("close", "关上"))) return true;
            float y0 = box.y + 52f, x0 = box.x + 16f;
            if (deskZones.Count == 0)
            {
                GUI.Label(new Rect(x0, y0, box.width - 32f, 44f), deskMsg.Length > 0 ? deskMsg : T("you have no zone yet: fly to a planet, land on an unowned zone and claim it", "你还没有产区：飞到星球上，落在无主产区登记占领"), ink);
                return false;
            }
            // 左边：自己的产区一行一个（最佳产区前面一颗五角星），点一下选它
            for (int k = 0; all && k < deskZones.Count && k < 9; k++)
            {
                var row = new Rect(x0, y0 + k * 38f, listW - 10f, 34f);
                Panel(row, k == deskPick ? ClayAmber : Color.white);
                bool best = friendsNow.best == deskZones[k].Slot.ToString();
                if (best) GUI.DrawTexture(new Rect(row.x + 6f, row.y + 7f, 20f, 20f), StarIcon);
                var named = deskZones[k].State != null && deskZones[k].State.Name.Length > 0;
                GUI.Label(new Rect(row.x + 30f, row.y, row.width - 34f, row.height), named ? deskZones[k].State.Name : SlotZh(deskZones[k].Slot), ink);   // 列表窄：起了名字的只写名字
                if (GUI.Button(row, GUIContent.none, GUIStyle.none)) { deskPick = k; deskLast = deskZones[k].Slot; deskMsg = ""; deskNaming = false; deskPlacer = null; deskPower = false; }
            }
            if (all && deskZones.Count > 9) GUI.Label(new Rect(x0, y0 + 9 * 38f, listW, 22f), T("and more: ", "还有 ") + (deskZones.Count - 9) + T("", " 个"), ink);

            // 右边：选中的那一个
            var dz = deskZones[deskPick]; float bx = x0 + listW, y = y0;
            bool isBest = friendsNow.best == dz.Slot.ToString();
            if (isBest) GUI.DrawTexture(new Rect(bx, y + 2f, 20f, 20f), StarIcon);
            GUI.Label(new Rect(bx + (isBest ? 26f : 0f), y, bodyW - 100f, 24f), DeskName(dz) + (isBest ? T("  (my best zone)", "  ★最佳产区") : ""), inkBold);
            // 建造（STN-R67 第 2 步；柜台里远程摆，STN-R68.1）：右边换成俯视图上的摆放，“返回”回到这一页
            if (deskPlacer != null && dz.State != null)
            {
                if (ClayButton(new Rect(bx + bodyW - 90f, y - 2f, 90f, 26f), T("back", "返回"))) { deskPlacer = null; return false; }
                // 人就在这个产区里：还能对着地面摆（地上出虚影）——面板关上，屏幕下方出一条按钮
                if (!all && ClayButton(new Rect(bx + bodyW - 260f, y - 2f, 160f, 26f), T("place on the ground", "到地面上摆"), ClayWarm)) { GroundPlaceBegin(deskPlacer); deskPlacer = null; return true; }
                PlacerMapGui(deskPlacer, new Rect(bx, y + 30f, bodyW, box.yMax - y - 42f), text => { var now = DeskApply(dz, text); if (now.State != null && deskPlacer != null) deskPlacer.Set(now.State); });
                return false;
            }
            // 供电（STN-R67 第 3 步）：右边换成每座设施一行的那一页（P0cApp.ZonePower.cs），“返回”回到这一页
            if (deskPower && dz.State != null)
            {
                if (ClayButton(new Rect(bx + bodyW - 90f, y - 2f, 90f, 26f), T("back", "返回"))) { deskPower = false; return false; }
                DeskLiveTick(dz);   // 供电这一页也隔几秒再要一遍（实时，STN-R123.1）
                DeskPowerGui(dz, new Rect(bx, y + 30f, bodyW, box.yMax - y - 78f));
                GUI.Label(new Rect(bx, box.yMax - 44f, bodyW, 36f), deskMsg, ink);
                return false;
            }
            if (dz.State != null && dz.Sum.Built && !deskNaming && ClayButton(new Rect(bx + bodyW - 190f, y - 2f, 90f, 26f), T("POWER", "供电"), ClayWarm)) { deskPower = true; deskMsg = ""; return false; }
            // 起名字（STN-R70）：点“改名”出输入框，“保存”发给服务器；留空保存就是用回标准名字
            if (dz.State != null && !deskNaming && ClayButton(new Rect(bx + bodyW - 90f, y - 2f, 90f, 26f), T("rename", "改名"))) { deskNaming = true; deskName = dz.State.Name; }
            y += 28f;
            if (deskNaming && dz.State != null)
            {
                deskName = GUI.TextField(new Rect(bx, y, 260f, 26f), deskName, ZoneNaming.MaxLength);
                if (ClayButton(new Rect(bx + 268f, y, 70f, 26f), T("save", "保存"), ClayGo))
                {
                    try { DeskPost(dz, "/zone/rename", "&name=" + UnityWebRequest.EscapeURL(ZoneNaming.Clean(deskName))); deskNaming = false; }
                    catch (ArgumentException e) { deskMsg = e.Message; }
                }
                if (ClayButton(new Rect(bx + 344f, y, 70f, 26f), T("cancel", "取消"))) deskNaming = false;
                if (!deskNaming) GUIUtility.keyboardControl = 0;   // 收起输入框：键盘还给游戏
                GUI.Label(new Rect(bx + 422f, y, bodyW - 422f, 26f), T("up to " + ZoneNaming.MaxLength + "; empty = standard name", "最多 " + ZoneNaming.MaxLength + " 个字；留空用标准名"), ink);
                y += 32f;
            }
            if (dz.State == null) { GUI.Label(new Rect(bx, y, bodyW, 44f), T("could not be read: ", "读不出来：") + dz.Fail, ink); return false; }
            DeskBuildTick(dz);
            DeskLiveTick(dz);
            var z = dz.State; var s = dz.Sum; int hours;
            bool wrap = ink.wordWrap; ink.wordWrap = true;
            Action<string, float> line = (text, least) => { float tall = Mathf.Max(least, ink.CalcHeight(new GUIContent(text), bodyW)); GUI.Label(new Rect(bx, y, bodyW, tall), text, ink); y += tall + 2f; };   // 行高按字算：一行写得下就不空出第二行
            line(T("landform: ", "地貌：") + LandformText(z.Landform) + T("    civilisation level: ", "    文明等级：") + s.Civ
                + (colonyClosed.TryGetValue(dz.Slot, out hours) ? T("    closed for ", "    封闭中，还有 ") + hours + T(" h", " 小时") : ""), 22f);
            if (!s.Built) line(T("no fortress yet: collect materials in matches, then build", "还没有堡垒：先在对局里攒素材，再来建造"), 22f);
            else
            {
                if (s.BuildingParts > 0) line(T("building: ", "建造中：") + s.BuildingParts + T(" parts, ", " 块零件，还要 ") + Mathf.CeilToInt(s.BuildLeftSec) + T(" s left (they do not count until built; stand still beside them for 3 s in the zone to speed them up)", " 秒（建成之前不算数；人在产区里到旁边站定 3 秒能加快）"), 22f);
                line(T("fortress: ", "堡垒：") + s.Walls + T(" wall buildings, ", " 段外墙、") + s.Facilities + T(" facilities (", " 座设施（") + (s.Parts - s.BuildingParts) + T(" parts)", " 块零件）"), 22f);
                var need = new List<string>(); var lacking = new List<string>();
                for (int m = 0; m < s.Need.Length; m++) { if (s.Need[m] > 0f) need.Add(Whole(s.Need[m]) + " " + ShortMaterial(m)); if (s.Short[m]) lacking.Add(ShortMaterial(m)); }
                line(T("health: ", "耐久：") + Mathf.RoundToInt(100f * s.Health01) + "%" + (!s.Damaged ? T("  (undamaged)", "（没有损伤）")
                    : T("    full repair: ", "    全修好要：") + string.Join(", ", need.ToArray())
                    + (lacking.Count == 0 ? "" : T("  (short of ", "（仓库里缺 ") + string.Join(", ", lacking.ToArray()) + T(": bought at the auction house with coins, cheapest first)", "：用钱到拍卖行买，便宜的先买）"))), 22f);
                float supply, demand; DeskPowerNow(dz, out supply, out demand);
                line(T("power: makes ", "发电：") + Amount(supply) + T(", needs ", "    用电：") + Amount(demand) + (s.Missing.Length == 0 ? "" : T("    missing: ", "    还缺：") + string.Join("; ", s.Missing)), 22f);
            }
            var mats = new List<string>();
            for (int m = 0; m < z.Materials.Length; m++) if (z.Materials[m] > 0) mats.Add(ShortMaterial(m) + " " + z.Materials[m]);
            line(T("warehouse: ", "仓库素材：") + (mats.Count == 0 ? T("empty", "空的") : string.Join(", ", mats.ToArray())) + T("    coins: ", "    钱：") + z.Coins, 22f);
            ink.wordWrap = wrap;

            // 能做的：修理、自动维修、五角星、飞过去
            float by = box.yMax - 84f, ax = bx;
            // 修理一直在这个位置：没有可修的时候是灰的、点了没用——后面几个按钮不跟着挪（Unity 查看 r549：修好以后按钮左移，原位置点到了“标为最佳产区”）
            bool canRepair = s.Built && s.Damaged;
            if (ClayButton(new Rect(ax, by, 90f, 32f), T("REPAIR", "修理"), canRepair ? Color.white : ClayOff) && canRepair) DeskPost(dz, "/zone/repair", "");
            ax += 98f;
            if (ClayButton(new Rect(ax, by, 170f, 32f), z.AutoRepair ? T("auto-repair: ON", "自动维修：开") : T("auto-repair: off", "自动维修：关"), z.AutoRepair ? ClayGo : Color.white)) DeskPost(dz, "/zone/autorepair", "&on=" + (z.AutoRepair ? "0" : "1"));
            ax += 178f;
            var star = new Rect(ax, by, 150f, 32f);
            if (ClayButton(star, "      " + (isBest ? T("unmark", "不标了") : T("my best zone", "标为最佳产区")), isBest)) BestZonePost(isBest ? "" : dz.Slot.ToString());
            GUI.DrawTexture(new Rect(star.x + 8f, star.y + 6f, 20f, 20f), StarIcon);
            ax += 158f;
            // 建造：对着俯视图摆（柜台里远程摆，STN-R68.1；指挥室里的面板也有，还能从那里转到“对着地面摆”）
            if (ClayButton(new Rect(ax, by, 90f, 32f), T("BUILD", "建造"), ClayWarm)) { DeskBuildOpen(dz); return false; }
            ax += 98f;
            if (all && InStation && phase == Phase.Playing && ClayButton(new Rect(ax, by, 110f, 32f), T("FLY THERE", "飞过去"), ClayCool))
            {
                string name = DeskName(dz);
                CloseStationPanel();
                StartCoroutine(SpaceToZone(dz.Slot, T("my zone: ", "我的产区：") + name, T("arrived: my zone: ", "到了：我的产区：") + name));
                return false;
            }
            GUI.Label(new Rect(bx, box.yMax - 44f, bodyW, 36f), deskMsg.Length > 0 ? deskMsg : frMsg.Length > 0 ? frMsg
                : all ? T("pick a zone on the left; repairs spend warehouse materials; turning auto-repair on repairs at once", "左边点一个产区；修理从仓库扣素材；打开自动维修会马上修一次") : T("this panel manages the zone you are standing in; all your zones: the zone desk in the station bank", "这里只管你现在所在的这个产区；管所有产区到空间站银行的产区管理柜台"), ink);
            return false;
        }

        /// <summary>银行柜台的那一块（StationThings 的 Panel）。</summary>
        void ZoneDeskPanel(float w, float h) { if (ZoneDeskGui(w, h)) CloseStationPanel(); }
        void DeskClosed() { deskNaming = false; GUIUtility.keyboardControl = 0; }   // 面板关了（走开、Esc）：正在打的名字不留着收键盘
    }
}
