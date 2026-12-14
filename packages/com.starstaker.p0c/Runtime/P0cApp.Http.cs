// 客户端向游戏服务器发的请求（代码审查 2026-12-14：原来十几处各写一遍 UnityWebRequest、各自拼出错的说法）：都走 Http 这一个。
// 往别的地址报测试结果的 Post（P0cApp.cs）不在此列：它发的是 JSON、地址是整条给的。
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine.Networking;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        /// <summary>
        /// 向游戏服务器发一个请求。pathAndQuery 是地址里主机后面的那一段（"/zone?player=..."）；body 不是 null 时作为文字正文发出去（保存蓝图、上传关卡）。
        /// 成功把回的文字交给 ok，否则把原因交给 fail：服务器说的话，没有就是网络的错；连不上时提醒看服务器开没开。
        /// 协程里要等它做完就 yield return Http(...)。
        /// </summary>
        System.Collections.IEnumerator Http(string method, string pathAndQuery, Action<string> ok, Action<string> fail, string body = null)
        {
            string http = HttpBase();
            if (http == null) { fail("the server address must end in /ws"); yield break; }
            using (var req = new UnityWebRequest(http + pathAndQuery, method))
            {
                req.downloadHandler = new DownloadHandlerBuffer();
                if (body != null)
                {
                    req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                    req.SetRequestHeader("Content-Type", "text/plain; charset=utf-8");
                }
                yield return req.SendWebRequest();
                string said = req.downloadHandler.text;
                if (req.result == UnityWebRequest.Result.Success) ok(said);
                else fail((said.Length > 0 ? said : req.error) + (req.responseCode == 0 ? " (is the game server running?)" : ""));
            }
        }

        /// <summary>服务器回的表：一行一条、制表符分列。列数不到 minColumns 的行不要（末尾的空行）。</summary>
        static List<string[]> Rows(string text, int minColumns)
        {
            var rows = new List<string[]>();
            foreach (string line in text.Split('\n')) { var f = line.Split('\t'); if (f.Length >= minColumns) rows.Add(f); }
            return rows;
        }
    }
}
