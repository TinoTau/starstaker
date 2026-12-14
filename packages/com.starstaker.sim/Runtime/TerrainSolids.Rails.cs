// 地形里的方块体：颠倒重力、滑轨、门（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：InvertedAt、StickToMagnet、RideRail、ApplyZones、SetDoorsOpen、DoorSolid、DoorCurved、IsWaterBox
using System;

namespace StarStaker.Sim
{
    public sealed partial class Terrain
    {
        /// <summary>这个位置的身体是不是在颠倒重力的范围里（ARC-R90 的第二种）：是的话“脚下”是天花板——头顶到板底的时候可以起跳（朝下蹬）。</summary>
        public bool InvertedAt(int room, Vec2 pos, float y, float height)
        {
            for (int k = 0; k < Mech.Length; k++)
            {
                var p = Mech[k];
                if (p.Kind != MechKind.Gravity || p.Power >= 0f || (ZonesOn & (1 << k)) == 0 || !ZoneHere(k, room)) continue;
                var q = ToView(k, pos, y);
                if (Math.Abs(q.X - p.Pos.X) > p.Half.X || Math.Abs(q.Z - p.Pos.Z) > p.Half.Z || q.Y + height < p.Pos.Y - p.Half.Y || q.Y > p.Pos.Y + p.Half.Y) continue;
                return true;
            }
            return false;
        }

        /// <summary>
        /// 磁性表面（ARC-R94、R98、R100：带近战武器的人靠近了被吸上去，沿着它走，按跳跃弹开）。表面是从 Pos 到 Track.B 的一段（可以横着贴在天花板下面，也可以竖着贴在墙上）。
        /// 身体中心离这一段不超过 MagnetReach（加上半个身体）就被吸住：不往下掉，贴在它旁边；贴着竖的表面时用上下键（along，朝上为正）沿着它爬；
        /// 按着跳跃键不吸——正吸着的时候按跳跃就是弹开：朝离开表面的方向给一个纵向速度（竖的表面是朝上跳开）。返回这一步是不是吸着。
        /// 只对带近战武器的人调用（调用的地方判断）。
        /// </summary>
        public bool StickToMagnet(int room, ref Vec2 pos, ref float y, ref float velY, float height, float radius, float along, bool jump, float speed, float jumpSpeed, float dt, InnerRules rules)
        {
            for (int k = 0; k < Mech.Length; k++)
            {
                var p = Mech[k];
                if (p.Kind != MechKind.Magnet || (ZonesOn & (1 << k)) == 0 || !ZoneHere(k, room)) continue;
                Vec3 a = p.Pos, d = viewB[k] - p.Pos; float len2 = Vec3.Dot(d, d);   // 另一头也换进机关的坐标系（关卡坐标里的房间就是 Track.B）
                if (len2 < 1e-6f) continue;
                var c = ToView(k, pos, y + height * 0.5f);
                float t = Vec3.Dot(c - a, d) / len2; t = t < 0f ? 0f : t > 1f ? 1f : t;
                Vec3 on = a + d * t, off = c - on; float dist = off.Len;
                if (dist > rules.MagnetReach + height * 0.5f) continue;
                Vec3 n = dist > 1e-4f ? off * (1f / dist) : new Vec3(0f, -1f, 0f);       // 从表面指向人
                bool flat = Math.Abs(n.Y) > 0.7f;                                         // 人在它的上面或下面（天花板、地板一类）；否则是贴在墙上
                // 正在离开它的不吸回来（刚弹开、正往下掉的；从墙上跳开、正往上升的）：不然轻点一下跳跃，下一个 tick 就又被吸回去
                if (flat ? velY * n.Y > rules.MagnetLetGoSpeed : velY > rules.MagnetLetGoSpeed) continue;
                if (jump) { velY = flat ? n.Y * rules.MagnetLaunchSpeed : jumpSpeed; return false; }   // 弹开
                float len = (float)Math.Sqrt(len2);
                if (!flat && along != 0f) { t = Math.Min(1f, Math.Max(0f, t + along * speed * dt * (d.Y >= 0f ? 1f : -1f) / len)); on = a + d * t; }   // 沿着竖的表面爬
                Vec3 to = on + n * ((flat ? height * 0.5f : radius) + 0.02f);
                FromView(k, new Vec3(to.X, to.Y - height * 0.5f, to.Z), out pos, out y); velY = 0f;
                return true;
            }
            return false;
        }

