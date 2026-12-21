// 在产区里建造：摆放（STN-R67 第 2 步；ARC-R314 至 R318 落蓝图、多退少补、整座换掉或加建）。
// 原来只在开发大厅“我的产区”里有一块占位界面，搬到这里；手感照占位做法（STN-R67.3）：俯视、位置吸附 1 米（FortRules.PlaceSnap）、转 90 度。
// ZonePlacer 是“正在往哪个产区摆哪一座”的全部状态：选的蓝图、位置、转角、整座换掉还是加建、算出来的结果和价钱（ZoneFort.Place，和服务器同一段）、俯视的小地图。
// 两个入口用同一个 ZonePlacer：空间站银行的产区管理柜台里对着俯视图摆（远程，STN-R68.1）；人在产区里时还能对着地面摆——
// 地上出虚影（绿的放得下、红的放不下），跟着鼠标指的地面走，点一下地面钉住、再点一下接着跟；屏幕下方一条按钮：转 90 度、整座换掉或加建、确认落下、取消。
// 落下以后服务器把这个产区当场换成新的样子，在场的人不用出去，被压着的挤到旁边（STN-R71）。
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using UnityEngine;
using Terrain = StarStaker.Sim.Terrain;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        sealed class ZonePlacer
        {
            public const int MapPx = 256;
            public ZoneState Zone; public MatchRuleSet Rules; public Terrain Ground;
            public string Pick, PickName; public Blueprint PickBp;   // 要落的那一座（自己存过的堡垒之一）
            public Vector2 At = new Vector2(-1f, -1f); public int Turn; public bool Replace;
            public ZonePlacement Preview;
            public Texture2D Map; Texture2D mapBase;
            /// <summary>小地图画的是哪一块：左下角在哪、边长多少米（整张图是 0、0、ArenaSize）。放大了建筑和虚影才看得清（Unity 查看 r551、r557：整张图上一座堡垒只有十几个像素）。</summary>
            public Vector2 ViewMin; public float ViewSpan;
            public const float MinSpan = 96f;
            /// <summary>小地图换成以 (cx, cz) 为中心、边长 span 米的一块（夹在场地里面）。</summary>
            public void Look(float cx, float cz, float span)
            {
                float a = Rules.ArenaSize; span = Mathf.Clamp(span, Mathf.Min(MinSpan, a), a);
                ViewSpan = span; ViewMin = new Vector2(Mathf.Clamp(cx - span * 0.5f, 0f, a - span), Mathf.Clamp(cz - span * 0.5f, 0f, a - span));
                if (mapBase != null) UnityEngine.Object.Destroy(mapBase); mapBase = null;
                if (!NoMap) DrawMap();
            }
            /// <summary>放大、缩小一倍：围着要落的那一点（还没点过就围着现在这一块的中心）。</summary>
            public void Zoom(float times)
            {
                Vector2 c = At.x >= 0f ? At : ViewMin + new Vector2(ViewSpan, ViewSpan) * 0.5f;
                Look(c.x, c.y, ViewSpan * times);
            }
            /// <summary>一打开先看哪一块：有堡垒就是堡垒那一带（它的外沿再放宽一倍，至少 MinSpan），没有就是整张图。</summary>
            void LookAtFort()
            {
                float a = Rules.ArenaSize;
                if (Zone.Layout.Parts.Length == 0) { Look(a * 0.5f, a * 0.5f, a); return; }
                float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
                foreach (var s in Bake.Run(Zone.Layout, new Vec3(0f, 0f, 0f)).Solids.Items) { x0 = Math.Min(x0, s.Min.X); z0 = Math.Min(z0, s.Min.Z); x1 = Math.Max(x1, s.Max.X); z1 = Math.Max(z1, s.Max.Z); }
                Look((x0 + x1) * 0.5f, (z0 + z1) * 0.5f, Math.Max(x1 - x0, z1 - z0) * 2f);
            }
            public bool NoMap;   // 对着地面摆的时候不用小地图：挪一格不重画

            /// <summary>换成这个产区存着的样子（地貌、种子没变就不重算地面）；位置、转角、选的蓝图留着。</summary>
            public void Set(ZoneState z)
            {
                bool sameGround = Zone != null && Zone.Landform == z.Landform && Zone.Seed == z.Seed;
                Zone = z;
                if (!sameGround) { Rules = ZoneState.Rules(z.Landform, z.Seed); Ground = ZoneFort.Ground(Rules); if (mapBase != null) UnityEngine.Object.Destroy(mapBase); mapBase = null; ViewSpan = 0f; }
                if (ViewSpan <= 0f && !NoMap) LookAtFort();   // 里面已经画了一遍
                Refresh();
            }

            /// <summary>位置吸附到格子上（和服务器落地时同一个数，ZoneFort.Moved）。</summary>
            public void MoveTo(float x, float z)
            {
                float snap = Rules.Pve.Fort.PlaceSnap;
                if (snap > 0f) { x = Mathf.Round(x / snap) * snap; z = Mathf.Round(z / snap) * snap; }
                At = new Vector2(x, z); Refresh();
            }

            /// <summary>仓库里够不够付（多退少补：只看要付的那几种）。</summary>
            public bool Affordable { get { if (Preview == null) return false; for (int m = 0; m < Preview.Pay.Length; m++) if (Preview.Pay[m] > Zone.Materials[m]) return false; return true; } }

            /// <summary>本机算一遍落完的样子和价钱（与服务器同一个 ZoneFort.Place），重画小地图。</summary>
            public void Refresh()
            {
                Preview = null;
                if (Zone == null) return;
                if (PickBp != null && At.x >= 0f) Preview = ZoneFort.Place(Zone.Layout, PickBp, At.x, At.y, Turn, Replace, Rules, Ground, Zone.Health);
                if (!NoMap) DrawMap();
            }

            void DrawMap()
            {
                if (ViewSpan <= 0f) { ViewSpan = Rules.ArenaSize; ViewMin = new Vector2(0f, 0f); }
                int n = MapPx; float px = ViewSpan / n;
                if (mapBase == null)
                {
                    mapBase = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
                    float lo = float.MaxValue, hi = float.MinValue;
                    var h = new float[n * n];
                    for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { float v = Ground.FieldHeight(ViewMin.x + (x + 0.5f) * px, ViewMin.y + (y + 0.5f) * px); h[y * n + x] = v; lo = Math.Min(lo, v); hi = Math.Max(hi, v); }
                    var pix = new Color32[n * n];
                    for (int k = 0; k < pix.Length; k++)
                    {
                        float t = hi > lo ? (h[k] - lo) / (hi - lo) : 0.5f;
                        bool wet = Ground.WaterLevel != Terrain.NoWater && h[k] < Ground.WaterLevel;
                        pix[k] = wet ? new Color32(60, 110, 170, 255) : new Color32((byte)(70 + 110 * t), (byte)(110 + 90 * t), (byte)(60 + 60 * t), 255);
                    }
                    float x0, z0, x1, z1; ZoneFort.LandingPatch(Rules, out x0, out z0, out x1, out z1);
                    Fill(pix, x0, z0, x1, z1, new Color32(190, 70, 60, 255), 0.55f);   // 进攻方落点：不能建（WLD-52）
                    mapBase.SetPixels32(pix); mapBase.Apply();
                }
                var o = mapBase.GetPixels32();
                if (Zone.Layout.Parts.Length > 0)   // 新产区里还没有堡垒（ARC-R320）
                    foreach (var s in Bake.Run(Zone.Layout, new Vec3(0f, 0f, 0f)).Solids.Items) Fill(o, s.Min.X, s.Min.Z, s.Max.X, s.Max.Z, new Color32(70, 70, 75, 255), 1f);
                if (Preview != null && Preview.Result != null)
                {
                    var c = Preview.Valid ? new Color32(80, 230, 240, 255) : new Color32(250, 60, 60, 255);
                    for (int i = Zone.Layout.Parts.Length - Preview.Removed; i < Preview.Result.Parts.Length; i++)
                    {
                        var p = Preview.Result.Parts[i]; var s = Solid.Turned(p.Pos, p.Half, p.Yaw, p.Pitch, p.Roll);
                        Fill(o, s.Min.X, s.Min.Z, s.Max.X, s.Max.Z, c, 1f);
                    }
                }
                if (Map == null) Map = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
                Map.SetPixels32(o); Map.Apply();
            }

            void Fill(Color32[] pix, float x0, float z0, float x1, float z1, Color32 c, float alpha)
            {
                int n = MapPx; float px = ViewSpan / n;
                x0 -= ViewMin.x; x1 -= ViewMin.x; z0 -= ViewMin.y; z1 -= ViewMin.y;
                if (x1 <= 0f || z1 <= 0f || x0 >= ViewSpan || z0 >= ViewSpan) return;   // 整块在这一块图的外面
                int ix0 = Mathf.Clamp(Mathf.FloorToInt(x0 / px), 0, n - 1), ix1 = Mathf.Clamp(Mathf.CeilToInt(x1 / px), 1, n);
                int iz0 = Mathf.Clamp(Mathf.FloorToInt(z0 / px), 0, n - 1), iz1 = Mathf.Clamp(Mathf.CeilToInt(z1 / px), 1, n);
                for (int z = iz0; z < iz1; z++) for (int x = ix0; x < ix1; x++) pix[z * n + x] = Color32.Lerp(pix[z * n + x], c, alpha);
            }

            /// <summary>发给服务器的那一串（/zone/place 的 fort、x、z、turn、mode）。</summary>
            public string Query()
            {
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                return "&fort=" + Pick + "&x=" + At.x.ToString("0.###", inv) + "&z=" + At.y.ToString("0.###", inv) + "&turn=" + Turn + "&mode=" + (Replace ? "replace" : "add");
            }
        }

        string placeMsg = "";
        bool mapDragging;   // 正在柜台的小地图上点着、拖着
        Vector2 placeScroll;

        // ---- 在产区里对着地面摆 ----
        ZonePlacer groundPlacer;      // 不是 null：正在对着地面摆（人在这个产区里）
        bool groundPinned, groundBarHover; int groundViewWas;

        /// <summary>开始对着地面摆：换成俯视（STN-R67.3），虚影跟着指的地面走。</summary>
        void GroundPlaceBegin(ZonePlacer pl)
        {
            groundPlacer = pl; pl.NoMap = true; groundPinned = false; placeMsg = "";
            groundViewWas = viewMode; viewMode = 0;
        }
        void GroundPlaceEnd() { if (groundPlacer == null) return; groundPlacer.NoMap = false; groundPlacer = null; viewMode = groundViewWas; }

        /// <summary>每帧（ReadInput 里，指的地面点算完以后）：虚影跟着指的地面走（吸附 1 米，换了格才重算）；在地面上点一下钉住或放开。离开这个产区就收掉。</summary>
        void GroundPlaceKeys()
        {
            if (groundPlacer == null) return;
            if (phase != Phase.Playing || !CameByShip || landedSlot != groundPlacer.Zone.Slot) { GroundPlaceEnd(); return; }
            if (pressLanded && !groundBarHover) groundPinned = !groundPinned;
            if (groundPinned || groundBarHover || !aimGroundOk) return;
            float snap = Mathf.Max(0.01f, groundPlacer.Rules.Pve.Fort.PlaceSnap);
            float x = Mathf.Round(aimGround.X / snap) * snap, z = Mathf.Round(aimGround.Z / snap) * snap;
            if (x != groundPlacer.At.x || z != groundPlacer.At.y) groundPlacer.MoveTo(x, z);
        }

        /// <summary>每帧：地上的虚影——要落的那一座新放的每块零件，绿的放得下而且付得起，红的不行。</summary>
        void RenderGroundPlaceGhost()
        {
            var pl = groundPlacer;
            if (pl == null || pl.Preview == null || pl.Preview.Result == null) return;
            bool ok = pl.Preview.Valid && pl.Affordable;
            for (int i = pl.Zone.Layout.Parts.Length - pl.Preview.Removed; i < pl.Preview.Result.Parts.Length; i++) view.DrawBuildGhost(pl.Preview.Result.Parts[i], ok);
        }

        /// <summary>价钱那一句：付多少、退多少、仓库够不够（ARC-R317 多退少补）；can：现在能不能确认落下。</summary>
        string PlacerPrice(ZonePlacer pl, out bool can)
        {
            can = false;
            if (pl.PickBp == null) return T("pick a blueprint first", "先选一张蓝图");
            if (pl.Preview == null) return T("then point at where it goes", "再指到要放的位置");
            if (!pl.Preview.Valid) return T("cannot place here: ", "放不下：") + string.Join("; ", pl.Preview.Problems.ToArray());
            if (!pl.Zone.Mine && pl.Preview.Removed > 0) return T("cannot place here: it overlaps the landlord's buildings (in a friend's zone you can only add)", "放不下：压着地主已有的建筑（在好友的产区里只能加建）");
            var pay = new List<string>(); var back = new List<string>(); var lack = new List<string>();
            for (int m = 0; m < pl.Preview.Pay.Length; m++)
            {
                int p = pl.Preview.Pay[m];
                if (p > 0) { pay.Add(p + " " + ShortMaterial(m)); if (p > pl.Zone.Materials[m]) lack.Add((p - pl.Zone.Materials[m]) + " " + ShortMaterial(m)); }
                else if (p < 0) back.Add(-p + " " + ShortMaterial(m));
            }
            can = lack.Count == 0;
            return "+" + pl.Preview.Added + T(" parts, -", " 块，-") + pl.Preview.Removed + T(" parts.  ", " 块。") + T("pay: ", "付：") + (pay.Count == 0 ? T("nothing", "不用付") : string.Join(", ", pay.ToArray()))
                + (back.Count == 0 ? "" : T("   get back: ", "   退：") + string.Join(", ", back.ToArray()))
                + (can ? T("   (the warehouse has enough)", "   （仓库够）") : T("   SHORT OF: ", "   仓库还差：") + string.Join(", ", lack.ToArray()));
        }

        /// <summary>对着地面摆时屏幕下方的那一条：价钱，和转 90 度、整座换掉或加建、钉住、确认落下、取消几个按钮（触屏也是点这些，不靠快捷键）。</summary>
        void GroundPlaceHud(float w, float h)
        {
            var pl = groundPlacer;
            if (pl == null) return;
            ClayStyles();
            var bar = new Rect(w * 0.5f - 380f, h - 270f, 760f, 104f);   // 在底部技能栏的上面（Unity 查看 r563：原来在 h-150，压住了技能栏）
            groundBarHover = bar.Contains(Event.current.mousePosition);
            Panel(bar);
            bool can; string price = PlacerPrice(pl, out can);
            bool wrap = ink.wordWrap; ink.wordWrap = true;
            GUI.Label(new Rect(bar.x + 12f, bar.y + 6f, bar.width - 24f, 40f), (pl.PickName ?? "") + "  " + price + (placeMsg.Length > 0 ? "   " + placeMsg : ""), ink);
            ink.wordWrap = wrap;
            float x = bar.x + 12f, y = bar.y + 56f;
            if (DeskButton(new Rect(x, y, 110f, 36f), T("turn 90", "转 90 度") + " " + (pl.Turn * 90) + "°", Color.white)) { pl.Turn = (pl.Turn + 1) % 4; pl.Refresh(); }
            x += 118f;
            if (pl.Zone.Mine)   // 在好友的产区里只能加建（STN-R72 先定第 3 条）：不给“整座换掉”
            {
                if (DeskButton(new Rect(x, y, 100f, 36f), T("replace all", "整座换掉"), pl.Replace ? ClayAmber : Color.white) && !pl.Replace) { pl.Replace = true; pl.Refresh(); }
                x += 108f;
                if (DeskButton(new Rect(x, y, 80f, 36f), T("build inside", "加建"), !pl.Replace ? ClayAmber : Color.white) && pl.Replace) { pl.Replace = false; pl.Refresh(); }
                x += 88f;
            }
            if (DeskButton(new Rect(x, y, 130f, 36f), groundPinned ? T("pinned: move it", "钉住了：再挪") : T("pin here", "钉在这里"), groundPinned ? ClayAmber : Color.white)) groundPinned = !groundPinned;
            x += 138f;
            if (DeskButton(new Rect(x, y, 130f, 36f), T("PLACE", "确认落下"), can ? new Color(0.75f, 0.95f, 0.78f) : new Color(0.8f, 0.8f, 0.8f)) && can)
                StartCoroutine(PlacerConfirm(pl, text => { try { SetZone(text); } catch (Exception) { } GroundPlaceEnd(); Notice(T("placed: it takes 20 s to build; stand still beside it for 3 s to speed it up", "落下了：20 秒建成，在旁边站定 3 秒能加快"), 6f); }));
            x += 138f;
            if (DeskButton(new Rect(x, y, 90f, 36f), T("cancel", "取消"), Color.white)) GroundPlaceEnd();
        }

        /// <summary>选一座自己存过的堡垒来摆：取回蓝图，重算。</summary>
        System.Collections.IEnumerator PlacerPick(ZonePlacer pl, string id, string name)
        {
            placeMsg = T("fetching the blueprint...", "正在取蓝图……");
            yield return Http("GET", "/forts/" + id + "?", text => { pl.Pick = id; pl.PickName = name; pl.PickBp = Blueprint.Parse(text); placeMsg = ""; }, why => placeMsg = why);
            pl.Refresh();
        }

        /// <summary>确认落下：服务器按同一段再算一遍、扣素材、存；回新的产区。</summary>
        System.Collections.IEnumerator PlacerConfirm(ZonePlacer pl, Action<string> placed)
        {
            if (pl.Pick == null || pl.Preview == null || !pl.Preview.Valid) yield break;
            placeMsg = T("placing...", "正在落下……");
            yield return Http("POST", "/zone/place?" + SlotQuery(pl.Zone.Slot) + pl.Query(), text =>
            {
                placeMsg = T("placed: it takes 20 s to build", "落下了：20 秒建成");
                pl.Pick = null; pl.PickName = null; pl.PickBp = null; pl.At = new Vector2(-1f, -1f);   // 位置也放下（Unity 查看 r557：“2. 在图上点……”后面还留着上一次的坐标）。 落下了就放下这张蓝图：要再落一份重新选（Unity 查看 r555：虚影留在原地，再按一次“确认落下”会在原地免费换一遍、建造时间从头算）
                placed(text); pl.Refresh();
            }, why => placeMsg = why);
        }

        /// <summary>
        /// 对着俯视图摆（产区管理柜台里的远程摆放）：左边小地图——灰的是立着的堡垒、红的是进攻方落点（不能建）、青的是要落的那一座（放不下是红的）；
        /// 在图上点或者拖就是挪位置（吸附 1 米）。右边：选蓝图、转 90 度、整座换掉还是加建、价钱（付多少、退多少、仓库够不够）、确认落下。
        /// area：画在哪。placed：落下以后服务器回的新产区。
        /// </summary>
        void PlacerMapGui(ZonePlacer pl, Rect area, Action<string> placed)
        {
            float map = Mathf.Min(area.height, 300f);
            var mr = new Rect(area.x, area.y, map, map);
            if (pl.Map != null) GUI.DrawTexture(mr, pl.Map);
            // 图的左上角三个按钮：放大、缩小、整张图（放大了建筑和虚影才看得清；触屏也是点这些）。先画按钮：点在按钮上不算在图上点
            bool full = pl.ViewSpan >= pl.Rules.ArenaSize, closest = pl.ViewSpan <= ZonePlacer.MinSpan;
            if (DeskButton(new Rect(mr.x + 4f, mr.y + 4f, 30f, 26f), "+", closest ? new Color(0.8f, 0.8f, 0.8f) : Color.white) && !closest) pl.Zoom(0.5f);
            if (DeskButton(new Rect(mr.x + 38f, mr.y + 4f, 30f, 26f), "-", full ? new Color(0.8f, 0.8f, 0.8f) : Color.white) && !full) pl.Zoom(2f);
            if (DeskButton(new Rect(mr.x + 72f, mr.y + 4f, 56f, 26f), T("all", "全图"), full ? new Color(0.8f, 0.8f, 0.8f) : Color.white) && !full) pl.Look(0f, 0f, pl.Rules.ArenaSize);
            var ev = Event.current;
            if ((ev.type == EventType.MouseDown || ev.type == EventType.MouseDrag) && mr.Contains(ev.mousePosition))
            {
                pl.MoveTo(pl.ViewMin.x + (ev.mousePosition.x - mr.x) / mr.width * pl.ViewSpan, pl.ViewMin.y + (1f - (ev.mousePosition.y - mr.y) / mr.height) * pl.ViewSpan);   // 地图上方是 +z
                mapDragging = true;
                ev.Use();
            }
            // 松手以后小地图自己挪到以刚点的那一点为中心（STN-R84“直接自动复位就好，不要让用户产生学习成本”）：放大着也能一路点过去，不用先缩小再放大
            if (mapDragging && ev.rawType == EventType.MouseUp) { mapDragging = false; if (pl.At.x >= 0f && pl.ViewSpan < pl.Rules.ArenaSize) pl.Look(pl.At.x, pl.At.y, pl.ViewSpan); }
            float x = mr.xMax + 14f, wide = area.xMax - x, y = area.y;
            bool wrap = ink.wordWrap; ink.wordWrap = true;
            GUI.Label(new Rect(x, y, wide, 22f), T("1. pick a blueprint (your saved fortresses)", "1. 选一张蓝图（自己存过的堡垒）"), inkBold); y += 24f;
            if (pveForts == null) GUI.Label(new Rect(x, y, wide, 22f), pveFortMsg, ink);
            else if (pveForts.Count == 0) GUI.Label(new Rect(x, y, wide, 40f), T("none saved yet: build one at the blueprint desk first", "还没存过：先到蓝图试验场的蓝图台搭一座存下来"), ink);
            else
            {
                var view = new Rect(x, y, wide, 96f);
                placeScroll = GUI.BeginScrollView(view, placeScroll, new Rect(0f, 0f, wide - 20f, pveForts.Count * 32f));
                for (int k = 0; k < pveForts.Count; k++)
                {
                    var row = pveForts[k];
                    if (DeskButton(new Rect(0f, k * 32f, wide - 22f, 28f), row[1], pl.Pick == row[0] ? ClayAmber : Color.white) && pl.Pick != row[0]) StartCoroutine(PlacerPick(pl, row[0], row[1]));
                }
                GUI.EndScrollView();
            }
            y += 102f;
            GUI.Label(new Rect(x, y, wide, 22f), T("2. tap or drag on the map (snaps to 1 m)", "2. 在图上点或拖动来挪位置（吸附 1 米）") + (pl.At.x >= 0f ? "  (" + pl.At.x.ToString("0") + ", " + pl.At.y.ToString("0") + ")" : ""), inkBold); y += 26f;
            if (DeskButton(new Rect(x, y, 96f, 30f), T("turn 90", "转 90 度") + " " + (pl.Turn * 90) + "°", Color.white)) { pl.Turn = (pl.Turn + 1) % 4; pl.Refresh(); }
            if (DeskButton(new Rect(x + 104f, y, 96f, 30f), T("replace all", "整座换掉"), pl.Replace ? ClayAmber : Color.white) && !pl.Replace) { pl.Replace = true; pl.Refresh(); }
            if (DeskButton(new Rect(x + 208f, y, 96f, 30f), T("build inside", "加建"), !pl.Replace ? ClayAmber : Color.white) && pl.Replace) { pl.Replace = false; pl.Refresh(); }
            y += 36f;
            // 价钱：付多少、退多少、仓库够不够（ARC-R317 多退少补）
            bool can; string price = PlacerPrice(pl, out can);
            GUI.Label(new Rect(x, y, wide, 62f), price, ink); y += 66f;
            if (DeskButton(new Rect(x, y, 150f, 34f), T("3. PLACE", "3. 确认落下"), can ? new Color(0.75f, 0.95f, 0.78f) : new Color(0.8f, 0.8f, 0.8f)) && can) StartCoroutine(PlacerConfirm(pl, placed));
            GUI.Label(new Rect(x + 160f, y, wide - 160f, 34f), placeMsg, ink);
            ink.wordWrap = wrap;
        }
    }
}
