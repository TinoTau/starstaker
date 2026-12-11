// 堡垒在地形里的那一半（PVE-07、08）：一圈方形的围墙写进占用网格（格子种类 KindWall、KindWallLower、KindWallUpper，见 Terrain.cs），
// 移动、视线、弹道、寻路走的都是原有的代码。按中心分成八个象限（东西 × 南北 × 上下两层）；象限被毁时它的墙格变成空的，不再挡路、挡弹道。
// 耐久不在这里：每个象限是模拟里的一个实体（单位 fortress-octant），走同一条伤害管线；地形只管“哪些象限的墙还在”。
// 服务器与客户端用同一段代码按规则集放置，之后只同步“还在的象限”这一个字节。
using System;

namespace StarStaker.Sim
{
    public sealed partial class Terrain
    {
        public const int Octants = 8;
        public const int AllOctants = 255;
        public bool HasFort;
        public Vec2 FortCentre;        // 八象限的原点：围墙外包范围的中心（PVE-07）
        public float FortHalf;         // 围墙外沿到中心的距离
        public float FortBase;         // 墙脚的高度（围墙范围内的地面整平到这个高度）
        public int OctantMask;         // 还在的象限：第 k 位对应象限 k
        int[] fortCells = new int[0];  // 开局时全部的墙格（占用网格里的下标）

        /// <summary>象限编号：第 0 位东（x 不小于中心），第 1 位上层，第 2 位北（z 不小于中心）。与原型 P1k 的编号相同。</summary>
        public static int Octant(bool east, bool upper, bool north) { return (east ? 1 : 0) | (upper ? 2 : 0) | (north ? 4 : 0); }
        public static bool OctantUpper(int octant) { return (octant & 2) != 0; }
        public bool OctantAlive(int octant) { return (OctantMask & (1 << octant)) != 0; }

        /// <summary>
        /// 在 centre 处放一座堡垒：整平地面，写入围墙（四面正中各留一个门），八个象限都在。
        /// 模拟与客户端在生成地形之后各调一次，结果逐位相同。
        /// </summary>
        public void PlaceFortress(Vec2 centre, FortRules f)
        {
            centre = new Vec2((float)Math.Round(centre.X), (float)Math.Round(centre.Z)); // 中心落在格子的交点上，四个象限的墙格一样多
            int half = (int)f.HalfSize, thick = (int)f.WallThickness, gate = (int)f.GateHalfWidth;
            if (centre.X - half < 1 || centre.Z - half < 1 || centre.X + half > N - 1 || centre.Z + half > N - 1)
                throw new InvalidOperationException("a fortress of half-size " + half + " m does not fit at (" + centre.X + ", " + centre.Z + ") on a " + Size + " m map");
            HasFort = true; FortCentre = centre; FortHalf = half;
            FortBase = FieldHeight(centre.X, centre.Z);
            StructMid = FortBase + f.WallHeight * 0.5f; StructTop = FortBase + f.WallHeight;
            if (H != null)
            {
                float inner = half + f.FlattenMargin;
                for (int vz = 0; vz <= HN; vz++)
                    for (int vx = 0; vx <= HN; vx++)
                    {
                        float d = Math.Max(Math.Abs(vx * Cell - centre.X), Math.Abs(vz * Cell - centre.Z));
                        if (d >= inner + f.FlattenBlend) continue;
                        int v = vz * (HN + 1) + vx;
                        H[v] = d <= inner ? FortBase : FortBase + (H[v] - FortBase) * ((d - inner) / f.FlattenBlend);
                    }
            }
            int cx0 = (int)centre.X, cz0 = (int)centre.Z, n = 0;
            // 围墙与整平范围内原有的天然障碍（遗迹的残墙）清掉：堡垒建在清出来的空地上，四个门不会被堵住。画面用的障碍清单同样裁掉这一块
            int clear = half + (int)f.FlattenMargin;
            for (int dz = -clear; dz < clear; dz++)
                for (int dx = -clear; dx < clear; dx++)
                {
                    int c = (cz0 + dz) * N + cx0 + dx;
                    if ((uint)(cx0 + dx) < (uint)N && (uint)(cz0 + dz) < (uint)N && (solid[c] == 1 || solid[c] == 3)) solid[c] = 0;
                }
            Obstacles = ClipObstacles(Obstacles, cx0 - clear, cz0 - clear, cx0 + clear, cz0 + clear);
            fortCells = new int[(2 * half) * (2 * half) - (2 * (half - thick)) * (2 * (half - thick))];
            for (int dz = -half; dz < half; dz++)
                for (int dx = -half; dx < half; dx++)
                {
                    bool ring = dx < -half + thick || dx >= half - thick || dz < -half + thick || dz >= half - thick;
                    bool inGate = (dx >= -gate && dx < gate) || (dz >= -gate && dz < gate);
                    bool corner = (dx < -half + thick || dx >= half - thick) && (dz < -half + thick || dz >= half - thick);
                    if (!ring || (inGate && !corner)) continue;
                    fortCells[n++] = (cz0 + dz) * N + cx0 + dx;
                }
            Array.Resize(ref fortCells, n);
            OctantMask = -1; // 与任何有效的值都不同：下面这次一定写格子
            SetOctants(AllOctants);
        }

