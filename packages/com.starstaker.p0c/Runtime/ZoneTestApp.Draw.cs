// 产区单机原型：绘制、界面（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：BoxM、RebuildStatic、Draw、DrawEvents、DrawBatch、OnGUI、EventLine、Line
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Landform = StarStaker.Sim.Landform; // 地貌的种类定义在模拟核心里
using UnityEngine.Rendering;

namespace StarStaker.P0c
{
    public sealed partial class ZoneTestApp
    {
        // ------------------------------------------------------------------ 绘制
        static Matrix4x4 BoxM(Vector3 min, Vector3 max)
        {
            return Matrix4x4.TRS((min + max) * 0.5f, Quaternion.identity, max - min);
        }

        void RebuildStatic()
        {
            for (int i = 0; i < staticBatches.Length; i++) staticBatches[i].Clear();
            float s = Size, half = s * 0.5f;
            bool flat = land.Kind == Landform.Flat;
            // 32 米一条网格线（只在平地测试场上画）
            for (float t = -half; flat && t <= half + 0.01f; t += 32f)
            {
                staticBatches[ColLine].Add(BoxM(new Vector3(t - 0.15f, 0f, -half), new Vector3(t + 0.15f, 0.03f, half)));
                staticBatches[ColLine].Add(BoxM(new Vector3(-half, 0f, t - 0.15f), new Vector3(half, 0.03f, t + 0.15f)));
            }
            // 荒野边界：一圈 12 米高、40 米厚的深色带
            const float wh = 12f, wt = 40f;
            float wb = -8f, wtop = (land.Kind == Landform.Canyon ? ZoneLandform.PlateauH : 0f) + wh;
            staticBatches[ColWild].Add(BoxM(new Vector3(-half - wt, wb, -half - wt), new Vector3(half + wt, wtop, -half)));
            staticBatches[ColWild].Add(BoxM(new Vector3(-half - wt, wb, half), new Vector3(half + wt, wtop, half + wt)));
            staticBatches[ColWild].Add(BoxM(new Vector3(-half - wt, wb, -half), new Vector3(-half, wtop, half)));
            staticBatches[ColWild].Add(BoxM(new Vector3(half, wb, -half), new Vector3(half + wt, wtop, half)));
            // 参照：中心 128 米见方的金色框 = 现有八角笼的模拟网格大小
            const float o = 64f;
            if (flat) {
            staticBatches[ColGold].Add(BoxM(new Vector3(-o, 0f, -o - 0.3f), new Vector3(o, 0.06f, -o + 0.3f)));
            staticBatches[ColGold].Add(BoxM(new Vector3(-o, 0f, o - 0.3f), new Vector3(o, 0.06f, o + 0.3f)));
            staticBatches[ColGold].Add(BoxM(new Vector3(-o - 0.3f, 0f, -o), new Vector3(-o + 0.3f, 0.06f, o)));
            staticBatches[ColGold].Add(BoxM(new Vector3(o - 0.3f, 0f, -o), new Vector3(o + 0.3f, 0.06f, o)));
            }
            if (roofBroken)
            {
                // 破顶的范围：地上一圈金色的框（俯视全图时也看得见）
                float hx = land.RoofHole.x, hz = land.RoofHole.y; const float hr = 48f;
                staticBatches[ColGold].Add(BoxM(new Vector3(hx - hr, 0.3f, hz - hr - 0.5f), new Vector3(hx + hr, 0.6f, hz - hr + 0.5f)));
                staticBatches[ColGold].Add(BoxM(new Vector3(hx - hr, 0.3f, hz + hr - 0.5f), new Vector3(hx + hr, 0.6f, hz + hr + 0.5f)));
                staticBatches[ColGold].Add(BoxM(new Vector3(hx - hr - 0.5f, 0.3f, hz - hr), new Vector3(hx - hr + 0.5f, 0.6f, hz + hr)));
                staticBatches[ColGold].Add(BoxM(new Vector3(hx + hr - 0.5f, 0.3f, hz - hr), new Vector3(hx + hr + 0.5f, 0.6f, hz + hr)));
            }
            // 遗迹的顶：用一格格的梁表示（实心的顶会挡住镜头）；破顶之后那一片没有梁
            if (land.Ceiling > 0f && !overview)
            {
                float cy = land.Ceiling;
                for (float bx = -half; bx < half - 0.01f; bx += 16f)
                    for (float bz = -half; bz < half - 0.01f; bz += 16f)
                    {
                        if (roofBroken && (new Vector2(bx + 8f, bz + 8f) - land.RoofHole).magnitude < 48f) continue;
                        staticBatches[ColBeam].Add(BoxM(new Vector3(bx, cy, bz - 0.2f), new Vector3(bx + 16f, cy + 0.3f, bz + 0.2f)));
                        staticBatches[ColBeam].Add(BoxM(new Vector3(bx - 0.2f, cy, bz), new Vector3(bx + 0.2f, cy + 0.3f, bz + 16f)));
                    }
            }
            for (int i = 0; i < blocks.Count; i++)
                staticBatches[blocks[i].Col].Add(BoxM(blocks[i].Min, blocks[i].Max));
            staticDirty = false;
        }

