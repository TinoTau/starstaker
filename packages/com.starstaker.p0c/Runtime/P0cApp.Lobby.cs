// 客户端：结果导出、大厅里的堡垒与关卡列表（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：N、SaveStats、Post、LevelList、FortList、LoadFortList、JoinWithFort、SortLevels、DeleteLevel、LikeLevel……
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;
using StarStaker.Sim;
using StarStaker.Sim.Net;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        // ------------------------------------------------------------------ 结果导出
        static string N(double v) { return double.IsNaN(v) || double.IsInfinity(v) ? "0" : v.ToString("0.###", CultureInfo.InvariantCulture); }

        void SaveStats()
        {
            if (core == null || core.M.Snapshots == 0) return;
            var m = core.M;
            double sec = (clockMs - startedMs) / 1000.0;
            int contact = m.ShotAgree + m.ShotClientOnly + m.ShotServerOnly;
            var sb = new StringBuilder();
            sb.Append("{\"test\":\"P0c\",\"device\":\"").Append((SystemInfo.deviceModel ?? "").Replace("\"", "'")).Append("\",\"platform\":\"").Append(Application.platform)
              .Append("\",\"tier\":\"").Append(tier == Proto.TierNone ? "none" : NetTier.All[tier].Name).Append("\",\"transport\":\"").Append(core.Unreliable ? "unreliable" : "websocket").Append("\",\"touch\":").Append(touchUi ? "true" : "false")
              .Append(",\"seconds\":").Append(N(sec)).Append(",\"inputs\":").Append(m.Inputs).Append(",\"snapshots\":").Append(m.Snapshots)
              .Append(",\"corrections\":").Append(m.Corrections).Append(",\"largeCorrections\":").Append(m.LargeCorrections)
              .Append(",\"correctionMeanCm\":").Append(N(m.Corrections > 0 ? m.CorrectionSum / m.Corrections * 100 : 0)).Append(",\"correctionMaxCm\":").Append(N(m.CorrectionMax * 100))
              .Append(",\"confirmP50Ms\":").Append(N(NetMetrics.Pct(m.RttMs, 0.5))).Append(",\"confirmP95Ms\":").Append(N(NetMetrics.Pct(m.RttMs, 0.95)))
              .Append(",\"snapGapP95Ms\":").Append(N(NetMetrics.Pct(m.SnapGapMs, 0.95))).Append(",\"snapGapMaxMs\":").Append(N(NetMetrics.Pct(m.SnapGapMs, 1.0)))
              .Append(",\"frozenPct\":").Append(N(m.RenderSamples > 0 ? 100.0 * m.RenderStarved / m.RenderSamples : 0))
              .Append(",\"shots\":").Append(m.Shots).Append(",\"shotAgree\":").Append(m.ShotAgree).Append(",\"shotClientOnly\":").Append(m.ShotClientOnly).Append(",\"shotServerOnly\":").Append(m.ShotServerOnly).Append(",\"shotDodged\":").Append(m.ShotDodged).Append(",\"shotBlockedByCover\":").Append(m.ShotBlocked)
              .Append(",\"shotDisputePct\":").Append(N(contact > 0 ? 100.0 * (m.ShotClientOnly + m.ShotServerOnly) / contact : 0))
              .Append(",\"incomingAgree\":").Append(m.IncomingAgree).Append(",\"incomingDisagree\":").Append(m.IncomingDisagree).Append(",\"incomingUnseen\":").Append(m.IncomingUnseen).Append(",\"incomingPhantom\":").Append(m.IncomingPhantom)
              .Append(",\"kills\":").Append(m.Kills).Append(",\"deaths\":").Append(m.Deaths)
              .Append(",\"fpsAvg\":").Append(N(sec > 0 ? Time.frameCount / Math.Max(1.0, Time.realtimeSinceStartupAsDouble) : 0)).Append("}");
            string json = sb.ToString();
            string name = "p0c_client_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".json";
            if (WebEnv.IsWeb)
            {
                string post = (WebEnv.Https ? "https://" : "http://") + WebEnv.Host + "/p0c-result";
                StartCoroutine(Post(post, json));
                lastSaved = "stats sent to server"; lastSavedUntil = Time.unscaledTime + SavedShowSec;
            }
            else
            {
                try
                {
                    string dir = System.IO.Path.Combine(Application.persistentDataPath, "p0c");
                    System.IO.Directory.CreateDirectory(dir);
                    System.IO.File.WriteAllText(System.IO.Path.Combine(dir, name), json);
                    lastSaved = "saved " + System.IO.Path.Combine(dir, name); lastSavedUntil = Time.unscaledTime + SavedShowSec;
                    // 同时发给服务器，结果集中在仓库的 results/ 下
                    string http = HttpBase();
                    if (http != null) StartCoroutine(Post(http + "/p0c-result", json));
                }
                catch (Exception e) { lastSaved = "save failed: " + e.Message; lastSavedUntil = Time.unscaledTime + SavedShowSec; }
            }
        }

        System.Collections.IEnumerator Post(string to, string json)
        {
            using (var req = new UnityWebRequest(to, "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                yield return req.SendWebRequest();
            }
        }

        // ---- 玩家传上来的关卡（ARC-R186）：大厅里列出来，选一关和别人一起闯 ----
        // 服务器 GET /levels 的每一行：编号、种类、mine 或 -、名字、游玩次数、通关次数、点赞数、单人最快秒数（- 为没有）
        List<string[]> levelRows;
        string levelPick, levelMsg = "", levelDeleteAsk;   // levelDeleteAsk：点过一次“delete”、等再点一次确认的那一关
        int levelSort;   // 0 新传的在前（服务器的次序） 1 点赞多的在前 2 玩的人多的在前（ARC-R194）

        void LevelList()
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("refresh list", GUILayout.Width(100))) StartCoroutine(LoadLevelList());
            GUILayout.Label(levelMsg, small);
            GUILayout.EndHorizontal();
            if (levelRows == null) return;
            int sort = Choice(new[] { "newest", "most liked", "most played" }, new[] { 0, 1, 2 }, levelSort);
            if (sort != levelSort) { levelSort = sort; SortLevels(); }
            foreach (var row in levelRows)
            {
                long plays = long.Parse(row[4]), clears = long.Parse(row[5]);
                string stats = "played " + plays + ", cleared " + (plays > 0 ? (100 * clears / plays) + "%" : "-") + ", likes " + row[6] + (row[7] != "-" ? ", solo best " + row[7] + " s" : "");
                GUILayout.BeginHorizontal();
                if (GUILayout.Button((row[0] == levelPick ? "> " : "") + row[3] + "  (" + row[1] + (row[2] == "mine" ? ", yours" : "") + ")\n" + stats)) { levelPick = row[0]; levelDeleteAsk = null; }
                if (row[2] == "mine" && GUILayout.Button(levelDeleteAsk == row[0] ? "sure?" : "delete", GUILayout.Width(60), GUILayout.ExpandHeight(true)))
                {
                    if (levelDeleteAsk == row[0]) { levelDeleteAsk = null; StartCoroutine(DeleteLevel(row[0])); }
                    else levelDeleteAsk = row[0];   // 点两次才删：删了就没了（连同点赞和速通记录）
                }
                GUILayout.EndHorizontal();
            }
        }

        /// <summary>建 PvE、产区闲逛的房间时选堡垒（ARC-R303）：内置的，或者自己存在服务器上的（编辑器的堡垒模式存的）。</summary>
        void FortList()
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("fortress", small, GUILayout.Width(60));
            if (GUILayout.Toggle(pveFort == null && !pveZone, "built-in", GUI.skin.button, GUILayout.Width(80)) && (pveFort != null || pveZone)) { pveFort = null; pveZone = false; }
            // 我的产区（ARC-R314 至 R318）：服务器存着的地貌、种子和立着的那一座；仓库与落地在下面
            if (GUILayout.Toggle(pveZone, "my zone", GUI.skin.button, GUILayout.Width(80)) && !pveZone) { pveZone = true; pveFort = null; if (zone == null) StartCoroutine(LoadZone()); }
            if (GUILayout.Button("my fortresses", GUILayout.Width(110))) StartCoroutine(LoadFortList());
            GUILayout.Label(pveFortMsg, small);
            GUILayout.EndHorizontal();
            if (pveZone) { ZonePanel(); return; }
            if (pveForts == null) return;
            foreach (var row in pveForts)
                if (GUILayout.Toggle(pveFort == row[0], row[1] + "  (" + row[0].Substring(0, 6) + ")", GUI.skin.button) && pveFort != row[0]) pveFort = row[0];
        }

        System.Collections.IEnumerator LoadFortList()
        {
            pveFortMsg = "loading...";
            return Http("GET", "/forts?",
                text => { pveForts = Rows(text, 2); pveFortMsg = pveForts.Count == 0 ? "none yet: build one in the editor (fortress mode)" : ""; },
                why => pveFortMsg = "list failed: " + why);
        }

        /// <summary>进一个用自己堡垒的 PvE 房间：先把蓝图取回来、本机登记同一份（规则集用 Pve.Fort.Layout = fort:编号 选它，两边要一样），再连。</summary>
        System.Collections.IEnumerator JoinWithFort(string id)
        {
            pveFortMsg = "fetching the fortress...";
            bool ready = false;
            yield return Http("GET", "/forts/" + id + "?",
                text =>
                {
                    try { Forts.Register(Blueprint.Parse(text), MatchRuleSet.Create("pve-zone")); ready = true; }
                    catch (Exception e) { pveFortMsg = ""; joinMsg = "the fortress could not be used: " + e.Message; }
                },
                why => { pveFortMsg = ""; joinMsg = "could not get the fortress: " + why; });
            if (!ready) yield break;
            pveFortMsg = "";
            Connect();
        }

        void SortLevels()
        {
            if (levelSort == 0) return;   // 服务器给的就是新传的在前；切回来要重新取（点 refresh list）
            int col = levelSort == 1 ? 6 : 4;
            levelRows.Sort((a, b) => long.Parse(b[col]).CompareTo(long.Parse(a[col])));
        }

        System.Collections.IEnumerator DeleteLevel(string id)
        {
            yield return Http("DELETE", "/levels/" + id + "?", _ => levelMsg = "deleted", why => levelMsg = "not deleted: " + why);
            if (levelPick == id) levelPick = null;
            yield return LoadLevelList();
        }

        /// <summary>点赞（ARC-R16a、R192）：通关过这一关才能点，一人一次；结果写进左上角的消息。</summary>
        System.Collections.IEnumerator LikeLevel(string id)
        {
            return Http("POST", "/levels/" + id + "/like?", _ => { Feed(T("liked", "已点赞")); likedLevel = id; }, why => Feed(T("not liked: ", "没点上：") + why));
        }

        System.Collections.IEnumerator LoadLevelList()
        {
            levelMsg = "loading...";
            return Http("GET", "/levels?",
                text =>
                {
                    levelRows = Rows(text, 1);
                    levelRows.RemoveAll(f => f.Length == 1 && f[0].Length == 0);   // 末尾的空行
                    foreach (var f in levelRows)
                        if (f.Length != 8) { levelMsg = "the server sent a list this client cannot read (" + f.Length + " columns, wanted 8): update the client"; levelRows = null; return; }
                    SortLevels();
                    levelMsg = levelRows.Count + " level(s)";
                    if (levelPick != null && !levelRows.Exists(r => r[0] == levelPick)) levelPick = null;
                },
                why => levelMsg = "list failed: " + why);
        }

        /// <summary>先取蓝图、登记好（欢迎消息里的规则集名字就是它的指纹，客户端得认得），再连进房间。</summary>
        System.Collections.IEnumerator JoinLevel(string id)
        {
            levelMsg = "fetching the level...";
            bool ready = false;
            yield return Http("GET", "/levels/" + id,
                text =>
                {
                    try { SolidLevels.Register(LevelBlueprint.Parse(text)); ready = true; }
                    catch (Exception e) { levelMsg = "the level could not be read: " + e.Message; }
                },
                why => levelMsg = "could not get the level: " + why);
            if (!ready) yield break;
            levelMsg = "";
            playingLevel = id;
            Connect();
        }

        string playingLevel, likedLevel;   // 正在玩的玩家关卡（大厅里选进来的；本机试玩、内置关卡为 null）、点过赞的那一关

        /// <summary>把关卡和通关录像传上服务器（ARC-R186）。结果交给 done。</summary>
        System.Collections.IEnumerator UploadLevel(string body, Action<string> done)
        {
            return Http("POST", "/levels?", said => done("uploaded: anyone can now pick it under 'player level (co-op)' (" + said + ")"), why => done("not uploaded: " + why), body);
        }

        void OnDestroy() { TraceClose(); NetClose(); ParkingReset(); }
    }
}
