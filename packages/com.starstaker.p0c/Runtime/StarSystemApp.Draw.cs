// 星系原型：绘制、界面（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：DrawList、DrawOne、Draw、DrawZones、OnGUI、DrawMap、Line
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace StarStaker.P0c
{
    public sealed partial class StarSystemApp
    {
        // ------------------------------------------------------------------ 绘制
        void DrawList(Mesh mesh, List<Matrix4x4> list, Material mat)
        {
            for (int at = 0; at < list.Count; at += chunk.Length)
            {
                int n = Mathf.Min(chunk.Length, list.Count - at);
                list.CopyTo(at, chunk, 0, n);
                Graphics.DrawMeshInstanced(mesh, 0, mat, chunk, n, null, ShadowCastingMode.Off, false);
            }
        }

        void DrawOne(Mesh mesh, Matrix4x4 m, Material mat) { Graphics.DrawMesh(mesh, m, mat, 0, null, 0, null, ShadowCastingMode.Off, false); }

        void Draw()
        {
            Vector3 cp = cam.transform.position;
            // 背景星点跟着镜头走
            tmpM.Clear();
            for (int i = 0; i < starsM.Count; i++) { var m = starsM[i]; m.m03 += cp.x; m.m13 += cp.y; m.m23 += cp.z; tmpM.Add(m); }
            DrawList(cube, tmpM, whiteMat);
            DrawOne(sphere, Matrix4x4.TRS(Vector3.zero, Quaternion.identity, Vector3.one * StarR * sphereK), starMat);
            DrawList(cube, orbitM, lineMat);
            for (int i = 0; i < bodies.Count; i++)
            {
                var b = bodies[i];
                if (b.Kind == BodyKind.Station)
                {
                    // 空间站：一个环加一根轴，占位造型
                    var rot = Quaternion.Euler(20f, (float)(simTime % 120.0) * 3f, 0f);
                    DrawOne(cube, Matrix4x4.TRS(b.Pos, rot, new Vector3(12f, 70f, 12f)), stationMat);
                    for (int k = 0; k < 12; k++)
                    {
                        var r2 = rot * Quaternion.Euler(0f, k * 30f, 0f);
                        DrawOne(cube, Matrix4x4.TRS(b.Pos + r2 * Vector3.forward * 36f, r2, new Vector3(20f, 8f, 8f)), stationMat);
                    }
                    continue;
                }
                DrawOne(sphere, Matrix4x4.TRS(b.Pos, Spin(b), Vector3.one * b.R * sphereK), Mat(b.Col));
                if (b.Kind == BodyKind.GasGiant) // 环
                    for (int k = 0; k < 48; k++)
                    {
                        var r2 = Quaternion.Euler(12f, k * 7.5f, 0f);
                        DrawOne(cube, Matrix4x4.TRS(b.Pos + r2 * Vector3.forward * b.R * 1.7f, r2, new Vector3(b.R * 0.24f, 1.5f, b.R * 0.35f)), Mat(new Color(0.70f, 0.62f, 0.50f)));
                    }
                if (b.Zones != null && (cp - b.Pos).magnitude < b.R * 8f) DrawZones(b, i == orbitBody);
            }
            if (mode == Mode.Space || mode == Mode.Warp)
            {
                // 运输飞船：占位造型
                var rot = Quaternion.Euler(pitch, yaw, 0f);
                DrawOne(cube, Matrix4x4.TRS(shipPos, rot, new Vector3(2.4f, 1.4f, 6f)), shipMat);
                DrawOne(cube, Matrix4x4.TRS(shipPos - rot * Vector3.forward * 1.5f, rot, new Vector3(7f, 0.3f, 2.2f)), shipMat);
                if (mode == Mode.Warp)
                {
                    // 亚空间：向后掠过的光条
                    var rng = new System.Random(7);
                    tmpM.Clear();
                    for (int k = 0; k < 120; k++)
                    {
                        float a = (float)rng.NextDouble() * 6.2832f, rr = 10f + (float)rng.NextDouble() * 60f, zz = ((float)rng.NextDouble() * 600f - phaseT * 900f) % 600f;
                        tmpM.Add(Matrix4x4.TRS(shipPos + rot * new Vector3(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr, zz + 300f), rot, new Vector3(0.3f, 0.3f, 40f)));
                    }
                    DrawList(cube, tmpM, whiteMat);
                }
            }
        }

        /// <summary>轨道上看到的产区：一小块按地貌上色的地面，加上布局摘要里的建筑方块（WLD-09、10、54）。</summary>
        void DrawZones(Body b, bool detailed)
        {
            var spin = Spin(b);
            for (int i = 0; i < b.Zones.Length; i++)
            {
                var z = b.Zones[i];
                Vector3 d = spin * z.Dir;
                var rot = Quaternion.FromToRotation(Vector3.up, d) * Quaternion.Euler(0f, z.Spin, 0f);
                Vector3 centre = b.Pos + d * (b.R + 0.25f);
                DrawOne(cube, Matrix4x4.TRS(centre, rot, new Vector3(Patch, 0.5f, Patch)), Mat(LandColors[z.Landform]));
                if (detailed && i == selZone)
                    for (int k = 0; k < 4; k++)
                    {
                        var r2 = rot * Quaternion.Euler(0f, k * 90f, 0f);
                        DrawOne(cube, Matrix4x4.TRS(centre + r2 * Vector3.forward * (Patch * 0.5f + 0.6f) + d * 0.6f, r2, new Vector3(Patch + 2.4f, 1.2f, 1.2f)), goldMat);
                    }
                if (!detailed) continue;
                List<ZoneTestApp.SummaryBlock> real;
                if (ZoneTestApp.Summaries.TryGetValue(z.Seed, out real))
                {
                    // 玩家去过的产区：离开地面时就更新成最新布局（WLD-10）
                    for (int k = 0; k < real.Count; k++)
                    {
                        var s = real[k];
                        float h = Mathf.Max(0.3f, s.H * Patch * 3f); // 高度夸大三倍，否则从轨道上看不出来
                        DrawOne(cube, Matrix4x4.TRS(centre + rot * new Vector3(s.X * Patch, 0.25f + h * 0.5f, s.Z * Patch), rot, new Vector3(Mathf.Max(0.2f, s.SX * Patch), h, Mathf.Max(0.2f, s.SZ * Patch))), Mat(s.Col));
                    }
                }
                else if (!z.Empty)
                {
                    // 别人的产区：每天更新一次的布局摘要（这里用种子编出来代替）
                    var rng = new System.Random(z.Seed);
                    int n = 5 + rng.Next(8);
                    for (int k = 0; k < n; k++)
                    {
                        float x = ((float)rng.NextDouble() - 0.5f) * Patch * 0.8f, zz = ((float)rng.NextDouble() - 0.5f) * Patch * 0.8f, sx = 1f + (float)rng.NextDouble() * 2f, h = 0.6f + (float)rng.NextDouble() * 2f;
                        DrawOne(cube, Matrix4x4.TRS(centre + rot * new Vector3(x, 0.25f + h * 0.5f, zz), rot, new Vector3(sx, h, sx)), Mat(new Color(0.62f, 0.64f, 0.68f)));
                    }
                }
            }
        }

        // ------------------------------------------------------------------ 界面
        void OnGUI()
        {
            if (mode == Mode.InZone) return;
            float s = Mathf.Max(1f, Screen.height / 720f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            float w = Screen.width / s, h = Screen.height / s;
            if (label == null) label = new GUIStyle(GUI.skin.label) { fontSize = 14, richText = true };
            GUI.Box(new Rect(8f, 8f, 560f, 132f), "");
            float y = 12f;
            string modeName = mode == Mode.Space ? "flying" : mode == Mode.Orbit ? "in orbit" : mode == Mode.Warp ? "SUBSPACE" : "crossing the wilderness";
            Line(ref y, "<b>STAR SYSTEM</b>   " + modeName + "   time speed ([ ]): x" + TimeScales[timeIdx].ToString("0") + "   M: star map   T: fast travel");
            if (mode == Mode.Space)
            {
                float dist; int near = Nearest(out dist);
                Line(ref y, "W forward, S back, mouse steer (click to lock, Esc to release), Shift x" + BoostMul.ToString("0") + " (test only)");
                if (near >= 0)
                {
                    var b = bodies[near];
                    Line(ref y, "nearest: <b>" + b.Name + "</b>   " + dist.ToString("0") + " away   " + (dist / ShipSpeed).ToString("0") + " s at cruise speed");
                    if (dist < b.R * 3f + 60f) Line(ref y, b.Colonizable ? "<b>O: enter orbit</b> (60 zones)" : Why(b));
                    else Line(ref y, "");
                }
                Line(ref y, "there are no other ships out here, and no space combat");
            }
            else if (mode == Mode.Orbit)
            {
                var b = bodies[orbitBody];
                Line(ref y, "<b>" + b.Name + "</b>   radius " + b.R.ToString("0") + "   60 zones   one turn every 2 real hours");
                Line(ref y, "mouse: look around the planet   <b>Enter: land on the aimed zone</b>   Backspace: leave orbit");
                if (selZone >= 0)
                {
                    var z = b.Zones[selZone];
                    bool mine = ZoneTestApp.Summaries.ContainsKey(z.Seed);
                    Line(ref y, "zone " + (selZone + 1) + ": <b>" + LandNames[z.Landform] + "</b>   " + (mine ? "visited: layout updated when you left" : z.Empty ? "nothing built" : "layout snapshot, refreshed once a day"));
                }
                else Line(ref y, "aim the crosshair at a zone");
                Line(ref y, "zone colours: green plain, sand desert, brown canyon, blue archipelago, grey ruins");
            }
            else Line(ref y, mode == Mode.Warp ? "in subspace nothing can be hit on the way" : "the flight over the wilderness stands in for loading");

            if (Cursor.lockState == CursorLockMode.Locked && mode == Mode.Orbit)
            {
                GUI.DrawTexture(new Rect(w * 0.5f - 1f, h * 0.5f - 7f, 2f, 14f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(w * 0.5f - 7f, h * 0.5f - 1f, 14f, 2f), Texture2D.whiteTexture);
            }
            if (showTravel)
            {
                var list = TravelList();
                GUI.Box(new Rect(w - 320f, 8f, 312f, 30f + list.Count * 20f), "");
                float ty = 12f;
                GUI.Label(new Rect(w - 312f, ty, 300f, 20f), "<b>FAST TRAVEL</b> (press the number)", label); ty += 22f;
                for (int i = 0; i < list.Count; i++) { GUI.Label(new Rect(w - 312f, ty, 300f, 20f), ((i + 1) % 10) + "  " + bodies[list[i]].Name, label); ty += 20f; }
            }
            if (showMap) DrawMap(w, h);
            if (msg.Length > 0 && Time.unscaledTime < msgUntil)
            {
                GUI.color = new Color(1f, 0.9f, 0.3f);
                GUI.Label(new Rect(14f, 144f, w - 28f, 24f), "<b>" + msg + "</b>", label);
                GUI.color = Color.white;
            }
            GUI.Label(new Rect(8f, h - 26f, w - 16f, 22f), "system layout, distances, orbital periods, ship speed and planet sizes here are placeholders, not rules", label);
        }

        /// <summary>星图：俯视整个星系，位置与实际一致（WLD-33）。</summary>
        void DrawMap(float w, float h)
        {
            float size = Mathf.Min(w, h) - 80f, cx = w * 0.5f, cy = h * 0.5f, maxA = 1f;
            for (int i = 0; i < bodies.Count; i++) if (bodies[i].Parent < 0) maxA = Mathf.Max(maxA, bodies[i].A * (1f + bodies[i].E));
            float k = size * 0.5f / maxA;
            GUI.color = new Color(0f, 0f, 0f, 0.82f); GUI.DrawTexture(new Rect(cx - size * 0.5f - 10f, cy - size * 0.5f - 10f, size + 20f, size + 20f), Texture2D.whiteTexture);
            GUI.color = new Color(0.35f, 0.42f, 0.52f);
            for (int i = 0; i < bodies.Count; i++)
            {
                if (bodies[i].Parent >= 0) continue;
                for (int q = 0; q < 72; q++) { Vector3 p = OrbitPoint(bodies[i], 6.2832f * q / 72f); GUI.DrawTexture(new Rect(cx + p.x * k - 1f, cy - p.z * k - 1f, 2f, 2f), Texture2D.whiteTexture); }
            }
            GUI.color = new Color(1f, 0.92f, 0.65f); GUI.DrawTexture(new Rect(cx - 7f, cy - 7f, 14f, 14f), dot);
            for (int i = 0; i < bodies.Count; i++)
            {
                var b = bodies[i];
                float r = b.Kind == BodyKind.GasGiant ? 7f : b.Parent >= 0 ? 2.5f : 4.5f;
                // 卫星离母星太近，在图上把间距放大才看得见
                Vector3 p = b.Parent >= 0 ? bodies[b.Parent].Pos + (b.Pos - bodies[b.Parent].Pos).normalized * (14f / k) : b.Pos;
                GUI.color = b.Col; GUI.DrawTexture(new Rect(cx + p.x * k - r, cy - p.z * k - r, r * 2f, r * 2f), dot);
                if (b.Parent < 0) { GUI.color = Color.white; GUI.Label(new Rect(cx + p.x * k + 8f, cy - p.z * k - 10f, 200f, 20f), b.Name, label); }
            }
            Vector3 me = orbitBody >= 0 ? bodies[orbitBody].Pos : shipPos;
            GUI.color = new Color(0.3f, 1f, 0.4f);
            GUI.DrawTexture(new Rect(cx + me.x * k - 6f, cy - me.z * k - 1f, 12f, 2f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(cx + me.x * k - 1f, cy - me.z * k - 6f, 2f, 12f), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(cx - size * 0.5f, cy + size * 0.5f - 14f, 400f, 20f), "green cross = you   M: close", label);
        }

        void Line(ref float y, string text)
        {
            GUI.Label(new Rect(14f, y, 900f, 20f), text, label);
            y += 20f;
        }
    }
}
