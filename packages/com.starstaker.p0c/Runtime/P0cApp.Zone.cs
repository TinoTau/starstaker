// 大厅里的“我的产区”（ARC-R314 至 R318）：地主仓库里的素材、产区的小地图（立着的那一座、不能建设的进攻方落点）、
// 把存过的一座堡垒落到产区（选位置、转角、整座换掉或在原地加建；先用 ZoneFort.Place 在本机预览价钱，与服务器同一段代码），
// 以及用 zone=mine 进自己的产区打 PvE 或闲逛。界面是占位的（美术以后再定）。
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
        bool pveZone;                      // 建房时选“我的产区”：地貌、种子、堡垒都按服务器存着的（zone=mine）
        ZoneState zone; MatchRuleSet zoneRules; Terrain zoneGround; string zoneMsg = "";
        Texture2D zoneMapBase, zoneMap; const int ZoneMapPx = 256;
        string zonePick; Blueprint zonePickBp;   // 要落的那一座（自己存过的堡垒之一）
        Vector2 zoneAt = new Vector2(-1f, -1f); int zoneTurn; bool zoneReplace;
        ZonePlacement zonePreview;

        /// <summary>FortList 下面：选了“我的产区”时显示仓库、小地图和落地的操作。</summary>
        void ZonePanel()
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(zone == null ? "load my zone" : "refresh", GUILayout.Width(110))) StartCoroutine(LoadZone());
            GUILayout.Label(zoneMsg, small);
            GUILayout.EndHorizontal();
            if (zone == null) return;
            var mats = new List<string>();
            for (int m = 0; m < zone.Materials.Length; m++) mats.Add(ShortMaterial(m) + " " + zone.Materials[m]);
            GUILayout.Label("warehouse: " + string.Join(", ", mats.ToArray()), small);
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

        /// <summary>堡垒的损伤与局外维修（ARC-R324、R325、R330）、测试用的素材（ARC-R331）。</summary>
        void RepairRow()
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("test: +50 of each material", GUILayout.Width(190))) StartCoroutine(ZonePost("/zone/test-materials", ""));
            bool auto = GUILayout.Toggle(zone.AutoRepair, "auto repair after matches", GUI.skin.button, GUILayout.Width(190));
            if (auto != zone.AutoRepair) StartCoroutine(ZonePost("/zone/autorepair", "&on=" + (auto ? "1" : "0")));
            GUILayout.EndHorizontal();
            if (zone.Layout.Parts.Length == 0) return;
            if (zone.Health == null) { GUILayout.Label("fortress: undamaged", small); return; }
            float sum = 0f; foreach (float h in zone.Health) sum += h;
            var need = ZoneRepair.Need(zone.Layout, zone.Health, zoneRules);
            var cost = new List<string>(); bool enough = true;
            for (int m = 0; m < need.Length; m++)
            {
                int whole = Mathf.CeilToInt(need[m] - 1e-4f);
                if (whole <= 0) continue;
                cost.Add(whole + " " + ShortMaterial(m));
                if (whole > zone.Materials[m]) enough = false;
            }
            GUILayout.BeginHorizontal();
            GUILayout.Label("fortress " + Mathf.RoundToInt(100f * sum / zone.Health.Length) + "% (damage stays after matches). Full repair: " + string.Join(", ", cost.ToArray()) + (enough ? "" : "  (not enough: repairs part of it)"), small);
            if (GUILayout.Button("REPAIR", GUILayout.Width(80))) StartCoroutine(ZonePost("/zone/repair", ""));
            GUILayout.EndHorizontal();
        }

        System.Collections.IEnumerator ZonePost(string path, string query)
        {
            string http = HttpBase();
            if (http == null) yield break;
            using (var req = new UnityWebRequest(http + path + "?" + IdentityQuery() + query, "POST"))
            {
                req.downloadHandler = new DownloadHandlerBuffer();
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) { zoneMsg = req.downloadHandler.text.Length > 0 ? req.downloadHandler.text : req.error; yield break; }
                SetZone(req.downloadHandler.text);
            }
        }

        static string ShortMaterial(int m) { string n = MatchRuleSet.Create("pve-zone").Materials[m]; return n.StartsWith("native-") ? n.Substring(7) : n; }

        System.Collections.IEnumerator LoadZone()
        {
            string http = HttpBase();
            if (http == null) { zoneMsg = "the server address must end in /ws"; yield break; }
            zoneMsg = "loading...";
            using (var req = UnityWebRequest.Get(http + "/zone?" + IdentityQuery()))
            {
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) { zoneMsg = "could not get your zone: " + req.error + " " + req.downloadHandler.text; yield break; }
                SetZone(req.downloadHandler.text);
            }
            if (pveForts == null) yield return LoadFortList();
        }

        void SetZone(string text)
        {
            try
            {
                var z = ZoneState.Parse(text);
                bool sameGround = zone != null && zone.Landform == z.Landform && zone.Seed == z.Seed;
                zone = z;
                if (!sameGround) { zoneRules = ZoneState.Rules(z.Landform, z.Seed); zoneGround = ZoneFort.Ground(zoneRules); zoneMapBase = null; }
                zoneMsg = "";
            }
            catch (Exception e) { zoneMsg = "your zone could not be read: " + e.Message; zone = null; return; }
            RefreshZonePreview();
        }

        System.Collections.IEnumerator PickZoneFort(string id)
        {
            string http = HttpBase();
            if (http == null) yield break;
            using (var req = UnityWebRequest.Get(http + "/forts/" + id))
            {
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) { zoneMsg = "could not get the fortress: " + req.error; yield break; }
                zonePick = id; zonePickBp = Blueprint.Parse(req.downloadHandler.text);
            }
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
            string http = HttpBase();
            if (http == null || zonePick == null) yield break;
            string q = "&fort=" + zonePick + "&x=" + zoneAt.x.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "&z=" + zoneAt.y.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                + "&turn=" + zoneTurn + "&mode=" + (zoneReplace ? "replace" : "add");
            zoneMsg = "placing...";
            using (var req = new UnityWebRequest(http + "/zone/place?" + IdentityQuery() + q, "POST"))
            {
                req.downloadHandler = new DownloadHandlerBuffer();
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) { zoneMsg = req.downloadHandler.text.Length > 0 ? req.downloadHandler.text : req.error; yield break; }
                SetZone(req.downloadHandler.text);
                zoneMsg = "placed";
            }
        }

        /// <summary>进自己的产区（zone=mine）：先取回立着的那一座、本机登记同一份（规则集用 Pve.Fort.Layout = zone:编号 选它，两边要一样），再连。</summary>
        System.Collections.IEnumerator JoinMyZone()
        {
            yield return LoadZone();
            if (zone == null) yield break;
            try { if (zone.Layout.Parts.Length > 0) Forts.RegisterZone(zone.Layout, zoneRules); }   // 还没建堡垒：服务器用 Pve.Fort.Layout=none，不用登记
            catch (Exception e) { zoneMsg = "your zone's fortress could not be used: " + e.Message; yield break; }
            Connect();
        }
    }
}