        /// <summary>
        /// 滑轨（ARC-R93，用户 2026-12-12 12:12：“滑轨踩上去自动滑到头”）：脚落在轨上（离轨不超过 RailReach、没有在往上升）的人被带着从 Pos 滑到 Track.B，
        /// 速度 Power 米/秒，一路上左右不听使唤；滑到头就松开，中途按跳跃键跳下来。返回这一步是不是在轨上。
        /// </summary>
        public bool RideRail(int room, Vec2 from, ref Vec2 pos, ref float y, ref float velY, bool jump, float jumpSpeed, float dt, InnerRules rules)
        {
            for (int k = 0; k < Mech.Length; k++)
            {
                var p = Mech[k];
                if (p.Kind != MechKind.Rail || (ZonesOn & (1 << k)) == 0 || !ZoneHere(k, room)) continue;
                Vec3 a = p.Pos, d = viewB[k] - p.Pos; float len2 = Vec3.Dot(d, d);   // 另一头也换进机关的坐标系（关卡坐标里的房间就是 Track.B）
                if (len2 < 1e-6f) continue;
                var at = ToView(k, from, y);          // 按这一步走动之前的位置算：在轨上的时候左右不听使唤
                float t = Vec3.Dot(at - a, d) / len2;
                if (t < -0.02f || t >= 1f) continue;
                Vec3 on = a + d * Math.Max(0f, t);
                if ((at - on).Len > rules.RailReach || velY > 0f) continue;
                if (jump) { velY = jumpSpeed; return false; }                     // 跳下来
                float t2 = Math.Max(0f, t) + p.Power * dt / (float)Math.Sqrt(len2);
                Vec3 to = a + d * Math.Min(1f, t2);
                FromView(k, to, out pos, out y); velY = 0f;
                return true;
            }
            return false;
        }

        /// <summary>
        /// 弹跳垫与气流对一个身体这一步的作用（ARC-R86）：改它的纵向速度，返回这一步被横着吹出去多远。
        /// grounded：它这一步开始时是不是站在地上（弹跳垫只弹站在上面的）。
        /// </summary>
        public Vec2 ApplyZones(int room, Vec2 pos, float y, float height, bool grounded, float dt, InnerRules rules, ref float velY, float gravity)
        {
            var push = new Vec2(0f, 0f);
            for (int k = 0; k < Mech.Length; k++)
            {
                if ((ZonesOn & (1 << k)) == 0 || !ZoneHere(k, room)) continue;
                var p = Mech[k];
                if (!p.IsZone) continue;
                var q = ToView(k, pos, y);   // 人在这件机关的坐标系里的位置（关卡坐标里的房间就是原来的位置）
                if (p.Kind == MechKind.Bounce)
                {
                    float dx = q.X - p.Pos.X, dz = q.Z - p.Pos.Z;
                    if (grounded && dx * dx + dz * dz <= p.Radius * p.Radius && Math.Abs(q.Y - p.Pos.Y) <= rules.PlateReach) velY = (float)Math.Sqrt(2f * gravity * p.Power) - 0.5f * gravity * dt;   // 与起跳同一种算法：这一步先走了半步的重力
                }
                else if (p.Kind == MechKind.Gravity)
                {
                    // 低重力的范围（ARC-R90 的第一种）：里面的重力是平时的 Power 倍（小于 1：跳得高、落得慢）。移动规则已经按平时的重力算过这一步，这里把多扣的补回来
                    if (Math.Abs(q.X - p.Pos.X) > p.Half.X || Math.Abs(q.Z - p.Pos.Z) > p.Half.Z || q.Y + height < p.Pos.Y - p.Half.Y || q.Y > p.Pos.Y + p.Half.Y) continue;
                    // 颠倒重力（ARC-R90 的第二种，Power 小于 0）：里面的重力朝上，是平时的 -Power 倍。站在地上的人也被托起来（移动规则对站着的人没有算重力，这里直接加上朝上的那一份）
                    if (p.Power < 0f) velY += gravity * (grounded ? -p.Power : 1f - p.Power) * dt;
                    else if (!grounded) velY += gravity * (1f - p.Power) * dt;
                }
                else if (p.Kind == MechKind.Wind)
                {
                    if (Math.Abs(q.X - p.Pos.X) > p.Half.X || Math.Abs(q.Z - p.Pos.Z) > p.Half.Z || q.Y + height < p.Pos.Y - p.Half.Y || q.Y > p.Pos.Y + p.Half.Y) continue;
                    Vec3 dir = global::StarStaker.Sim.Solid.Turned(p.Pos, new Vec3(0.3f, 0.3f, 0.3f), p.Turn.X, p.Turn.Y, p.Turn.Z).AxisX;
                    float want = dir.Y * p.Power;
                    if (dir.Y > 0.01f && velY < want) velY = Math.Min(want, velY + (rules.WindAccel + gravity) * dt);        // 往上吹：托起来，最快到气流的速度
                    else if (dir.Y < -0.01f && velY > want) velY = Math.Max(want, velY - rules.WindAccel * dt);            // 往下吹：压下去
                    push = push + StepFromView(k, pos, y, new Vec2(dir.X, dir.Z) * (p.Power * dt));   // 横着吹的那一份换成人脚下的方向
                }
            }
            return push;
        }

