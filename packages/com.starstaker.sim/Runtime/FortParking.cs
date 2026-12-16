// 设施门口自带的一块地（TPL-R43 至 R50）：载具车间大门外一个车位（停车场，TPL-R44、R45），机器人车间大门外一个展示位（站一台模特，TPL-R49、R50）。
// 都不用在蓝图里摆，别的零件不能压它们（TPL-R44“摆车间时这块地别的建筑不能压”、TPL-R50“照停车场”）。
// 贴着大门那一面（设施自己的 +x，和屋子的大门同一面，CommandRoom.cs）、正对着门，边长 Pve.Fort.ParkingSize、ShowcaseSize（车、机器人比它大也照停，TPL-R45）。
// 蓝图编辑器、存蓝图、局外摆进产区、对局里当场建造都查 FortSpec，所以都在这一处拦。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public static class FortParking
    {
        /// <summary>门口的一块：地面上的中心、朝外的方向（设施的 +x，水平、单位长）、横着的方向，和半边长。</summary>
        public struct Spot { public Vec2 Centre, Out, Side; public float Half; public int Solid; }

        /// <summary>哪种设施门口有一块、多大：载具车间的车位、机器人车间的展示位。</summary>
        public static float SizeOf(FacilityKind kind, FortRules f) { return kind == FacilityKind.VehicleWorkshop ? f.ParkingSize : kind == FacilityKind.Workshop ? f.ShowcaseSize : 0f; }

        /// <summary>这一份定型结果里每座 kind 设施门口的那一块（按零件先后）。</summary>
        public static List<Spot> Of(Baked baked, FacilityKind kind, float size)
        {
            var spots = new List<Spot>();
            for (int i = 0; i < baked.Parts.Length; i++)
            {
                var p = baked.Parts[i];
                Spot s;
                if (p.Class == PartClass.Facility && p.Kind == kind && SpotOf(baked.Solids.Items[i], i, size, out s)) spots.Add(s);
            }
            return spots;
        }

        /// <summary>一座设施（它的方块体 b，第 solid 块）门口那一块：贴着它 +x 那一面、正对着门。竖起来的设施（大门朝天）没有门口，返回 false。编辑器画出来也用这一段。</summary>
        public static bool SpotOf(Solid b, int solid, float size, out Spot spot)
        {
            spot = default(Spot);
            var ax = new Vec2(b.AxisX.X, b.AxisX.Z); float len = ax.Len;
            if (len < 1e-4f) return false;
            ax = new Vec2(ax.X / len, ax.Z / len);
            float half = size * 0.5f, reach = Math.Abs(b.Half.X * len) + half;
            spot = new Spot { Centre = new Vec2(b.Centre.X + ax.X * reach, b.Centre.Z + ax.Z * reach), Out = ax, Side = new Vec2(-ax.Z, ax.X), Half = half, Solid = solid };
            return true;
        }

        /// <summary>
        /// 这块场地此刻能用的那一块：第一座还立着的 kind 设施门口的（没电、被渗透的也算立着）；没有返回 false。
        /// 服务器的模拟（停车）和客户端（走到车位旁开菜单、画展示位上的模特）用的是这同一段。
        /// </summary>
        public static bool Find(Terrain t, FacilityKind kind, FortRules f, out Spot spot)
        {
            spot = default(Spot);
            if (!t.HasFort) return false;
            int shop = -1;
            for (int b = 0; b < t.Fort.Units.Length && shop < 0; b++) if (t.Fort.Units[b].Kind == kind && t.FortBuildingAlive(b)) shop = b;
            if (shop < 0) return false;
            foreach (var s in Of(t.Fort, kind, SizeOf(kind, f))) if (t.Fort.UnitOfSolid[s.Solid] == shop) { spot = s; return true; }
            return false;
        }

        /// <summary>有零件压着哪一块（车位、展示位），写进 problems（设施自己不算；那一块和零件的外包范围按水平面上的分离轴比）。</summary>
        public static void Check(Baked baked, FortRules f, List<string> problems)
        {
            foreach (var kind in new[] { FacilityKind.VehicleWorkshop, FacilityKind.Workshop })
            {
                float size = SizeOf(kind, f);
                string what = kind == FacilityKind.VehicleWorkshop ? "parking space in front of the vehicle workshop" : "showcase in front of the robot workshop";
                foreach (var spot in Of(baked, kind, size))
                    for (int i = 0; i < baked.Solids.Items.Length; i++)
                    {
                        if (i == spot.Solid) continue;
                        var b = baked.Solids.Items[i];
                        if (!Overlaps(spot, b.Min.X, b.Min.Z, b.Max.X, b.Max.Z)) continue;
                        problems.Add("part " + i + " stands on the " + what + " (part " + spot.Solid + "); keep a " + size.ToString("0") + " m square in front of its door clear");
                        break;
                    }
            }
        }

        /// <summary>车位（转了向的正方形）和一块与坐标轴对齐的长方形（x0..x1、z0..z1）有没有重叠：四条分离轴都分不开才算重叠，只碰到边不算。</summary>
        public static bool Overlaps(Spot s, float x0, float z0, float x1, float z1)
        {
            const float Touch = 1e-3f;
            // 车位四个角
            Vec2 c = s.Centre, a = new Vec2(s.Out.X * s.Half, s.Out.Z * s.Half), b = new Vec2(s.Side.X * s.Half, s.Side.Z * s.Half);
            float sx0 = c.X - Math.Abs(a.X) - Math.Abs(b.X), sx1 = c.X + Math.Abs(a.X) + Math.Abs(b.X);
            float sz0 = c.Z - Math.Abs(a.Z) - Math.Abs(b.Z), sz1 = c.Z + Math.Abs(a.Z) + Math.Abs(b.Z);
            if (sx1 <= x0 + Touch || sx0 >= x1 - Touch || sz1 <= z0 + Touch || sz0 >= z1 - Touch) return false;   // 世界的 x、z 两条轴
            foreach (var axis in new[] { s.Out, s.Side })
            {
                float centre = c.X * axis.X + c.Z * axis.Z, lo = float.MaxValue, hi = float.MinValue;
                foreach (var corner in new[] { new Vec2(x0, z0), new Vec2(x1, z0), new Vec2(x0, z1), new Vec2(x1, z1) })
                {
                    float d = corner.X * axis.X + corner.Z * axis.Z;
                    lo = Math.Min(lo, d); hi = Math.Max(hi, d);
                }
                if (hi <= centre - s.Half + Touch || lo >= centre + s.Half - Touch) return false;
            }
            return true;
        }
    }
}
