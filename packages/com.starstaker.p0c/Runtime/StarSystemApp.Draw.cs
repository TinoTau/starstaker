// 星系原型：绘制、界面（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：DrawList、DrawOne、Draw、DrawZones、OnGUI、DrawMap、Line
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using StarStaker.Sim;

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
                if (b.Rings) // 土星的环
                    for (int k = 0; k < 48; k++)
                    {
                        var r2 = Quaternion.Euler(12f, k * 7.5f, 0f);
                        DrawOne(cube, Matrix4x4.TRS(b.Pos + r2 * Vector3.forward * b.R * 1.7f, r2, new Vector3(b.R * 0.24f, 1.5f, b.R * 0.35f)), Mat(new Color(0.70f, 0.62f, 0.50f)));
                    }
                if (b.Zones != null && (cp - b.Pos).magnitude < b.R * 8f) DrawZones(b, i == orbitBody && mode != Mode.Low);
                if (mode == Mode.Low && i == orbitBody) DrawLow(b);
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
                if (z.Outline != null) DrawOutline(z.Outline, centre, rot);
            }
        }

        /// <summary>
        /// 轨道上看到的堡垒轮廓（WLD-05、09、54；STN-R48：“只需要模糊的远眺图就可以，但是不要太模糊，能让人看清楚产区建设程度，是刚刚开始建设，还是建设满了”）：
        /// 照产区的真实比例画——ZoneOutline 的 16×16 格，有零件的格子立一个方块（越高的建筑方块越高）。刚开始建设的只有一两格，建满了的铺满整块地。
        /// </summary>
        void DrawOutline(byte[] cells, Vector3 centre, Quaternion rot)
        {
            int n = ZoneOutline.Grid; float step = Patch / n;
            var grey = Mat(new Color(0.62f, 0.64f, 0.68f));
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                {
                    byte c = cells[z * n + x];
                    if (c == 0) continue;
                    float h = Mathf.Clamp(0.3f + ZoneOutline.Height(c) * 0.08f, 0.4f, 2.5f);   // 高度夸大了：照比例一栋 4 米的屋子只有 0.07
                    DrawOne(cube, Matrix4x4.TRS(centre + rot * new Vector3((x + 0.5f) * step - Patch * 0.5f, 0.25f + h * 0.5f, (z + 0.5f) * step - Patch * 0.5f), rot, new Vector3(step * 0.9f, h, step * 0.9f)), grey);
                }
        }

        // ------------------------------------------------------------------ 界面
        void OnGUI()
        {
            float s = Mathf.Max(1f, Screen.height / 720f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            float w = Screen.width / s, h = Screen.height / s;
            if (label == null) { label = new GUIStyle(GUI.skin.label) { fontSize = 14, richText = true }; if (TextFont != null) label.font = TextFont; }
            GUI.Box(new Rect(8f, 8f, 560f, 132f), "");
            float y = 12f;
            string modeName = mode == Mode.Space ? L("flying", "飞行中") : mode == Mode.Low ? L("low altitude", "低空") : mode == Mode.Orbit ? L("in orbit", "在轨道上") : mode == Mode.Cruise ? L("cruising", "亚光速航行") : mode == Mode.Warp ? L("SUBSPACE", "亚空间") : L("crossing the wilderness", "飞越荒野");
            Line(ref y, L("<b>SOLAR SYSTEM</b>   ", "<b>太阳系</b>   ") + modeName + L("   time speed ([ ]): x", "   时间流速（[ ]）：x") + TimeScales[timeIdx].ToString("0") + L("   M: star map   T: fast travel", "   M：星图   T：快速旅行"));
            if (mode == Mode.Space)
            {
                float dist; int near = Nearest(out dist);
                Line(ref y, L("W forward, S back, mouse steer (click to lock, Esc to release), Shift x", "W 前进，S 后退，鼠标转向（点一下画面锁定，Esc 松开），Shift x") + BoostMul.ToString("0") + L(" (test only)", "（测试用）"));
                if (near >= 0)
                {
                    var b = bodies[near];
                    Line(ref y, L("nearest: <b>", "最近：<b>") + NameOf(b) + "</b>   " + L(dist.ToString("0") + " away   " + (dist / ShipSpeed).ToString("0") + " s at cruise speed", "距离 " + dist.ToString("0") + "   巡航 " + (dist / ShipSpeed).ToString("0") + " 秒"));
                    if (CanDock) Line(ref y, L("<b>O: dock at the system station</b>", "<b>O：靠站（星系空间站）</b>"));
                    else if (dist < b.R * 3f + 60f) Line(ref y, b.Colonizable ? L("<b>O: enter orbit</b> (60 zones)", "<b>O：进入轨道</b>（60 个产区）") : Why(b));
                    else Line(ref y, "");
                }
                Line(ref y, L("there are no other ships out here, and no space combat", "宇宙里看不到别人的飞船，也没有空间战斗"));
            }
            else if (mode == Mode.Low) LowGui(ref y);
            else if (mode == Mode.Orbit)
            {
                var b = bodies[orbitBody];
                Line(ref y, "<b>" + NameOf(b) + "</b>   " + L("60 zones   civilisation level ", "60 个产区   文明等级 ") + ColonyWorld.CivLevelOf(b.Colony) + L("   one turn every 2 real hours", "   2 现实小时自转一圈"));
                Line(ref y, L("drag to turn the planet (it snaps to the nearest zone)   tap a marker to go to your zone   buttons below: land, low altitude, leave", "按住拖动转星球（松开吸附到最近的产区）   点标记转到自己的产区   底下的按钮：降落、低空、离开轨道"));
                if (selZone >= 0)
                {
                    var z = b.Zones[selZone];
                    string who = WhoText(b.IdOf(selZone));
                    Line(ref y, L("zone ", "产区 ") + (selZone + 1) + L(": <b>", "：<b>") + (TextFont != null ? LandNamesZh[z.Landform] : LandNames[z.Landform]) + "</b>   <b>" + who + "</b>   " + (z.Empty ? L("nothing built", "没有建筑") : L("rough layout", "大致布局")));
                }
                else Line(ref y, L("aim the crosshair at a zone", "把准星对准一个产区"));
                Line(ref y, L("zone colours: green plain, sand desert, brown canyon, blue archipelago, grey ruins", "产区的颜色：绿 平原，沙黄 沙漠，棕 峡谷，蓝 群岛，灰 遗迹"));
            }
            else Line(ref y, mode == Mode.Cruise ? CruiseLine() : mode == Mode.Warp ? L("in subspace nothing can be hit on the way", "亚空间里不会撞到沿途的星球") : L("the flight over the wilderness stands in for loading", "飞越荒野的这一段就是加载"));

            if (mode == Mode.Orbit) OrbitMarks(w, h);
            if (mode == Mode.Low) LowButtons(w, h);
            if (mode == Mode.Orbit)
            {
                GUI.DrawTexture(new Rect(w * 0.5f - 1f, h * 0.5f - 7f, 2f, 14f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(w * 0.5f - 7f, h * 0.5f - 1f, 14f, 2f), Texture2D.whiteTexture);
            }
            if (showTravel)
            {
                var list = TravelList();
                GUI.Box(new Rect(w - 320f, 8f, 312f, 30f + list.Count * 20f), "");
                float ty = 12f;
                GUI.Label(new Rect(w - 312f, ty, 300f, 20f), L("<b>FAST TRAVEL</b> (press the number)", "<b>快速旅行</b>（按数字）"), label); ty += 22f;
                for (int i = 0; i < list.Count; i++) { GUI.Label(new Rect(w - 312f, ty, 300f, 20f), ((i + 1) % 10) + "  " + NameOf(bodies[list[i]]), label); ty += 20f; }
            }
            if (showMap)
            {
                float big = Mathf.Min(w, h) - 80f;
                DrawMap(w * 0.5f, h * 0.5f, big, true);
                if (GUI.Button(new Rect(w * 0.5f - big * 0.5f, h * 0.5f - big * 0.5f, 48f, 40f), "<b>×</b>", label == null ? GUI.skin.button : new GUIStyle(GUI.skin.button) { fontSize = 22, richText = true })) showMap = false;   // 屏幕上能关（操作不靠快捷键）
            }
            else
            {
                // 小地图（STN-R122.7“任何场景都需要小地图”；Unity 第二十五次查看：星系航行里没有）：右下角，点一下或按 M 打开大的星图
                const float mini = 170f; float mx = w - 12f - mini * 0.5f - 10f, my = h - 84f - mini * 0.5f - 10f;   // 在底部那排按钮（降落、离开轨道……，h-74 起）上面（Unity 第二十六次查看：压住了“离开轨道”）
                DrawMap(mx, my, mini, false);
                if (GUI.Button(new Rect(mx - mini * 0.5f - 10f, my - mini * 0.5f - 10f, mini + 20f, mini + 20f), GUIContent.none, GUIStyle.none)) showMap = true;
            }
            if (msg.Length > 0 && Time.unscaledTime < msgUntil)
            {
                GUI.color = new Color(1f, 0.9f, 0.3f);
                GUI.Label(new Rect(14f, 144f, w - 28f, 24f), "<b>" + msg + "</b>", label);
                GUI.color = Color.white;
            }
            GUI.Label(new Rect(8f, h - 26f, w - 16f, 22f), L("distances, orbital periods, ship speed and planet sizes here are placeholders, not rules", "这里的距离、公转周期、飞船速度、星球大小都是占位，不是规则"), label);
        }

        /// <summary>
        /// 轨道上（TPL-R53）：自己的产区上方一个标记（占位：圆框里一个“我”字；以后换成玩家头像，好友的产区换成好友头像——好友还没做），点它镜头转过去；
        /// 底下三个按钮：降落到准星对着的产区、降到低空、离开轨道（和回车、L、Backspace 同一段）。
        /// </summary>
        void OrbitMarks(float w, float h)
        {
            var b = bodies[orbitBody];
            if (OwnerOf != null && cam != null)
            {
                var spin = Spin(b); Vector3 toCam = (cam.transform.position - b.Pos).normalized;
                for (int i = 0; i < b.Zones.Length; i++)
                {
                    if (OwnerOf(b.IdOf(i)) != 1) continue;
                    Vector3 d = spin * b.Zones[i].Dir;
                    if (Vector3.Dot(d, toCam) < 0.2f) continue;   // 在星球背面
                    Vector3 sp = cam.WorldToScreenPoint(b.Pos + d * (b.R + 3f));
                    if (sp.z <= 0f) continue;
                    float k = Mathf.Max(1f, Screen.height / 720f);   // 屏幕像素换成界面坐标（OnGUI 里按这个缩放过；高于 720 像素时原来画偏、点偏，审查客户端第 5 条）
                    var r = new Rect(sp.x / k - 22f, h - sp.y / k - 52f, 44f, 44f);
                    if (GUI.Button(r, "<b>" + L("ME", "我") + "</b>")) AimAt(b, i);
                }
            }
            float bw = 180f, by = h - 74f, bx = w * 0.5f - bw * 1.5f - 10f;
            GUI.enabled = selZone >= 0;
            if (GUI.Button(new Rect(bx, by, bw, 40f), L("land here", "降落"))) askLand = true;
            if (GUI.Button(new Rect(bx + bw + 10f, by, bw, 40f), L("low altitude", "降到低空"))) askLow = true;
            GUI.enabled = true;
            if (GUI.Button(new Rect(bx + 2f * (bw + 10f), by, bw, 40f), L("leave orbit", "离开轨道"))) askLeave = true;
        }

        /// <summary>星图：俯视整个星系，位置与实际一致（WLD-33）；以 (cx, cy) 为中心、边长 size 的一块。big：大的那张（星球名字、下面一行说明）；小地图不写字。</summary>
        void DrawMap(float cx, float cy, float size, bool big)
        {
            float maxA = 1f;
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
                if (big && b.Parent < 0) { GUI.color = Color.white; GUI.Label(new Rect(cx + p.x * k + 8f, cy - p.z * k - 10f, 200f, 20f), NameOf(b), label); }
            }
            Vector3 me = orbitBody >= 0 ? bodies[orbitBody].Pos : shipPos;
            GUI.color = new Color(0.3f, 1f, 0.4f);
            GUI.DrawTexture(new Rect(cx + me.x * k - 6f, cy - me.z * k - 1f, 12f, 2f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(cx + me.x * k - 1f, cy - me.z * k - 6f, 2f, 12f), Texture2D.whiteTexture);
            GUI.color = Color.white;
            if (big) GUI.Label(new Rect(cx - size * 0.5f, cy + size * 0.5f - 14f, 400f, 20f), L("green cross = you   M: close", "绿色十字是你   M：关上"), label);
        }

        void Line(ref float y, string text)
        {
            GUI.Label(new Rect(14f, y, 900f, 20f), text, label);
            y += 20f;
        }
    }
}
