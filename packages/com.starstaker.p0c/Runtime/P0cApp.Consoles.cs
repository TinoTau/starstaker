// 玩法挂到游戏里的操作台上（STN-R113：“pve对局和产区PvP 接到空间站和产区指挥台上，双船接到空间站指挥台上，战术小队接到八角笼房间。如果join菜单只作为测试工具倒是可以保留”）。
//   空间站指挥室的作战台（StationUse.Ops，指挥席前面那两个）：在我的产区开主动 PvE、产区 PvP（我守 / 我攻）、双船。
//   公共大厅八角笼旁的战术小队报名台（StationUse.Squad）：战术小队。
//   产区指挥室的面板（P0cApp.Travel.cs）：开 PvE、管理这个产区之外多一个“产区 PvP”，点了换成这一块（ZonePvpConsole）。
// 每一块里的选项和机库运输船的去向面板（开始菜单，现在只当测试工具）是同一段（ZonePvpMenu、DualShipMenu、SquadMenu），出发也走同一条路（FlyToZone、Connect）。
using System;
using StarStaker.Sim;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        Vector2 consoleScroll;
        bool zonePvpOpen;   // 产区指挥室里的“产区 PvP”那一块开着

        /// <summary>操作台面板的底和框（深色不透明底）；返回放内容的那一块。</summary>
        Rect ConsoleBox(float w, float h)
        {
            var box = new Rect(w * 0.5f - 300f, 60f, 600f, Mathf.Min(h - 110f, 600f));
            var keep = GUI.color; GUI.color = new Color(0.08f, 0.09f, 0.12f, 0.92f); GUI.DrawTexture(box, Texture2D.whiteTexture); GUI.color = keep;
            return box;
        }

        /// <summary>操作台面板（作战台、小队报名台、产区指挥室的产区 PvP）都是这一个样子：深色底、能滚动的内容、出发的提示，底下“关上”（back 不是 null 时前面多一个“返回”）。</summary>
        void ConsolePanel(float w, float h, Action body, Action close, Action back = null)
        {
            GUILayout.BeginArea(ConsoleBox(w, h), GUI.skin.box);
            consoleScroll = GUILayout.BeginScrollView(consoleScroll);
            body();
            if (joinMsg.Length > 0) GUILayout.Label(joinMsg, small);
            GUILayout.EndScrollView();
            GUILayout.BeginHorizontal();
            if (back != null && GUILayout.Button(T("back", "返回"), GUILayout.Height(32))) back();
            if (GUILayout.Button(T("close (G / Esc)", "关上（G 或 Esc）"), GUILayout.Height(32))) close();
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        /// <summary>空间站指挥室的作战台：主动 PvE、产区 PvP、双船。</summary>
        void OpsPanel(float w, float h)
        {
            ConsolePanel(w, h, () =>
            {
                GUILayout.Label(T("OPERATIONS CONSOLE: where to fight", "作战台：去哪里打"), big);
                GUILayout.Label(T("PvE MATCH IN MY ZONE", "在我的产区开启主动 PvE 对局"), big);
                pveCiv = Choice(new[] { T("civ 1", "文明 1"), T("civ 2", "文明 2"), T("civ 3", "文明 3"), T("civ 4", "文明 4"), T("civ 5", "文明 5") }, new[] { 1, 2, 3, 4, 5 }, pveCiv);
                pveMates = Choice(new[] { T("alone", "一个人"), T("1 bot", "1 个代打"), T("3 bots", "3 个代打") }, new[] { 0, 1, 3 }, pveMates);
                if (GUILayout.Button(T("START A PvE MATCH IN MY ZONE", "出发：在我的产区开启主动 PvE 对局"), GUILayout.Height(36))) { CloseStationPanel(); pveCase = 0; FlyToMyZone("pve"); }
                ZonePvpMenu();   // 产区 PvP：我守、我攻（P0cApp.ZonePvp.cs）
                GUILayout.Space(8);
                DualShipMenu();
                if (GUILayout.Button(T("GO: DUAL SHIP", "出发：双船"), GUILayout.Height(36))) StartPlayMode("dualship");
            }, CloseStationPanel);
        }

        /// <summary>公共大厅八角笼旁的战术小队报名台。</summary>
        void SquadPanel(float w, float h)
        {
            ConsolePanel(w, h, () =>
            {
                SquadMenu();   // P0cApp.ZonePvp.cs
                if (GUILayout.Button(T("GO: TACTICAL SQUAD", "出发：战术小队"), GUILayout.Height(36))) StartPlayMode("squad");
            }, CloseStationPanel);
        }

        /// <summary>从操作台出发去一种不在产区上的玩法（双船、战术小队）：和开始菜单的 JOIN 同一条路（Connect）。有队友先召集，只有队长能开。</summary>
        void StartPlayMode(string key)
        {
            CloseStationPanel(); stationLeaveOpen = false;
            mode = System.Array.IndexOf(ModeKeys, key); joinMsg = "";
            if (SummonFirst(RoomQuery(), key)) return;
            playingLevel = null;
            LeaveStationQuietly();
            Connect();
        }

        /// <summary>产区指挥室里的“产区 PvP”那一块（STN-R113）：和作战台同一段选项；“返回”回到开 PvE 的面板。</summary>
        void ZonePvpConsole(float w, float h)
        {
            ConsolePanel(w, h, ZonePvpMenu, () => zonePvpOpen = false, () => { zonePvpOpen = false; zonePveOpen = true; });
        }
    }
}