        public void SetDoorsOpen(int mask)
        {
            if (mask == DoorsOpen) return;
            DoorsOpen = mask;
            if (levelCurvedDoors) LoadCurvedLevel();   // 星球、壳房间里的门：开着的那块弯方块拿掉（ARC-R167）
            var open = new bool[levelStatics.Length];
            for (int k = 0; k < Mech.Length; k++) if (Mech[k].Kind == MechKind.Door && Mech[k].Curved < 0 && (mask & (1 << k)) != 0) open[Mech[k].Solid] = true;
            var shut = new System.Collections.Generic.List<Solid>();
            for (int i = 0; i < levelStatics.Length; i++) if (!open[i]) shut.Add(levelStatics[i]);
            Solids = new SolidSet(shut.ToArray());
            Version++;
        }

        /// <summary>第 k 件机关（一扇门）的方块体：不管它此刻开着还是关着。星球、壳房间里的门见 DoorCurved。</summary>
        public Solid DoorSolid(int k) { return levelStatics[Mech[k].Solid]; }

        /// <summary>第 k 件机关（一扇门）是不是星球、壳房间里的门（它的方块体是一块弯方块）；是的话给出那块弯方块和它所在的房间（不管门此刻开着还是关着）。</summary>
        public bool DoorCurved(int k, out int room, out BoxObj box)
        {
            box = default(BoxObj); room = -1;
            if (Mech[k].Curved < 0) return false;
            box = levelCurved[Mech[k].Curved].Box; room = levelCurved[Mech[k].Curved].Room;
            return true;
        }

        CurvedPart[] levelCurved = new CurvedPart[0];   // 关卡里全部的弯方块（含关着的门）
        bool levelCurvedDoors;                           // 其中有没有门

        // ---- 星球、壳房间里的会动的方块体（ARC-R166）：和不动的弯方块放在同一份里（排在后面），每个 tick 改它们的位置 ----
        CurvedMover[] curvedMovers = new CurvedMover[0];
        int[] curvedOf = new int[0];          // 第 m 组会动的方块体是第几个球面上的（不是的为 -1）
        int[][] moverSlot = new int[0][];     // 每个球面上的会动的方块体，每块在它那个房间的方块里排第几
        float[] moverU = new float[0], moverUPrev = new float[0];   // 这一个 tick、上一个 tick 走到了几分之几
        int[] staticCount = new int[0];       // 每个房间的方块里前多少块是不动的（画面只重建这些）
        const int SweepSamples = 9;           // 分桶时沿轨迹取几处（两头算在内），桶盖住它走过的地方

        /// <summary>room 号房间的第 index 块方块是不是水（球面上会动的方块体里 Water 的那几组；画面用）。</summary>
        public bool IsWaterBox(int room, int index)
        {
            for (int c = 0; c < curvedMovers.Length; c++)
                if (curvedMovers[c].Room == room && Movers[curvedMovers[c].Mover].Water)
                    foreach (int slot in moverSlot[c]) if (slot == index) return true;
            return false;
        }

        /// <summary>有没有球面上的会动的方块体。</summary>
        public bool HasCurvedMovers { get { return curvedMovers.Length > 0; } }
        /// <summary>球面上的会动的方块体有几组（画面按组建网，没动的组不重建）。</summary>
        public int CurvedMoverCount { get { return curvedMovers.Length; } }
    }
}
