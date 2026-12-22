// 编辑器里给设施摆家具（ARC-R445、R446）：加一件、挪、转、拿掉。位置是那间屋自己的坐标，吸到格子上、夹在屋里。
// 拼装台上家具当一件完整的零件举起、转、放下（STN-R128）：手底下是哪间屋就放在哪间屋的地板上（HeldFurniture），家具之间不重叠；点画面选中一件（FurnitureRay）。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public sealed partial class VehicleEditor
    {
        /// <summary>第 part 块零件是不是一座能摆家具的设施（功能设施，指挥室除外：它屋里的东西是固定的、能用的）。</summary>
        public bool CanFurnish(int part)
        {
            return Fortress && (uint)part < (uint)Parts.Count && Parts[part].Class == PartClass.Facility && Parts[part].Kind != FacilityKind.Command;
        }

        /// <summary>第 part 座设施里摆着几件。</summary>
        public int FurnitureIn(int part) { int n = 0; foreach (var f in Furniture) if (f.Part == part) n++; return n; }

        /// <summary>把一件家具摆好：位置吸到格子上，整件夹在屋里的净空以内（wallThick 是墙厚、scale 是屋里的比例）。</summary>
        public Furnishing Fit(Furnishing f, float wallThick, float scale)
        {
            var p = Parts[f.Part];
            float hx, hz; Furnishings.Extent(f, scale, out hx, out hz);
            float maxX = Math.Max(0f, p.Half.X - wallThick - hx), maxZ = Math.Max(0f, p.Half.Z - wallThick - hz);
            f.X = Math.Max(-maxX, Math.Min(maxX, (float)Math.Round(f.X / Furnishings.Snap) * Furnishings.Snap));
            f.Z = Math.Max(-maxZ, Math.Min(maxZ, (float)Math.Round(f.Z / Furnishings.Snap) * Furnishings.Snap));
            return f;
        }

        /// <summary>在第 part 座设施屋里的 (x, z) 摆一件第 kind 种家具。返回它在 Furniture 里的位置；这座设施摆不了、或者已经摆满返回 -1。</summary>
        public int AddFurniture(int part, int kind, float x, float z, int turns, float wallThick, float scale)
        {
            if (!CanFurnish(part) || (uint)kind >= (uint)Furnishings.All.Length || FurnitureIn(part) >= Furnishings.MaxPerFacility) return -1;
            Furniture.Add(Fit(new Furnishing { Part = part, Kind = kind, X = x, Z = z, Turns = turns & 3 }, wallThick, scale));
            return Furniture.Count - 1;
        }

        /// <summary>把第 k 件挪到 (x, z)、转 turns 个 90 度（转了以后重新夹进屋里）。</summary>
        public void MoveFurniture(int k, float x, float z, int turns, float wallThick, float scale)
        {
            var f = Furniture[k]; f.X = x; f.Z = z; f.Turns = turns & 3;
            Furniture[k] = Fit(f, wallThick, scale);
        }

        public void RemoveFurniture(int k) { Furniture.RemoveAt(k); }

        /// <summary>手离一间屋的墙外面多远还算在这间屋里（米，占位）。</summary>
        public const float RoomReach = 1f;

        /// <summary>
        /// 手上拿着第 kind 种家具、绑着 look（没绑是 null）、转了 turns 个 90 度、手在 hand（编辑器坐标）：放下去是 f 这个样子，放不放得下。
        /// 手底下（楼上楼下取高度最近的）那间能摆家具的屋；吸到格子上、整件夹在屋里；堵着大门里侧、和已有的家具叠着就放不下（垫子除外），这时 f 还是会叠上去的样子。
        /// </summary>
        public FurnitureFit HeldFurniture(int kind, string look, Vec3 hand, int turns, CommandRoomRules c, out Furnishing f)
        {
            float wallThick = c.WallThick, scale = c.Scale;
            f = new Furnishing { Part = -1, Kind = kind, Turns = turns & 3, Look = look }; float best = float.MaxValue;
            for (int i = 0; i < Parts.Count; i++)
            {
                if (!CanFurnish(i)) continue;
                var p = Parts[i]; var s = Solid.Of(p); Vec3 rel = hand - p.Pos;
                float x = Dot(rel, s.AxisX), y = Dot(rel, s.AxisY), z = Dot(rel, s.AxisZ);
                float ox = Math.Max(0f, Math.Abs(x) - p.Half.X), oz = Math.Max(0f, Math.Abs(z) - p.Half.Z);
                if (ox > RoomReach || oz > RoomReach) continue;
                float far = Math.Max(0f, Math.Abs(y) - p.Half.Y) + ox + oz;
                if (far >= best) continue;
                best = far; f.Part = i; f.X = x; f.Z = z;
            }
            if (f.Part < 0) return FurnitureFit.NoRoom;
            f = Fit(f, wallThick, scale);
            if (FurnitureIn(f.Part) >= Furnishings.MaxPerFacility) return FurnitureFit.Full;
            if (Furnishings.BlocksDoorway(f, Parts[f.Part], c)) return FurnitureFit.Doorway;
            return FurnitureOverlaps(f, scale) ? FurnitureFit.Overlaps : FurnitureFit.Ok;
        }

        /// <summary>f 和同一间屋里已有的一件叠在一起（贴着不算；垫子不算，Furnishings.Flat）。只拦手上拿着的：以前存的蓝图里叠着的照样收。</summary>
        public bool FurnitureOverlaps(Furnishing f, float scale)
        {
            if (Furnishings.Flat(f.Kind)) return false;
            float hx, hz, gx, gz; Furnishings.Extent(f, scale, out hx, out hz);
            foreach (var g in Furniture)
            {
                if (g.Part != f.Part || Furnishings.Flat(g.Kind)) continue;
                Furnishings.Extent(g, scale, out gx, out gz);
                if (Math.Abs(g.X - f.X) < hx + gx - 1e-3f && Math.Abs(g.Z - f.Z) < hz + gz - 1e-3f) return true;
            }
            return false;
        }

        /// <summary>第 part 座设施的地板（薄薄一块）：摆家具时设施画成它，屋里看得见；点画面时手落在它上面。</summary>
        public BlueprintPart Floor(int part)
        {
            var p = Parts[part]; var s = Solid.Of(p);
            p.Pos = p.Pos - s.AxisY * (p.Half.Y - FloorHalf); p.Half = new Vec3(p.Half.X, FloorHalf, p.Half.Z);
            return p;
        }
        const float FloorHalf = 0.03f;

        /// <summary>一件家具在编辑器坐标里的方块：立在它那间屋的地板上。look 是它绑着的物体（画的人拿到了才给；null 是占位的样子）。</summary>
        public BlueprintPart FurnitureBox(Furnishing f, float scale, FurnitureLook look)
        {
            var p = Parts[f.Part];
            p.Pos = Furnishings.Stand(Solid.Of(p), Furnishings.Dressed(Furnishings.Prop(f), look), scale, FloorHalf * 2f, out p.Half);
            return p;
        }

        /// <summary>一条射线最先碰到哪一件家具（没有返回 -1），hit 是碰到的那一点。没碰到家具、碰到一间能摆家具的屋的地板：part 是那座设施，hit 在地板上；都没有 part 是 -1。</summary>
        public int FurnitureRay(Vec3 origin, Vec3 dir, float scale, out int part, out Vec3 hit)
        {
            int best = -1; float bestT = float.MaxValue, t; Vec3 n; part = -1;
            for (int k = 0; k < Furniture.Count; k++)
                if (RayBox(origin, dir, FurnitureBox(Furniture[k], scale, null), out t, out n) && t < bestT) { bestT = t; best = k; part = Furniture[k].Part; }
            for (int i = 0; i < Parts.Count; i++)
                if (CanFurnish(i) && RayBox(origin, dir, Floor(i), out t, out n) && t < bestT) { bestT = t; best = -1; part = i; }
            hit = part >= 0 ? origin + dir * bestT : new Vec3(0f, 0f, 0f);
            return best;
        }

        /// <summary>第 part 座设施屋里的 (x, z) 这一点上是哪一件家具（后摆的在上面）；没有返回 -1。</summary>
        public int FurnitureAt(int part, float x, float z, float scale)
        {
            for (int k = Furniture.Count - 1; k >= 0; k--)
            {
                var f = Furniture[k];
                if (f.Part != part) continue;
                float hx, hz; Furnishings.Extent(f, scale, out hx, out hz);
                if (Math.Abs(x - f.X) <= hx && Math.Abs(z - f.Z) <= hz) return k;
            }
            return -1;
        }
    }
}
