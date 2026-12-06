// P0a 测试地图生成：一座堡垒＋七个不同形状的建筑群，全部由标准碰撞体形状的组件拼成。
// 对应 P0a-CLIENT-STRESS.md §1.1。组件总数严格等于配置值；同一种子结果一致。
using System;
using System.Collections.Generic;

namespace StarStaker.P0a.Core
{
    public enum PieceShape : byte { Box = 0, Cylinder = 1, Sphere = 2, Hull = 3 }
    public enum GroupKind : byte { Fortress = 0, Regular = 1, Long = 2, LShape = 3, UShape = 4, Ring = 5, MultiFloor = 6, Floating = 7 }

    public struct Piece
    {
        public V3 Pos;          // 中心
        public V3 Scale;
        public float RotY;      // 度
        public PieceShape Shape;
        public byte Group;      // 0=堡垒，1..7=建筑群
        public byte Octant;     // 三维八象限 0..7（仅作分组标记，roadmap GDD-07）
    }

    public sealed class World
    {
        public const float Cell = 2f;       // 组件边长（米）
        public const int GroupCount = 8;

        public Piece[] Pieces;
        public bool[] Alive;
        public V3[] GroupCenter = new V3[GroupCount];
        public int[] TurretPiece;           // 每个炮塔附着的堡垒组件下标（-1=无）
        public int AliveCount;
        public int DestructionEvents;       // 已发生的分区移除次数
        public int Regenerations;           // 全部拆完后整体重建的次数（长时间测试用）

        readonly List<int> sectionOrder = new List<int>();   // group*8+octant
        int sectionCursor;

        public static World Generate(StressConfig cfg)
        {
            var w = new World();
            int n = Math.Max(0, cfg.BuildingPieces);
            w.Pieces = new Piece[n];
            w.Alive = new bool[n];
            var rng = new Rng(cfg.Seed);

            // 各组配额：堡垒 40%，其余七组均分，余数给堡垒。
            int[] quota = new int[GroupCount];
            int others = (int)(n * 0.6f) / 7;
            for (int g = 1; g < GroupCount; g++) quota[g] = others;
            quota[0] = n - others * 7;

            float ringR = cfg.MapSize * 0.3f;
            w.GroupCenter[0] = new V3(0, 0, 0);
            for (int g = 1; g < GroupCount; g++)
            {
                double a = (g - 1) * (2 * Math.PI / 7) + 0.4;
                w.GroupCenter[g] = new V3((float)Math.Cos(a) * ringR, 0, (float)Math.Sin(a) * ringR);
            }

            int idx = 0;
            int[] fortressTop = null;
            for (int g = 0; g < GroupCount; g++)
            {
                int start = idx;
                var kind = (GroupKind)g;
                int layer = 0;
                int[] top = g == 0 ? NewFilled(FootprintCount(kind, 0), -1) : null;
                var cells = new List<V3>();
                while (idx - start < quota[g])
                {
                    cells.Clear();
                    Footprint(kind, layer, cells);
                    for (int c = 0; c < cells.Count && idx - start < quota[g]; c++)
                    {
                        var p = new Piece();
                        float baseY = kind == GroupKind.Floating ? 14f : 0f;
                        p.Pos = new V3(
                            w.GroupCenter[g].x + cells[c].x * Cell,
                            baseY + Cell * 0.5f + layer * Cell,
                            w.GroupCenter[g].z + cells[c].z * Cell);
                        int local = idx - start;
                        p.Shape = local % 13 == 12 ? PieceShape.Sphere
                                : local % 11 == 10 ? PieceShape.Hull
                                : local % 7 == 6 ? PieceShape.Cylinder : PieceShape.Box;
                        p.Scale = new V3(Cell, Cell, Cell);
                        p.RotY = p.Shape == PieceShape.Hull ? rng.Range(0f, 360f) : 0f;
                        p.Group = (byte)g;
                        w.Pieces[idx] = p;
                        w.Alive[idx] = true;
                        if (top != null && c < top.Length) top[c] = idx;
                        idx++;
                    }
                    layer++;
                }
                if (g == 0) fortressTop = top;
                AssignOctants(w.Pieces, start, idx);
            }
            w.AliveCount = n;

            // 炮塔：沿堡垒外圈均匀取列，放在该列最高的组件上。
            w.TurretPiece = new int[Math.Max(0, cfg.Turrets)];
            for (int t = 0; t < w.TurretPiece.Length; t++)
            {
                w.TurretPiece[t] = -1;
                if (fortressTop == null || fortressTop.Length == 0) continue;
                int outer = Math.Min(fortressTop.Length, OuterRingCells);
                int cell = (int)((long)t * outer / w.TurretPiece.Length);
                w.TurretPiece[t] = fortressTop[cell];
            }

            // 分区移除顺序：确定性洗牌。
            for (int s = 0; s < GroupCount * 8; s++) w.sectionOrder.Add(s);
            for (int i = w.sectionOrder.Count - 1; i > 0; i--)
            {
                int j = rng.Range(0, i + 1);
                int tmp = w.sectionOrder[i]; w.sectionOrder[i] = w.sectionOrder[j]; w.sectionOrder[j] = tmp;
            }
            return w;
        }