        void Draw()
        {
            if (cube == null || mats == null) return;
            if (staticDirty) RebuildStatic();
            for (int i = 0; i < dynBatches.Length; i++) dynBatches[i].Clear();
            if (terrainMesh != null && terrainMat != null) Graphics.DrawMesh(terrainMesh, Matrix4x4.identity, terrainMat, 0, null, 0, null, ShadowCastingMode.Off, false);
            DrawEvents();

            // 玩家：一个 1.8 米高的小人（俯视全图时放大成标记，否则看不见）
            float k = overview ? Size / 120f : 1f;
            dynBatches[ColPlayer].Add(Matrix4x4.TRS(pos + new Vector3(0f, 0.9f * k, 0f), Quaternion.Euler(0f, yaw, 0f), new Vector3(0.7f * k, 1.8f * k, 0.45f * k)));
            // 机器人占位
            float rk = overview ? Size / 250f : 1f;
            for (int i = 0; i < robots.Count; i++)
            {
                Vector3 rp = robots[i].Pos; rp.y = Surface(rp.x, rp.z);
                dynBatches[ColRobot].Add(Matrix4x4.TRS(rp + new Vector3(0f, 0.8f * rk, 0f), Quaternion.identity, new Vector3(1.2f * rk, 1.6f * rk, 1.2f * rk)));
            }
            // 摆放预览：地面一块薄板加四根角柱
            if (aimValid)
            {
                Block pb; string why;
                if (Placement(aimPoint, presetIdx, out pb, out why))
                {
                    Vector3 min = pb.Min, max = pb.Max;
                    float y0 = min.y, y1 = max.y;
                    dynBatches[ColGold].Add(BoxM(new Vector3(min.x, y0, min.z), new Vector3(max.x, y0 + 0.12f, max.z)));
                    const float p = 0.25f;
                    dynBatches[ColGold].Add(BoxM(new Vector3(min.x, y0, min.z), new Vector3(min.x + p, y1, min.z + p)));
                    dynBatches[ColGold].Add(BoxM(new Vector3(max.x - p, y0, min.z), new Vector3(max.x, y1, min.z + p)));
                    dynBatches[ColGold].Add(BoxM(new Vector3(min.x, y0, max.z - p), new Vector3(min.x + p, y1, max.z)));
                    dynBatches[ColGold].Add(BoxM(new Vector3(max.x - p, y0, max.z - p), new Vector3(max.x, y1, max.z)));
                }
            }
            PveDraw();
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                DrawBatch(staticBatches[i], mats[i]);
                DrawBatch(dynBatches[i], mats[i]);
            }
        }

