// 运兵舱的编队（V0.27.6 第一百五十九节；TPL-R138“记在服务器，玩家的常用编队，允许记录10套编队，允许改编队名字”）。
// 服务器上每人存 10 套（/robots 回的 formation 那几行；RobotsApi.cs）。客户端手上有一份“正在用的”（podSlots、pvpKitted、podName，P0cApp.RobotPods.cs）：
// 选哪一套就把哪一套抄过来；在编组面板里改完，关面板、换另一套的时候和存着的不一样就存回服务器。开局带的是正在用的这一套。
// “现在用第几套”也记在服务器（TPL-R139；/robots 回的 formation-pick 那一行）。
using System.Collections.Generic;
using StarStaker.Sim;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        /// <summary>服务器上存着的一套。</summary>
        sealed class PodFormation { public string Name = ""; public long[] Slots = new long[PodCount * PodSize]; public readonly List<long> Kits = new List<long>(); }

        readonly PodFormation[] podForms = NewForms();
        static PodFormation[] NewForms() { var f = new PodFormation[RobotForge.FormationCount]; for (int k = 0; k < f.Length; k++) f[k] = new PodFormation(); return f; }
        bool podFormsRead;        // 服务器的那一份读到过了
        bool podFormsAsked;       // 已经去要过了（运输船的面板第一次画的时候要一次）
        int podFormAt;            // 正在用第几套（服务器记着，TPL-R139）
        string podName = "";      // 正在用的这一套的名字（面板里能改）

        int PodForm { get { return podFormAt; } }
        /// <summary>界面上写的名字：没起名的写“编队 N”。</summary>
        string FormTitle(int k, string name) { return name.Length > 0 ? name : T("team ", "编队 ") + (k + 1); }

        /// <summary>读 /robots 回的一行 formation：第几套 名字 名单 装修理包的（空的写 -）；formation-pick：现在用第几套。</summary>
        void ReadFormation(string[] f)
        {
            if (f[0] == "formation-pick") { int at; if (f.Length >= 2 && int.TryParse(f[1], out at)) podFormAt = Mathf.Clamp(at, 0, podForms.Length - 1); return; }
            int k; if (f.Length < 5 || !int.TryParse(f[1], out k) || k < 0 || k >= podForms.Length) return;
            var form = new PodFormation { Name = f[2] == "-" ? "" : System.Uri.UnescapeDataString(f[2]) };
            if (f[3] != "-") { string[] ids = f[3].Split(','); for (int i = 0; i < ids.Length && i < form.Slots.Length; i++) long.TryParse(ids[i], out form.Slots[i]); }
            if (f[4] != "-") foreach (string id in f[4].Split(',')) { long v; if (long.TryParse(id, out v)) form.Kits.Add(v); }
            podForms[k] = form; podFormsRead = true;
        }

        /// <summary>把正在用的那一套从存着的抄过来（读到服务器的表以后、换一套以后）。</summary>
        void PodsLoad()
        {
            var form = podForms[PodForm];
            System.Array.Copy(form.Slots, podSlots, podSlots.Length);
            pvpKitted.Clear(); pvpKitted.AddRange(form.Kits);
            podName = form.Name;
        }

        /// <summary>正在用的和存着的那一套是不是不一样了。</summary>
        bool PodsDirty
        {
            get
            {
                var form = podForms[PodForm];
                if (podName != form.Name || pvpKitted.Count != form.Kits.Count) return true;
                for (int i = 0; i < podSlots.Length; i++) if (podSlots[i] != form.Slots[i]) return true;
                foreach (long id in pvpKitted) if (!form.Kits.Contains(id)) return true;
                return false;
            }
        }

        /// <summary>改过了就存回服务器（整套）。本机这一份先改，不等服务器回话。pick 不是负数：同一次请求里顺带记下换用第几套。返回发没发请求。</summary>
        bool PodsSave(int pick = -1)
        {
            if (!podFormsRead || !PodsDirty) return false;
            var form = new PodFormation { Name = podName };
            System.Array.Copy(podSlots, form.Slots, podSlots.Length); form.Kits.AddRange(pvpKitted);
            podForms[PodForm] = form;
            int last = -1; for (int i = 0; i < podSlots.Length; i++) if (podSlots[i] != 0) last = i;
            var parts = new string[last + 1]; for (int i = 0; i <= last; i++) parts[i] = podSlots[i] != 0 ? podSlots[i].ToString() : "";
            WorksAsk("POST", "/robots/formation", "&slot=" + PodForm + "&name=" + System.Uri.EscapeDataString(podName) + "&robots=" + string.Join(",", parts) + "&kits=" + string.Join(",", pvpKitted) + (pick >= 0 ? "&pick=" + pick : ""), null);
            return true;
        }

        /// <summary>换用第 k 套：手上改过的先存（一次请求里存旧的、记下换到新的），没改过就只记下换到第几套；再把那一套抄过来。</summary>
        void PodsPick(int k)
        {
            if (k == PodForm) return;
            if (!PodsSave(k) && podFormsRead) WorksAsk("POST", "/robots/formation-pick", "&slot=" + k, null);
            podFormAt = k;
            PodsLoad(); podPick = null; podDrag = null;
        }

        int FormCount(PodFormation f) { int n = 0; foreach (long id in f.Slots) if (id != 0) n++; return n; }

        /// <summary>编组面板顶上：10 套编队的按钮（两排，正在用的涂黄，写名字和台数），下面一栏改正在用的这一套的名字。返回占了多高。</summary>
        float FormsRow(float x0, float y, float width)
        {
            const float bh = 28f; float bw = (width - 4 * 6f) / 5f;
            for (int k = 0; k < podForms.Length; k++)
            {
                var r = new Rect(x0 + (k % 5) * (bw + 6f), y + (k / 5) * (bh + 4f), bw, bh);
                bool on = k == PodForm;
                var old = GUI.color; if (on) GUI.color = new Color(1f, 0.9f, 0.5f);
                bool hit = GUI.Button(r, FormTitle(k, on ? podName : podForms[k].Name) + "  " + (on ? PodsLoaded : FormCount(podForms[k])));
                GUI.color = old;
                if (hit) PodsPick(k);
            }
            y += 2 * (bh + 4f) + 2f;
            GUI.Label(new Rect(x0, y + 3f, 150f, 22f), T("name of this team:", "这一套的名字："), ink);
            var field = new Rect(x0 + 150f, y, 240f, 26f);
            var ev = Event.current;
            if (ev.type == EventType.MouseDown && !field.Contains(ev.mousePosition)) GUIUtility.keyboardControl = 0;   // 点别处：名字那一栏不再收键盘
            podName = GUI.TextField(field, podName, RobotForge.FormationNameMax);
            GUI.Label(new Rect(x0 + 400f, y + 3f, width - 400f, 22f), T("(saved when you close this or pick another team)", "（关上面板或换一套时存到服务器）"), ink);
            return 2 * (bh + 4f) + 2f + 30f;
        }

        /// <summary>运输船面板里的一行：带哪一套编队，左右两个按钮换。第一次画的时候向服务器要一次表。</summary>
        void FormsPickRow()
        {
            if (!podFormsRead && !podFormsAsked) { podFormsAsked = true; WorksAsk("GET", "/robots", "", null); }
            GUILayout.BeginHorizontal();
            int n = RobotForge.FormationCount;
            if (GUILayout.Button("<", GUILayout.Width(40f), GUILayout.Height(30))) PodsPick((PodForm + n - 1) % n);
            GUILayout.Label(T("team ", "带第 ") + (PodForm + 1) + T(": ", " 套：") + FormTitle(PodForm, podName) + T("  robots ", "  机器人 ") + PodsLoaded + T("  kits ", "  修理包 ") + pvpKitted.Count, small);
            if (GUILayout.Button(">", GUILayout.Width(40f), GUILayout.Height(30))) PodsPick((PodForm + 1) % n);
            GUILayout.EndHorizontal();
        }
    }
}
