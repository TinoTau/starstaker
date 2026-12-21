// 在建的建筑（STN-R72.2“都要 20 秒，可加速”；STN-R72.3“每人加一倍，可叠加”）：读条和旁边站定的人数。
// 服务器只在快慢变了的时候发一次（SBuildPace：每栋还要多少步、旁边站定几个人），画面记下收到的时刻，之后照同一条式子（BuildPace.Done01）自己往前推。
// 当场建造的对局和游历用的是同一段；游历里没有对局的快照，哪一栋在建也看这里（RenderVisitFort）。
// 占位画法：在建的是脚手架的黄色（ArenaView.DrawFort），头顶一条进度、百分数、“×几”是几个人在帮着建。
using StarStaker.Sim;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        int buildPaceSeen = -1; float buildPaceAt;

        /// <summary>第 b 栋此刻建到几成（0 到 1）；不在建返回 -1。</summary>
        float BuildDone01(int b)
        {
            if (core == null || core.Rules == null || b < 0 || b >= core.BuildLeft.Length || core.BuildLeft[b] <= 0) return -1f;
            if (core.BuildPaceSeq != buildPaceSeen) { buildPaceSeen = core.BuildPaceSeq; buildPaceAt = Time.unscaledTime; }
            float done = BuildPace.Done01(core.Rules, core.BuildLeft[b], core.BuildHelp[b], Time.unscaledTime - buildPaceAt);
            return done >= 1f ? -1f : done;   // 推到头了：当它建成了（服务器的“建成了”紧跟着就到）
        }

        /// <summary>每栋在建的建筑头顶：一条进度、百分数、几个人在帮着建。</summary>
        void DrawBuildBars(float w, float h)
        {
            var t = core != null ? core.Terrain : null;
            if (t == null || !t.HasFort || cam == null || core.BuildLeft.Length == 0) return;
            float scale = Screen.height / Mathf.Max(1f, h);   // 界面是按比例放大画的（GUI.matrix）：屏幕像素要换成界面的单位
            for (int b = 0; b < t.Fort.Units.Length && b < core.BuildLeft.Length; b++)
            {
                float done = BuildDone01(b);
                if (done < 0f) continue;
                var u = t.Fort.Units[b];
                Vector3 s = cam.WorldToScreenPoint(view.ToWorld(new Vector3((u.Min.X + u.Max.X) * 0.5f, u.Max.Y, (u.Min.Z + u.Max.Z) * 0.5f)) + Vector3.up * 1.2f);
                if (s.z <= 0f) continue;
                float x = s.x / scale, y = h - s.y / scale;
                var bar = new Rect(x - 45f, y - 6f, 90f, 10f);
                Fill(bar, new Color(0.1f, 0.1f, 0.12f, 0.75f));
                Fill(new Rect(bar.x, bar.y, bar.width * done, bar.height), ClayAmber);
                int help = core.BuildHelp[b];
                string text = Mathf.FloorToInt(done * 100f) + "%" + (help > 0 ? "  ×" + (1 + help) : "");
                GUI.Label(new Rect(bar.x, bar.y - 18f, 160f, 18f), T("building ", "建造中 ") + text, ink);
            }
        }
    }
}