        void DrawEvents()
        {
            // 飓风：一根越往上越粗的柱子
            if (windOn)
            {
                float gy = Surface(windPos.x, windPos.y);
                for (int i = 0; i < 10; i++)
                {
                    float wdt = 6f + i * 3.5f;
                    dynBatches[ColWind].Add(Matrix4x4.TRS(new Vector3(windPos.x, gy + 3f + i * 6f, windPos.y), Quaternion.Euler(0f, Time.unscaledTime * 240f + i * 37f, 0f), new Vector3(wdt, 6f, wdt)));
                }
            }
            if (land.Kind == Landform.Desert && clockOn && wormCycleIdx >= 0)
            {
                float ph = clock - wormCycleIdx * WormCycle;
                if (ph < WormWarn)
                {
                    // 预兆：沙面隆起，越来越高
                    float grow = ph / WormWarn;
                    for (float x = wormX0 - WormStretch; x <= wormX0 + WormStretch; x += 12f)
                        dynBatches[ColSwell].Add(Matrix4x4.TRS(new Vector3(x, 0.3f + grow, land.Curve(0, x)), Quaternion.Euler(0f, 45f, 0f), new Vector3(9f, 0.6f + grow * 2.4f, 9f)));
                }
                else if (ph < WormWarn + WormPass)
                {
                    float hx = WormHeadX(ph);
                    for (int i = 0; i < 8; i++)
                    {
                        float x = hx - i * 6f;
                        dynBatches[ColWorm].Add(Matrix4x4.TRS(new Vector3(x, 2.2f + Mathf.Sin(x * 0.2f) * 1.2f, land.Curve(0, x)), Quaternion.identity, new Vector3(6.5f, i == 0 ? 7f : 5.5f, i == 0 ? 9f : 7f)));
                    }
                }
            }
        }

        void DrawBatch(List<Matrix4x4> list, Material mat)
        {
            for (int at = 0; at < list.Count; at += chunk.Length)
            {
                int n = Mathf.Min(chunk.Length, list.Count - at);
                list.CopyTo(at, chunk, 0, n);
                Graphics.DrawMeshInstanced(cube, 0, mat, chunk, n, null, ShadowCastingMode.Off, false);
            }
        }

