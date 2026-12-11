// 堡垒在地形里的那一半（PVE-07、08；统一架构 A2，ARC-R39 至 R44）：围墙是一份蓝图（Blueprints.PveFort）定型出来的方块体，
// 移动、视线、弹道、寻路走的都是方块体那一条路（TerrainSolids.cs）。围墙按“连在一起算一栋”分成几栋外墙（现在的方墙被四个门断成四个拐角，所以是四栋）；
// 一栋外墙被打到 0 就整栋变成废墟：它的方块体拿掉，不再挡路、挡弹道（ARC-R41）。
// 耐久不在这里：每栋外墙是模拟里的一个实体（单位 fortress-wall），走同一条伤害管线；地形只管“哪几栋还在”。
// 服务器与客户端用同一段代码按规则集放置，之后只同步“还在的外墙”这一个字节。
using System;

namespace StarStaker.Sim
{
    public sealed partial class Terrain
    {
        public bool HasFort;
        public Vec2 FortCentre;        // 围墙外包范围的中心（PVE-07）
        public float FortHalf;         // 围墙外沿到中心的距离
        public float FortBase;         // 墙脚的高度（围墙范围内的地面整平到这个高度）
        public float FortTop;          // 墙顶的高度
        public Baked Fort;             // 围墙的蓝图定型的结果：方块体与一栋一栋的外墙
        public int FortWalls { get { return Fort == null ? 0 : Fort.Units.Length; } }
        public int FortWallMask;       // 还在的外墙：第 k 位对应第 k 栋
        public bool FortWallAlive(int wall) { return (FortWallMask & (1 << wall)) != 0; }

