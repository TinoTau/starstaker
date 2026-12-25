// 对局里造载具的面板：列出自己存过的载具和价钱。成员：VehPanelToggle、VehFetch、VehiclePanel
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        // ---- 对局里造载具（ARC-R250 至 R258）：右上角“build a vehicle [N]”打开面板（B 已经是放信标），列出自己存过的载具和价钱，点 build 就在自家车间门口组装 ----
        bool vehPanel; string vehMsg = "";
        readonly List<string[]> vehList = new List<string[]>();
        readonly Dictionary<string, Blueprint> vehBp = new Dictionary<string, Blueprint>();
        readonly Dictionary<int, double> assembleAt = new Dictionary<int, double>();   // 实体 → 组装开始的时刻（毫秒）
        readonly Dictionary<int, float> assembleSec = new Dictionary<int, float>();
        Vector2 vehScroll;

        void VehPanelToggle() { vehPanel = !vehPanel; if (vehPanel) StartCoroutine(VehFetch()); }

        System.Collections.IEnumerator VehFetch()
        {
            vehList.Clear(); vehMsg = "loading your vehicles...";
            bool listed = false;
            yield return Http("GET", "/vehicles?", text => { vehList.AddRange(Rows(text, 2)); listed = true; }, why => vehMsg = "list failed: " + why);
            if (!listed) yield break;
            vehMsg = vehList.Count == 0 ? T("you have not saved a vehicle yet: assemble one at the pad in the blueprint lab first", "还没有存过载具：先到蓝图试验场的拼装台拼一辆") : "";
            foreach (var f in vehList.ToArray())
            {
                string id = f[0];
                if (!vehBp.ContainsKey(id)) yield return Http("GET", "/vehicles/" + id + "?", text => vehBp[id] = Blueprint.Parse(text), why => { });   // 取不到的这一行就没有价钱，下次打开再取
            }
        }

        void VehiclePanel(float w, float h)
        {
            var ev = Event.current;
            if (ev != null && ev.type == EventType.KeyDown && ev.keyCode == KeyCode.N && GUIUtility.keyboardControl == 0 && core.Rules != null && Simulation.VehicleSlotCount(core.Rules) > 0) { VehPanelToggle(); ev.Use(); }
            if (!vehPanel) return;
            var r = new Rect(w * 0.5f - 230f, 90f, 460f, Mathf.Min(420f, h - 180f));
            GUILayout.BeginArea(r, boxStyle);
            GUILayout.Label("build a vehicle (it is assembled at your vehicle workshop door, " + core.Rules.Vehicles.BuildSec.ToString("0") + " s)", big);
            if (vehMsg.Length > 0) GUILayout.Label(vehMsg, small);
            vehScroll = GUILayout.BeginScrollView(vehScroll);
            foreach (var f in vehList)
            {
                Blueprint bp;
                GUILayout.BeginHorizontal();
                bool bot = vehBp.TryGetValue(f[0], out bp) && VehicleSpec.Count(bp, VehicleKind.Core) > 0 && VehicleSpec.Count(bp, VehicleKind.Seat) == 0;   // 只装核心的无人车（STN-R111）
                GUILayout.Label(f[1] + (bot ? T("  (unmanned)", "（无人车）") : ""), GUILayout.Width(150));
                if (bp != null)
                {
                    var cost = core.Rules.VehicleCost(bp);
                    var sb = new StringBuilder();
                    for (int m = 0; m < cost.Length; m++) if (cost[m] > 0) sb.Append(cost[m]).Append(' ').Append(ShortMaterial(m)).Append("  ");   // 普通素材、稀有素材（操纵杆），TPL-R32
                    GUILayout.Label((sb.Length == 0 ? "free" : sb.ToString()) + " | power " + VehiclePower(bp).ToString("0"), small, GUILayout.Width(200));   // 开着时耗堡垒的电（ARC-R274）
                    if (GUILayout.Button("build", GUILayout.Width(70))) { int n = core.WriteBuildVehicle(gearBuf, f[0]); NetSend(gearBuf, n); }
                }
                else GUILayout.Label("loading...", small);
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            if (GUILayout.Button("close [N]")) vehPanel = false;
            GUILayout.EndArea();
        }
    }
}
