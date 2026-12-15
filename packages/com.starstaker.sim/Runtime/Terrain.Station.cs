// 地形：空间站的墙（V0.27.5）。圆筒壳体的格子里，按 StationLayout 立起隔墙（留门洞）和两圈之间的那一段（留通道）。
using System;

namespace StarStaker.Sim
{
    public sealed partial class Terrain
    {
        /// <summary>
        /// 空间站（模板 "station"）：每个圆环五等分，相邻两间之间一道隔墙、正中留门洞；两个圆环之间的那一段是实心的，
        /// 只在每间房正对着隔壁圈的地方留一条通道。墙一直到顶（高度见 ShellCoverHeight），翻不过去。
        /// </summary>
        /// <summary>这一格的“墙”是不是房间里的摆设或八角笼的围栏占的（客户端画墙时跳过这些格子，它们另画）。</summary>
        public static bool StationPropAt(int x, int z)
        {
            if (StationLayout.CageWallCell(x, z)) return true;   // 笼子里的掩体不在这里：它们照墙画
            for (int i = 0; i < StationProps.All.Length; i++)
            {
                var p = StationProps.All[i];
                if (!p.Solid) continue;
                var c = p.Centre;
                if (x >= (int)Math.Floor(c.X - p.HalfAlong) && x < (int)Math.Ceiling(c.X + p.HalfAlong) && z >= (int)Math.Floor(c.Z - p.HalfBack) && z < (int)Math.Ceiling(c.Z + p.HalfBack)) return true;
            }
            return false;
        }

        void LoadStation(string cageTemplate, System.Collections.Generic.List<ZoneVolume> zones)
        {
            Array.Clear(solid, 0, solid.Length);
            int w = (int)StationLayout.Width, door = (int)StationLayout.DoorHalf, len = (int)StationLayout.RoomLen;
            for (int ring = 0; ring < StationLayout.Rings; ring++)
            {
                int z0 = (int)StationLayout.RingMin(ring), z1 = (int)StationLayout.RingMax(ring), mid = (z0 + z1) / 2;
                // 隔墙：第 k 间与第 k-1 间之间
                for (int k = 0; k < StationLayout.RoomsPerRing; k++)
                    for (int t = 0; t < StationLayout.WallThick; t++)
                        for (int z = z0; z < z1; z++)
                            if (z < mid - door || z >= mid + door) solid[z * N + Wx(k * len - 1 + t)] = 1;
            }
            // 两圈之间的那一段（留着通道）
            for (int z = 0; z < w; z++) for (int x = 0; x < N; x++) if (StationLayout.GapWallCell(x, z)) solid[z * N + x] = 1;
            // 房间里挡人的摆设（StationProps）：脚下的格子标成墙。画面上它们不按墙画（客户端照表一件一件画）
            for (int i = 0; i < StationProps.All.Length; i++)
            {
                var p = StationProps.All[i];
                if (!p.Solid) continue;
                var c = p.Centre;
                for (int z = (int)Math.Floor(c.Z - p.HalfBack); z < (int)Math.Ceiling(c.Z + p.HalfBack); z++)
                    for (int x = (int)Math.Floor(c.X - p.HalfAlong); x < (int)Math.Ceiling(c.X + p.HalfAlong); x++)
                        if (z >= 0 && z < w) solid[z * N + Wx(x)] = 1;
            }
            // 八角笼的围栏（STN-R15、ARE-13）：一圈到顶的墙，攻击和人都越不过去，只有红门、蓝门能进出
            { var m = StationLayout.CageMin; int size = (int)StationLayout.CageSize;
              for (int z = (int)m.Z - 1; z <= (int)m.Z + size; z++) for (int x = (int)m.X - 1; x <= (int)m.X + size; x++) if (StationLayout.CageWallCell(x, z)) solid[z * N + Wx(x)] = 1; }
            // 笼子里的掩体（MAP-01、02）：公共八角笼的那张模板，写在一张 48×48 的小格子里再搬过来；红蓝安全区里不放
            {
                var m = StationLayout.CageMin; int size = (int)StationLayout.CageSize;
                var local = new System.Collections.Generic.List<ZoneVolume>();
                if (zones != null)
                    for (int i = 0; i < zones.Count; i++)
                    {
                        var zv = zones[i]; zv.Min = new Vec2(zv.Min.X - m.X, zv.Min.Z - m.Z); zv.Max = new Vec2(zv.Max.X - m.X, zv.Max.Z - m.Z); local.Add(zv);
                    }
                var cells = new byte[size * size];
                ArenaTemplateInto(cells, size, cageTemplate, local);
                for (int z = (int)m.Z; z < (int)m.Z + size; z++)
                    for (int x = (int)m.X; x < (int)m.X + size; x++)
                    {
                        int lx, lz;
                        if (StationLayout.CageCell(x, z, out lx, out lz) && cells[lz * size + lx] != 0) solid[z * N + Wx(x)] = 1;
                    }
            }
            for (int z = w; z < N; z++) for (int x = 0; x < N; x++) solid[z * N + x] = 2;   // 轴向两端之外
            Version++;
        }
    }
}
