// 载具与堡垒编辑器：服务器上存着的列表、打开；对局里造载具的面板（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：VedOpenList、VedOpen、VehPanelToggle、VehFetch、VehiclePanel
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
        void VedOpenList()
        {
            GUILayout.Label("your fortresses (on the server)", big);
            if (vedListMsg.Length > 0) GUILayout.Label(vedListMsg, small);
            edOpenScroll = GUILayout.BeginScrollView(edOpenScroll);
            foreach (var f in vedList)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(f[1] + "  (" + f[0].Substring(0, 6) + ")" + (f.Length > 2 && f[2] == "incomplete" ? T("  not valid, not shared", "  不合规，不能分享") : ""))) StartCoroutine(VedOpen(f[0]));
                // 删掉存着的这一份（ARC-R337），先问一句（ARC-R338）：点 delete 变成 “sure?”，再点才删；点别的一行或关掉列表就不问了
                string id = f[0];
                if (vedDeleteAsk != id) { if (GUILayout.Button("delete", GUILayout.Width(60))) vedDeleteAsk = id; }
                else if (GUILayout.Button("sure?", GUILayout.Width(60)))
                {
                    vedDeleteAsk = null;
                    StartCoroutine(Http("DELETE", "/" + VedKind + "/" + id + "?", _ => { if (vedSavedId == id) vedSavedId = null; StartCoroutine(VedFetchList()); }, why => vedListMsg = why));   // 删的是正在编辑的那一份：它不再是“存好的”
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            if (GUILayout.Button("close")) { vedOpenList = false; vedDeleteAsk = null; }
        }

        System.Collections.IEnumerator VedOpen(string id)
        {
            return Http("GET", "/" + VedKind + "/" + id + "?",   // 带上身份：自己存的不合规的也拿得到（TPL-R53）
                text =>
                {
                    ved = VehicleEditor.FromBlueprint(Blueprint.Parse(text)); vedSel = -1; vedOpenList = false;
                    VehicleChanged(); vedSavedId = id; VedRefocus();
                },
                why => vedListMsg = "could not get it: " + why);
        }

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
            vehMsg = vehList.Count == 0 ? "you have not saved a vehicle yet: build one in the editor (vehicle mode) first" : "";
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
                    for (int m = 0; m < cost.Length; m++) if (cost[m] > 0) sb.Append(cost[m]).Append(' ').Append(MaterialZh(m)).Append("  ");   // 普通素材、稀有素材（操纵杆），TPL-R32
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
