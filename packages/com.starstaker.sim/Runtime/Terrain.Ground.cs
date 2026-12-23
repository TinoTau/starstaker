// 地形：身体站在哪、头顶多高、掩体高度（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：SphereBody、SlideAlongWall、HasWalls、Terrain、Solid、Kind、BlocksSpan、Headroom、CoverTop、Height……
using System;

namespace StarStaker.Sim
{
    public sealed partial class Terrain
    {
        /// <summary>
        /// 球面房间里脚底在 y 高度、半径 r 的人与方块的关系。返回是否被挡住；
        /// ground：脚下能站的最高的面（没有则为 0）；head：头顶最低的障碍允许脚底到多高（没有则不限）。
        /// </summary>
        bool SphereBody(int room, float x, float z, float r, float y, out float ground, out float head)
        {
            ground = 0f; head = float.MaxValue;
            V3 w = ShapeOf(room).World(new Vec2(x, z), y);
            var near = Near(room, w);
            bool blocked = false;
            for (int i = 0; i < near.Length; i++)
            {
                var c = curved[room].Boxes[near[i]];
                float lx, lz;
                if (!Beside(in c, w, r, out lx, out lz)) continue;
                if (y >= c.Top - 0.05f)
                {
                    // 在这个方块上方：它的顶面可以站（脚要踩在面上，不能只是蹭到边）
                    if (lx <= c.HalfU + r * 0.5f && lz <= c.HalfV + r * 0.5f && c.Top > ground) ground = c.Top;
                }
                else if (y + BodyHeight <= c.Bottom) { if (c.Bottom - BodyHeight < head) head = c.Bottom - BodyHeight; } // 整个人在它下面：头顶到它的底面为止
                else if (Round(in c, w, r)) blocked = true; // 身体与它重叠（身体是圆的：方块的角那里按圆算，与平地的方块体一致，ARC-R164）
            }
            return blocked;
        }

        /// <summary>
        /// 顶着墙走就沿墙面滑过去（ARC-R164、R173）：从 from 按速度 vel 走 dt（高度 y），挡住这一步的墙在 testY 上量。
        /// 没有挡路的墙、或者不是朝墙里走，返回 false。
        /// 关卡坐标里的房间：去掉朝墙里的那一部分速度（墙的朝向问方块体，SolidWallNormal）。
        /// 球面房间：在挡路的那块弯方块自己的那片地面坐标里做同一件事——方块在那里就是平地上的长方体，人在那片坐标里沿它的面平着滑，
        /// 再换回去；离墙的距离不变，不用另加“漂移补偿”（ARC-R173：与平地同一句话，ARC-R170）。
        /// </summary>
        public bool SlideAlongWall(int room, Vec2 from, float y, float testY, Vec2 vel, float dt, float r, out Vec2 to)
        {
            to = from;
            var shape = ShapeOf(room);
            Vec2 full = shape.Step(from, y, vel * dt);
            if (LevelSpace(room))
            {
                Vec2 n;
                if (!SolidWallNormal(full.X, full.Z, r, testY, out n)) return false;
                float into = vel.X * n.X + vel.Z * n.Z;
                if (into >= 0f) return false;
                to = shape.Step(from, y, (vel - n * into) * dt);
                return true;
            }
            V3 w = shape.World(full, testY);
            var near = Near(room, w);
            for (int i = 0; i < near.Length; i++)
            {
                var c = curved[room].Boxes[near[i]];
                float lx, lz;
                if (!Beside(in c, w, r, out lx, out lz)) continue;
                if (testY >= c.Top - 0.05f || testY + BodyHeight <= c.Bottom || !Round(in c, w, r)) continue;   // 站在它上面、整个人在它下面、只是挨着角：不是墙（与 SphereBody 同一条）
                // 在方块那片地面坐标里：这一步从哪到哪，碰的是哪一面
                float a0, h0, b0, a1, h1, b1;
                c.P.ToFlat(shape.World(from, y), out a0, out h0, out b0);
                c.P.ToFlat(shape.World(full, y), out a1, out h1, out b1);
                float pa = a1 - Math.Max(-c.HalfU, Math.Min(c.HalfU, a1)), pb = b1 - Math.Max(-c.HalfV, Math.Min(c.HalfV, b1));
                if (pa == 0f && pb == 0f) { if (c.HalfU - Math.Abs(a1) < c.HalfV - Math.Abs(b1)) pa = a1 >= 0f ? 1f : -1f; else pb = b1 >= 0f ? 1f : -1f; }
                float da = a1 - a0, db = b1 - b0;
                float far = (float)Math.Sqrt(pa * pa + pb * pb); pa /= far; pb /= far;   // 墙朝外的方向：面上就是那一面，角那里从角指向人（和平地上 Solids.PushOut 一样；原来角上也按一面墙算，会顶死在角上，STN-R151）
                float into = da * pa + db * pb;
                if (into >= 0f) return false;
                if (pa != 0f && pb != 0f) { float push = r + 1e-3f - far; da += pa * push; db += pb * push; }   // 角：照走，再退到刚好挨着角的地方，就绕着角过去了
                else { da -= pa * into; db -= pb * into; }                     // 面：朝墙里的那一部分去掉，沿墙的那一部分照走
                V3 t = c.P.ToWorld(a0 + da, h0, b0 + db);
                float ty; shape.ToChart(t.X, t.Y, t.Z, out to, out ty);
                return true;
            }
            return false;
        }

