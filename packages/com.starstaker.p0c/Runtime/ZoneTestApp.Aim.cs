// 产区单机原型：镜头与瞄准（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：PlaceCamera、UpdateAim、Placement、PlaceAt、RemoveAt、FillCity
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Landform = StarStaker.Sim.Landform; // 地貌的种类定义在模拟核心里
using UnityEngine.Rendering;

namespace StarStaker.P0c
{
    public sealed partial class ZoneTestApp
    {
        // ------------------------------------------------------------------ 镜头与瞄准
        void PlaceCamera()
        {
            if (overview)
            {
                cam.transform.position = new Vector3(0f, Size * 1.2f, 0f);
                cam.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
                return;
            }
            var rot = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 head = pos + new Vector3(0f, 1.6f, 0f);
            Vector3 want = head - rot * Vector3.forward * 7f + new Vector3(0f, 1.2f, 0f);
            float camFloor = Surface(want.x, want.z) + 0.4f;
            if (want.y < camFloor) want.y = camFloor;
            cam.transform.position = want;
            cam.transform.rotation = rot;
        }

        void UpdateAim(Mouse mouse)
        {
            aimValid = false;
            Ray ray;
            if (overview)
            {
                if (mouse == null) return;
                Vector2 mp = mouse.position.ReadValue();
                ray = cam.ScreenPointToRay(new Vector3(mp.x, mp.y, 0f));
            }
            else ray = new Ray(cam.transform.position, cam.transform.forward);
            if (ray.direction.y >= -1e-3f) return;
            // 沿视线一步步找到地面（或水面）
            float t = 0f, stepLen = overview ? 4f : 1f, maxT = overview ? Size * 3f : 140f;
            Vector3 p = ray.origin;
            bool hit = false;
            for (; t < maxT; t += stepLen)
            {
                p = ray.origin + ray.direction * t;
                if (p.y <= Surface(p.x, p.z)) { hit = true; break; }
            }
            if (!hit) return;
            if (!overview)
            {
                // 只能在身边摆放：超出 80 米就不算
                Vector3 d = p - pos; d.y = 0f;
                if (d.magnitude > 80f) return;
            }
            float half = Size * 0.5f;
            if (Mathf.Abs(p.x) > half || Mathf.Abs(p.z) > half) return;
            aimPoint = new Vector3(Mathf.Round(p.x / Grid) * Grid, 0f, Mathf.Round(p.z / Grid) * Grid);
            aimValid = true;
        }

        /// <summary>算出一个方块摆在这里的位置；不能摆时返回原因。</summary>
        bool Placement(Vector3 centre, int preset, out Block blk, out string why)
        {
            var ps = Presets[preset];
            blk = new Block { Col = ps.Col };
            why = null;
            float half = Size * 0.5f;
            Vector3 min = new Vector3(centre.x - ps.Size.x * 0.5f, 0f, centre.z - ps.Size.z * 0.5f);
            Vector3 max = new Vector3(centre.x + ps.Size.x * 0.5f, 0f, centre.z + ps.Size.z * 0.5f);
            if (min.x < -half || min.z < -half || max.x > half || max.z > half) { why = "outside the zone"; return false; }
            // 占地范围内取五个点：地面最高处、最深的水、有没有流沙
            float ground = -1000f, low = 1000f; bool quick = false;
            for (int i = 0; i < 5; i++)
            {
                float sx = i == 0 ? centre.x : (i == 1 || i == 2 ? min.x : max.x), sz = i == 0 ? centre.z : (i == 1 || i == 3 ? min.z : max.z);
                float h = land.HeightAt(sx, sz);
                if (h > ground) ground = h;
                if (h < low) low = h;
                if (land.QuickAt(sx, sz)) quick = true;
            }
            if (quick) { why = "cannot build inside quicksand (only along its edge)"; return false; } // WLD-84
            // 下面已有方块就叠上去
            int under = -1; float top = -1000f;
            for (int i = 0; i < blocks.Count; i++)
            {
                var o = blocks[i];
                if (o.Max.x <= min.x || o.Min.x >= max.x || o.Max.z <= min.z || o.Min.z >= max.z) continue;
                if (o.Max.y > top) { top = o.Max.y; under = i; }
            }
            bool overWater = land.Water - low > ZoneLandform.ShallowDepth;
            float baseY;
            if (under >= 0 && top > ground)
            {
                baseY = top;
                var o = blocks[under];
                if (o.Float) { blk.Float = true; blk.SupX = o.SupX; blk.SupZ = o.SupZ; blk.Rel = o.Rel + (o.Max.y - o.Min.y); }
            }
            else if (preset == PontoonPreset)
            {
                if (!overWater) { why = "pontoons go on water"; return false; }
                blk.Float = true; blk.SupX = centre.x; blk.SupZ = centre.z; blk.Rel = -0.5f;
                baseY = Mathf.Max(land.Water, land.HeightAt(centre.x, centre.z) + 0.5f) - 0.5f;
            }
            else
            {
                if (overWater) { why = "water here: lay a pontoon or a bridge first"; return false; } // WLD-90
                baseY = ground;
            }
            min.y = baseY; max.y = baseY + ps.Size.y;
            blk.Min = min; blk.Max = max;
            return true;
        }