        /// <summary>把障碍清单里落在方框（x0,z0）到（x1,z1）里的部分裁掉：与方框相交的长方体换成它在方框外面的几块。</summary>
        static Obstacle[] ClipObstacles(Obstacle[] list, float x0, float z0, float x1, float z1)
        {
            var kept = new System.Collections.Generic.List<Obstacle>(list.Length);
            foreach (var o in list)
            {
                if (o.MaxX <= x0 || o.MinX >= x1 || o.MaxZ <= z0 || o.MinZ >= z1) { kept.Add(o); continue; }
                Obstacle piece;
                if (o.MinX < x0) { piece = o; piece.MaxX = x0; kept.Add(piece); }
                if (o.MaxX > x1) { piece = o; piece.MinX = x1; kept.Add(piece); }
                float ix0 = Math.Max(o.MinX, x0), ix1 = Math.Min(o.MaxX, x1);
                if (o.MinZ < z0) { piece = o; piece.MinX = ix0; piece.MaxX = ix1; piece.MaxZ = z0; kept.Add(piece); }
                if (o.MaxZ > z1) { piece = o; piece.MinX = ix0; piece.MaxX = ix1; piece.MinZ = z1; kept.Add(piece); }
            }
            return kept.ToArray();
        }

        /// <summary>哪些象限还在。变了才改格子，并让 Version 递增（寻路失效，宿主重发）。</summary>
        public void SetOctants(int mask)
        {
            if (mask == OctantMask) return;
            OctantMask = mask;
            for (int k = 0; k < fortCells.Length; k++)
            {
                int c = fortCells[k];
                bool east = c % N >= (int)FortCentre.X, north = c / N >= (int)FortCentre.Z;
                bool lower = OctantAlive(Octant(east, false, north)), upper = OctantAlive(Octant(east, true, north));
                solid[c] = lower && upper ? KindWall : lower ? KindWallLower : upper ? KindWallUpper : (byte)0;
            }
            Version++;
        }

        /// <summary>象限 octant 的位置：它那一角的墙外沿（画面、信标“在堡垒旁”的判断用）。</summary>
        public Vec2 OctantCorner(int octant, float outside)
        {
            float d = FortHalf + outside;
            return new Vec2(FortCentre.X + ((octant & 1) != 0 ? d : -d), FortCentre.Z + ((octant & 4) != 0 ? d : -d));
        }

        /// <summary>占用网格里这个墙格属于哪个象限，按高度 y 分上下层；只剩一层的格子就是那一层。不是墙格返回 -1。</summary>
        int OctantOfCell(int cx, int cz, float y)
        {
            int k = Kind(cx, cz);
            if (k != KindWall && k != KindWallLower && k != KindWallUpper) return -1;
            bool upper = k == KindWallUpper || (k == KindWall && y >= StructMid);
            return Octant(cx >= (int)FortCentre.X, upper, cz >= (int)FortCentre.Z);
        }

        /// <summary>
        /// 离 p 最近、还在的墙格（水平距离量到格子中心），不超过 range。找到时 cell 是格子中心。
        /// lowestTier 为真（近战拆墙）：记在那一格还在的最下面一层，并且只算够得着的墙（PVE-57）——那一层的底离堡垒地基不超过 reachHeight；
        /// 否则（投射）优先记上层——飞行与投射的怪物从高处、远处打，reachHeight 不起作用。
        /// corner 不小于 0：只找与象限 corner 同一角的墙（4 级文明起集中打最薄弱的一角）。
        /// 返回象限编号；没有返回 -1。
        /// </summary>
        public int NearestWall(Vec2 p, float range, bool lowestTier, float reachHeight, int corner, out Vec2 cell)
        {
            cell = p;
            if (!HasFort || OctantMask == 0) return -1;
            bool east = (corner & 1) != 0, north = (corner & 4) != 0;
            float reach = FortHalf + range;
            if (Math.Abs(p.X - FortCentre.X) > reach || Math.Abs(p.Z - FortCentre.Z) > reach) return -1;
            float best = range * range; int bc = -1;
            for (int k = 0; k < fortCells.Length; k++)
            {
                int c = fortCells[k];
                if (solid[c] == 0) continue;
                if (lowestTier && solid[c] == KindWallUpper && StructMid - FortBase > reachHeight) continue;
                if (corner >= 0 && (c % N >= (int)FortCentre.X != east || c / N >= (int)FortCentre.Z != north)) continue;
                float dx = c % N + 0.5f - p.X, dz = c / N + 0.5f - p.Z, d = dx * dx + dz * dz;
                if (d < best) { best = d; bc = c; }
            }
            if (bc < 0) return -1;
            cell = new Vec2(bc % N + 0.5f, bc / N + 0.5f);
            return OctantOfCell(bc % N, bc / N, lowestTier ? FortBase : StructTop);
        }

