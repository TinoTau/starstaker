// 玩家运动里问“这里是不是安全区、走不走得进去”的两段（2026-12-21 从 Motor.cs 原样拆出：代码文件不超过 500 行）。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public static partial class PlayerMotor
    {
        /// <summary>room 号房间里的位置 p 在不在 faction 一方自己的安全区里。</summary>
        public static bool InsideOwnSafeZone(int room, Vec2 p, List<ZoneVolume> zones, int faction, Terrain t) { return InsideOwnSafeZone(room, p, t.FieldHeight(p.X, p.Z), zones, faction, t); }
        public static bool InsideOwnSafeZone(int room, Vec2 p, float y, List<ZoneVolume> zones, int faction, Terrain t)
        {
            // 场地自己带的那几圈：运输船周围（TPL-R23）、产区 PvP 守方的固定复活点（TPL-R80）
            if (room == Terrain.MainRoom)
                for (int k = 0; k < t.SafeRings.Length; k++)
                    if (t.SafeRings[k].Faction == faction && t.SafeRingOn(k) && t.SafeRings[k].Contains(p)) return true;
            for (int i = 0; i < zones.Count; i++)
                if ((zones[i].Flags & ZoneFlags.SafeZone) != 0 && zones[i].Owner == faction && zones[i].Contains(room, p, t)) return true;
            return t.NearCommandRoom(room, p, y);   // 指挥室里和它的门口附近：从里面出来得到的无敌离开这里就没了（ARC-R356）
        }

        /// <summary>从 from 走到 (x,z) 会不会被挡住：地形（掩体、陡坡、深水，Terrain.MoveBlocked），或对方的安全区（ARE-26：敌方玩家本人不能进入对方安全区）。</summary>
        public static bool Blocked(int room, Vec2 from, float x, float z, float r, Terrain t, List<ZoneVolume> zones, int faction, float y)
        {
            if (t.MoveBlocked(room, from.X, from.Z, x, z, r, y)) return true;
            if (t.EdgeBuffer > 0f) { float d = t.EdgeDistance(x, z); if (d < t.EdgeBuffer && d < t.EdgeDistance(from.X, from.Z)) return true; } // 边缘缓冲带：不能主动往里走得更深（PVE-53）
            for (int i = 0; i < zones.Count; i++)
            {
                var zv = zones[i];
                if ((zv.Flags & ZoneFlags.SafeZone) == 0 || zv.Owner == faction) continue;
                if (zv.Overlaps(room, x, z, r, t)) return true;
            }
            // 场地自己带的安全区（Terrain.SafeRings）同一条规矩：对方玩家走不进来。它出现时已经站在里面的（刚打毁指挥室的进攻方）只能往外走
            if (room == Terrain.MainRoom)
                for (int k = 0; k < t.SafeRings.Length; k++)
                {
                    var ring = t.SafeRings[k];
                    if (ring.Faction == faction || !t.SafeRingOn(k) || !ring.Overlaps(x, z, r)) continue;
                    if (!ring.Overlaps(from.X, from.Z, r) || Vec2.DistSq(new Vec2(x, z), ring.At) <= Vec2.DistSq(from, ring.At)) return true;
                }
            return false;
        }
    }
}
