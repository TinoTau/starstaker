// 选复活点（TPL-R80、STN-R80）：产区 PvP 里己方的几个固定复活点；守方的堡垒里有几间指挥室时选复活在哪一间。同一条消息（CSpawn）、同一排按钮。
using StarStaker.Sim;
using StarStaker.Sim.Net;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        /// <summary>己方的复活点就是各间指挥室（守方、堡垒里有指挥室）：序号是第几间（Terrain.CommandRooms）。</summary>
        bool SpawnsAreCommandRooms
        {
            get
            {
                var g = core.Growth; var t = core.Terrain;
                return t != null && t.HasCommandRoom && core.Rules != null && core.Faction == core.Rules.Pve.Defenders && g.SpawnPoints != null && g.SpawnPoints.Length == t.CommandRooms.Length;
            }
        }

        /// <summary>此刻屏幕上有没有“选复活点”那一排（有不止一个可选的）。倒下等复活时第一、第三人称要放开鼠标让他点（P0cApp.Input）。</summary>
        bool SpawnPickShown
        {
            get
            {
                var g = core.Growth;
                if (core.Entity < 0 || core.Rules == null || !g.Seen || g.SpawnPoints == null || g.SpawnPoints.Length < 2) return false;
                if (ZonePvpMatch) return core.Pve.Phase == PvePhase.Swarm && !PvpShowdown;   // 决战以后不能复活
                return SpawnsAreCommandRooms && core.Terrain.CommandRoomOpen;                 // 全部指挥室被毁：不能复活，没得选
            }
        }

        /// <summary>
        /// 一排按钮：活着时小小一排在左上面板下面，倒下等复活时放大到屏幕中间。
        /// 产区 PvP 坐船来的一方（TPL-R80“给几个固定的复活点，避免被堵”）：“自动、1、2、3”，“自动”是去附近对方最少的那个。
        /// 在指挥室里复活的一方（STN-R80“可以让玩家选择复活在哪一间”）：“指挥室 1、2、3”，被打掉的那一间是灰的、点不了（产区 PvP 里点得了：全打掉以后在废墟上复活）；
        /// 亮着的是下一次真的会去的那一间（选的那间被打掉了就是还在的序号最小的一间）。倒下时上面多一张小示意图，标出每一间在哪（占位的画法）。
        /// </summary>
        void SpawnPick(float w, float h)
        {
            if (!SpawnPickShown || gearOpen) return;   // 装备界面开着时不画（同 ZonePvpButtons）
            var g = core.Growth; var t = core.Terrain;
            bool rooms = SpawnsAreCommandRooms, dead = !core.Alive;
            int goes = rooms && t.CommandRoomOpen ? t.CommandToSpawn(g.SpawnChoice < 0 ? 0 : g.SpawnChoice) : g.SpawnChoice;
            int first = rooms ? 1 : 0, n = g.SpawnPoints.Length + 1 - first;
            float bw = dead ? 110f : rooms ? 76f : 58f, bh = dead ? 36f : 24f, sx = dead ? w * 0.5f - bw * n * 0.5f : 12f, sy = dead ? h * 0.5f + 30f : 142f;
            if (dead) GUI.Label(new Rect(w * 0.5f - 220f, sy - 24f, 440f, 20f), rooms ? T("choose the command room to respawn in", "选复活在哪一间指挥室") : T("choose where to respawn", "选复活点（被堵了就换一个）"), inkCentre);
            if (dead && rooms) SpawnSketch(new Rect(w * 0.5f - 70f, sy - 170f, 140f, 140f), goes);
            for (int k = 0; k < n; k++)
            {
                int point = k + first - 1;   // -1 是“自动”
                bool gone = rooms && !ZonePvpMatch && !t.CommandAlive(point);
                var r = new Rect(sx + k * bw, sy, bw - 4f, bh);
                Panel(r, gone ? new Color(0.6f, 0.6f, 0.6f) : point == goes ? ClayGo : Color.white);
                GUI.Label(r, point < 0 ? T("auto", "自动") : rooms ? T("room ", "指挥室 ") + (point + 1) : (dead ? T("point ", "复活点 ") : "") + (point + 1), inkCentre);
                if (!gone && Event.current.type == EventType.MouseDown && Event.current.button == 0 && r.Contains(Event.current.mousePosition))
                {
                    int nb = core.WriteSpawnChoice(gearBuf, point < 0 ? Simulation.AutoSpawn : point); NetSend(gearBuf, nb);
                    Event.current.Use();
                }
            }
        }

        /// <summary>小示意图：各间指挥室的相对位置（上北下南按场地的 z，占位），每间一个带编号的方块；会去的那一间是绿的，被打掉的是暗红的。</summary>
        void SpawnSketch(Rect box, int goes)
        {
            var g = core.Growth; var t = core.Terrain;
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            for (int k = 0; k < g.SpawnPoints.Length; k++) { var p = g.SpawnPoints[k]; minX = Mathf.Min(minX, p.X); maxX = Mathf.Max(maxX, p.X); minZ = Mathf.Min(minZ, p.Z); maxZ = Mathf.Max(maxZ, p.Z); }
            float span = Mathf.Max(1f, Mathf.Max(maxX - minX, maxZ - minZ)), pad = 22f, mark = 22f;
            Panel(box);
            for (int k = 0; k < g.SpawnPoints.Length; k++)
            {
                var p = g.SpawnPoints[k];
                float x = box.x + pad + (p.X - (minX + maxX) * 0.5f + span * 0.5f) / span * (box.width - pad * 2f), y = box.yMax - pad - (p.Z - (minZ + maxZ) * 0.5f + span * 0.5f) / span * (box.height - pad * 2f);
                var r = new Rect(x - mark * 0.5f, y - mark * 0.5f, mark, mark);
                Panel(r, !t.CommandAlive(k) ? new Color(0.55f, 0.3f, 0.3f) : k == goes ? new Color(0.55f, 0.95f, 0.6f) : new Color(0.8f, 0.85f, 0.9f));
                GUI.Label(r, (k + 1).ToString(), inkCentre);
            }
        }
    }
}
