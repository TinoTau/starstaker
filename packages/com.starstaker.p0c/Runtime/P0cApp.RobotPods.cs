// 编组运兵舱（V0.27.6 第一百一十九、一百五十八节；TPL-R104“从仓库里把堆叠好的机器人拖进运兵舱，一个运兵舱最多容纳10个机器人”）。
// 一共存 10 套编队，记在服务器（TPL-R138；P0cApp.RobotForms.cs）；这里的 podSlots、pvpKitted 是正在用的那一套。
// 入口是空间站机器人制造中心里那只空的运兵舱（TPL-R136 选乙、TPL-R137）：走到跟前用交互键 G 打开。运输船的面板里只写一行“放了几台”。
// 上面是制造箱里一堆一堆的机器人（只有能用的），下面是 10 个运兵舱。把一堆拖到某个舱上，就从那一堆里拿机器人把这个舱填满（最多 10 台）；
// 触屏或不方便拖的：先点一堆，再点一个舱。第 1 舱最先投。没放满的位置对局里由临时机器人补。修理包按舱装：一台一个（TPL-R102），装到仓库里的用完为止。
using System.Collections.Generic;
using StarStaker.Sim;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        const int PodCount = 10, PodSize = 10;
        bool podsOpen { get { return stationPanel == StationUse.PodBay; } }                                          // 编组的面板开着（在空的运兵舱跟前按了交互键）
        readonly long[] podSlots = new long[PodCount * PodSize];   // 每个位置放的是哪一台（0 是空位：临时机器人）；第 k 舱是第 k×10 到 k×10+9 个
        readonly List<long> pvpKitted = new List<long>();       // 装了修理包的那几台
        string podDrag, podPick; Vector2 podDragFrom;           // 正拖着的那一堆；点中的那一堆（点了再点舱）

        int PodsLoaded { get { int n = 0; foreach (long id in podSlots) if (id != 0) n++; return n; } }
        bool InPods(long id) { return System.Array.IndexOf(podSlots, id) >= 0; }

        /// <summary>连接地址里的名单（ZonePvpQuery）：robots= 第 n 个就是第 n 个位置，空位不写；kits= 装了修理包的。一台没放就不写。</summary>
        string PvpRosterQuery()
        {
            int last = -1; for (int i = 0; i < podSlots.Length; i++) if (podSlots[i] != 0) last = i;
            if (last < 0) return "";
            var parts = new string[last + 1]; for (int i = 0; i <= last; i++) parts[i] = podSlots[i] != 0 ? podSlots[i].ToString() : "";
            return "&robots=" + string.Join(",", parts) + (pvpKitted.Count == 0 ? "" : "&kits=" + string.Join(",", pvpKitted));
        }

        /// <summary>仓库的表更新以后：正在用的那一套照服务器存着的来；拆掉了的、要修的从舱里拿出来；修理包不超过仓库里有的。</summary>
        void PodsAfterRead()
        {
            if (podFormsRead) PodsLoad();
            for (int i = 0; i < podSlots.Length; i++) if (podSlots[i] != 0 && !worksRobots.Exists(r => r.Id == podSlots[i] && r.Usable)) podSlots[i] = 0;
            pvpKitted.RemoveAll(id => !InPods(id));
            if (pvpKitted.Count > worksKits) pvpKitted.RemoveRange(worksKits, pvpKitted.Count - worksKits);
        }

        void PodsOpened() { podPick = null; podDrag = null; WorksAsk("GET", "/robots", "", null); }
        /// <summary>编组的面板刚关上（点“好了”、再按交互键、Esc、走开）：改过的存回服务器。</summary>
        void PodsClosed() { podDrag = null; GUIUtility.keyboardControl = 0; PodsSave(); }

        /// <summary>运输船面板里产区 PvP、双船那两块：带哪一套编队。编组不在这里（TPL-R136），到机器人制造中心那只空的运兵舱旁。</summary>
        void PvpRosterMenu()
        {
            FormsPickRow();
            GUILayout.Label(T("(load the pods in the robot works)", "（编组：到机器人制造中心的运兵舱旁）"), small);
        }

        /// <summary>从这一堆里拿没放进舱的机器人，把第 pod 舱的空位填上。</summary>
        void PodFill(RobotStack s, int pod)
        {
            foreach (long id in s.Ids)
            {
                if (InPods(id)) continue;
                int free = -1; for (int i = pod * PodSize; i < (pod + 1) * PodSize; i++) if (podSlots[i] == 0) { free = i; break; }
                if (free < 0) return;
                podSlots[free] = id;
            }
        }

        /// <summary>这个舱的修理包：还有没装的、仓库里还有就给它们装上；都装了（或装不上了）再点就全卸。</summary>
        void PodKits(int pod)
        {
            bool added = false;
            for (int i = pod * PodSize; i < (pod + 1) * PodSize; i++)
                if (podSlots[i] != 0 && !pvpKitted.Contains(podSlots[i]) && pvpKitted.Count < worksKits) { pvpKitted.Add(podSlots[i]); added = true; }
            if (!added) for (int i = pod * PodSize; i < (pod + 1) * PodSize; i++) pvpKitted.Remove(podSlots[i]);
        }

        /// <summary>舱里放的是什么，一堆一行（最多 4 行，多了写“等”；舱的格子按 4 行加一排按钮留的高度）。</summary>
        string PodText(int pod, out int count, out int kits)
        {
            var lines = new List<string>(); var counts = new List<int>(); count = 0; kits = 0;
            for (int i = pod * PodSize; i < (pod + 1) * PodSize; i++)
            {
                long id = podSlots[i]; if (id == 0) continue;
                var r = worksRobots.Find(x => x.Id == id); if (r == null) continue;
                count++; if (pvpKitted.Contains(id)) kits++;
                string name = (r.Enhanced ? "★" : "") + KindZh(r);
                int at = lines.IndexOf(name); if (at < 0) { lines.Add(name); counts.Add(1); } else counts[at]++;
            }
            var text = new System.Text.StringBuilder();
            for (int k = 0; k < lines.Count && k < 4; k++) text.Append(lines[k]).Append(" x").Append(counts[k]).Append('\n');
            if (lines.Count > 4) text.Append(T("and more", "等"));
            return text.ToString();
        }

        void PodsPanel(float w, float h)
        {
            var box = new Rect(w * 0.5f - 380f, 40f, 760f, Mathf.Min(h - 60f, 700f));
            Panel(box);
            var ev = Event.current; float x0 = box.x + 14f, y = box.y + 10f, width = box.width - 28f;
            GUI.Label(new Rect(x0, y, 420f, 30f), T("LOAD THE PODS", "编组运兵舱"), inkBig);
            if (GUI.Button(new Rect(box.xMax - 250f, y, 130f, 30f), T("empty all", "全部清空"))) { System.Array.Clear(podSlots, 0, podSlots.Length); pvpKitted.Clear(); }
            if (GUI.Button(new Rect(box.xMax - 110f, y, 96f, 30f), T("done", "好了"))) { CloseStationPanel(); return; }
            y += 34f;
            y += FormsRow(x0, y, width);
            GUI.Label(new Rect(x0, y, width, 22f), T("drag a stack onto a pod (or tap a stack, then a pod). Pod 1 drops first. Repair kits you have: ", "把一堆拖到运兵舱上（或者先点一堆、再点舱）。第 1 舱最先投。手里的修理包：") + worksKits, ink);
            y += 26f;
            // 仓库里能用的各堆（数字是还没放进舱的）
            const float tw = 136f, th = 64f; int perRow = Mathf.Max(1, (int)(width / (tw + 6f))), shown = 0; RobotStack over = null;
            foreach (var s in worksStacks)
            {
                if (!s.Sample.Usable) continue;
                int left = 0; foreach (long id in s.Ids) if (!InPods(id)) left++;
                var r = new Rect(x0 + (shown % perRow) * (tw + 6f), y + (shown / perRow) * (th + 6f), tw, th); shown++;
                if (ev.type == EventType.MouseDown && r.Contains(ev.mousePosition) && left > 0) { podDrag = s.Key; podDragFrom = ev.mousePosition; ev.Use(); }
                if (r.Contains(ev.mousePosition)) over = s;
                StackTile(r, s, left, podPick == s.Key || podDrag == s.Key, left == 0, false);
            }
            if (shown == 0) GUI.Label(new Rect(x0, y, width, 24f), T("no robots yet: make them at the assembly gantry beside this", "还没有机器人：到旁边的装配架造"), ink);
            y += Mathf.Max(1, (shown + perRow - 1) / perRow) * (th + 6f) + 8f;
            // 10 个运兵舱，两排
            float pw = (width - 4 * 6f) / 5f, ph = 150f; int dropPod = -1;
            for (int p = 0; p < PodCount; p++)
            {
                var r = new Rect(x0 + (p % 5) * (pw + 6f), y + (p / 5) * (ph + 6f), pw, ph);
                int count, kits; string inside = PodText(p, out count, out kits);
                GUI.Box(r, GUIContent.none, GUI.skin.box);
                GUI.Label(new Rect(r.x + 6f, r.y + 2f, pw - 12f, 20f), T("pod ", "第 ") + (p + 1) + T("", " 舱") + "  " + count + "/" + PodSize, inkBold);
                GUI.Label(new Rect(r.x + 6f, r.y + 22f, pw - 12f, 96f), count > 0 ? inside : T("(temporary robots)", "（临时机器人）"), ink);
                if (count > 0 && GUI.Button(new Rect(r.x + 4f, r.yMax - 28f, pw * 0.34f, 24f), T("empty", "清空"))) { for (int i = p * PodSize; i < (p + 1) * PodSize; i++) { pvpKitted.Remove(podSlots[i]); podSlots[i] = 0; } }
                if (count > 0 && GUI.Button(new Rect(r.x + pw * 0.38f, r.yMax - 28f, pw * 0.62f - 4f, 24f), T("kit ", "包 ") + kits + "/" + count)) PodKits(p);
                if (r.Contains(ev.mousePosition)) dropPod = p;
            }
            // 松手：拖到了舱上就填；几乎没动就是“点了一堆”（再点同一堆是取消）
            if (ev.type == EventType.MouseUp && podDrag != null)
            {
                var s = worksStacks.Find(x => x.Key == podDrag);
                if (s != null && dropPod >= 0) { PodFill(s, dropPod); podPick = null; }
                else if ((ev.mousePosition - podDragFrom).magnitude < 12f) podPick = podPick == podDrag ? null : podDrag;
                podDrag = null; ev.Use();
            }
            else if (ev.type == EventType.MouseDown && podPick != null && dropPod >= 0)
            {
                var s = worksStacks.Find(x => x.Key == podPick);
                if (s != null) PodFill(s, dropPod);
                podPick = null; ev.Use();   // 放进去以后不再留着选中的黄色
            }
            if (podDrag != null) { var s = worksStacks.Find(x => x.Key == podDrag); if (s != null) GUI.Box(new Rect(ev.mousePosition.x - 60f, ev.mousePosition.y - 20f, 120f, 40f), StackText(s.Sample).Split('\n')[0], GUI.skin.button); }
        }
    }
}