        void PlaceAt(Vector3 centre, int preset)
        {
            Block blk; string why;
            if (!Placement(centre, preset, out blk, out why)) { Say(why); return; }
            blocks.Add(blk);
            staticDirty = true;
        }

        void RemoveAt(Vector3 p)
        {
            int best = -1; float bestTop = -1000f; bool natural = false;
            for (int i = 0; i < blocks.Count; i++)
            {
                var b = blocks[i];
                if (p.x < b.Min.x || p.x > b.Max.x || p.z < b.Min.z || p.z > b.Max.z) continue;
                if (b.Max.y > bestTop) { bestTop = b.Max.y; best = i; natural = b.Natural; }
            }
            if (best < 0) return;
            if (natural) { Say("natural obstacles cannot be removed"); return; } // WLD-88
            blocks.RemoveAt(best); staticDirty = true;
        }

        /// <summary>一键铺满：48 米街区加 12 米街道，外圈一圈墙。只是为了看“建满”是什么观感，不是布局规则。</summary>
        void FillCity()
        {
            blocks.RemoveAll(blk => !blk.Natural);
            quietPlace = true; // 铺不下的地方（水、流沙）直接跳过，不逐条提示
            var r = new System.Random(777 + sizeIdx);
            float half = Size * 0.5f;
            const float cell = 48f, street = 12f, pitchLen = cell + street, inset = 16f;
            int n = Mathf.FloorToInt((Size - inset * 2f + street) / pitchLen);
            float start = -(n * pitchLen - street) * 0.5f;
            for (int ix = 0; ix < n; ix++)
                for (int iz = 0; iz < n; iz++)
                {
                    float x0 = start + ix * pitchLen, z0 = start + iz * pitchLen;
                    int kind = r.Next(4);
                    if (kind == 0)
                    {
                        // 一栋大型设施加四座塔
                        PlaceAt(new Vector3(x0 + 24f, 0f, z0 + 24f), 3);
                        PlaceAt(new Vector3(x0 + 4f, 0f, z0 + 4f), 4);
                        PlaceAt(new Vector3(x0 + 44f, 0f, z0 + 44f), 4);
                    }
                    else if (kind == 1)
                    {
                        // 四栋中型设施
                        for (int a = 0; a < 2; a++)
                            for (int b = 0; b < 2; b++)
                                PlaceAt(new Vector3(x0 + 12f + a * 24f, 0f, z0 + 12f + b * 24f), 2);
                    }
                    else if (kind == 2)
                    {
                        // 一片小型设施
                        for (int a = 0; a < 4; a++)
                            for (int b = 0; b < 4; b++)
                                if (r.Next(4) != 0) PlaceAt(new Vector3(x0 + 4f + a * 12f, 0f, z0 + 4f + b * 12f), 1);
                    }
                    // kind == 3：留空（广场、庭院）
                }
            // 外圈墙：两格高
            float w = half - 6f;
            for (float t = -w; t <= w + 0.01f; t += Grid)
                for (int layer = 0; layer < 2; layer++)
                {
                    PlaceAt(new Vector3(t, 0f, -w), 0); PlaceAt(new Vector3(t, 0f, w), 0);
                    if (t > -w + 0.01f && t < w - 0.01f) { PlaceAt(new Vector3(-w, 0f, t), 0); PlaceAt(new Vector3(w, 0f, t), 0); }
                }
            quietPlace = false;
            staticDirty = true;
        }
    }
}