        // ------------------------------------------------------------------ 界面
        void OnGUI()
        {
            float s = Mathf.Max(1f, Screen.height / 720f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            float w = Screen.width / s, h = Screen.height / s;
            if (label == null) label = new GUIStyle(GUI.skin.label) { fontSize = 14, richText = true };

            float size = Size;
            int cm = (int)(clock / 60f), cs = (int)(clock % 60f);
            string clockLine = "match clock (K): " + (clockOn ? "RUNNING" : "stopped") + "  " + cm.ToString("00") + ":" + cs.ToString("00") + "   speed (X): x" + clockMul + "   J: jump to next event";
            float y = 12f;
            if (overview)
            {
                // 俯视全图时只留三行，不挡地图
                GUI.Box(new Rect(8f, 8f, 470f, 68f), "");
                Line(ref y, "<b>" + size.ToString("0") + " m   landform (L): " + LandNames[landIdx] + "</b>   seed (R): " + seed + "   M: back");
                Line(ref y, clockLine);
                Line(ref y, EventLine());
            }
            else
            {
            GUI.Box(new Rect(8f, 8f, 470f, 316f), "");
            Line(ref y, "<b>ZONE SIZE TEST</b>   " + size.ToString("0") + " x " + size.ToString("0") + " m   (keys 1-4: 256 / 384 / 512 / 768)");
            Line(ref y, "cross at walk speed: " + (size / WalkSpeed).ToString("0") + " s   diagonal: " + (size * 1.4142f / WalkSpeed).ToString("0") + " s");
            Line(ref y, "area: " + (size * size / 10000f).ToString("0.0") + " ha   = " + (size * size / (128f * 128f)).ToString("0.0") + " x the 128 m arena grid (gold square)");
            Line(ref y, "pos: " + pos.x.ToString("0") + ", " + pos.z.ToString("0") + "   height: " + pos.y.ToString("0.0") + " m   " + (flying ? "FLYING" : grounded ? "on ground" : "falling"));
            Line(ref y, "speed (Tab): " + SpeedNames[speedIdx]);
            Line(ref y, "block ([ ]): " + Presets[presetIdx].Name + "   placed: " + PlacedCount() + "   robots: " + robots.Count);
            Line(ref y, "stopwatch (T): " + (timing ? "RUNNING  " : "stopped  ") + timeSec.ToString("0.0") + " s   " + timeDist.ToString("0") + " m");
            Line(ref y, "WASD move, mouse look (click to lock, Esc to release)");
            Line(ref y, "F fly on/off, E up, Q down   M overview map");
            Line(ref y, "LMB place, RMB remove   G fill city, C clear");
            Line(ref y, "N +50 robots, B clear robots");
            Line(ref y, "<b>landform (L): " + LandNames[landIdx] + "</b>   map seed (R): " + seed);
            Line(ref y, clockLine);
            Line(ref y, EventLine());
            Line(ref y, "eaten: " + eaten + "   blown away: " + blown + "   washed away: " + washed + (OnLeave != null ? "   <b>Backspace: take off, back to orbit</b>" : ""));
            }
            PveGui(w, h);
            if (msg.Length > 0 && Time.unscaledTime < msgUntil)
            {
                var old = GUI.color; GUI.color = new Color(1f, 0.9f, 0.3f);
                GUI.Label(new Rect(14f, overview ? 82f : 330f, 700f, 26f), "<b>" + msg + "</b>", label); // 放在信息面板下面，不压在面板上
                GUI.color = old;
            }
            if (!overview && Cursor.lockState == CursorLockMode.Locked)
            {
                GUI.DrawTexture(new Rect(w * 0.5f - 1f, h * 0.5f - 7f, 2f, 14f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(w * 0.5f - 7f, h * 0.5f - 1f, 14f, 2f), Texture2D.whiteTexture);
            }
            GUI.Label(new Rect(8f, h - 26f, w - 16f, 22f), "block sizes, test speeds and robot shapes here are placeholders, not rules", label);
        }

        string EventLine()
        {
            if (land.Kind == Landform.Flat) return "no landform events on the flat test ground";
            if (!clockOn && clock <= 0f) return "events only happen while the match clock runs";
            float next = NextEventAt();
            string eta = next > 0f ? "  (in " + Mathf.Max(0f, next - clock).ToString("0") + " s)" : "";
            switch (land.Kind)
            {
                case Landform.Plain: return windOn ? "HURRICANE crossing the zone" : "next hurricane" + eta;
                case Landform.Desert:
                {
                    float ph = clock % WormCycle;
                    return ph < WormWarn ? "sand swelling: worm" + eta : ph < WormWarn + WormPass ? "SANDWORM passing" : "next worm" + eta;
                }
                case Landform.Canyon: return clock < 600f ? "rainstorm at 10:00" + eta : land.Water > 0.1f ? "RAINSTORM: canyons flooded" : "rainstorm over";
                case Landform.Archipelago:
                    return "sea level " + land.Water.ToString("0.0") + " m  " + (clock < 300f ? "tide rising, turns" + eta : clock < 600f ? "tide falling, land bridges" + eta : clock < 780f ? "LAND BRIDGES OPEN, cut again" + eta : "tide back, islands cut off");
                case Landform.Ruins: return roofBroken ? "ROOF BROKEN (height limit stays " + ZoneLandform.RuinCeiling.ToString("0.0") + " m)" : "roof breaks at 10:00" + eta;
            }
            return "";
        }

        void Line(ref float y, string text)
        {
            GUI.Label(new Rect(14f, y, 460f, 20f), text, label);
            y += 20f;
        }
    }
}
