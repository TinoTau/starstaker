// 成组的方块体：姿态、整组移动、轨迹（2026-12-14 原样拆出：代码文件不超过 500 行）
using System;

namespace StarStaker.Sim
{
    /// <summary>一组方块体整体所在的位置与朝向（只绕竖直轴转：载具、移动平台都不会侧翻，ARC-R34）。</summary>
    public struct SolidPose
    {
        public Vec3 Pos; public float YawDeg;
        public SolidPose(Vec3 pos, float yawDeg) { Pos = pos; YawDeg = yawDeg; }
    }

    /// <summary>
    /// 会动的一组方块体（ARC-R27、R34：载具是会动的建筑单位；内部关卡的移动平台与它共用）。
    /// 方块体存的是这一组自己的坐标（Local）；整组带着一个位置与朝向。查询时把问题换到这一组自己的坐标里去问 Local，再把答案换回来——
    /// 因为只绕竖直轴转，竖直的身体换过去还是竖直的，所以与静止的方块体是同一套判断，没有第二份。
    /// </summary>
    public sealed class SolidGroup
    {
        public readonly SolidSet Local;
        public SolidPose Pose;
        public SolidGroup(SolidSet local, SolidPose pose) { Local = local ?? throw new ArgumentNullException("local"); Pose = pose; }

        void Turn(out float c, out float s) { double a = Pose.YawDeg * Math.PI / 180.0; c = (float)Math.Cos(a); s = (float)Math.Sin(a); }

        /// <summary>世界里的一点换到这一组自己的坐标。朝向的约定与 Solid.Turned 的 yaw 相同。</summary>
        public Vec3 ToLocal(Vec3 p)
        {
            float c, s; Turn(out c, out s);
            float dx = p.X - Pose.Pos.X, dz = p.Z - Pose.Pos.Z;
            return new Vec3(c * dx - s * dz, p.Y - Pose.Pos.Y, s * dx + c * dz);
        }

        public Vec3 ToWorld(Vec3 l)
        {
            float c, s; Turn(out c, out s);
            return new Vec3(Pose.Pos.X + c * l.X + s * l.Z, Pose.Pos.Y + l.Y, Pose.Pos.Z - s * l.X + c * l.Z);
        }

        Vec3 DirToLocal(Vec3 d) { float c, s; Turn(out c, out s); return new Vec3(c * d.X - s * d.Z, d.Y, s * d.X + c * d.Z); }
        Vec2 DirToWorld(Vec2 d) { float c, s; Turn(out c, out s); return new Vec2(c * d.X + s * d.Z, -s * d.X + c * d.Z); }

        public bool BlocksBody(float x, float z, float r, float feetY, float height)
        {
            Vec3 l = ToLocal(new Vec3(x, feetY, z));
            return Local.BlocksBody(l.X, l.Z, r, l.Y, height);
        }

        public bool GroundBelow(float x, float z, float fromY, out float y)
        {
            Vec3 l = ToLocal(new Vec3(x, fromY, z));
            if (!Local.GroundBelow(l.X, l.Z, l.Y, out y)) return false;
            y += Pose.Pos.Y;
            return true;
        }

        public int Ray(Vec3 from, Vec3 dir, float maxT, out float t) { return Local.Ray(ToLocal(from), DirToLocal(dir), maxT, out t); }

        public bool Contains(Vec3 p) { return Local.Contains(ToLocal(p)); }

        /// <summary>同 SolidSet.FootingBelow；这一组底下没有“场地的地面”，所以只看这一组自己的表面。</summary>
        public Footing FootingBelow(float x, float z, float r, float fromY, float maxSlope, out float y, out Vec2 slide)
        {
            Vec3 l = ToLocal(new Vec3(x, fromY, z));
            var f = Local.FootingBelow(l.X, l.Z, r, l.Y, maxSlope, null, out y, out slide);
            y += Pose.Pos.Y;
            slide = DirToWorld(slide);
            return f;
        }

        /// <summary>
        /// 这一组从 before 动到现在的位置与朝向时，原来在世界里 p 这一点、跟着它一起动的东西（站在它上面的人）现在在哪。
        /// </summary>
        public Vec3 Carried(Vec3 p, SolidPose before)
        {
            var now = Pose; Pose = before;
            Vec3 l = ToLocal(p);
            Pose = now;
            return ToWorld(l);
        }
    }

    /// <summary>
    /// 一组方块体怎么动（内部关卡的移动平台、升降机，IWA-06）：在 A、B 两点之间来回，走一个来回用 PeriodTicks 个 tick；同时每个 tick 转 YawDegPerTick 度。
    /// 位置只由 tick 决定，所以服务器与客户端的预测各自算出来的是同一个位置。载具不用它：载具的位置来自它自己的移动（以后接）。
    /// </summary>
    public struct SolidTrack
    {
        public Vec3 A, B; public int PeriodTicks; public float YawDeg, YawDegPerTick;

        public SolidPose At(int tick)
        {
            if (PeriodTicks <= 0) return new SolidPose(A, YawDeg + YawDegPerTick * tick);
            return new SolidPose(A + (B - A) * U(tick), YawDeg + YawDegPerTick * tick);
        }

        /// <summary>tick 这一刻走到了 A 到 B 的几分之几（0 到 1，来回）。不走的（周期为 0）是 0。球面上的会动的方块体按它沿弧走（ARC-R166）。</summary>
        public float U(int tick)
        {
            if (PeriodTicks <= 0) return 0f;
            int phase = ((tick % PeriodTicks) + PeriodTicks) % PeriodTicks;
            float u = phase * 2f / PeriodTicks;
            if (u > 1f) u = 2f - u;
            return u;
        }
    }

    /// <summary>场地上一组会动的方块体：它的形状、怎么动、上一个 tick 在哪（带着上面的人走要用）。</summary>
    public sealed class SolidMover
    {
        public SolidGroup Group; public SolidTrack Track; public SolidPose Prev;
        public bool Water;   // 画成水（规则上没有区别）
    }
}
