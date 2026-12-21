// 地形：寻路格（地面单位绕路用）（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：EnsureNav、NavOpen、WalkClear
using System;

namespace StarStaker.Sim
{
    public sealed partial class Terrain
    {
        // ---------- 寻路格（地面单位绕路用）----------
        // 边长 NavCell 的格子：格子里有墙、或格子的中心与四角里有一处在深水里、有一处的坡度超过上限（按 NavSlopeMargin 留余量），就不能走。
        // 陡坡上下都不走，所以寻路不会把单位带下悬崖。地形变化（Version）后在下一次查询时重算。平地上 NavCell 是 1 米，这张表就是占用网格本身。
        int navVersion = -1, navN;
        bool[] navBlocked, navWalled;   // navWalled：这一格走不了是因为里面有墙（掩体格、方块体），不是因为深水、陡坡
        public int NavN { get { return (int)Math.Ceiling(Size / NavCell); } }

        void EnsureNav()
        {
            if (navVersion == Version) return;
            navVersion = Version;
            navN = NavN;
            if (navBlocked == null || navBlocked.Length != navN * navN) { navBlocked = new bool[navN * navN]; navWalled = new bool[navN * navN]; }
            float steep = MaxWalkSlope * NavSlopeMargin;
            for (int cz = 0; cz < navN; cz++)
                for (int cx = 0; cx < navN; cx++)
                {
                    bool blocked = false;
                    int x1 = (int)Math.Ceiling((cx + 1) * NavCell) - 1, z1 = (int)Math.Ceiling((cz + 1) * NavCell) - 1;
                    for (int z = (int)(cz * NavCell); z <= z1 && !blocked; z++)
                        for (int x = (int)(cx * NavCell); x <= x1; x++)
                            if (Solid(x, z)) { blocked = true; break; }
                    bool walled = blocked;
                    // 取中心与四角五处：寻路比实际的通行规则（MoveBlocked，逐点判断）保守，单位不会被带到差一点过不去的地方
                    for (int k = 0; H != null && !blocked && k < 5; k++)
                    {
                        float mx = (cx + (k == 0 ? 0.5f : k < 3 ? 0f : 1f)) * NavCell, mz = (cz + (k == 0 ? 0.5f : (k & 1) == 0 ? 1f : 0f)) * NavCell;
                        blocked = WaterDepth(mx, mz) > DeepWaterDepth || Slope(mx, mz) > steep;
                    }
                    // 方块体：这一格里有它占着的地方就不能走——取格子的正中与四角（各往里收一点）、半个身高处五个点，有一个在方块体里就算。
                    // 与格子墙“这一格里有墙格就不能走”是同一个意思；不按身体的宽度往外扩：
                    // 扩出去的那一圈格子人其实站得进去，寻路却说不能走，代打贴着墙打的时候会被当成“站在走不了的地方”硬拉开（2026-12-12 换堡垒时查出）
                    for (int k = 0; Solids != null && !blocked && k < 5; k++)
                    {
                        const float inset = 0.05f;
                        float mx = k == 0 ? (cx + 0.5f) * NavCell : (cx + (k < 3 ? 0f : 1f)) * NavCell + (k < 3 ? inset : -inset);
                        float mz = k == 0 ? (cz + 0.5f) * NavCell : (cz + ((k & 1) == 0 ? 1f : 0f)) * NavCell + ((k & 1) == 0 ? -inset : inset);
                        blocked = NavSolidsContain(new Vec3(mx, FieldHeight(mx, mz) + BodyHeight * 0.5f, mz));   // 寻路不算堡垒的门（NavSolids，ARC-R305）
                        walled |= blocked;
                    }
                    navBlocked[cz * navN + cx] = blocked; navWalled[cz * navN + cx] = walled;
                }
        }

        /// <summary>寻路格 (cx,cz) 走不了是不是因为里面有墙（掩体格、方块体）。深水、陡坡、范围之外不算。</summary>
        public bool NavWalled(int cx, int cz) { EnsureNav(); return (uint)cx < (uint)navN && (uint)cz < (uint)navN && navWalled[cz * navN + cx]; }

        /// <summary>寻路格 (cx,cz) 能不能走。范围之外不能走。</summary>
        public bool NavOpen(int cx, int cz)
        {
            EnsureNav();
            return (uint)cx < (uint)navN && (uint)cz < (uint)navN && !navBlocked[cz * navN + cx];
        }

        /// <summary>
        /// 同上，但按身体的宽度查：中线之外，左右各偏 halfWidth 的两条平行线也都要走得通。
        /// 只查中线的话，贴着墙角的直线“走得通”，身体却被墙角挡住：单位朝目标直走、顶在墙角上一动不动（2026-12-11 双船自动对局里查出：决战中双方隔着 30 米互相看得见、各顶着一个墙角，打到时间到）。
        /// </summary>
        public bool WalkClear(int room, Vec2 a, Vec2 b, float halfWidth)
        {
            if (!WalkClear(room, a, b)) return false;
            Vec2 d = b - a;
            if (halfWidth <= 0f || d.LenSq < 1e-6f) return true;
            d = d.Normalized;
            var side = new Vec2(-d.Z, d.X) * halfWidth;
            return WalkClear(room, a + side, b + side) && WalkClear(room, a - side, b - side);
        }

        /// <summary>
        /// 地面单位能不能从 a 沿直线走到 b（寻路格上的 DDA）：沿途经过的每一格都要能走。能就直接走，不能才用寻路场。
        /// 平地上它与只看掩体的视线查询 Los(a, b) 是同一回事；有高度场时还要求沿途没有崖壁与深水（看得见不等于走得到）。
        /// </summary>
        public bool WalkClear(int room, Vec2 a, Vec2 b)
        {
            if (ShapeOf(room).Shell) return Los(room, a, b);
            EnsureNav();
            float inv = 1f / NavCell;
            float ax = a.X * inv, az = a.Z * inv, bx = b.X * inv, bz = b.Z * inv;
            int x = (int)Math.Floor(ax), z = (int)Math.Floor(az);
            int x1 = (int)Math.Floor(bx), z1 = (int)Math.Floor(bz);
            float dx = bx - ax, dz = bz - az;
            int sx = dx > 0 ? 1 : -1, sz = dz > 0 ? 1 : -1;
            float tdx = dx != 0 ? Math.Abs(1f / dx) : float.MaxValue;
            float tdz = dz != 0 ? Math.Abs(1f / dz) : float.MaxValue;
            float tmx = dx != 0 ? ((dx > 0 ? x + 1 - ax : ax - x) * tdx) : float.MaxValue;
            float tmz = dz != 0 ? ((dz > 0 ? z + 1 - az : az - z) * tdz) : float.MaxValue;
            int guard = 2 * navN + 4;
            while (guard-- > 0)
            {
                if (x == x1 && z == z1) return true;
                float tin;
                if (tmx < tmz) { tin = tmx; tmx += tdx; x += sx; } else { tin = tmz; tmz += tdz; z += sz; }
                if (tin >= 1f) return true;   // 已经走过终点（与 Los 同一条）：终点正好在格子边上时不能接着往后查，否则朝 +X、+Z 走的会被终点后面的墙说成“走不通”
                if (!NavOpen(x, z)) return false;
            }
            return true;
        }
    }
}