        /// <summary>room 号房间里有没有要“顶着走就沿墙面滑过去”的墙：关卡坐标里的方块体，或球面房间里的弯方块。</summary>
        public bool HasWalls(int room) { return LevelSpace(room) ? Solids != null : room < curved.Length && curved[room] != null; }

        public Terrain(float size)
        {
            Size = size;
            N = (int)Math.Ceiling(size);
            solid = new byte[N * N];
        }

        public bool Solid(int cx, int cz)
        {
            cx = Wx(cx);
            if ((uint)cx >= (uint)N || (uint)cz >= (uint)N) return true;
            byte k = solid[cz * N + cx];
            return k == 1 || k == 2; // 顶棚下面是空的，不算实心
        }

        // 格子的种类：0 空地，1 掩体（高 CoverHeight），2 不可越过的边界，3 顶棚（离地 RoofBottom 到 RoofTop 的一块板，下面可以站人）；
        public float RoofBottom = 2.2f, RoofTop = 2.5f;
        /// <summary>
        /// 身高，与只给两个地面坐标的视线查询（机器人、怪物、机器人玩家的索敌）在弯曲场地上取的视线高度。
        /// 唯一的定义在规则集（MatchRuleSet.BodyHeight、SightHeight）；持有地形的一方在创建地形的同一处照规则集设置这两个数。
        /// </summary>
        public float BodyHeight, SightHeight;
        public int Kind(int cx, int cz)
        {
            cx = Wx(cx);
            if ((uint)cx >= (uint)N || (uint)cz >= (uint)N) return 2;
            return solid[cz * N + cx];
        }

        /// <summary>这个格子在高度 lo 到 hi 之间有没有东西挡着（视线、弹道用）。</summary>
        public bool BlocksSpan(int cx, int cz, float lo, float hi)
        {
            int k = Kind(cx, cz);
            if (k == 0) return false;
            if (k == 1) return CoverTop(cx, cz) > lo;
            if (k == 3) return hi >= RoofBottom && lo <= RoofTop;
            return true;
        }

        /// <summary>头顶有顶棚时，脚底最高能到哪里（身高顶到板底为止）；没有则不限。</summary>
        public float Headroom(int room, float x, float z, float r, float y)
        {
            if (ShapeOf(room).Sphere) { float sg, sh; SphereBody(room, x, z, r, y, out sg, out sh); return sh; }
            bool underRoof = y + BodyHeight <= RoofBottom; // 否则已经在板子的高度或更高
            int x0 = (int)Math.Floor(x - r), x1 = (int)Math.Floor(x + r);
            int z0 = (int)Math.Floor(z - r), z1 = (int)Math.Floor(z + r);
            float space = float.MaxValue;
            if (Solids != null)
            {
                // 头顶的方块体：从脚边那一截的上沿往上找，身高顶到它的底面为止
                float up, from = y + FootClear(r);
                if (SolidsAbove(x, z, from, out up)) space = Math.Max(y, from + up - BodyHeight);
            }
            for (int cz = z0; cz <= z1; cz++)
                for (int cx = x0; cx <= x1; cx++)
                {
                    int k = Kind(cx, cz);
                    if (k == 3 && underRoof) return RoofBottom - BodyHeight;
                }
            return space;
        }