        /// <summary>象限 octant 这一层的墙在竖直方向的中点（朝它射击时瞄的高度）。</summary>
        public float OctantAimHeight(int octant) { return OctantUpper(octant) ? (StructMid + StructTop) * 0.5f : (FortBase + StructMid) * 0.5f; }

        /// <summary>一小段弹道（a 到 b）撞上了哪个象限的墙：沿途每半米取一点，第一个落在墙体里的。没有撞上墙返回 -1。</summary>
        public int OctantHit(Vec2 a, float ay, Vec2 b, float by)
        {
            if (!HasFort) return -1;
            float len = (b - a).Len;
            int steps = (int)(len * 2f) + 1;
            for (int i = 1; i <= steps; i++)
            {
                float t = i / (float)steps, x = a.X + (b.X - a.X) * t, z = a.Z + (b.Z - a.Z) * t, y = ay + (by - ay) * t;
                int cx = (int)Math.Floor(x), cz = (int)Math.Floor(z);
                if (BlocksSpan(cx, cz, y, y)) return OctantOfCell(cx, cz, y);
            }
            return -1;
        }

        /// <summary>
        /// 在 p、高度 y 炸开、半径 radius 的一次爆炸碰到了哪些象限的墙（EQP-70）：返回象限的位掩码。
        /// 一个墙格的一层是一个方柱（水平 1 米见方，竖直是那一层的上下沿）；爆炸中心到方柱最近的一点不超过 radius 就算碰到。
        /// </summary>
        public int OctantsInBlast(Vec2 p, float y, float radius)
        {
            if (!HasFort || OctantMask == 0) return 0;
            float reach = FortHalf + radius + 1f;
            if (Math.Abs(p.X - FortCentre.X) > reach || Math.Abs(p.Z - FortCentre.Z) > reach) return 0;
            int mask = 0; float r2 = radius * radius;
            for (int k = 0; k < fortCells.Length; k++)
            {
                int c = fortCells[k]; byte kind = solid[c];
                if (kind != KindWall && kind != KindWallLower && kind != KindWallUpper) continue;
                int cx = c % N, cz = c / N;
                float dx = Math.Max(0f, Math.Max(cx - p.X, p.X - (cx + 1))), dz = Math.Max(0f, Math.Max(cz - p.Z, p.Z - (cz + 1)));
                float flat = dx * dx + dz * dz;
                if (flat > r2) continue;
                bool east = cx >= (int)FortCentre.X, north = cz >= (int)FortCentre.Z;
                if (kind != KindWallUpper) { float dy = Math.Max(0f, Math.Max(FortBase - y, y - StructMid)); if (flat + dy * dy <= r2) mask |= 1 << Octant(east, false, north); }
                if (kind != KindWallLower) { float dy = Math.Max(0f, Math.Max(StructMid - y, y - StructTop)); if (flat + dy * dy <= r2) mask |= 1 << Octant(east, true, north); }
            }
            return mask;
        }

        /// <summary>p 周围 dist 以内有没有墙（堡垒的墙、残墙、石桥、掩体都算）：飓风来时“躲好了”的判断（PVE-09）。</summary>
        public bool NearWall(Vec2 p, float dist)
        {
            int x0 = (int)Math.Floor(p.X - dist), x1 = (int)Math.Floor(p.X + dist), z0 = (int)Math.Floor(p.Z - dist), z1 = (int)Math.Floor(p.Z + dist);
            for (int cz = z0; cz <= z1; cz++)
                for (int cx = x0; cx <= x1; cx++)
                {
                    if ((uint)cx >= (uint)N || (uint)cz >= (uint)N) continue;
                    int k = solid[cz * N + cx];
                    if (k != 0 && k != 2) return true;
                }
            return false;
        }
    }
}
