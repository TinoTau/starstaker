// 产区的停车场和机器人展示位（TPL-R43 至 R50）。
//   停车场：走到载具车间门口的车位旁，按 G（或点“停车场”按钮）弹出菜单，菜单里是停车场里收着的每一台车的模型图（TPL-R48、R49：“菜单内容改成展示模型，替代数字编号或者列表”）；
//   点哪一张图就选哪一台：它停到车位上，原来停着的那台收起来，自己走过去上车（TPL-R45）。车位在哪、够不够近，和服务器用同一段（FortParking.Find、Simulation.ParkingReach）。
//   展示位：机器人车间门口站一台模特（最后造或摆的那一种机器人，TPL-R50）；只是画出来，不是实体。
// 模型图：用一台不显示在屏幕上的镜头，把车按同一段画法（ArenaView.DrawVehicle）画进一张图里，同一种车只画一次。
using System.Collections.Generic;
using StarStaker.Sim;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        bool parkingOpen;
        StarStaker.Sim.Terrain parkSpotTerrain; int parkSpotVersion; bool parkSpotOk; FortParking.Spot parkSpot;

        /// <summary>自己此刻站在车位旁边（这一局有停车场的话）。</summary>
        bool AtParking
        {
            get
            {
                if (core.Rules == null || core.Terrain == null || core.Entity < 0 || !core.Alive || Simulation.VehicleSlotCount(core.Rules) == 0) return false;
                // 车位在哪只在地形变了（放、拆、毁了一栋）时重找（审查 12-17 第三节“停车场每帧找车位”）
                if (parkSpotTerrain != core.Terrain || parkSpotVersion != core.Terrain.Version)
                {
                    parkSpotTerrain = core.Terrain; parkSpotVersion = core.Terrain.Version;
                    parkSpotOk = FortParking.Find(core.Terrain, FacilityKind.VehicleWorkshop, core.Rules.Pve.Fort, out parkSpot);
                }
                return parkSpotOk && Vec2.DistSq(core.Predicted.Pos, parkSpot.Centre) <= Simulation.ParkingReach * Simulation.ParkingReach;
            }
        }

        /// <summary>按键：车位旁按 G 开菜单；开着时 G 或 Esc 关上（选车只点模型图）。返回 true 表示这一下 G 归停车场（别的交互不再接）。</summary>
        bool ParkingKeys(UnityEngine.InputSystem.Keyboard kb, bool interact)
        {
            if (parkingOpen)
            {
                if (!AtParking || interact || EscPressed(kb)) { parkingOpen = false; return true; }
                return true;
            }
            if (!interact || !AtParking) return false;
            parkingOpen = true;
            return true;
        }

        const float SortieH = 36f;   // 每张模型图下面“出击”那一行多高

        void PickParked(int index)
        {
            int n = core.WriteBuildPickVehicle(sendBuf, index); NetSend(sendBuf, n);
            parkingOpen = false;
        }

        // ---- 模型图
        Camera thumbCam;
        readonly Dictionary<string, RenderTexture> thumbs = new Dictionary<string, RenderTexture>();   // 按蓝图的内容认：同一种车只画一次
        readonly Dictionary<int, string> thumbIdOfUnit = new Dictionary<int, string>();               // 单位 → 蓝图内容编号：每台车只算一次（审查 12-17 第三节“每帧对每台车算 ContentId”）
        MatchRuleSet thumbRules;
        const int ThumbW = 192, ThumbH = 128;
        static readonly Vector3 ThumbStage = new Vector3(0f, -5000f, 0f);   // 画模型图的地方：远在场地底下，只给模型图的那台镜头画

        /// <summary>菜单里每一台的模型图都备好（每帧的按键那一段里调：镜头画图不放在界面那一段里）。</summary>
        void PrepareThumbs()
        {
            if (core.Rules == null || core.Garage == null) return;
            if (thumbRules != core.Rules) { thumbRules = core.Rules; thumbIdOfUnit.Clear(); }   // 同一条连接上重开了一局：同一个单位编号可能换了车
            foreach (int u in core.Garage) { var bp = core.Rules.Units[u].Vehicle; if (bp != null) Thumb(u, bp, core.Rules.Units[u].Radius); }
        }

        string ThumbId(int unit, Blueprint bp)
        {
            string id;
            if (!thumbIdOfUnit.TryGetValue(unit, out id)) { id = bp.ContentId(); thumbIdOfUnit[unit] = id; }
            return id;
        }

        /// <summary>这台车的模型图已经画好、还在（显存里的图丢了要重画）。</summary>
        RenderTexture ThumbReady(int unit, Blueprint bp)
        {
            RenderTexture rt;
            return thumbs.TryGetValue(ThumbId(unit, bp), out rt) && rt != null && rt.IsCreated() ? rt : null;
        }

        /// <summary>这一种车的模型图（没画过、或者显存里的图丢了就现画一张）。</summary>
        Texture Thumb(int unit, Blueprint bp, float radius)
        {
            string id = ThumbId(unit, bp);
            var rt = ThumbReady(unit, bp);
            if (rt != null) return rt;
            RenderTexture old;
            if (thumbs.TryGetValue(id, out old) && old != null) { old.Release(); Destroy(old); }
            if (thumbCam == null)
            {
                var go = new GameObject("ParkingThumbCamera");
                thumbCam = go.AddComponent<Camera>();
                thumbCam.enabled = false;
                thumbCam.clearFlags = CameraClearFlags.SolidColor; thumbCam.backgroundColor = new Color(0.86f, 0.82f, 0.74f);
                thumbCam.fieldOfView = 30f;
            }
            rt = new RenderTexture(ThumbW, ThumbH, 16);
            float dist = Mathf.Max(3f, radius) * 3.2f;
            thumbCam.transform.position = ThumbStage + new Vector3(dist * 0.75f, dist * 0.55f, -dist * 0.75f);
            thumbCam.transform.LookAt(ThumbStage + Vector3.up * Mathf.Max(0.6f, radius * 0.35f));
            thumbCam.nearClipPlane = 0.1f; thumbCam.farClipPlane = dist * 4f;
            thumbCam.targetTexture = rt;
            view.OnlyFor = thumbCam;
            view.DrawVehicle(ThumbStage, Mathf.PI * 0.25f, bp, core.Rules.Pve.Defenders, -1f);
            view.OnlyFor = null;
            thumbCam.Render();
            thumbCam.targetTexture = null;
            thumbs[id] = rt;
            return rt;
        }

        /// <summary>
        /// 停车场的状态和模型图全清：模型图的显存和那台镜头都放掉（审查 12-17 第三节“RenderTexture 和缩略图相机不释放”）。
        /// 换一局时（ConnectTo：单位编号换了，下一局同一个编号可能是别的车）和退出时（OnDestroy）调。
        /// </summary>
        void ParkingReset()
        {
            parkingOpen = false; parkSpotTerrain = null;
            foreach (var rt in thumbs.Values) if (rt != null) { rt.Release(); Destroy(rt); }
            thumbs.Clear(); thumbIdOfUnit.Clear(); thumbRules = null;
            if (thumbCam != null) { Destroy(thumbCam.gameObject); thumbCam = null; }
        }

        /// <summary>车位旁的提示；菜单开着时是一格一格的模型图，点图就选（TPL-R48、R49）。</summary>
        void ParkingHud(float w, float h)
        {
            if (!AtParking) { parkingOpen = false; return; }
            ClayStyles();
            if (!parkingOpen)
            {
                var tip = new Rect(w * 0.5f - 200f, h - 230f, 400f, 34f);
                if (GUI.Button(tip, T("parking: G or tap to choose a vehicle", "停车场：按 G 或点这里选载具"))) parkingOpen = true;
                return;
            }
            int n = core.Garage.Length, cols = Mathf.Clamp(n, 1, 4), rows = Mathf.Max(1, (n + cols - 1) / cols);
            float cw = ThumbW + 12f, ch = ThumbH + 12f + SortieH;
            var box = new Rect(w * 0.5f - (cols * cw + 40f) * 0.5f, h * 0.5f - (rows * ch + 100f) * 0.5f, cols * cw + 40f, rows * ch + 100f);
            if (n == 0) box = new Rect(w * 0.5f - 220f, h * 0.5f - 60f, 440f, 120f);
            Panel(box);
            GUI.Label(new Rect(box.x, box.y + 8f, box.width, 24f), n == 0 ? T("no vehicles in the parking (they are all out)", "停车场里没有车了（都开出去了）")
                : T("parking: tap a vehicle to park it here, or SORTIE to send it straight out", "停车场：点车停到车位上；点“出击”直接开到外面"), inkCentre);
            for (int k = 0; k < n; k++)
            {
                var bp = core.Rules.Units[core.Garage[k]].Vehicle;
                if (bp == null) continue;
                var cell = new Rect(box.x + 20f + (k % cols) * cw, box.y + 40f + (k / cols) * ch, ThumbW, ThumbH);
                var pic = ThumbReady(core.Garage[k], bp);
                if (pic != null ? GUI.Button(cell, pic, GUIStyle.none) : GUI.Button(cell, bp.Name)) { PickParked(k); return; }   // 图还没画好（或要重画）的那一帧先写名字
                // 出击（STN-R99.4、R100）：不停到车位上，直接摆到车位外面；菜单不关，可以接着一台台出击
                if (ClayButton(new Rect(cell.x, cell.yMax + 2f, cell.width, SortieH - 6f), T("SORTIE", "出击"), new Color(1f, 0.86f, 0.62f))) { int m = core.WriteBuildSortieVehicle(sendBuf, k); NetSend(sendBuf, m); return; }
            }
            if (GUI.Button(new Rect(box.x + box.width * 0.5f - 100f, box.yMax - 44f, 200f, 34f), T("close (G / Esc)", "关上（G 或 Esc）"))) parkingOpen = false;
        }

        /// <summary>机器人车间门口展示位上的模特（TPL-R50）：最后造或摆的那一种机器人，站在展示位中间、面朝外；只是画出来，没有血条。</summary>
        void DrawShowcase()
        {
            if (core.Rules == null || core.Terrain == null || core.ShowcaseUnit < 0) return;
            FortParking.Spot spot;
            if (!FortParking.Find(core.Terrain, FacilityKind.Workshop, core.Rules.Pve.Fort, out spot)) return;
            var at = view.ToWorld(StarStaker.Sim.Terrain.MainRoom, new Vector3(spot.Centre.X, GroundY(spot.Centre.X, spot.Centre.Z), spot.Centre.Z));
            var u = core.Rules.Units[core.ShowcaseUnit];
            view.DrawUnit(at, Mathf.Atan2(spot.Out.Z, spot.Out.X), EntityKind.Robot, core.Rules.Pve.Defenders, core.ShowcaseUnit, -1f, u.Radius);
        }
    }
}
