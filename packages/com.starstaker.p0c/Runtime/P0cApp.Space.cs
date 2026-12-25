// 宇宙与行星轨道（STN-R36、R40、R45；WLD-25、27、61）：把星系场景 StarSystemApp 挂进游戏里。
// 从空间站机库的运输船飞进宇宙（手动飞、快速旅行、进木卫三的轨道挑产区降落、回空间站旁边靠站）；
// 从产区的运输船“进入行星轨道”（直接到木卫三的轨道上，对着刚才那个产区）。
// 在宇宙里不连服务器（WLD-34：宇宙里只有自己）；降落时再连到那一号产区（自己的走“我的产区”那条路，别的走 mode=colony）。
using System.Collections.Generic;
using StarStaker.Sim;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        StarSystemApp space;       // 不为 null：人在宇宙里或行星轨道上，游戏自己的每帧和界面都让给它
        ZoneId colonySlot = ZoneId.None;   // 正要连的是哪颗星球的第几号产区（只在发起连接的那一下用）
        ZoneId landedSlot = ZoneId.None;   // 现在落在哪颗星球的第几号产区（不在星球上是 None）：进轨道时镜头对着它
        bool landNear;   // landAt 是测试开关 start-land.txt 给的：那一点落不了时改落在它周围最近的空地（Terrain.NearestLanding；服务器按 landnear=1 算的是同一处）
        Vector2 landAt = new Vector2(-1f, -1f);   // 低空飞行时玩家自己挑的落点（产区里的坐标；负数是没挑）：连那一号产区时带上 land=
        bool InSpace { get { return space != null; } }

        // ---- 产区归属与占领登记（STN-R51；服务器 GET /colony、POST /colony/claim）
        readonly Dictionary<ZoneId, int> colonyClosed = new Dictionary<ZoneId, int>();   // 在封闭阶段的产区：还有几小时解开
        readonly HashSet<ZoneId> colonyMine = new HashSet<ZoneId>(), colonyOther = new HashSet<ZoneId>(), claimMine = new HashSet<ZoneId>(), claimOther = new HashSet<ZoneId>();
        // 有主人的产区堡垒的轮廓（TPL-R38：轨道上、低空都画；TPL-R42、R43：服务器每颗星球一份记录、五分钟更新）：每颗星球取一次，过了五分钟才再取
        readonly Dictionary<ZoneId, byte[]> colonyOutlines = new Dictionary<ZoneId, byte[]>();
        readonly Dictionary<int, float> outlinesFetched = new Dictionary<int, float>();   // 星球 → 上一次取到的时刻（Time.realtimeSinceStartup）
        const float OutlineEverySec = 300f;
        ZoneId claimSlot = ZoneId.None;   // 正要连的是占领第几号产区的那一局（只在发起连接的那一下用）
        string zoneNotice = ""; float zoneNoticeUntil;   // 产区里屏幕上方的一行通知（登记的回答、被别人占领时的提醒）

        void Notice(string text, float sec) { zoneNotice = text; zoneNoticeUntil = Time.realtimeSinceStartup + sec; }

        /// <summary>取一遍木卫三上哪几号有主人、哪几号正在被占领。取不到就留着上一次的。</summary>
        System.Collections.IEnumerator LoadColony()
        {
            yield return Http("GET", "/colony?", text =>
            {
                colonyMine.Clear(); colonyOther.Clear(); claimMine.Clear(); claimOther.Clear(); myZones.Clear(); colonyClosed.Clear();
                foreach (string line in text.Split('\n'))
                {
                    string[] f = line.Trim().Split(' ');
                    int n;
                    if (f.Length != 4 || ColonyWorld.PlanetIndex(f[1]) < 0 || !int.TryParse(f[2], out n)) continue;   // zone 星球 编号 mine|other；claiming 星球 编号 mine|other
                    var slot = new ZoneId(ColonyWorld.PlanetIndex(f[1]), n);
                    if (!slot.Valid) continue;
                    if (f[0] == "zone") { (f[3] == "mine" ? colonyMine : colonyOther).Add(slot); if (f[3] == "mine") myZones.Add(slot); }
                    else if (f[0] == "claiming") (f[3] == "mine" ? claimMine : claimOther).Add(slot);
                    else if (f[0] == "closed") { int hours; if (int.TryParse(f[3], out hours)) colonyClosed[slot] = hours; }   // closed 星球 编号 还有几小时：封闭阶段（WLD-106）
                }
            }, why => { });
        }

        /// <summary>每颗殖民星球的堡垒轮廓记录（GET /colony/outlines?planet=）：五分钟内取过的不再取；取到一颗就让星系场景重画。取不到的留着上一次的。</summary>
        System.Collections.IEnumerator LoadOutlines()
        {
            for (int p = 0; p < ColonyWorld.Planets.Length; p++)
            {
                float at;
                if (outlinesFetched.TryGetValue(p, out at) && Time.realtimeSinceStartup - at < OutlineEverySec) continue;
                int planet = p;
                yield return Http("GET", "/colony/outlines?" + "&planet=" + ColonyWorld.Planets[planet], text =>
                {
                    foreach (var gone in new List<ZoneId>(colonyOutlines.Keys)) if (gone.Planet == planet) colonyOutlines.Remove(gone);
                    foreach (string line in text.Split('\n'))
                    {
                        string[] f = line.Trim().Split(' ');
                        int n;
                        if (f.Length != 2 || !int.TryParse(f[0], out n)) continue;   // 编号 轮廓文字
                        try { colonyOutlines[new ZoneId(planet, n)] = ZoneOutline.Parse(f[1]); }
                        catch (System.FormatException e) { Debug.LogWarning("[space] the outline of zone " + n + " could not be read: " + e.Message); }
                    }
                    outlinesFetched[planet] = Time.realtimeSinceStartup;
                    if (space != null) space.OutlinesChanged();
                }, why => { });
            }
        }

        /// <summary>现在落的这个产区能不能登记占领：在木卫三上、不是自己的、不是占位堡垒的、还没有主人。</summary>
        bool CanClaimHere { get { return landedSlot.Valid && !ColonyWorld.IsPlaceholder(landedSlot) && !colonyMine.Contains(landedSlot) && !colonyOther.Contains(landedSlot); } }

        /// <summary>
        /// 在运输船旁边向空间站登记、占领这个无主产区（STN-R51）：问服务器；通过了就断开游历、开占领的那一局 PvE（文明等级是星球定的，STN-R52；代打队友按上次选的）；
        /// 别人正在占领：通知“已经被其他玩家申请占领，请尽快回避”。
        /// </summary>
        System.Collections.IEnumerator ClaimZone()
        {
            var slot = landedSlot; bool ok = false; string said = "";
            Notice(T("asking the station...", "正在向空间站登记……"), 10f);
            yield return Http("POST", "/colony/claim?" + "&planet=" + slot.PlanetName + "&number=" + slot.Number, text => { ok = text.Trim() == "ok"; said = text; }, why => { said = why; });
            if (!ok)
            {
                Notice(said.Contains("claiming") ? T("this zone is already being claimed by another player: please move away soon", "这个产区已经被其他玩家申请占领，请尽快回避")
                    : said.Contains("yours") ? T("this zone is already yours", "这个产区已经是你的了")
                    : said.Contains("owned") ? T("this zone already has an owner", "这个产区已经有主人了")
                    : T("the station did not answer: ", "空间站没有回答：") + said, 8f);
                yield break;
            }
            if (landedSlot != slot || phase != Phase.Playing) yield break;   // 等回答的时候人已经走了
            zoneShipOpen = false;
            if (SummonFirst(ClaimQuery(slot))) { Notice(T("registered with the station: waiting for your party", "登记通过：等队友答复"), 6f); yield break; }   // 有队友：先召集（P0cApp.Summon.cs）
            SaveStats(); NetClose(); phase = Phase.Menu; status = "";
            BeginTravel(ColonyWorld.IsNative(slot) ? T("registered with the station: the fight for this zone begins (destroy or infiltrate every native building to take it)", "登记通过：占领对局开始（土著的建筑全部打掉或渗透，这个产区就归你）")
                : T("registered with the station: the fight for this zone begins (kill the chieftain to take it)", "登记通过：占领对局开始（打死首领，这个产区就归你）"));
            mode = System.Array.IndexOf(ModeKeys, "pve"); pveZone = false; pveFort = null; playingLevel = null; joinMsg = "";
            claimSlot = slot; Connect(); claimSlot = ZoneId.None;
        }

        /// <summary>
        /// 在别人的地方游历时盯着这个产区有没有被别人登记占领（STN-R51；WLD-68 产区在打对局时游历者被传到星球上空）：
        /// 每隔几秒问一次服务器；被别人占领了就通知，过几秒送到木卫三的轨道上。
        /// </summary>
        System.Collections.IEnumerator WatchClaim(ZoneId slot)
        {
            while (landedSlot == slot && (phase == Phase.Playing || phase == Phase.Connecting))
            {
                yield return new WaitForSecondsRealtime(3f);
                if (phase != Phase.Playing || landedSlot != slot || !CameByShip) continue;
                yield return LoadColony();
                if (!claimOther.Contains(slot)) continue;
                Notice(T("this zone has been claimed by another player: please move away soon (you will be lifted to orbit)", "这个产区已经被其他玩家申请占领，请尽快回避（即将把你送到星球上空）"), 6f);
                yield return new WaitForSecondsRealtime(5f);
                if (phase == Phase.Playing && landedSlot == slot && CameByShip) SpaceFromZone();
                yield break;
            }
        }

        /// <summary>进宇宙。orbit：直接在木卫三的轨道上（从产区起飞）；否则在空间站旁边（从机库起飞）。调用的人先断开现在这一处。</summary>
        void EnterSpace(bool orbit, bool low = false, float lowX = 0f, float lowZ = 0f)
        {
            ClayStyles();   // 中文字体在这里备好
            travelNote = null; zoneShipOpen = false; zonePveOpen = false; zonePvpOpen = false; zoneDeskHere = false; stationLeaveOpen = false;
            var go = new GameObject("StarSystem");
            space = go.AddComponent<StarSystemApp>();
            space.Hosted = true; space.TextFont = cjkFont; space.UseCamera = cam;
            bool mine = zone != null && zone.Slot.Valid && zone.Mine;
            space.MyZone = mine ? zone.Slot : ZoneId.None;
            space.OwnedOutline = slot => { byte[] o; return colonyOutlines.TryGetValue(slot, out o) ? o : null; };
            space.OnHostUi = OnPartyUi;   // 点队伍框、邀请弹窗：不锁鼠标、不转星球
            space.HostTyping = () => ChatTyping;
            space.StartAtColony = orbit; space.StartZone = landedSlot;
            space.OnLand = SpaceLand; space.OnDock = SpaceDock; space.OnLandAt = SpaceLandAt;
            space.StartLow = low && landedSlot.Valid; space.StartX = lowX; space.StartZ = lowZ;
            space.MyRules = MyZoneVisitRules();
            space.OwnerOf = slot => colonyMine.Contains(slot) ? 1 : colonyOther.Contains(slot) ? 2 : 0;
            space.BeingClaimed = slot => claimOther.Contains(slot) || claimMine.Contains(slot);
            StartCoroutine(LoadColony());     // 进宇宙时取一遍归属（取到之前按上一次的）
            StartCoroutine(LoadOutlines());   // 堡垒轮廓：每颗星球一份记录，五分钟内取过的不再取
        }

        /// <summary>自己产区的游历规则集（地貌、种子、立着的那一座）：低空飞到自己产区上空时，星系场景用它判断哪里能落。没有产区是 null。</summary>
        MatchRuleSet MyZoneVisitRules()
        {
            if (zone == null || !zone.Slot.Valid || !zone.Mine) return null;
            try
            {
                var p = MatchRuleSet.Create("zone-visit").Params;
                p.Landform = zone.Landform; p.TerrainSeed = zone.Seed;
                p.Tuning = new[] { "Pve.Fort.Layout=" + (zone.Layout.Parts.Length == 0 ? Forts.None : Forts.RegisterZone(zone.Layout, zoneRules, true)) };
                return MatchRuleSet.Create("zone-visit", p);
            }
            catch (System.Exception e) { Debug.LogWarning("[space] my zone could not be read for the low flight: " + e.Message); return null; }
        }

        void LeaveSpace() { if (space != null) Destroy(space.gameObject); space = null; }

        /// <summary>从空间站机库的运输船飞进宇宙：先取回自己的产区（轨道上要画它的布局），再离站。</summary>
        System.Collections.IEnumerator SpaceFromStation()
        {
            LeaveStationQuietly();
            zoneWant = ZoneId.None;
            yield return LoadZone();
            landedSlot = ZoneId.None;
            EnterSpace(false);
        }

        /// <summary>从产区的运输船进入行星轨道（STN-R40）：断开这个产区，到木卫三的轨道上。</summary>
        void SpaceFromZone(bool low = false)
        {
            Vec2 from = core.Terrain != null ? MyShip.Pos : new Vec2(0f, 0f);   // 低空：从自己的船停着的地方上空起飞
            SaveStats(); NetClose(); phase = Phase.Menu; status = "";
            EnterSpace(true, low, from.X, from.Z);
        }

        /// <summary>在轨道上选了一个产区降落：有主人的走“有主人的产区”那条路（FlyToZone），别的连到那一号的游历（占位堡垒或空地）。</summary>
        void SpaceLand(ZoneId slot)
        {
            landAt = DevLandAt(); landNear = landAt.x >= 0f;   // 平时是“没挑落点”；测试开关 start-land.txt 写了坐标就落在那里
            LandIn(slot);
        }

        /// <summary>低空飞行时自己挑了落点（STN-R49）：连那一号产区时带上落点，服务器按同一个函数定（落不了就照自动的先后）。</summary>
        void SpaceLandAt(ZoneId slot, float x, float z)
        {
            landAt = new Vector2(x, z); landNear = false;
            LandIn(slot);
        }

        void LandIn(ZoneId slot)
        {
            LeaveSpace();
            // 有主人的产区（自己的、别人的）：地貌、种子、堡垒是服务器存着的，先取回再连（TPL-R37）；别人的只能游历
            if (colonyMine.Contains(slot) || colonyOther.Contains(slot)) { FlyToZone(slot, "visit"); return; }
            BeginTravel(T("transport ship: landing in zone ", "运输船：降落在" + ColonyWorld.PlanetsZh[slot.Planet] + "的产区 ") + slot.Number);
            mode = System.Array.IndexOf(ModeKeys, "visit"); pveZone = false; pveFort = null; playingLevel = null; joinMsg = "";
            colonySlot = slot; Connect(); colonySlot = ZoneId.None;
            landedSlot = slot;
            StartCoroutine(WatchClaim(slot));
        }

        /// <summary>在空间站旁边靠站：过场，回空间站指挥室（STN-R38）。</summary>
        void SpaceDock()
        {
            LeaveSpace();
            landedSlot = ZoneId.None; landAt = new Vector2(-1f, -1f);
            BeginTravel(T("transport ship: into the hangar... through the teleporter to the command bridge", "运输船：驶入机库……走进传送装置，传送到指挥室"));
            GoStation();
        }
    }
}