        /// <summary>
        /// 在 centre 处放一座堡垒：整平地面，清掉范围里的天然障碍，把围墙的蓝图定型在这里，全部外墙都在。
        /// 模拟与客户端在生成地形之后各调一次，结果逐位相同。
        /// </summary>
        public void PlaceFortress(Vec2 centre, FortRules f)
        {
            centre = new Vec2((float)Math.Round(centre.X), (float)Math.Round(centre.Z)); // 中心落在格子的交点上
            int half = (int)f.HalfSize;
            if (centre.X - half < 1 || centre.Z - half < 1 || centre.X + half > N - 1 || centre.Z + half > N - 1)
                throw new InvalidOperationException("a fortress of half-size " + half + " m does not fit at (" + centre.X + ", " + centre.Z + ") on a " + Size + " m map");
            if (Solids != null) throw new InvalidOperationException("this terrain already has solids; a fortress and a solid level on the same map are not supported yet");
            HasFort = true; FortCentre = centre; FortHalf = half;
            FortBase = FieldHeight(centre.X, centre.Z);
            FortTop = FortBase + f.WallHeight;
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
            int cx0 = (int)centre.X, cz0 = (int)centre.Z;
            // 围墙与整平范围内原有的天然障碍（遗迹的残墙）清掉：堡垒建在清出来的空地上，四个门不会被堵住。画面用的障碍清单同样裁掉这一块
            int clear = half + (int)f.FlattenMargin;
            for (int dz = -clear; dz < clear; dz++)
                for (int dx = -clear; dx < clear; dx++)
                {
                    int c = (cz0 + dz) * N + cx0 + dx;
                    if ((uint)(cx0 + dx) < (uint)N && (uint)(cz0 + dz) < (uint)N && (solid[c] == 1 || solid[c] == 3)) solid[c] = 0;
                }
            Obstacles = ClipObstacles(Obstacles, cx0 - clear, cz0 - clear, cx0 + clear, cz0 + clear);
            Fort = Bake.Run(Blueprints.PveFort(f), new Vec3(centre.X, FortBase, centre.Z));
            if (Fort.Units.Length > 8) throw new InvalidOperationException("the fortress has " + Fort.Units.Length + " wall buildings; the 'walls still standing' byte holds 8");
            FortWallMask = -1; // 与任何有效的值都不同：下面这次一定重建
            SetFortWalls((1 << Fort.Units.Length) - 1);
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

        /// <summary>哪几栋外墙还在。变了才重建方块体，并让 Version 递增（寻路失效，宿主重发）。</summary>
        public void SetFortWalls(int mask)
        {
            if (mask == FortWallMask) return;
            FortWallMask = mask;
            var alive = new System.Collections.Generic.List<Solid>();
            for (int i = 0; i < Fort.Solids.Items.Length; i++) if (FortWallAlive(Fort.UnitOfSolid[i])) alive.Add(Fort.Solids.Items[i]);
            Solids = new SolidSet(alive.ToArray());
            Version++;
        }

        /// <summary>第 wall 栋外墙的位置：它的外包范围离堡垒中心最远的那一角，再往外 outside 米（画面、“最薄弱的一栋”的进攻点用）。</summary>
        public Vec2 FortWallCorner(int wall, float outside)
        {
            var u = Fort.Units[wall];
            float x = Math.Abs(u.Max.X - FortCentre.X) >= Math.Abs(u.Min.X - FortCentre.X) ? u.Max.X + outside : u.Min.X - outside;
            float z = Math.Abs(u.Max.Z - FortCentre.Z) >= Math.Abs(u.Min.Z - FortCentre.Z) ? u.Max.Z + outside : u.Min.Z - outside;
            return new Vec2(x, z);
        }

        /// <summary>
        /// 离 p 最近、还在的外墙（水平距离量到墙体上最近的一点），不超过 range。找到时 point 是墙体上的那一点。
        /// only 不小于 0：只找第 only 栋（4 级文明起集中打最薄弱的一栋）。返回外墙的编号；没有返回 -1。
        /// </summary>
        public int NearestWall(Vec2 p, float range, int only, out Vec2 point)
        {
            point = p;
            if (!HasFort || FortWallMask == 0) return -1;
            float reach = FortHalf + range;
            if (Math.Abs(p.X - FortCentre.X) > reach || Math.Abs(p.Z - FortCentre.Z) > reach) return -1;
            float best = range * range; int bw = -1; float mid = (FortBase + FortTop) * 0.5f;
            for (int i = 0; i < Fort.Solids.Items.Length; i++)
            {
                int w = Fort.UnitOfSolid[i];
                if (!FortWallAlive(w) || (only >= 0 && w != only)) continue;
                var s = Fort.Solids.Items[i];
                // 墙体上离 p 最近的一点：换到墙自己的坐标里夹到它的范围内，再换回来（墙是竖直的，所以只看水平的两条轴）
                Vec3 l = s.ToLocal(new Vec3(p.X, mid, p.Z));
                Vec3 c = s.Centre + s.AxisX * Math.Max(-s.Half.X, Math.Min(s.Half.X, l.X)) + s.AxisZ * Math.Max(-s.Half.Z, Math.Min(s.Half.Z, l.Z));
                float dx = c.X - p.X, dz = c.Z - p.Z, d = dx * dx + dz * dz;
                if (d < best) { best = d; bw = w; point = new Vec2(c.X, c.Z); }
            }
            return bw;
        }

        /// <summary>占着堡垒中心某一侧（东或西、南或北）那个拐角的是第几栋外墙；那一侧没有外墙返回 -1。只对“每个拐角一栋”的围墙有意义（测试与画面用）。</summary>
        public int FortWallAt(bool east, bool north)
        {
            for (int w = 0; w < FortWalls; w++)
            {
                var u = Fort.Units[w];
                float cx = (u.Min.X + u.Max.X) * 0.5f, cz = (u.Min.Z + u.Max.Z) * 0.5f;
                if (cx >= FortCentre.X == east && cz >= FortCentre.Z == north) return w;
            }
            return -1;
        }

        /// <summary>外墙在竖直方向的中点（朝它射击时瞄的高度）。</summary>
        public float FortWallAimHeight { get { return (FortBase + FortTop) * 0.5f; } }

        /// <summary>一小段弹道（a 到 b）撞上了哪一栋外墙；没有撞上返回 -1。</summary>
        public int FortWallHit(Vec2 a, float ay, Vec2 b, float by)
        {
            if (!HasFort || FortWallMask == 0) return -1;
            int hit = -1; float best = 1f;
            Vec3 from = new Vec3(a.X, ay, a.Z), dir = new Vec3(b.X - a.X, by - ay, b.Z - a.Z);
            for (int i = 0; i < Fort.Solids.Items.Length; i++)
            {
                float t;
                if (FortWallAlive(Fort.UnitOfSolid[i]) && Fort.Solids.Items[i].Ray(from, dir, best, out t) && (hit < 0 || t < best)) { best = t; hit = Fort.UnitOfSolid[i]; }
            }
            return hit;
        }

        /// <summary>在 p、高度 y 炸开、半径 radius 的一次爆炸碰到了哪几栋外墙（EQP-70）：返回位掩码。爆炸中心到墙体最近的一点不超过 radius 就算碰到。</summary>
        public int FortWallsInBlast(Vec2 p, float y, float radius)
        {
            if (!HasFort || FortWallMask == 0) return 0;
            float reach = FortHalf + radius + 1f;
            if (Math.Abs(p.X - FortCentre.X) > reach || Math.Abs(p.Z - FortCentre.Z) > reach) return 0;
            int mask = 0; float r2 = radius * radius; var at = new Vec3(p.X, y, p.Z);
            for (int i = 0; i < Fort.Solids.Items.Length; i++)
                if (FortWallAlive(Fort.UnitOfSolid[i]) && Fort.Solids.Items[i].DistSq(at) <= r2) mask |= 1 << Fort.UnitOfSolid[i];
            return mask;
        }

        /// <summary>p 周围 dist 以内有没有墙（堡垒的墙、残墙、石桥、掩体都算）：飓风来时“躲好了”的判断（PVE-09）。</summary>
        public bool NearWall(Vec2 p, float dist)
        {
            if (HasFort && FortWallMask != 0)
            {
                Vec2 at;
                if (NearestWall(p, dist, -1, out at) >= 0) return true;
            }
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
