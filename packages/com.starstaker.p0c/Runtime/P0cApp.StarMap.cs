// 指挥室的全息星图（V0.27.6 第一百六十八节；STN-R10“星图在指挥室”；TPL-R147“星图就以全息影像的形式出现在房间中央，悬浮在空中即可，
// 让用户一抬头就能看见当前星系的行星位置，把能殖民的星球标记成不同的颜色”）。
// 悬在指挥室正中、人头顶上的一张水平的星图：正中是恒星，一圈圈是各行星的轨道，行星、卫星、空间站都在它们此刻真正的方位上
// （StarSystemApp.Snapshot：和飞进宇宙看到的是同一张表、同一个算法、同一个时间）。能殖民的星球是绿色，别的是青色，空间站是白色，恒星是黄色。
// 轨道半径不是按真比例缩的（按真比例里面几颗会挤成一团）：按半长轴的平方根缩，次序和方位不变。只是画面，全部是占位画法。
using System.Collections.Generic;
using StarStaker.Sim;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        const float HoloHeight = 9f;      // 占位：星图悬在离地多高
        const float HoloRadius = 14f;     // 占位：最外面那条轨道画多大
        const float HoloRefreshSec = 5f;  // 多久重算一次位置（星球走得慢）
        const int HoloRingDots = 36;      // 一条轨道画几个点
        static readonly Color HoloStar = new Color(1f, 0.85f, 0.3f), HoloColony = new Color(0.3f, 1f, 0.45f), HoloOther = new Color(0.35f, 0.85f, 1f), HoloStation = Color.white;

        List<StarSystemApp.MapBody> holoBodies; float holoAt = -1000f;

        /// <summary>每帧（只在空间站里、离指挥室不远的时候）：画那张全息星图。</summary>
        void DrawStarMap()
        {
            var c = StationLayout.EntryOf(StationRoomKind.Bridge); int ring, room;
            if (core.Entity < 0 || !StationLayout.RoomAt(c, out ring, out room)) return;
            var mid = StationLayout.Centre(ring, room);
            float away = Mathf.Abs(core.Predicted.Pos.X - mid.X); away = Mathf.Min(away, StationLayout.Circ - away);
            if (away > StationLayout.RoomLen * 1.2f) return;   // 隔着一间以上：看不到，不画
            if (holoBodies == null || Time.realtimeSinceStartup - holoAt > HoloRefreshSec) { holoBodies = StarSystemApp.Snapshot(); holoAt = Time.realtimeSinceStartup; }
            float outer = 1f, biggest = 1f;
            foreach (var b in holoBodies) if (b.Parent < 0) { outer = Mathf.Max(outer, b.A); biggest = Mathf.Max(biggest, b.R); }
            var centre = new Vector3(mid.X, HoloHeight, mid.Z);
            view.DrawHolo(centre, 1.4f, HoloStar, 0.95f, false);
            // 行星：方位照此刻真正的方位，离恒星多远按半长轴的平方根缩
            var at = new Vector3[holoBodies.Count]; var size = new float[holoBodies.Count];
            for (int i = 0; i < holoBodies.Count; i++)
            {
                var b = holoBodies[i];
                if (b.Parent >= 0) continue;
                float r = HoloRadius * Mathf.Sqrt(b.A / outer);
                var dir = new Vector2(b.Pos.x, b.Pos.z); dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector2.right;
                at[i] = centre + new Vector3(dir.x * r, 0f, dir.y * r);
                size[i] = Mathf.Lerp(0.4f, 1.1f, Mathf.Sqrt(b.R / biggest));
                for (int k = 0; k < HoloRingDots; k++)
                {
                    float a = 6.2832f * k / HoloRingDots;
                    view.DrawHolo(centre + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r), 0.14f, HoloOther, 0.35f, true);
                }
                view.DrawHolo(at[i], size[i], b.Colonizable ? HoloColony : HoloOther, b.Colonizable ? 0.95f : 0.6f, false);
            }
            // 卫星和空间站：绕在它那颗行星旁边，方位照真的；能殖民的画大一点、绿色
            for (int i = 0; i < holoBodies.Count; i++)
            {
                var b = holoBodies[i];
                if (b.Parent < 0) continue;
                var p = holoBodies[b.Parent];
                var d3 = b.Pos - p.Pos; var dir = new Vector2(d3.x, d3.z); dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector2.right;
                float r = size[b.Parent] * 0.5f + 0.3f + 0.9f * Mathf.Sqrt(b.A / 1300f);
                var pos = at[b.Parent] + new Vector3(dir.x * r, 0f, dir.y * r);
                if (b.Station) view.DrawHolo(pos, 0.3f, HoloStation, 0.95f, false);
                else view.DrawHolo(pos, b.Colonizable ? 0.5f : 0.24f, b.Colonizable ? HoloColony : HoloOther, b.Colonizable ? 0.95f : 0.5f, false);
            }
        }
    }
}
