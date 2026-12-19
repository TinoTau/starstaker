// 机器人制造箱（V0.27.6 第一百五十八节；TPL-R104“把制造好的机器人放在仓库里，而不是以列表形式展示在制造界面里”；
// TPL-R136“给制造中心增加一个制造箱就好了”；TPL-R137“一个是箱子，一个是空的运兵舱，互动以后可以打开对应的UI”）。
// 空间站机器人制造中心里的一只箱子，走到跟前用交互键 G 打开：造好的机器人一堆一格；点一堆，下面出强化一台、拆一台、修一台（TPL-R106）。
// 没有别的入口、没有快捷键（TPL-R136）。数据和格子的画法在 P0cApp.RobotWorks.cs，这里只是界面。
using StarStaker.Sim;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        bool boxOpen;   // 制造箱的面板开着

        void ToggleRobotBox() { boxOpen = !boxOpen; worksMsg = ""; worksPick = null; if (boxOpen) WorksAsk("GET", "/robots", "", null); }

        void RobotBoxPanel(float w, float h)
        {
            var box = new Rect(w * 0.5f - 300f, 70f, 600f, Mathf.Min(h - 120f, 520f));
            Panel(box);
            GUILayout.BeginArea(new Rect(box.x + 16f, box.y + 12f, box.width - 32f, box.height - 24f));
            GUILayout.BeginHorizontal();
            GUILayout.Label(T("ROBOT BOX (", "制造箱（") + worksRobots.Count + T(" robots)", " 台机器人）"), inkBig);
            if (GUILayout.Button(T("close", "关上"), GUILayout.Width(80f), GUILayout.Height(32))) boxOpen = false;
            GUILayout.EndHorizontal();
            RobotBoxView(box.width - 32f);
            if (worksMsg.Length > 0) GUILayout.Label(worksMsg, inkBold);
            GUILayout.EndArea();
        }

        /// <summary>一堆一格。点一堆，下面出“强化一台”“拆一台”“修一台”。</summary>
        void RobotBoxView(float width)
        {
            if (worksStacks.Count == 0) { GUILayout.Label(T("empty: make robots at the assembly gantry beside this", "空的：到旁边的装配架造"), ink); return; }
            const float tw = 136f, th = 64f; int perRow = Mathf.Max(1, (int)(width / (tw + 6f)));
            var area = GUILayoutUtility.GetRect(width, ((worksStacks.Count + perRow - 1) / perRow) * (th + 6f));
            for (int i = 0; i < worksStacks.Count; i++)
            {
                var s = worksStacks[i];
                if (StackTile(new Rect(area.x + (i % perRow) * (tw + 6f), area.y + (i / perRow) * (th + 6f), tw, th), s, s.Ids.Count, worksPick == s.Key, false, true)) worksPick = worksPick == s.Key ? null : s.Key;
            }
            var pick = worksStacks.Find(x => x.Key == worksPick);
            // 强化用哪种首领部位材料（TPL-R91）：点一堆没强化的，再点“强化一台”——主武器不变，词条和肉鸽维度随机，不能重来
            GUILayout.Label(T("enhance with (chief part, 1 each):", "强化用的首领部位材料（一次 1 份）："), ink);
            GUILayout.BeginHorizontal();
            for (int m = MatchRuleSet.MatCrest; m <= MatchRuleSet.MatTail; m++)
                if (GUILayout.Toggle(worksPart == m, ShortMaterial(m) + " " + WorksHave(m), GUI.skin.button, GUILayout.Height(28))) worksPart = m;
            GUILayout.EndHorizontal();
            if (pick == null) { GUILayout.Label(T("tap a stack: enhance, dismantle or repair one of it", "点一堆：强化一台、拆一台、修一台"), ink); return; }
            var one = pick.Sample; long last = pick.Ids[pick.Ids.Count - 1];
            bool back = one.Enhanced && RobotForge.IsPartMaterial(one.Part);
            GUILayout.BeginHorizontal();
            if (!one.Enhanced && one.Usable && GUILayout.Button(T("ENHANCE ONE (random, cannot be redone)", "强化一台（随机，不能重来）"), GUILayout.Height(40)))
                WorksAsk("POST", "/robots/enhance", "&id=" + last + "&material=" + MaterialNames[worksPart], () => { var r = worksRobots.Find(x => x.Id == last); return r == null ? "" : T("enhanced: ", "强化出了：") + StackText(r).Replace("\n", "  "); });
            // 拆解只退强化用的那份部位材料（TPL-R102）；同一堆里各台用的材料可能不同，退的是拆掉那台用的
            if (GUILayout.Button(T("DISMANTLE ONE", "拆一台") + (back ? T(" (back: 1 part material)", "（退 1 份部位材料）") : T(" (nothing back)", "（什么都不退）")), GUILayout.Height(40)))
                WorksAsk("POST", "/robots/dismantle", "&id=" + last, () => T("dismantled one", "拆掉了一台"));
            if (!one.Usable && GUILayout.Button(T("REPAIR ONE (hide x", "修一台（普通素材 x") + RobotForge.RepairCommon + T(")", "）"), GUILayout.Height(40)))
                WorksAsk("POST", "/robots/repair", "&id=" + last, () => T("repaired one", "修好了一台"));
            GUILayout.EndHorizontal();
        }
    }
}
