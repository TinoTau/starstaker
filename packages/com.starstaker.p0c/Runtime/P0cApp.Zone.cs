// 大厅里的“我的产区”（ARC-R314 至 R318）：地主仓库里的素材、产区的小地图（立着的那一座、不能建设的进攻方落点）、
// 把存过的一座堡垒落到产区（选位置、转角、整座换掉或在原地加建；先用 ZoneFort.Place 在本机预览价钱，与服务器同一段代码），
// 以及用 zone=星球名:编号 进自己的产区打 PvE 或闲逛、进别人的产区游历（TPL-R37）。界面是占位的（美术以后再定）。
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using UnityEngine;
using UnityEngine.Networking;
using Terrain = StarStaker.Sim.Terrain;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        bool pveZone;                      // 建房时选“我的产区”：地貌、种子、堡垒都按服务器存着的（zone=星球名:编号）
        ZoneState zone; MatchRuleSet zoneRules; Terrain zoneGround; string zoneMsg = "";
        Texture2D zoneMapBase, zoneMap; const int ZoneMapPx = 256;
        string zonePick; Blueprint zonePickBp;   // 要落的那一座（自己存过的堡垒之一）
        Vector2 zoneAt = new Vector2(-1f, -1f); int zoneTurn; bool zoneReplace;
        ZonePlacement zonePreview;

        /// <summary>FortList 下面：选了“我的产区”时显示仓库、小地图和落地的操作。</summary>
        void ZonePanel()
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(zone == null ? "load my zone" : "refresh", GUILayout.Width(110))) { zoneWant = ZoneId.None; StartCoroutine(LoadZone()); }
            GUILayout.Label(zoneMsg, small);
            GUILayout.EndHorizontal();
            if (zone == null) return;
            // 哪一号（TPL-R37）：有几个产区时在它们之间换
            GUILayout.BeginHorizontal();
            GUILayout.Label(!zone.Slot.Valid ? T("you have no zone yet: fly to a planet, land on an unowned zone and claim it", "你还没有产区：飞到星球上，落在一个无主产区，登记占领")
                : zone.Mine ? T("zone: ", "产区：") + SlotZh(zone.Slot) : T("someone else's zone: ", "别人的产区：") + SlotZh(zone.Slot), small);
            if (myZones.Count > 1 && GUILayout.Button(T("next of my zones", "换一个我的产区"), GUILayout.Width(140)))
            {
                int at = myZones.IndexOf(zone.Slot);
                homeSlot = myZones[(at + 1) % myZones.Count]; zoneWant = ZoneId.None;
                StartCoroutine(LoadZone());
            }
            GUILayout.EndHorizontal();
            var mats = new List<string>();
            for (int m = 0; m < zone.Materials.Length; m++) mats.Add(ShortMaterial(m) + " " + zone.Materials[m]);
            GUILayout.Label("warehouse: " + string.Join(", ", mats.ToArray()), small);
            GUILayout.Label("coins: " + zone.Coins, small);
            if (!zone.Slot.Valid || !zone.Mine) return;   // 没有产区、别人的产区：没有可落地、可修的
            RepairRow();
            if (zone.Layout.Parts.Length == 0) GUILayout.Label("no fortress yet: fight in your zone to collect materials (a match without a fortress is lost at time up; killing the boss still wins), then place your first one", small);
            GUILayout.Label("zone " + zone.Landform.ToString().ToLowerInvariant() + " " + zoneRules.ArenaSize.ToString("0") + " m; grey = your fortress, red = attackers' landing ground (cannot build), cyan = where the picked fortress goes. Click the map to place.", small);
            Rect r = GUILayoutUtility.GetRect(ZoneMapPx, ZoneMapPx, GUILayout.Width(ZoneMapPx), GUILayout.Height(ZoneMapPx));
            if (zoneMap != null) GUI.DrawTexture(r, zoneMap);
            var ev = Event.current;
            if (ev.type == EventType.MouseDown && r.Contains(ev.mousePosition))
            {
                float a = zoneRules.ArenaSize;
                zoneAt = new Vector2((ev.mousePosition.x - r.x) / r.width * a, (1f - (ev.mousePosition.y - r.y) / r.height) * a);   // 地图上方是 +z
                RefreshZonePreview(); ev.Use();
            }
            GUILayout.Label("place which fortress (from 'my fortresses' above):", small);
            if (pveForts != null)
                foreach (var row in pveForts)
                    if (GUILayout.Toggle(zonePick == row[0], row[1] + "  (" + row[0].Substring(0, 6) + ")", GUI.skin.button) && zonePick != row[0]) StartCoroutine(PickZoneFort(row[0]));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("turn 90", GUILayout.Width(80))) { zoneTurn = (zoneTurn + 1) % 4; RefreshZonePreview(); }
            bool rep = GUILayout.Toggle(zoneReplace, "replace the whole fortress", GUI.skin.button);
            bool add = GUILayout.Toggle(!zoneReplace, "build inside (overlaps removed)", GUI.skin.button);
            if (rep != zoneReplace && rep) { zoneReplace = true; RefreshZonePreview(); }
            else if (add && zoneReplace) { zoneReplace = false; RefreshZonePreview(); }
            GUILayout.EndHorizontal();
            if (zonePreview != null)
            {
                if (!zonePreview.Valid) GUILayout.Label("cannot place here: " + string.Join("; ", zonePreview.Problems.ToArray()), small);
                else
                {
                    var pay = new List<string>(); bool enough = true;
                    for (int m = 0; m < zonePreview.Pay.Length; m++)
                    {
                        if (zonePreview.Pay[m] == 0) continue;
                        pay.Add((zonePreview.Pay[m] > 0 ? "pay " : "get back ") + Math.Abs(zonePreview.Pay[m]) + " " + ShortMaterial(m));
                        if (zonePreview.Pay[m] > zone.Materials[m]) enough = false;
                    }
                    GUILayout.Label("+" + zonePreview.Added + " parts, -" + zonePreview.Removed + " parts: " + (pay.Count == 0 ? "costs nothing" : string.Join(", ", pay.ToArray())) + (enough ? "" : "  (not enough in the warehouse)"), small);
                    if (GUILayout.Button("PLACE IN MY ZONE", GUILayout.Height(30))) StartCoroutine(PlaceInZone());
                }
            }
        }

        /// <summary>堡垒的损伤与局外维修（ARC-R324、R325、R330、R335）、测试用的素材（ARC-R331）。</summary>
        void RepairRow()
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("test: +50 of each material", GUILayout.Width(190))) ZonePost("/zone/test-materials", "");
            if (GUILayout.Button("test: coins + sell orders", GUILayout.Width(190))) ZonePost("/exchange/test-data", "");   // 交易所的测试数据（ARC-R342）
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();   // 开关另起一行：三个按钮排一行比大厅的面板宽
            // 开着关着写在字上（按钮样式的开关看不出选没选中，和编辑器的连线开关同一个做法）
            bool auto = GUILayout.Toggle(zone.AutoRepair, zone.AutoRepair ? "auto repair after matches: ON" : "auto repair after matches: off", GUI.skin.button, GUILayout.Width(230));
            if (auto != zone.AutoRepair) ZonePost("/zone/autorepair", "&on=" + (auto ? "1" : "0"));
            GUILayout.EndHorizontal();
            if (zone.Layout.Parts.Length == 0) return;
            if (zone.Health == null) { GUILayout.Label("fortress: undamaged", small); return; }
            float sum = 0f; foreach (float h in zone.Health) sum += h;
            // 全修好要多少（按比例算，带小数：ARC-R333）；哪种素材不够，用它的零件只修得回一部分（ARC-R335 每种素材各修各的）
            var need = ZoneRepair.Need(zone.Layout, zone.Health, zoneRules);
            var cost = new List<string>(); var lacking = new List<string>();
            for (int m = 0; m < need.Length; m++)
            {
                if (need[m] <= 0f) continue;
                cost.Add(need[m].ToString("0.##") + " " + ShortMaterial(m));
                if (need[m] > zone.Materials[m] - zone.RepairOwed[m]) lacking.Add(ShortMaterial(m));
            }
            GUILayout.BeginHorizontal();
            GUILayout.Label("fortress " + Mathf.RoundToInt(100f * sum / zone.Health.Length) + "% (damage stays after matches). Full repair: " + string.Join(", ", cost.ToArray())
                + (lacking.Count == 0 ? "" : "  (short of " + string.Join(", ", lacking.ToArray()) + ": bought from the exchange with your coins, cheapest first; what you cannot afford stays damaged)"), small);
            if (GUILayout.Button("REPAIR", GUILayout.Width(80))) ZonePost("/zone/repair", "");
            GUILayout.EndHorizontal();
        }

        /// <summary>改产区的请求（维修、自动维修、测试素材）：服务器回新的产区。</summary>
        void ZonePost(string path, string query) { StartCoroutine(Http("POST", path + "?" + IdentityQuery() + SlotQuery(zone.Slot) + query, SetZone, why => zoneMsg = why)); }

        static readonly string[] MaterialNames = MatchRuleSet.Create("pve-zone").Materials;   // 只取一次：这个面板每帧要显示十几个名字
        static string ShortMaterial(int m) { string n = MaterialNames[m]; return n.StartsWith("native-") ? n.Substring(7) : n; }

        /// <summary>
        /// 要看的是哪一号产区（TPL-R37：产区按星球 + 编号存，一个人可以有几个）。None：自己的那一个——homeSlot 选的，没选过就是服务器说的最早得到的那一个。
        /// 在轨道上落到一个有主人的产区时是那一号（可能是别人的：只能游历）。
        /// </summary>
        ZoneId zoneWant = ZoneId.None, homeSlot = ZoneId.None;
        /// <summary>自己的产区，按得到的先后（GET /colony 的顺序）。</summary>
        readonly List<ZoneId> myZones = new List<ZoneId>();
        /// <summary>局外的产区操作（取、落地、维修）指的是哪一号：planet= 和 number=；不带就是服务器说的最早的那一个。</summary>
        static string SlotQuery(ZoneId slot) { return slot.Valid ? "&planet=" + slot.PlanetName + "&number=" + slot.Number : ""; }
        static string SlotZh(ZoneId slot) { return ColonyWorld.PlanetsZh[slot.Planet] + " " + slot.Number + " 号"; }

        System.Collections.IEnumerator LoadZone()
        {
            zoneMsg = "loading...";
            var want = zoneWant.Valid ? zoneWant : homeSlot;
            yield return Http("GET", "/zone?" + IdentityQuery() + SlotQuery(want), SetZone, why => { zoneMsg = "could not get the zone: " + why; zone = null; });
            if (pveForts == null) yield return LoadFortList();
        }

        void SetZone(string text)
        {
            try
            {
                var z = ZoneState.Parse(text);
                bool sameGround = zone != null && zone.Landform == z.Landform && zone.Seed == z.Seed;
                zone = z;
                if (!sameGround) { zoneRules = ZoneState.Rules(z.Landform, z.Seed); zoneGround = ZoneFort.Ground(zoneRules); if (zoneMapBase != null) Destroy(zoneMapBase); zoneMapBase = null; }
                zoneMsg = "";
            }
            catch (Exception e) { zoneMsg = "your zone could not be read: " + e.Message; zone = null; return; }
            RefreshZonePreview();
        }

        System.Collections.IEnumerator PickZoneFort(string id)
        {
            yield return Http("GET", "/forts/" + id + "?" + IdentityQuery(), text => { zonePick = id; zonePickBp = Blueprint.Parse(text); }, why => zoneMsg = "could not get the fortress: " + why);
            RefreshZonePreview();
        }

        /// <summary>本机算一遍落完的样子和价钱（与服务器同一个 ZoneFort.Place），重画小地图。</summary>
        void RefreshZonePreview()
        {
            zonePreview = null;
            if (zone == null) return;
            if (zonePickBp != null && zoneAt.x >= 0f)
                zonePreview = ZoneFort.Place(zone.Layout, zonePickBp, zoneAt.x, zoneAt.y, zoneTurn, zoneReplace, zoneRules, zoneGround, zone.Health);
            DrawZoneMap();
        }

        void DrawZoneMap()
        {
            int n = ZoneMapPx; float a = zoneRules.ArenaSize, px = a / n;
            if (zoneMapBase == null)
            {
                zoneMapBase = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
                float lo = float.MaxValue, hi = float.MinValue;
                var h = new float[n * n];
                for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { float v = zoneGround.FieldHeight((x + 0.5f) * px, (y + 0.5f) * px); h[y * n + x] = v; lo = Math.Min(lo, v); hi = Math.Max(hi, v); }
                var pix = new Color32[n * n];
                for (int k = 0; k < pix.Length; k++)
                {
                    float t = hi > lo ? (h[k] - lo) / (hi - lo) : 0.5f;
                    bool wet = zoneGround.WaterLevel != Terrain.NoWater && h[k] < zoneGround.WaterLevel;
                    pix[k] = wet ? new Color32(60, 110, 170, 255) : new Color32((byte)(70 + 110 * t), (byte)(110 + 90 * t), (byte)(60 + 60 * t), 255);
                }
                float x0, z0, x1, z1; ZoneFort.LandingPatch(zoneRules, out x0, out z0, out x1, out z1);
                Fill(pix, x0, z0, x1, z1, new Color32(190, 70, 60, 255), 0.55f);
                zoneMapBase.SetPixels32(pix); zoneMapBase.Apply();
            }
            var o = zoneMapBase.GetPixels32();
            if (zone.Layout.Parts.Length > 0)   // 新产区里还没有堡垒（ARC-R320）
                foreach (var s in Bake.Run(zone.Layout, new Vec3(0f, 0f, 0f)).Solids.Items) Fill(o, s.Min.X, s.Min.Z, s.Max.X, s.Max.Z, new Color32(70, 70, 75, 255), 1f);
            if (zonePreview != null && zonePreview.Result != null)
            {
                var c = zonePreview.Valid ? new Color32(80, 230, 240, 255) : new Color32(250, 60, 60, 255);
                for (int i = zone.Layout.Parts.Length - zonePreview.Removed; i < zonePreview.Result.Parts.Length; i++)
                {
                    var p = zonePreview.Result.Parts[i]; var s = Solid.Turned(p.Pos, p.Half, p.Yaw, p.Pitch, p.Roll);
                    Fill(o, s.Min.X, s.Min.Z, s.Max.X, s.Max.Z, c, 1f);
                }
            }
            if (zoneMap == null) zoneMap = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            zoneMap.SetPixels32(o); zoneMap.Apply();
        }

        void Fill(Color32[] pix, float x0, float z0, float x1, float z1, Color32 c, float alpha)
        {
            int n = ZoneMapPx; float px = zoneRules.ArenaSize / n;
            int ix0 = Mathf.Clamp(Mathf.FloorToInt(x0 / px), 0, n - 1), ix1 = Mathf.Clamp(Mathf.CeilToInt(x1 / px), 1, n);
            int iz0 = Mathf.Clamp(Mathf.FloorToInt(z0 / px), 0, n - 1), iz1 = Mathf.Clamp(Mathf.CeilToInt(z1 / px), 1, n);
            for (int z = iz0; z < iz1; z++) for (int x = ix0; x < ix1; x++) pix[z * n + x] = Color32.Lerp(pix[z * n + x], c, alpha);
        }

        System.Collections.IEnumerator PlaceInZone()
        {
            if (zonePick == null) yield break;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string q = "&fort=" + zonePick + "&x=" + zoneAt.x.ToString("0.###", inv) + "&z=" + zoneAt.y.ToString("0.###", inv) + "&turn=" + zoneTurn + "&mode=" + (zoneReplace ? "replace" : "add");
            zoneMsg = "placing...";
            yield return Http("POST", "/zone/place?" + IdentityQuery() + SlotQuery(zone.Slot) + q, text => { SetZone(text); zoneMsg = "placed"; }, why => zoneMsg = why);
        }

        /// <summary>进一个有主人的产区（zone=星球名:编号）：先取回立着的那一座、本机登记同一份（规则集用 Pve.Fort.Layout = zone:编号 选它，两边要一样），再连。</summary>
        System.Collections.IEnumerator JoinMyZone()
        {
            yield return LoadZone();
            if (zone == null) { joinMsg = zoneMsg; yield break; }
            if (!zone.Slot.Valid) { joinMsg = T("you have no zone yet: fly to a planet, land on an unowned zone and claim it", "你还没有产区：飞到星球上，落在一个无主产区，登记占领"); yield break; }
            if (!zone.Mine && ModeKeys[mode] != "visit" && !(ModeKeys[mode] == "pvp" && pvpSide == "att")) { joinMsg = T("that zone is not yours: you can only visit it", "这不是你的产区：只能游历"); yield break; }
            landedSlot = zone.Slot;
            if (zone.Slot.Valid && !colonyMine.Contains(zone.Slot)) colonyMine.Add(zone.Slot);   // 从空间站直接飞来时没取过这颗星球的归属名单：落的就是自己的这一号，船边不该有“占领这个无主产区”（CanClaimHere）
            try { if (zone.Layout.Parts.Length > 0) Forts.RegisterZone(zone.Layout, zoneRules, ModeKeys[mode] == "visit"); }   // 游历：还缺能源、指挥室的也看得到（服务器同样，ZonePick）   // 还没建堡垒：服务器用 Pve.Fort.Layout=none，不用登记
            catch (Exception e) { joinMsg = "your zone's fortress could not be used: " + e.Message; yield break; }
            Connect();
        }
    }
}