        public const float Tall = 1000f;
        public const float ArenaCoverHeight = 1f; // 八角笼掩体的高度（占位）：跳得上去，站在地面上的人打不过去
        public float CoverHeight = ArenaCoverHeight; // 这张场地的掩体（墙）多高；空间站里是到顶的墙，只有八角笼里面的掩体还是 ArenaCoverHeight（CoverTop）
        /// <summary>
        /// 这一格掩体的顶面在多高：平地上就是 CoverHeight；有高度场时是这一格地面的高度再加 CoverHeight——掩体立在地面上，不是悬在海拔 CoverHeight 的地方
        /// （山丘上的掩体原来比地面还低、挡不住人；2026-12-11 小队用上地貌时改）。
        /// </summary>
        public float CoverTop(int cx, int cz)
        {
            if (stationCage && StationLayout.InCage(new Vec2(cx + 0.5f, cz + 0.5f))) return ArenaCoverHeight;   // 空间站：八角笼里的掩体和公共八角笼的一样矮（STN-R24）
            return H == null ? CoverHeight : FieldHeight(cx + 0.5f, cz + 0.5f) + CoverHeight;
        }
        /// <summary>格子顶面的高度：空地 0，掩体 CoverHeight，场地边界不可越过。</summary>
        public float Height(int cx, int cz)
        {
            cx = Wx(cx);
            if ((uint)cx >= (uint)N || (uint)cz >= (uint)N) return Tall;
            byte v = solid[cz * N + cx];
            return v == 0 || v == 3 ? 0f : v == 1 ? CoverTop(cx, cz) : Tall;
        }

        /// <summary>脚底在 y 高度的圆是否被挡住：碰到比脚底高的格子。</summary>
        public bool Blocked3(int room, float x, float z, float r, float y)
        {
            if (ShapeOf(room).Sphere) { float sg, sh; return SphereBody(room, x, z, r, y, out sg, out sh); }
            if (Solids != null && SolidsBlockBody(x, z, r, y)) return true;
            int x0 = (int)Math.Floor(x - r), x1 = (int)Math.Floor(x + r);
            int z0 = (int)Math.Floor(z - r), z1 = (int)Math.Floor(z + r);
            for (int cz = z0; cz <= z1; cz++)
                for (int cx = x0; cx <= x1; cx++)
                {
                    int k = Kind(cx, cz);
                    if (k == 0) continue; // 空地：挡不挡由地面高度决定（MoveBlocked），这里只管格子里的东西
                    if (k == 3)
                    {
                        // 顶棚：身体碰到那块板才算挡住；站在板上面、或者整个人在板下面都可以通过
                        if (y + BodyHeight > RoofBottom && y < RoofTop - 0.05f) return true;
                    }
                    else if (Height(cx, cz) > y + 0.05f) return true;
                }
            return false;
        }

        /// <summary>圆脚下的地面高度（圆盖住的格子里最高的那个；边界墙不算）。</summary>
        public float Ground(int room, float x, float z, float r) { return Ground(room, x, z, r, 0f); }

        /// <summary>放在 (x,z)、放的人脚底在 y：这个东西落在哪个高度。方块体搭的场地（堡垒、内部关卡）里是脚下那一层的表面；别的场地是高度场（一直如此）。</summary>
        public float FloorBelow(int room, float x, float z, float y) { return Solids != null ? Ground(room, x, z, 0f, y) : FieldHeight(x, z); }

        /// <summary>脚底在 y 高度时脚下的地面：高度场（圆心处），与圆盖住的掩体顶面里最高的；人在顶棚上方时，顶棚的上表面就是地面。</summary>
        public float Ground(int room, float x, float z, float r, float y)
        {
            if (ShapeOf(room).Sphere) { float sg, sh; SphereBody(room, x, z, r, y, out sg, out sh); return sg; }
            int x0 = (int)Math.Floor(x - r), x1 = (int)Math.Floor(x + r);
            int z0 = (int)Math.Floor(z - r), z1 = (int)Math.Floor(z + r);
            float g = FieldHeight(x, z);
            for (int cz = z0; cz <= z1; cz++)
                for (int cx = x0; cx <= x1; cx++)
                {
                    int k = Kind(cx, cz);
                    if (k == 0 || k == 2 || (k == 3 && y < RoofTop - 0.05f)) continue; // 空地与顶棚下面：就是高度场；边界墙不能站
                    float h = k == 3 ? RoofTop : CoverTop(cx, cz);
                    if (h > g) g = h;
                }
            float top;
            if (Solids != null && SolidsGround(x, z, r, y, out top) && top > g) g = top;
            return g;
        }
    }
}
