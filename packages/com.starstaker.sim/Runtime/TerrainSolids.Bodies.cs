// 地形里的方块体：倒圆的车身挡不挡、顺墙滑开、挡视线（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：RoundedBlocks、BodyCapsuleBlocks、SolidsGround、SlidesOffSolid、NavSolidsContain、SolidsContain、SolidsAbove、SolidWallNormal、SolidsBlockSight
using System;

namespace StarStaker.Sim
{
    public sealed partial class Terrain
    {
        /// <summary>
        /// 载具的身体（ARC-R247，用户 2026-12-13 18:55：“如果能按车身高度来画圆柱体的话就可以了吧”）：一个竖着的圆柱，半径是车的半径、高是车身的高，
        /// 边上倒圆（倒圆的半径取高的一半，不超过车的半径）。做法：圆柱中间那一圈（半径减去倒圆）上铺一些竖着的细胶囊，胶囊的半径就是倒圆的半径，合起来就是这个倒圆的圆柱。
        /// 胶囊之间的间距不超过倒圆的半径（大车最多铺四圈、每圈最多 32 根，再大就稀一点）。
        /// </summary>
        bool RoundedBlocks(float x, float z, float r, float feetY, float height)
        {
            float rho = Math.Max(0.05f, Math.Min(r, height * 0.5f)), core = r - rho;
            if (BodyCapsuleBlocks(x, z, rho, feetY, height)) return true;
            if (core <= 0.01f) return false;
            int rings = Math.Min(MaxBodyRings, (int)Math.Ceiling(core / rho));
            for (int k = 1; k <= rings; k++)
            {
                float rr = core * k / rings;
                int n = Math.Min(MaxBodyRingCapsules, Math.Max(6, (int)Math.Ceiling(2.0 * Math.PI * rr / rho)));
                for (int j = 0; j < n; j++)
                {
                    double a = 2.0 * Math.PI * j / n;
                    if (BodyCapsuleBlocks(x + rr * (float)Math.Cos(a), z + rr * (float)Math.Sin(a), rho, feetY, height)) return true;
                }
            }
            return false;
        }
        const int MaxBodyRings = 4, MaxBodyRingCapsules = 32;

        bool BodyCapsuleBlocks(float x, float z, float r, float feetY, float height)
        {
            if (Solids.BlocksBody(x, z, r, feetY, height)) return true;
            for (int i = 0; i < Movers.Length; i++) if (Movers[i].Group.BlocksBody(x, z, r, feetY, height)) return true;
            return false;
        }

        /// <summary>脚底在 y 的身体脚下的方块体表面（从脚边那一截的上沿往下找）。</summary>
        bool SolidsGround(float x, float z, float r, float y, out float top)
        {
            float from = y + FootClear(r) + StepEps;
            bool any = Solids.GroundUnderBody(x, z, r, from, MaxWalkSlope, out top);
            // 会动的方块体：正中底下的表面（站在平台的边上、正中已经出去了就不算被它托着）
            for (int i = 0; i < Movers.Length; i++)
            {
                float mt;
                if (Movers[i].Group.GroundBelow(x, z, from, out mt) && (!any || mt > top)) { top = mt; any = true; }
            }
            return any;
        }

        /// <summary>
        /// 脚底在 y 的身体是不是正踩在一块站不住的方块体表面上（太陡，或者容不下它，ARC-R17、R21、R22）；是的话 slide 是滑下去的水平方向。
        /// 脚下是地面（高度场、掩体）或者离方块体的表面还有距离时返回 false。
        /// </summary>
        public bool SlidesOffSolid(int room, float x, float z, float r, float y, out Vec2 slide)
        {
            slide = new Vec2(0f, 0f);
            if (Solids == null || !LevelSpace(room)) return false;
            float top;
            if (floorFn == null) floorFn = FieldHeight;
            if (Solids.FootingBelow(x, z, r, y + FootClear(r) + StepEps, MaxWalkSlope, floorFn, out top, out slide) != Footing.Slide) return false;
            // 正落在脚下的表面上（Ground：身体被一圈里最高的点托着），不是从上方飞过
            return y <= Ground(room, x, z, r, y) + StepEps;
        }

        Func<float, float, float> floorFn;

        /// <summary>寻路用：同 SolidsContain，但堡垒的门不算（门开不开要看此刻谁在旁边，寻路只看墙）。</summary>
        bool NavSolidsContain(Vec3 p)
        {
            if ((NavSolids ?? Solids).Contains(p)) return true;
            for (int i = 0; i < Movers.Length; i++) if (Movers[i].Group.Contains(p)) return true;
            return false;
        }

        bool SolidsContain(Vec3 p)
        {
            if (Solids.Contains(p)) return true;
            for (int i = 0; i < Movers.Length; i++) if (Movers[i].Group.Contains(p)) return true;
            return false;
        }

        /// <summary>从 from 竖直往上最先碰到的方块体底面离 from 多远；头顶没有返回 false。</summary>
        bool SolidsAbove(float x, float z, float from, out float up)
        {
            bool any = Solids.Ray(new Vec3(x, from, z), new Vec3(0f, 1f, 0f), Tall, out up) >= 0;
            for (int i = 0; i < Movers.Length; i++)
            {
                float t;
                if (Movers[i].Group.Ray(new Vec3(x, from, z), new Vec3(0f, 1f, 0f), Tall, out t) >= 0 && (!any || t < up)) { up = t; any = true; }
            }
            return any;
        }

        /// <summary>
        /// 身体站到 (x, z) 会被静止的方块体挡住时，那面墙朝外的水平方向（顶着墙走时沿墙面滑过去要用，Motor.Step）。没有被方块体挡住返回 false。
        /// </summary>
        public bool SolidWallNormal(float x, float z, float r, float y, out Vec2 n)
        {
            n = new Vec2(0f, 0f);
            if (Solids == null) return false;
            float clear = FootClear(r);
            return Solids.PushOut(x, z, r, y + clear, BodyHeight - clear, out n);
        }

        bool SolidsBlockSight(Vec2 a, float ay, Vec2 b, float by)
        {
            float t;
            Vec3 from = new Vec3(a.X, ay, a.Z), dir = new Vec3(b.X - a.X, by - ay, b.Z - a.Z);
            if (Solids.Ray(from, dir, 1f, out t) >= 0) return true;
            for (int i = 0; i < Movers.Length; i++) if (Movers[i].Group.Ray(from, dir, 1f, out t) >= 0) return true;
            return false;
        }
    }
}
