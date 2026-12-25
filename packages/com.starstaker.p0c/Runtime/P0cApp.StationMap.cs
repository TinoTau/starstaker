// 客户端：地图上画什么（小地图、大地图共用，P0cApp.MapView.cs）。全是占位（Claude 先定；STN-R122.7“具体细节等美术资产到位”）：
//   背景：空间站是两个圆环摊平的十间房；别的场景是一张按地形算的底图（高低、水、挡路的东西），地形变了重算。
//   建筑：每栋一块深色（PvE 里按耐久变色）；功能设施画一个图标（STN-R122.7 产区里每个功能设施的图标）。
//   空间站里每个操作台一个图标（STN-R122.7）。人：自己蓝、队友蓝菱形带白边、己方别的人浅蓝、敌人红、首领大红点、能源动物黄。
// 另外指挥室头上挂同一个图标（STN-R122.2“不要用文字，有必要的话给小地图和建筑头上挂图标”）。
using StarStaker.Sim;
using StarStaker.Sim.Net;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        // ---- 图标（占位：形状 + 颜色；0 方、1 圆、2 菱形）----
        static void FacilityIcon(FacilityKind k, out int shape, out Color col)
        {
            switch (k)
            {
                case FacilityKind.Command: shape = 0; col = new Color(0.30f, 0.55f, 1f); return;
                case FacilityKind.Energy: shape = 2; col = new Color(1f, 0.85f, 0.25f); return;
                case FacilityKind.Workshop: shape = 1; col = new Color(1f, 0.6f, 0.25f); return;
                case FacilityKind.VehicleWorkshop: shape = 0; col = new Color(0.4f, 0.85f, 0.45f); return;
                case FacilityKind.Port: shape = 2; col = new Color(0.4f, 0.9f, 0.9f); return;
                default: shape = 1; col = new Color(0.9f, 0.9f, 0.9f); return;
            }
        }
        static void StationMapIcon(StationUse u, out int shape, out Color col)
        {
            switch (u)
            {
                case StationUse.Ship: shape = 2; col = new Color(0.4f, 0.9f, 0.9f); return;
                case StationUse.Bank: shape = 0; col = new Color(1f, 0.85f, 0.25f); return;
                case StationUse.Auction: shape = 0; col = new Color(1f, 0.55f, 0.75f); return;
                case StationUse.ZoneDesk: shape = 2; col = new Color(0.30f, 0.55f, 1f); return;
                case StationUse.StarMap: case StationUse.Ops: case StationUse.Squad: shape = 1; col = new Color(0.7f, 0.5f, 1f); return;
                case StationUse.RobotWorks: case StationUse.RobotBox: case StationUse.PodBay: shape = 1; col = new Color(1f, 0.6f, 0.25f); return;
                case StationUse.Storage: case StationUse.TrialBox: shape = 0; col = new Color(0.65f, 0.5f, 0.35f); return;
                case StationUse.BlueprintTest: case StationUse.Assembly: shape = 2; col = new Color(0.4f, 0.85f, 0.45f); return;
                case StationUse.Challenge: shape = 1; col = new Color(1f, 0.35f, 0.3f); return;
                case StationUse.Leisure: shape = 1; col = new Color(1f, 0.55f, 0.75f); return;
                default: shape = StationProps.IsGearBench(u) ? 2 : 1; col = new Color(0.95f, 0.75f, 0.35f); return;
            }
        }

        // ---- 背景 ----
        /// <summary>盖满整个场地的一张 n×n 的图（底图、迷雾各一张）。</summary>
        static Texture2D MapTexture(int n) { return new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp }; }
        /// <summary>把盖满整个场地的一张图画到地图上（纹理第 0 行在下面，GUI 画纹理也是）。</summary>
        void DrawFieldTexture(Texture2D tex, Rect a, Vector2 c, float s)
        {
            Vector2 lt = MapPoint(a, c, s, 0f, core.Terrain.Size), rb = MapPoint(a, c, s, core.Terrain.Size, 0f);
            GUI.DrawTexture(new Rect(lt.x, lt.y, rb.x - lt.x, rb.y - lt.y), tex);
        }
        void StationMapBackground(Rect a, Vector2 c, float s)
        {
            int hereRing, hereRoom; bool inRoom = StationLayout.RoomAt(core.Predicted.Pos, out hereRing, out hereRoom);
            for (int ring = 0; ring < StationLayout.Rings; ring++)
                for (int k = 0; k < StationLayout.RoomsPerRing; k++)
                {
                    Vec2 mid = StationLayout.Centre(ring, k);
                    Vector2 p = MapPoint(a, c, s, mid.X, mid.Z);
                    float rw = StationLayout.RoomLen * s - 2f, rh = StationLayout.RingWidth * s;
                    Fill(new Rect(p.x - rw * 0.5f, p.y - rh * 0.5f, rw, rh), inRoom && ring == hereRing && k == hereRoom ? new Color(0.98f, 0.88f, 0.6f) : new Color(0.88f, 0.86f, 0.8f));
                }
        }

        Texture2D groundTex; StarStaker.Sim.Terrain groundFor; int groundVersion = -1;
        const int GroundTexSize = 128;   // 占位：底图多细
        /// <summary>场地的底图：每格看高低、水、挡不挡路（地形变了重算，一局一两次）。</summary>
        void TerrainMapBackground(Rect a, Vector2 c, float s)
        {
            var t = core.Terrain;
            if (groundTex == null || !ReferenceEquals(groundFor, t) || groundVersion != t.Version)
            {
                if (groundTex == null) groundTex = MapTexture(GroundTexSize);
                groundFor = t; groundVersion = t.Version;
                var px = new Color32[GroundTexSize * GroundTexSize]; float cell = t.Size / GroundTexSize, lo = float.MaxValue, hi = float.MinValue;
                var hs = new float[px.Length];
                for (int j = 0; j < GroundTexSize; j++) for (int i = 0; i < GroundTexSize; i++) { float hgt = t.FieldHeight((i + 0.5f) * cell, (j + 0.5f) * cell); hs[j * GroundTexSize + i] = hgt; lo = Mathf.Min(lo, hgt); hi = Mathf.Max(hi, hgt); }
                for (int j = 0; j < GroundTexSize; j++)
                    for (int i = 0; i < GroundTexSize; i++)
                    {
                        float x = (i + 0.5f) * cell, z = (j + 0.5f) * cell, hgt = hs[j * GroundTexSize + i];
                        Color col;
                        if (t.WaterLevel != StarStaker.Sim.Terrain.NoWater && hgt < t.WaterLevel) col = new Color(0.25f, 0.45f, 0.7f);
                        else if (t.CircleBlocked(StarStaker.Sim.Terrain.MainRoom, x, z, cell * 0.35f)) col = new Color(0.28f, 0.27f, 0.3f);
                        else { float k = hi > lo ? (hgt - lo) / (hi - lo) : 0.5f; col = Color.Lerp(new Color(0.55f, 0.6f, 0.45f), new Color(0.85f, 0.82f, 0.7f), k); }
                        px[j * GroundTexSize + i] = col;
                    }
                groundTex.SetPixels32(px); groundTex.Apply(false);
            }
            DrawFieldTexture(groundTex, a, c, s);
        }

        // ---- 迷雾（STN-R124.1“大地图保留迷雾，显示基本地形就好，参考魔兽争霸3，己方单位的视野共享”）----
        // 地形底图一直看得到；己方的人和机器人看得见的范围是亮的，范围外蒙一层灰。看得见的范围按各自的视野半径（SightRange）画圆，
        // 不算墙挡视线（占位，Claude 先定：服务器发不发敌人才是真正的迷雾，GDD-01-R013；这一层只是让人看出自己一方看得到哪里）。
        Texture2D fogTex; float fogAt = -1f;
        const int FogTexSize = 64; const float FogEverySec = 0.3f;
        void FogMapLayer(Rect a, Vector2 c, float s)
        {
            var t = core.Terrain; if (t == null) return;
            if (fogTex == null) fogTex = MapTexture(FogTexSize);
            if (Time.unscaledTime - fogAt >= FogEverySec)
            {
                fogAt = Time.unscaledTime;
                var eyes = new System.Collections.Generic.List<Vector3>();   // x、z、半径
                if (core.Alive) eyes.Add(new Vector3(core.Predicted.Pos.X, core.Predicted.Pos.Z, core.Rules.Units[core.Unit].SightRange));
                for (int id = 0; id < core.EntityCount; id++)
                {
                    RemoteEntity e;
                    if (id == core.Entity || !core.GetRemote(id, clockMs, out e) || !e.Alive || e.Faction != core.Faction) continue;
                    if (e.Kind != EntityKind.Player && e.Kind != EntityKind.Robot && e.Kind != EntityKind.Monster) continue;
                    eyes.Add(new Vector3(e.Pos.X, e.Pos.Z, core.Rules.Units[e.Unit].SightRange));
                }
                var px = new Color32[FogTexSize * FogTexSize]; float cell = t.Size / FogTexSize;
                for (int j = 0; j < FogTexSize; j++)
                    for (int i = 0; i < FogTexSize; i++)
                    {
                        float x = (i + 0.5f) * cell, z = (j + 0.5f) * cell; bool lit = false;
                        foreach (var eye in eyes) { float dx = x - eye.x, dz = z - eye.y; if (dx * dx + dz * dz <= eye.z * eye.z) { lit = true; break; } }
                        px[j * FogTexSize + i] = lit ? new Color32(0, 0, 0, 0) : new Color32(20, 20, 28, 150);
                    }
                fogTex.SetPixels32(px); fogTex.Apply(false);
            }
            DrawFieldTexture(fogTex, a, c, s);
        }

        // ---- 建筑、图标、人 ----
        void FortMapMarks(Rect a, Vector2 c, float s)
        {
            var t = core.Terrain; if (t == null || !t.HasFort) return;
            var pv = core.Pve; bool pve = pv.Seen;
            for (int b = 0; b < t.Fort.Units.Length; b++)
            {
                var u = t.Fort.Units[b];
                Vector2 p0 = MapPoint(a, c, s, u.Min.X, u.Max.Z), p1 = MapPoint(a, c, s, u.Max.X, u.Min.Z);
                float hp = pve && b < pv.FortBuilding01.Length ? pv.FortBuilding01[b] : 1f;
                Color col = hp <= 0f ? ClayRed : hp < 0.5f ? ClayAmber : t.FortBuildingIsNative(b) ? new Color(0.5f, 0.3f, 0.25f) : new Color(0.3f, 0.55f, 1f);   // 堡垒的建筑带颜色（自己的蓝、土著的褐），和地形里挡路的灰色分开（Unity 第二十四次查看）
                Fill(new Rect(p0.x, p0.y, Mathf.Max(3f, p1.x - p0.x), Mathf.Max(3f, p1.y - p0.y)), col);   // 至少 3 个界面单位：薄墙也看得出是蓝的（Unity 第二十五次查看：围墙看着和地形的灰墙一样）
            }
            for (int b = 0; b < t.Fort.Units.Length; b++)
            {
                var u = t.Fort.Units[b]; if (u.Class != PartClass.Facility) continue;
                int shape; Color col; FacilityIcon(u.Kind, out shape, out col);
                MapIcon(MapPoint(a, c, s, (u.Min.X + u.Max.X) * 0.5f, (u.Min.Z + u.Max.Z) * 0.5f), shape, col, 10f);
            }
            if (pve) MapIcon(MapPoint(a, c, s, pv.Beacon.X, pv.Beacon.Z), 1, Color.white, 7f);
        }

        void StationMapMarks(Rect a, Vector2 c, float s)
        {
            foreach (var prop in StationProps.All)
            {
                if (!prop.Functional) continue;
                int shape; Color col; StationMapIcon(prop.Use, out shape, out col);
                Vec2 at = prop.Centre; MapIcon(MapPoint(a, c, s, at.X, at.Z), shape, col, 8f);
            }
        }

        void PeopleMapMarks(Rect a, Vector2 c, float s)
        {
            var rules = core.Rules;
            for (int id = 0; id < core.EntityCount; id++)
            {
                RemoteEntity e;
                if (id == core.Entity || !core.GetRemote(id, clockMs, out e) || !e.Alive || e.Hidden) continue;
                Vector2 p = MapPoint(a, c, s, e.Pos.X, e.Pos.Z);
                if (p.x < -10f || p.y < -10f || p.x > a.width + 10f || p.y > a.height + 10f) continue;
                bool chief = rules.Pve.IsBoss(e.Unit), elite = e.Unit == rules.Pve.NativeElite, animal = e.Unit == MatchRuleSet.UnitAnimalLow || e.Unit == MatchRuleSet.UnitAnimalHigh;
                if (animal) MapIcon(p, 1, new Color(1f, 0.81f, 0.29f), 6f);
                else if (e.Kind == EntityKind.Player && IsTeammate(core.NameOf(id) ?? "")) { MapIcon(p, 2, Color.white, 12f); MapIcon(p, 2, NameOfTeammate, 9f); }   // 队友：蓝菱形带白边（STN-R159“小地图上标出队友”）
                else if (e.Faction == core.Faction) { if (e.Kind == EntityKind.Player || e.Kind == EntityKind.Robot) MapIcon(p, 1, new Color(0.6f, 0.8f, 1f), e.Kind == EntityKind.Player ? 6f : 4f); }
                else if (e.Kind != EntityKind.Monster || chief || elite || core.Pve.Seen) MapIcon(p, 1, new Color(1f, 0.42f, 0.36f), chief ? 10f : elite ? 7f : 4f);
            }
            MapIcon(MapPoint(a, c, s, core.Predicted.Pos.X, core.Predicted.Pos.Z), 1, ClayBlue, 9f);   // 自己画在最上面
        }

        /// <summary>指挥室头上挂图标（STN-R122.2：俯视时找得到指挥室，不用文字）：和地图上同一个图标，在画面里、离得不太远才画。</summary>
        void DrawHeadIcons(float w, float h)
        {
            var t = core.Terrain;
            if (t == null || !t.HasFort || cam == null || view == null || core.Entity < 0 || InStation || InCommandRoom) return;   // 在指挥室里不画：屋里的画面另有缩放（透镜），图标会偏到别处（Unity 第二十四次查看）
            if (Event.current.type != EventType.Repaint) return;
            for (int b = 0; b < t.Fort.Units.Length; b++)
            {
                var u = t.Fort.Units[b]; if (!u.IsCommand) continue;
                float cx = (u.Min.X + u.Max.X) * 0.5f, cz = (u.Min.Z + u.Max.Z) * 0.5f;
                if (Mathf.Abs(cx - core.Predicted.Pos.X) > 90f || Mathf.Abs(cz - core.Predicted.Pos.Z) > 90f) continue;   // 占位：90 米以内
                Vector2 g; if (!GuiPointOf(view.ToWorld(new Vector3(cx, u.Max.Y, cz)) + Vector3.up * 1.5f, out g)) continue;
                int shape; Color col; FacilityIcon(u.Kind, out shape, out col);
                MapIcon(g, shape, col, 18f);
            }
        }
    }
}
