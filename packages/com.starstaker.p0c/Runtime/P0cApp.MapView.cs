// 客户端：小地图和大地图（STN-R122.7“任何场景都需要小地图，小地图也应该可以随时点开变成大地图界面，玩家可以拖拽查看视野外的内容，参考 mmorpg 的小地图”）。
// 小地图：右下角一块，以自己为中心、照一定的范围画；点一下（或按 M）打开大地图。
// 大地图：一整块面板，开始时整张地图都看得见；鼠标、手指拖着看别处，滚轮、＋－键放大缩小，◎ 回到自己，× 或 Esc、M 关上。
// 画什么（背景、建筑、图标、人）在 P0cApp.StationMap.cs。图标都是占位（Claude 先定，等美术资产到位）。
using StarStaker.Sim;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        bool mapOpen, bigMapDragging;
        Vector2 mapPan, mapDragLast;   // 大地图正中对着世界里的哪一点（x、z）
        float mapZoom = 1f;            // 1：整张地图正好放得下
        const float MiniRadius = 60f;  // 占位：小地图从自己到边上照多少米
        const float MapZoomMax = 12f;

        /// <summary>小地图在界面上的位置。PvE 对局里和原来一样（按键提示框下面、战斗键上面）；别的场景在战斗键和“view: …”那行字上面。</summary>
        Rect MiniMapRect(float w, float h)
        {
            float barRight = w * 0.5f + 300f + 44f;   // 离护盾条右端留出空当（Unity 第二十四次查看：贴着“390”）
            float bottom = core.Pve.Seen ? CombatRowTop(w, h) - 8f : CombatRowTop(w, h) - 30f, most = core.Pve.Seen ? Mathf.Min(184f, bottom - (h - 200f)) : 170f;
            // 不压右边那一列功能键（Unity 第二十四次查看：窗口放大时“好友”键压住了小地图右上角）：放不下就缩小，再不行挪到那一列左边
            float keysBottom = 0f; float sc = GuiScale;
            if (FriendsKeyShown) keysBottom = Mathf.Max(keysBottom, (Screen.height - FriendsRect.y) / sc);
            if (BagKeyDrawn) keysBottom = Mathf.Max(keysBottom, (Screen.height - GearRect.y) / sc);
            if (AccountKeyShown) keysBottom = Mathf.Max(keysBottom, (Screen.height - AccountRect.y) / sc);
            float right = w - 12f, size = Mathf.Clamp(Mathf.Min(right - barRight, Mathf.Min(most, bottom - keysBottom - 8f)), 90f, 184f);
            if (bottom - size < keysBottom + 8f) right = Mathf.Min(right, KeysLeft(w));   // 还是压着：挪到那一列左边
            return new Rect(right - size, bottom - size, size, size);
        }

        /// <summary>小地图：以自己为中心。点一下打开大地图。大地图开着、开着别的面板时不画。</summary>
        void DrawMiniMap(float w, float h)
        {
            if (core.Entity < 0 || core.Terrain == null || mapOpen || AnyPanelOpen || Assembling) return;   // 拼装时不画：压住零件库最右一列（Unity 第三十一次查看）
            var r = MiniMapRect(w, h);
            Panel(r, new Color(0.35f, 0.34f, 0.4f));
            var me = new Vector2(core.Predicted.Pos.X, core.Predicted.Pos.Z);
            if (Event.current.type == EventType.Repaint) DrawMapContent(new Rect(r.x + 4f, r.y + 4f, r.width - 8f, r.height - 8f), me, (r.width * 0.5f - 4f) / MiniRadius);
            if (GUI.Button(r, GUIContent.none, GUIStyle.none)) OpenBigMap();
        }

        /// <summary>这一下点击归地图（点小地图、点大地图的按钮、在大地图上拖）：不算开枪，松开时也不补一枪（Unity 第二十六次查看：点地图像是开了枪）。</summary>
        void SwallowMapClick() { guiPressAt = Time.unscaledTime; pressOnGui = true; tapShot = false; }

        void OpenBigMap() { SwallowMapClick(); mapOpen = true; mapZoom = 1f; mapPan = MapExtent * 0.5f; bigMapDragging = false; }   // 一开始整张地图都在框里、居中（Unity 第二十四次查看：原来对着自己，偏到一边、被切掉一块）

        /// <summary>整张地图有多大（世界里的米）：空间站摊平是一圈长、两圈宽；别的场景是方的场地。</summary>
        Vector2 MapExtent { get { return InStation ? new Vector2(StationLayout.Circ, StationLayout.Width) : new Vector2(core.Terrain.Size, core.Terrain.Size); } }

        /// <summary>大地图：盖在画面上（右边那一列功能键、右下的战斗键不盖住）。拖、滚轮、＋－、◎、×。</summary>
        void DrawBigMap(float w, float h)
        {
            if (!mapOpen || core.Terrain == null) return;
            var box = new Rect(24f, 56f, Mathf.Max(240f, KeysLeft(w) - 48f), Mathf.Max(200f, CombatRowTop(w, h) - 72f));
            var ev0 = Event.current; bool e0IsMouse = ev0.isMouse && ev0.type != EventType.MouseMove;
            Panel(box);
            var area = new Rect(box.x + 10f, box.y + 46f, box.width - 20f, box.height - 56f);
            Vector2 ext = MapExtent; float fit = Mathf.Min(area.width / ext.x, area.height / ext.y), scale = fit * mapZoom;
            // 按钮（左上，右上角在测试时点不到，TPL-R142）：关上、放大、缩小、回到自己
            if (e0IsMouse) SwallowMapClick();   // 大地图开着：上面的每一下点击都归它
            if (ClayButton(new Rect(box.x + 10f, box.y + 8f, 34f, 30f), "×")) { mapOpen = false; SwallowMapClick(); return; }
            if (ClayButton(new Rect(box.x + 52f, box.y + 8f, 34f, 30f), "+")) mapZoom = Mathf.Min(MapZoomMax, mapZoom * 1.5f);
            if (ClayButton(new Rect(box.x + 92f, box.y + 8f, 34f, 30f), "−")) mapZoom = Mathf.Max(1f, mapZoom / 1.5f);
            if (ClayButton(new Rect(box.x + 132f, box.y + 8f, 34f, 30f), "◎")) mapPan = new Vector2(core.Predicted.Pos.X, core.Predicted.Pos.Z);
            // 拖着看别处（鼠标、手指同一套事件）；滚轮放大缩小
            var e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && area.Contains(e.mousePosition)) { bigMapDragging = true; mapDragLast = e.mousePosition; e.Use(); }
            else if (e.type == EventType.MouseDrag && bigMapDragging)
            {
                Vector2 d = e.mousePosition - mapDragLast; mapDragLast = e.mousePosition;
                mapPan.x -= d.x / scale; mapPan.y += d.y / scale; e.Use();
            }
            else if (e.type == EventType.MouseUp && bigMapDragging) { bigMapDragging = false; e.Use(); }
            else if (e.type == EventType.ScrollWheel && area.Contains(e.mousePosition)) { mapZoom = Mathf.Clamp(mapZoom * (e.delta.y > 0f ? 1f / 1.2f : 1.2f), 1f, MapZoomMax); e.Use(); }
            // 不拖出地图：看得到的那一块不出地图（比框小的那一边就居中；空间站沿圆环方向是一圈，绕回来）。缩小时跟着往中间收（Unity 第二十四次查看：缩小后据点被挤到框外）
            scale = fit * mapZoom;
            float halfW = area.width * 0.5f / scale, halfH = area.height * 0.5f / scale;
            if (halfW * 2f >= ext.x) mapPan.x = ext.x * 0.5f;   // 框比地图宽：居中（空间站也是，Unity 第二十五次查看：缩到最小时偏了、绕了一格）
            else mapPan.x = InStation ? Mathf.Repeat(mapPan.x, ext.x) : Mathf.Clamp(mapPan.x, halfW, ext.x - halfW);
            mapPan.y = halfH * 2f >= ext.y ? ext.y * 0.5f : Mathf.Clamp(mapPan.y, halfH, ext.y - halfH);
            if (e.type == EventType.Repaint) DrawMapContent(area, mapPan, scale);
        }

        /// <summary>世界里的一点（x、z）在地图这一块里的位置：centre 对着这一块正中，scale 是每米多少界面单位。空间站沿圆环方向绕一圈，取离正中近的那一份。</summary>
        Vector2 MapPoint(Rect a, Vector2 centre, float scale, float x, float z)
        {
            float dx = x - centre.x;
            if (InStation) dx = Mathf.Repeat(dx + StationLayout.Circ * 0.5f, StationLayout.Circ) - StationLayout.Circ * 0.5f;
            return new Vector2(a.width * 0.5f + dx * scale, a.height * 0.5f - (z - centre.y) * scale);
        }

        /// <summary>画地图的内容（只在 Repaint 里调）：裁在 area 里，先背景，再建筑、图标，最后是人，自己画在最上面。</summary>
        void DrawMapContent(Rect area, Vector2 centre, float scale)
        {
            GUI.BeginGroup(area);
            var a = new Rect(0f, 0f, area.width, area.height);
            Fill(a, new Color(0.2f, 0.21f, 0.25f));
            if (InStation) StationMapBackground(a, centre, scale); else TerrainMapBackground(a, centre, scale);
            FortMapMarks(a, centre, scale);
            if (InStation) StationMapMarks(a, centre, scale); else FogMapLayer(a, centre, scale);   // 迷雾盖在地形、建筑上，人在它上面（空间站里没有敌人：不蒙）
            PeopleMapMarks(a, centre, scale);
            GUI.EndGroup();
        }

        /// <summary>地图上的一个图标（占位：方块、圆、菱形三种形状，带深色描边）。shape：0 方、1 圆、2 菱形。</summary>
        void MapIcon(Vector2 at, int shape, Color col, float size)
        {
            // 菱形是一张图，不转 GUI.matrix：转的中心不算界面缩放，窗口小的时候菱形跑到别处（Unity 第三十一次查看）
            var tex = shape == 1 && bubbleTex != null ? bubbleTex : shape == 2 ? DiamondTex : Texture2D.whiteTexture;
            if (shape == 2) size *= 1.06f;
            var outer = new Rect(at.x - size * 0.5f - 1.5f, at.y - size * 0.5f - 1.5f, size + 3f, size + 3f);
            var inner = new Rect(at.x - size * 0.5f, at.y - size * 0.5f, size, size);
            var c = GUI.color;
            GUI.color = Ink; GUI.DrawTexture(outer, tex);
            GUI.color = col; GUI.DrawTexture(inner, tex);
            GUI.color = c;
        }

        static Texture2D diamondTex;
        static Texture2D DiamondTex
        {
            get
            {
                if (diamondTex != null) return diamondTex;
                const int n = 32; const float half = (n - 1) * 0.5f;
                diamondTex = new Texture2D(n, n, TextureFormat.RGBA32, false);
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++) diamondTex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(half + 0.5f - Mathf.Abs(x - half) - Mathf.Abs(y - half))));
                diamondTex.Apply();
                return diamondTex;
            }
        }
    }
}