        /// <summary>
        /// 批量移除下一个仍有组件的分区（V0.23.8 §V0.23.3“分区归零批量移除”）。
        /// 返回被移除的组件数。全部拆完后整体重建并返回负数（绝对值为重建数量）。
        /// </summary>
        public int DestroyNextSection()
        {
            for (int tries = 0; tries < sectionOrder.Count; tries++)
            {
                int s = sectionOrder[sectionCursor];
                sectionCursor = (sectionCursor + 1) % sectionOrder.Count;
                int g = s / 8, o = s % 8, removed = 0;
                for (int i = 0; i < Pieces.Length; i++)
                {
                    if (Alive[i] && Pieces[i].Group == g && Pieces[i].Octant == o) { Alive[i] = false; removed++; }
                }
                if (removed > 0) { AliveCount -= removed; DestructionEvents++; return removed; }
            }
            for (int i = 0; i < Alive.Length; i++) Alive[i] = true;
            AliveCount = Alive.Length;
            Regenerations++;
            return -Alive.Length;
        }

        public bool TurretAlive(int t)
        {
            int p = TurretPiece[t];
            return p >= 0 && Alive[p];
        }

        // ---------- 形状 ----------
        const int OuterRingCells = 116;   // 30×30 外圈周长格数

        static int[] NewFilled(int n, int v) { var a = new int[n]; for (int i = 0; i < n; i++) a[i] = v; return a; }

        static int FootprintCount(GroupKind k, int layer) { var l = new List<V3>(); Footprint(k, layer, l); return l.Count; }

        static void RingRect(List<V3> o, int w, int d)
        {
            float ox = -(w - 1) * 0.5f, oz = -(d - 1) * 0.5f;
            for (int x = 0; x < w; x++) o.Add(new V3(ox + x, 0, oz));
            for (int z = 1; z < d; z++) o.Add(new V3(ox + w - 1, 0, oz + z));
            for (int x = w - 2; x >= 0; x--) o.Add(new V3(ox + x, 0, oz + d - 1));
            for (int z = d - 2; z >= 1; z--) o.Add(new V3(ox, 0, oz + z));
        }

        static void FillRect(List<V3> o, int w, int d, float offX, float offZ)
        {
            float ox = -(w - 1) * 0.5f + offX, oz = -(d - 1) * 0.5f + offZ;
            for (int x = 0; x < w; x++) for (int z = 0; z < d; z++) o.Add(new V3(ox + x, 0, oz + z));
        }

        /// <summary>某一层的占位格（单位：格）。外圈必须排在最前，炮塔按前 OuterRingCells 个取位。</summary>
        static void Footprint(GroupKind k, int layer, List<V3> o)
        {
            switch (k)
            {
                case GroupKind.Fortress: RingRect(o, 30, 30); RingRect(o, 14, 14); break;
                case GroupKind.Regular: FillRect(o, 6, 6, 0, 0); break;
                case GroupKind.Long: FillRect(o, 20, 2, 0, 0); break;
                case GroupKind.LShape: FillRect(o, 10, 2, 0, 0); FillRect(o, 2, 8, -4, 5); break;
                case GroupKind.UShape:
                    FillRect(o, 8, 1, 0, -3.5f); FillRect(o, 1, 6, -3.5f, 0.5f); FillRect(o, 1, 6, 3.5f, 0.5f); break;
                case GroupKind.Ring:
                    for (int i = 0; i < 38; i++)
                    {
                        double a = i * 2 * Math.PI / 38;
                        o.Add(new V3((float)Math.Cos(a) * 6f, 0, (float)Math.Sin(a) * 6f));
                    }
                    break;
                case GroupKind.MultiFloor:
                    if (layer % 3 == 0) FillRect(o, 6, 6, 0, 0); else RingRect(o, 6, 6);
                    break;
                case GroupKind.Floating: FillRect(o, 5, 5, 0, 0); break;
            }
        }

        static void AssignOctants(Piece[] p, int start, int end)
        {
            if (end <= start) return;
            float minX = float.MaxValue, minY = float.MaxValue, minZ = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue, maxZ = float.MinValue;
            for (int i = start; i < end; i++)
            {
                minX = Math.Min(minX, p[i].Pos.x); maxX = Math.Max(maxX, p[i].Pos.x);
                minY = Math.Min(minY, p[i].Pos.y); maxY = Math.Max(maxY, p[i].Pos.y);
                minZ = Math.Min(minZ, p[i].Pos.z); maxZ = Math.Max(maxZ, p[i].Pos.z);
            }
            float cx = (minX + maxX) * 0.5f, cy = (minY + maxY) * 0.5f, cz = (minZ + maxZ) * 0.5f;
            for (int i = start; i < end; i++)
            {
                int o = (p[i].Pos.x > cx ? 1 : 0) | (p[i].Pos.y > cy ? 2 : 0) | (p[i].Pos.z > cz ? 4 : 0);
                p[i].Octant = (byte)o;
            }
        }
    }
}
