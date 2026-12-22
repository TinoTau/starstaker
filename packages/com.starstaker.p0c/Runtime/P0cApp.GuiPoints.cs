// 客户端：世界里的一点画到界面上的哪里（头顶的名字、读条、人数，屏幕边上的方向标记）。原来每处各算一遍“屏幕像素 ÷ 界面倍数、上下翻过来”，合到这里（STN-R117）。
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        /// <summary>世界里的一点（Unity 坐标）在界面上的位置（界面单位，原点左上）。在镜头后面返回 false。</summary>
        bool GuiPointOf(Vector3 world, out Vector2 gui)
        {
            Vector3 sp = cam.WorldToScreenPoint(world);
            float sc = GuiScale;
            gui = new Vector2(sp.x / sc, (Screen.height - sp.y) / sc);
            return sp.z > 0f;
        }

        /// <summary>
        /// 屏幕边上的方向标记放在哪：这一点在画面里（离四边都超过 margin）返回 false；在画面外或镜头后面，返回 true，at 是从画面中心朝它的方向、
        /// 贴着画面边（左右多留 padX）的那一点。w、h 是界面的宽高。
        /// </summary>
        bool EdgePointOf(Vector3 world, float w, float h, float margin, float padX, out Vector2 at)
        {
            Vector2 g; bool front = GuiPointOf(world, out g);
            at = g;
            if (front && g.x > margin && g.x < w - margin && g.y > margin && g.y < h - margin) return false;   // 已经在画面里
            var d = new Vector2(g.x - w * 0.5f, g.y - h * 0.5f);
            if (!front) d = -d;   // 在镜头后面时投影是反的
            if (d.sqrMagnitude < 1e-4f) d = new Vector2(0f, 1f);
            float k = Mathf.Min((w * 0.5f - margin - padX) / Mathf.Max(1e-3f, Mathf.Abs(d.x)), (h * 0.5f - margin) / Mathf.Max(1e-3f, Mathf.Abs(d.y)));
            at = new Vector2(w * 0.5f, h * 0.5f) + d * k;
            return true;
        }
    }
}
