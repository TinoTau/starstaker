// 去好友的最佳产区（STN-R64“不是直接传送，而是一段从机库进入宇宙进行亚光速飞行再抵达的过程，避免出现读条的画面”）：
// 游戏从机库起飞后设 AutoTo，飞船自己沿一条弧线飞到那颗星球，镜头最后转向星球、对准那个产区，接着和手动降落一样俯冲下去（TransitDown → OnLand）。
// 航线往外弯，不从恒星旁边穿过；路上不能操作。
// 时长跟着实际读条走（STN-R65）：最短 CruiseMinSec；游戏还没连好（AutoReady 是 false）就在离星球不远处放慢、等着，连好了再飞完最后一段。
using System;
using UnityEngine;
using StarStaker.Sim;

namespace StarStaker.P0c
{
    public sealed partial class StarSystemApp
    {
        /// <summary>由游戏设：自动飞去的产区（不设是 None：照常手动飞）；AutoLabel 是界面上写的去哪（如“好友 某某 的最佳产区”）。</summary>
        [NonSerialized] public ZoneId AutoTo = ZoneId.None;
        [NonSerialized] public string AutoLabel = "";
        /// <summary>游戏那边连好了没有（没设当作连好了）。</summary>
        [NonSerialized] public Func<bool> AutoReady;
        /// <summary>俯冲到云层以后停在那（游戏收掉这个场景），不交回去再升起来。</summary>
        [NonSerialized] public bool HoldAfterLand;
        const float CruiseMinSec = 4f, CruiseWaitAt = 0.85f;   // 占位：最快几秒飞到；没连好时停在航线的哪一处慢慢挪
        float cruiseT;   // 航线走到哪（0 到 1）
        bool landHeld;   // 已经交给游戏、停在云层那一处
        Vector3 cruiseFrom; int cruiseBody = -1, cruiseZone;

        /// <summary>开始自动航行（Start 里、离站以后）。那颗星球不在这个星系里就照常停在空间站旁边。</summary>
        void StartCruise()
        {
            cruiseBody = BodyOfColony(AutoTo.Planet);
            if (cruiseBody < 0 || AutoTo.Number < 1 || AutoTo.Number > bodies[cruiseBody].Zones.Length) { AutoTo = ZoneId.None; return; }
            cruiseZone = AutoTo.Number - 1; cruiseFrom = shipPos;
            mode = Mode.Cruise; phaseT = 0f; cruiseT = 0f; orbitBody = -1;
            Say(L("cruising at sub-light speed", "亚光速航行") + (AutoLabel.Length > 0 ? L(": ", "：") + AutoLabel : ""));
        }

        /// <summary>航线上的第 k（0 到 1）处。终点是对准那个产区的轨道位置（和降落开始时一样），所以到了直接俯冲、镜头不跳。</summary>
        Vector3 CruiseAt(float k, out Vector3 end)
        {
            var b = bodies[cruiseBody];
            AimAt(b, cruiseZone);   // 星球在转：每帧重新对准
            end = OrbitCamPos(b, 1f);
            Vector3 mid = (cruiseFrom + end) * 0.5f;
            float r = Mathf.Max(cruiseFrom.magnitude, end.magnitude) * 1.1f;
            if (mid.magnitude < r) mid = (mid.sqrMagnitude > 1f ? mid.normalized : Vector3.up) * r;   // 往外弯：不从恒星旁边穿过
            float u = 1f - k;
            return u * u * cruiseFrom + 2f * u * k * mid + k * k * end;
        }

        void CruiseStep(float dt)
        {
            phaseT += dt;
            bool ready = AutoReady == null || AutoReady();
            if (ready || cruiseT < CruiseWaitAt) cruiseT = Mathf.Min(1f, cruiseT + dt / CruiseMinSec);
            else cruiseT += (0.95f - cruiseT) * (1f - Mathf.Exp(-dt * 0.15f));   // 没连好：越来越慢，停不到 0.95 以外
            float t = cruiseT, k = Mathf.SmoothStep(0f, 1f, t);
            Vector3 end, at = CruiseAt(k, out end), ahead = CruiseAt(Mathf.Min(1f, k + 0.01f), out end) - at;
            var b = bodies[cruiseBody];
            Vector3 look = ahead.sqrMagnitude > 1e-4f ? ahead.normalized : (b.Pos - at).normalized;
            look = Vector3.Slerp(look, (b.Pos - at).normalized, Mathf.SmoothStep(0f, 1f, (t - 0.7f) / 0.3f));   // 最后三成慢慢转向星球
            shipPos = at;
            yaw = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg; pitch = -Mathf.Asin(Mathf.Clamp(look.y, -1f, 1f)) * Mathf.Rad2Deg;
            if (t < 1f) return;
            // 到了：和手动在轨道上点“降落”一样俯冲下去
            orbitBody = cruiseBody; selZone = cruiseZone; AutoTo = ZoneId.None;
            mode = Mode.TransitDown; phaseT = 0f;
            Say(L("descending", "降落中") + (AutoLabel.Length > 0 ? L(": ", "：") + AutoLabel : ""));
        }

        /// <summary>航行时镜头：贴着飞船、看着前方（最后看着星球）；中段视野略宽一点显得快。</summary>
        void CruiseCamera()
        {
            Vector3 dir = Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward;
            cam.transform.SetPositionAndRotation(shipPos, Quaternion.LookRotation(dir, Vector3.up));   // 终点就是俯冲开始的镜头位置：接上不跳
            cam.fieldOfView = Mathf.Lerp(55f, 70f, Mathf.Sin(cruiseT * Mathf.PI));
        }

        string CruiseLine()
        {
            bool ready = AutoReady == null || AutoReady();
            string left = ready || cruiseT < CruiseWaitAt ? L("   ", "   还有 ") + Mathf.Max(0f, (1f - cruiseT) * CruiseMinSec).ToString("0") + L(" s", " 秒") : L("   approaching", "   正在接近");
            return L("sub-light cruise", "亚光速航行") + (AutoLabel.Length > 0 ? L(" to ", "：前往") + AutoLabel : "") + left;
        }
    }
}
