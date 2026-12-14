// 编辑器里给设施摆家具（ARC-R445、R446）：加一件、挪、转、拿掉。位置是那间屋自己的坐标，吸到格子上、夹在屋里。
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
