// 画面：方块体、机关与内部关卡（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：DrawSolids、AboveFloor、OtherRoom、DrawCourse、DrawMech
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using StarStaker.Sim;

namespace StarStaker.P0c
{
    public sealed partial class ArenaView
    {
        /// <summary>
        /// 方块体（统一架构 A1 的测试场）：每块按它自己的朝向画成一个长方体。占位画法，等美术；颜色按它是不是与坐标轴对齐分两种，便于在测试场里辨认。
        /// </summary>
        public void DrawSolids(SolidSet solids) { DrawSolids(solids, null, null); }

        /// <summary>俯视里只画当前这一层（ARC-R124“多层房间只显示当前层的内容，不做透视”）：底面在这个高度以上的东西算上面一层，不画。正无穷 = 都画。</summary>
        public float HideFrom = float.PositiveInfinity;
        public bool AboveFloor(float bottomY) { return bottomY >= HideFrom; }

        /// <summary>
        /// 对局里只画自己所在的那个房间（ARC-R146）：按房间编号判断（ARC-R155 第 2 步）。单位看它自己记着的房间；关卡里的东西（方块体、机关、起终点）
        /// 看它在关卡里写的位置落在哪个房间（RoomTable.RoomOfPoint，和模拟用的是同一个函数）。“房间外面”是 0 号，也算一个房间。
        /// 死了、观战的时候 AllRooms 为真：都画（和原来一样）。
        /// </summary>
        public bool AllRooms = true;
        public bool OtherRoom(int room) { return !AllRooms && room != Room; }
        public bool OtherRoom(Vec3 levelPoint) { return !AllRooms && terrain != null && terrain.Rooms.RoomOfPoint(levelPoint) != Room; }

        /// <summary>同上；hidden[i] 为真的是隐形的方块体（ARC-R110）：unseen[i] 为真时不画（没有被己方的眼照到），照到了画成发青的半亮色。</summary>
        public void DrawSolids(SolidSet solids, bool[] hidden, bool[] unseen)
        {
            for (int i = 0; i < solids.Items.Length; i++)
            {
                bool isHidden = hidden != null && i < hidden.Length && hidden[i];
                if (isHidden && unseen != null && i < unseen.Length && unseen[i]) continue;
                var s = solids.Items[i];
                var rot = Quaternion.LookRotation(new Vector3(s.AxisZ.X, s.AxisZ.Y, s.AxisZ.Z), new Vector3(s.AxisY.X, s.AxisY.Y, s.AxisY.Z));
                bool aligned = s.AxisX.X == 1f && s.AxisY.Y == 1f;
                if (OtherRoom(s.Centre)) continue;
                if (AboveFloor(s.Centre.Y - (Mathf.Abs(s.AxisX.Y) * s.Half.X + Mathf.Abs(s.AxisY.Y) * s.Half.Y + Mathf.Abs(s.AxisZ.Y) * s.Half.Z))) continue;
                DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(s.Centre.X, s.Centre.Y, s.Centre.Z), rot, new Vector3(s.Half.X * 2f, s.Half.Y * 2f, s.Half.Z * 2f)), isHidden ? new Color(0.35f, 0.85f, 0.9f) : aligned ? WallCol : new Color(0.72f, 0.60f, 0.45f));
            }
        }

        /// <summary>会动的方块体：每一组按它此刻的位置与朝向画（占位画法，蓝色，便于辨认）。</summary>
        /// <summary>
        /// 内部关卡的路线标记（占位的画法）：检查点是一根细柱，开启过的是绿色、没开启的是白色；
        /// 终点是紧急停止按钮（ARC-R196）：灰色的底座上一个红色的大按钮，按下以后按钮沉下去、一明一暗地闪（alarmSec：按下了多久，没按下为负）。
        /// </summary>
        public void DrawCourse(InnerCourse c, int reached, float alarmSec, bool coverUp)
        {
            // 终点区（ARC-R206、R207）：在区的底面描一圈细边（占位）；区里有守卫时是红的，没有时是灰的。星球、壳上贴着球面描
            if (c.HasGoalZone && !OtherRoom(c.GoalZonePos) && !AboveFloor(c.GoalZonePos.Y))
                ZoneOutline(terrain != null ? terrain.Rooms : null, c.GoalZonePos, c.GoalZoneHalf, c.GoalZoneFace, true, 0.08f, coverUp ? new Color(1f, 0.3f, 0.25f) : new Color(0.6f, 0.6f, 0.6f), LevelToWorld);
            for (int k = 0; k < c.Checkpoints.Length; k++)
            {
                var p = c.Checkpoints[k];
                if (AboveFloor(p.Y) || OtherRoom(p)) continue;
                DrawUpright(box, lit, p, Matrix4x4.TRS(new Vector3(0f, 1.5f, 1.2f), Quaternion.identity, new Vector3(0.15f, 3f, 0.15f)), k <= reached ? new Color(0.25f, 0.8f, 0.35f) : new Color(0.9f, 0.9f, 0.9f));
            }
            if (!AboveFloor(c.Goal.Y) && !OtherRoom(c.Goal))
            {
                bool pressed = alarmSec >= 0f;
                DrawUpright(box, lit, c.Goal, Matrix4x4.TRS(new Vector3(0f, 0.5f, 1.2f), Quaternion.identity, new Vector3(0.7f, 1f, 0.7f)), new Color(0.55f, 0.55f, 0.58f));
                float glow = pressed ? 0.5f + 0.5f * Mathf.Sin(alarmSec * 6f) : 1f;
                DrawUpright(box, lit, c.Goal, Matrix4x4.TRS(new Vector3(0f, pressed ? 1.04f : 1.12f, 1.2f), Quaternion.identity, new Vector3(0.55f, pressed ? 0.08f : 0.24f, 0.55f)), pressed ? Color.Lerp(new Color(0.45f, 0.33f, 0.05f), new Color(1f, 0.82f, 0.2f), glow) : new Color(1f, 0.12f, 0.1f));
                // 保护罩（ARC-R205、R206）：终点区里有守卫时，按钮外面罩着一个浅蓝的框（占位：四根立柱加一块顶板）
                if (coverUp)
                {
                    var cc = new Color(0.55f, 0.85f, 1f);
                    for (int k = 0; k < 4; k++)
                        DrawUpright(box, lit, c.Goal, Matrix4x4.TRS(new Vector3((k & 1) == 0 ? -0.45f : 0.45f, 0.75f, 1.2f + ((k & 2) == 0 ? -0.45f : 0.45f)), Quaternion.identity, new Vector3(0.08f, 1.5f, 0.08f)), cc);
                    DrawUpright(box, lit, c.Goal, Matrix4x4.TRS(new Vector3(0f, 1.5f, 1.2f), Quaternion.identity, new Vector3(1.0f, 0.08f, 1.0f)), cc);
                }
            }
        }

        // 每件触发器一种颜色；它控制的门、平台带同一种颜色的标记，中间有一条同色的连线。
        static readonly Color[] MechColors = { new Color(0.2f, 0.85f, 0.95f), new Color(0.95f, 0.45f, 0.85f), new Color(0.95f, 0.85f, 0.25f), new Color(0.55f, 0.95f, 0.45f), new Color(0.95f, 0.6f, 0.25f) };

        /// <summary>
        /// 机关（ARC-R67，用户 2026-12-12 08:20：“尽量不要给文字提示，用更自然的方式让玩家感受到应该怎么做”）。占位的画法，但规矩是定的：
        /// 不出文字；一件触发器和它控制的东西用同一种颜色，中间画一条连线——没通时暗着，通了亮起来并且一明一暗地闪；
        /// 开关是一个斜着的小方块，通了变大变亮；压力板是贴地的一片，踩下去会沉；关着的门正面有一道同色的竖条，开了只剩门槛；
        /// 受控的平台正面有一道同色的横条。
        /// </summary>
        readonly System.Collections.Generic.List<BeamSeg> beamSegs = new System.Collections.Generic.List<BeamSeg>();
        bool[] beamLit = new bool[0];
        readonly System.Collections.Generic.List<Vec3> boltDraw = new System.Collections.Generic.List<Vec3>();

        public void DrawMech(StarStaker.Sim.Terrain t, byte[] state, Vec3[] keyAt, InnerRules inner, int tickHz, MotorField field, MatchRuleSet rules)
        {
            // 能源光束（ARC-R74）：与模拟用同一个函数走一遍，画出每一段。颜色与玩家的子弹、激光都不同（青白色，占位，美术未定）
            if (state.Length >= t.Mech.Length)
            {
                if (beamLit.Length != t.Mech.Length) beamLit = new bool[t.Mech.Length];
                beamSegs.Clear();
                Beams.Trace(t, t.Mech, state, inner.BeamMaxLen, inner.BeamMaxBounces, beamSegs, beamLit);
                foreach (var sg in beamSegs)
                {
                    Vector3 a = new Vector3(sg.A.X, sg.A.Y, sg.A.Z), b = new Vector3(sg.B.X, sg.B.Y, sg.B.Z), d3 = b - a; float len = d3.magnitude;
                    if (len < 0.01f) continue;
                    DrawLevel(box, lit, Matrix4x4.TRS((a + b) * 0.5f, Quaternion.FromToRotation(Vector3.right, d3 / len), new Vector3(len, 0.09f, 0.09f)), new Color(0.6f, 1f, 0.95f) * (0.9f + 0.1f * Mathf.Sin(Time.unscaledTime * 20f)));
                }
            }
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 6f);
            int colour = 0;
            var colourOf = new int[t.Mech.Length];
            for (int k = 0; k < t.Mech.Length; k++) if (t.Mech[k].IsSource) colourOf[k] = colour++ % MechColors.Length;
            for (int k = 0; k < t.Mech.Length && k < state.Length; k++)
            {
                var p = t.Mech[k]; bool on = state[k] != 0;
                if (AboveFloor(p.Pos.Y) || (p.Kind != MechKind.Teleport && OtherRoom(p.Pos))) continue;   // 上面一层的机关：俯视里不画（ARC-R124）；别的房间里的不画（ARC-R146；传送装置两头可以在不同房间，各头自己看）
                SetMechFrame(k, p.Pos);
                if (p.Kind == MechKind.Switch)
                {
                    Color c = MechColors[colourOf[k]];
                    DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X, p.Pos.Y, p.Pos.Z), Quaternion.Euler(0f, 0f, on ? 45f : 0f), Vector3.one * (on ? 0.6f : 0.45f)), on ? c * pulse : c * 0.6f);
                    DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X, p.Pos.Y - 0.45f, p.Pos.Z), Quaternion.identity, new Vector3(0.12f, 0.7f, 0.12f)), new Color(0.3f, 0.3f, 0.32f));   // 底下的立柱
                }
                else if (p.Kind == MechKind.Bounce)
                {
                    // 弹跳垫：一块粉色的厚垫子，一鼓一鼓的；断着的时候是扁的
                    float puff = on ? 0.12f + 0.06f * Mathf.Sin(Time.unscaledTime * 8f) : 0.04f;
                    DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X, p.Pos.Y + puff * 0.5f, p.Pos.Z), Quaternion.identity, new Vector3(p.Radius * 2f, puff, p.Radius * 2f)), on ? new Color(1f, 0.55f, 0.75f) : new Color(0.5f, 0.35f, 0.4f));
                }
                else if (p.Kind == MechKind.Swing)
                {
                    // 摆荡点：一个绿色的小环（斜着的方块），下面垂着一截短绳示意能钩；断着的时候暗
                    Color sc = on ? new Color(0.4f, 1f, 0.6f) * pulse : new Color(0.25f, 0.4f, 0.3f);
                    DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X, p.Pos.Y, p.Pos.Z), Quaternion.Euler(0f, 0f, 45f), Vector3.one * 0.45f), sc);
                    DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X, p.Pos.Y - 0.6f, p.Pos.Z), Quaternion.identity, new Vector3(0.05f, 0.9f, 0.05f)), sc * 0.7f);
                }
                else if (p.Kind == MechKind.Magnet)
                {
                    mechFrame = Matrix4x4.identity;   // 两头都是关卡里的真实位置：直接连起来画
                    // 磁性表面：一条发绿的板（《双影奇境》里是发绿光的表面；占位）
                    DrawAlong(t, k, p.Pos, t.ViewB(k), 0f, 1f, new Vector3(1f, 0.12f, 1.2f), on ? new Color(0.3f, 0.95f, 0.45f) * pulse : new Color(0.2f, 0.4f, 0.25f));
                }
                else if (p.Kind == MechKind.MagnetSwitch)
                {
                    DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X, p.Pos.Y, p.Pos.Z), Quaternion.Euler(0f, 0f, 45f), Vector3.one * 0.5f), on ? new Color(0.3f, 0.95f, 0.45f) * pulse : new Color(0.2f, 0.5f, 0.3f));
                }
                else if (p.Kind == MechKind.Rail)
                {
                    mechFrame = Matrix4x4.identity;   // 两头都是关卡里的真实位置：直接连起来画
                    // 滑轨：一根金色的细杆，上面几个顺着滑的方向跑的小块（断着的时候暗、不跑）
                    var vb = t.ViewB(k); float rl = (vb - p.Pos).Len;
                    if (rl > 0.01f)
                    {
                        DrawAlong(t, k, p.Pos, vb, 0f, 1f, new Vector3(1f, 0.1f, 0.3f), on ? new Color(1f, 0.8f, 0.3f) : new Color(0.45f, 0.4f, 0.25f));
                        if (on) for (int i = 0; i < 4; i++) { float f = Mathf.Repeat(Time.unscaledTime * p.Power / rl + i * 0.25f, 1f); DrawAlong(t, k, p.Pos, vb, f, f + 0.3f / rl, new Vector3(1f, 0.16f, 0.36f), new Color(1f, 0.95f, 0.6f)); }
                    }
                }
                else if (p.Kind == MechKind.Gravity)
                {
                    // 低重力的范围：里面几粒慢慢往上飘的小方块（断着的时候不画）
                    if (on)
                        for (int i = 0; i < 8; i++)
                        {
                            float u = Mathf.Repeat(Time.unscaledTime * 0.15f + i * 0.29f, 1f) * 2f - 1f, v = ((i * 0.618f) % 1f) * 2f - 1f;
                            DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X + v * p.Half.X * 0.9f, p.Pos.Y + u * p.Half.Y, p.Pos.Z), Quaternion.Euler(0f, 0f, 45f), Vector3.one * 0.12f), new Color(0.75f, 0.6f, 1f) * (1f - Mathf.Abs(u) * 0.6f));
                        }
                }
                else if (p.Kind == MechKind.Wind)
                {
                    // 气流：范围里几根顺着风向不停飘过去的细条（断着的时候不画）
                    if (on)
                    {
                        Vec3 wd = Beams.Oriented(new MechPart { Kind = MechKind.Emitter, Pos = p.Pos, Turn = p.Turn }, false).AxisX;
                        var dir = new Vector3(wd.X, wd.Y, wd.Z); var side = new Vector3(-dir.y, dir.x, 0f);
                        float along = Mathf.Abs(dir.x) * p.Half.X + Mathf.Abs(dir.y) * p.Half.Y, across = Mathf.Abs(side.x) * p.Half.X + Mathf.Abs(side.y) * p.Half.Y;
                        for (int i = 0; i < 6; i++)
                        {
                            float u = Mathf.Repeat(Time.unscaledTime * p.Power * 0.25f + i * 0.37f, 1f) * 2f - 1f, v = ((i * 0.618f) % 1f) * 2f - 1f;
                            var c0 = new Vector3(p.Pos.X, p.Pos.Y, p.Pos.Z) + dir * (u * along) + side * (v * across * 0.8f);
                            DrawLevel(box, lit, Matrix4x4.TRS(c0, Quaternion.FromToRotation(Vector3.right, dir), new Vector3(0.7f, 0.05f, 0.05f)), new Color(0.8f, 0.95f, 1f) * (1f - Mathf.Abs(u) * 0.7f));
                        }
                    }
                }
                else if (p.Kind == MechKind.Shooter)
                {
                    // 射击装置：一个朝着射击方向的深色方块；弹丸是橙色的小方块，位置与模拟用同一个函数算
                    var o = Beams.Oriented(new MechPart { Kind = MechKind.Emitter, Pos = p.Pos, Turn = p.Turn }, false);
                    var rot = Quaternion.LookRotation(new Vector3(o.AxisZ.X, o.AxisZ.Y, o.AxisZ.Z), new Vector3(o.AxisY.X, o.AxisY.Y, o.AxisY.Z));
                    DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X, p.Pos.Y, p.Pos.Z), rot, new Vector3(0.8f, 0.6f, 0.6f)), on ? new Color(0.55f, 0.2f, 0.15f) : new Color(0.3f, 0.25f, 0.25f));
                    if (on)
                    {
                        Bolts.At(t, k, t.MoverTick, rules, boltDraw, null, field);   // 被屏障、掩体挡下的弹丸不画（ARC-R112）
                        mechFrame = Matrix4x4.identity;   // 弹丸的位置在装置的坐标系里：换成画面里的一点（球面上沿弧飞，ARC-R169）
                        foreach (var bv in boltDraw) { var b = t.ViewToLevel(k, bv); DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(b.X, b.Y, b.Z), Quaternion.Euler(0f, 0f, 45f), Vector3.one * (rules.ProjectileHitPad * 2f)), new Color(1f, 0.6f, 0.15f) * pulse); }
                    }
                }
                else if (p.Kind == MechKind.Teleport)
                {
                    // 传送装置：两头各一块同色的发光垫子，上面一根慢慢转的细柱；断着的时候暗
                    Color c = new Color(0.6f, 0.4f, 0.95f) * (on ? pulse : 0.4f);
                    foreach (var end in new[] { p.Pos, p.Track.B })
                    {
                        if (OtherRoom(end)) continue;   // 两头可以在不同的房间
                        DrawUpright(box, lit, end, Matrix4x4.TRS(new Vector3(0f, 0.05f, 0f), Quaternion.identity, new Vector3(p.Radius * 2f, 0.1f, p.Radius * 2f)), c);
                        if (on) DrawUpright(box, lit, end, Matrix4x4.TRS(new Vector3(0f, 1f, 0f), Quaternion.Euler(0f, Time.unscaledTime * 120f, 0f), new Vector3(0.12f, 1.8f, 0.12f)), c * 0.8f);
                    }
                    if (!p.Return) { }   // 只能从 Pos 那一头进：另一头画得一样（占位，没有区分入口出口）
                }
                else if (p.Kind == MechKind.Plate)
                {
                    Color c = MechColors[colourOf[k]];
                    // 倒计时的压力板：板上方一根横条，剩多少时间就有多长（ARC-R83，不给文字）
                    if (p.HoldSec > 0f && on) DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X, p.Pos.Y + 0.6f, p.Pos.Z), Quaternion.identity, new Vector3(p.Radius * 2f * state[k] / InnerRules.CountdownSteps, 0.12f, 0.12f)), c * pulse);
                    DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X, p.Pos.Y + (on ? 0.02f : 0.07f), p.Pos.Z), Quaternion.identity, new Vector3(p.Radius * 2f, on ? 0.04f : 0.14f, p.Radius * 2f)), on ? c * pulse : c * 0.55f);
                }
                else if (p.Kind == MechKind.Key)
                {
                    // 钥匙：一个慢慢转的同色小方块，在原处、在带着它的人头顶、或者掉在地上；用掉了就不画
                    if (state[k] != KeyState.Used && keyAt != null && k < keyAt.Length)
                    {
                        SetMechFrame(keyAt[k]);   // 钥匙卡可能跟着人走开：按它此刻那一点立着
                        DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(keyAt[k].X, keyAt[k].Y + 0.08f * Mathf.Sin(Time.unscaledTime * 3f), keyAt[k].Z), Quaternion.Euler(0f, Time.unscaledTime * 120f, 45f), new Vector3(0.38f, 0.38f, 0.12f)), MechColors[colourOf[k]] * pulse);
                    }
                }
                else if (p.Kind == MechKind.Sensor)
                {
                    // 感应器：它的范围画成一个立着的细框，有人在里面时亮
                    Color c = MechColors[colourOf[k]] * (on ? pulse : 0.6f);
                    float d = p.Radius * 2f;
                    foreach (float sy in new[] { -1f, 1f }) DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X, p.Pos.Y + sy * p.Radius, p.Pos.Z), Quaternion.identity, new Vector3(d, 0.05f, 0.05f)), c);
                    foreach (float sx in new[] { -1f, 1f }) DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X + sx * p.Radius, p.Pos.Y, p.Pos.Z), Quaternion.identity, new Vector3(0.05f, d, 0.05f)), c);
                }
                else if (p.Kind == MechKind.Relay || p.Kind == MechKind.Timer)
                {
                    // 线路的节点、定时器：一个小方块，通了亮；定时器通着的时候慢慢转。到它读的每一件有一条连线
                    Color c = MechColors[colourOf[k]];
                    DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X, p.Pos.Y, p.Pos.Z), Quaternion.Euler(0f, 0f, p.Kind == MechKind.Timer && on ? Time.unscaledTime * 180f : 0f), Vector3.one * 0.3f), on ? c * pulse : c * 0.6f);
                    // 对局里不画联动的线，也不画标签（ARC-R136：“对局里不需要显示连线和数字标签，只需要在蓝图阶段显示就可以”）
                }
                else if (p.Kind == MechKind.Crate)
                {
                    // 箱子本身由 DrawMovers 画（它是一组会动的方块体）；这里只画挨打留下的裂痕：每挨一下多一道深色的斜条（ARC-R77，不给文字）
                    int hits = state[k] & CrateState.HitMask; var at = t.ViewToLevel(k, t.FreePos[p.Mover]);   // 球面上的箱子：它自己坐标系里的位置换成画面里的一点
                    SetMechFrame(k, t.FreePos[p.Mover]);
                    for (int h = 0; h < hits && (state[k] & CrateState.Lost) == 0; h++)
                        DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(at.X + (h - 0.5f) * p.Half.X * 0.6f, at.Y + p.Half.Y, at.Z - p.Half.Z - 0.02f), Quaternion.Euler(0f, 0f, h == 0 ? 55f : -50f), new Vector3(p.Half.X * 1.7f, 0.07f, 0.03f)), new Color(0.08f, 0.1f, 0.15f));
                }
                else if (p.Kind == MechKind.Emitter || p.Kind == MechKind.Mirror)
                {
                    // 发射器：一个朝着发射方向的小方块；镜子：一块薄板，朝向就是它此刻的朝向，读了别的机关的用那件机关的颜色描一条边
                    var o = Beams.Oriented(p, on);
                    var rot = Quaternion.LookRotation(new Vector3(o.AxisZ.X, o.AxisZ.Y, o.AxisZ.Z), new Vector3(o.AxisY.X, o.AxisY.Y, o.AxisY.Z));
                    var at = new Vector3(p.Pos.X, p.Pos.Y, p.Pos.Z);
                    if (p.Kind == MechKind.Emitter) DrawLevel(box, lit, Matrix4x4.TRS(at, rot, new Vector3(0.7f, 0.45f, 0.45f)), on ? new Color(0.5f, 0.9f, 0.85f) : new Color(0.25f, 0.35f, 0.35f));
                    else
                    {
                        DrawLevel(box, lit, Matrix4x4.TRS(at, rot, new Vector3(p.Half.X * 2f, p.Half.Y * 2f, p.Half.Z * 2f)), new Color(0.85f, 0.92f, 1f));
                        if (p.Inputs.Length > 0)
                        {
                            Color c = MechColors[colourOf[p.Inputs[0]]];
                            DrawLevel(box, lit, Matrix4x4.TRS(at, rot, new Vector3(p.Half.X * 2f + 0.1f, p.Half.Y * 1.2f, 0.08f)), on ? c * pulse : c * 0.6f);
                            var sp = t.Mech[p.Inputs[0]];
                            Vector3 a = new Vector3(sp.Pos.X, sp.Pos.Y, p.Pos.Z - 1.53f), b = new Vector3(p.Pos.X, p.Pos.Y, p.Pos.Z - 1.53f), d3 = b - a; float len = d3.magnitude;
                            if (len > 0.01f) DrawLevel(box, lit, Matrix4x4.TRS((a + b) * 0.5f, Quaternion.FromToRotation(Vector3.right, d3 / len), new Vector3(len, on ? 0.1f : 0.06f, 0.03f)), on ? c * pulse : c * 0.45f);
                        }
                    }
                }
                else if (p.Kind == MechKind.Receiver)
                {
                    // 接收器：一个斜着的小方块，被照到时亮
                    Color c = MechColors[colourOf[k]];
                    DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X, p.Pos.Y, p.Pos.Z), Quaternion.Euler(45f, 0f, 45f), Vector3.one * (p.Radius * 1.3f)), on ? c * pulse : c * 0.5f);
                }
                else if (p.Kind == MechKind.Hazard)
                {
                    // 周期障碍：红色的长方体，开着的时候一明一暗；位置与会动的方块体用同一个 tick
                    var at = t.ViewToLevel(k, t.HazardCentre(k, t.MoverTick));   // 障碍此刻的中心在画面里的哪一点（与模拟同一个，Terrain.HazardCentre；球面上沿弧走）
                    SetMechFrame(k, t.HazardCentre(k, t.MoverTick));
                    Color hc = on ? new Color(0.95f, 0.2f, 0.15f) * pulse : new Color(0.4f, 0.2f, 0.2f);
                    bool spikes = p.Track.A.X == p.Track.B.X && p.Track.A.Y == p.Track.B.Y && p.Track.A.Z == p.Track.B.Z;
                    if (!spikes) Batch(Matrix4x4.TRS(new Vector3(at.X, at.Y, at.Z), Quaternion.identity, new Vector3(p.Half.X * 2f, p.Half.Y * 2f, p.Half.Z * 2f)), hc);
                    else
                    {
                        // 尖刺（不动的障碍）：一排立着的尖角（斜着的小方块露出一个角），断着的时候缩进去
                        int n = Mathf.Max(2, Mathf.RoundToInt(p.Half.X * 2f / 0.4f)); float w = p.Half.X * 2f / n, rise = on ? 0f : -p.Half.Y * 1.5f;
                        for (int i = 0; i < n; i++)
                            Batch(Matrix4x4.TRS(new Vector3(at.X - p.Half.X + (i + 0.5f) * w, at.Y - p.Half.Y + rise, at.Z), Quaternion.Euler(0f, 0f, 45f), new Vector3(w * 0.7f, w * 0.7f, p.Half.Z * 1.6f)), on ? new Color(0.85f, 0.85f, 0.9f) : hc);
                    }
                }
                else if (p.Kind == MechKind.Door || p.Kind == MechKind.Platform)
                {
                    // 被控制的东西（门、受控的平台）：自己身上的同色标记，加上到每件触发器的连线。
                    // 别的种类不走这里：原来这里是“其余一律当平台”，跷跷板（没有触发器）进来就读了不存在的第一件触发器（2026-12-12 在 Unity 里试“机关一览”时报错）
                    Vector3 at; float front;
                    StarStaker.Sim.Terrain.BoxObj cd; int cdRoom;
                    if (p.Kind == MechKind.Door && t.DoorCurved(k, out cdRoom, out cd))
                    {
                        // 星球、壳房间里的门（ARC-R167）：关着时那块弯方块本身由球面地面一起画；这里只画同色标记——开着时底下一片，关着时正面一块
                        mechFrame = Matrix4x4.identity;
                        var cc = t.CurvedCentre(cdRoom, in cd);
                        var frame = Matrix4x4.TRS(new Vector3(cc.X, cc.Y, cc.Z), Quaternion.LookRotation(new Vector3(cd.Ev.X, cd.Ev.Y, cd.Ev.Z), new Vector3(cd.Up.X, cd.Up.Y, cd.Up.Z)), Vector3.one);
                        float hh = (cd.Top - cd.Bottom) * 0.5f;
                        Color c = p.Inputs.Length > 0 ? MechColors[colourOf[p.Inputs[0]]] : new Color(0.55f, 0.4f, 0.3f);
                        if (on) DrawRaw(box, lit, frame * Matrix4x4.TRS(new Vector3(0f, -hh + 0.03f, 0f), Quaternion.identity, new Vector3(cd.HalfU * 2f, 0.06f, cd.HalfV * 2f)), c * pulse);
                        else DrawRaw(box, lit, frame * Matrix4x4.TRS(new Vector3(0f, 0f, -cd.HalfV - 0.03f), Quaternion.identity, new Vector3(cd.HalfU * 0.8f, hh * 1.6f, 0.04f)), c * 0.75f);
                        at = new Vector3(cc.X, cc.Y, cc.Z); front = cc.Z;
                    }
                    else if (p.Kind == MechKind.Door)
                    {
                        var d = t.DoorSolid(k);
                        at = new Vector3(d.Centre.X, d.Centre.Y, d.Centre.Z); front = d.Centre.Z - d.Half.Z - 0.03f;
                        // 能炸开的墙（不读机关的门）：墙面上两道裂纹示意“这堵墙不结实”；炸开之后地上留一片碎渣的颜色
                        Color c = p.Inputs.Length > 0 ? MechColors[colourOf[p.Inputs[0]]] : new Color(0.55f, 0.4f, 0.3f);
                        if (p.Inputs.Length == 0 && !on)
                        {
                            DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(d.Centre.X, d.Centre.Y + d.Half.Y * 0.3f, front), Quaternion.Euler(0f, 0f, 50f), new Vector3(d.Half.X * 1.6f, 0.06f, 0.04f)), new Color(0.12f, 0.1f, 0.1f));
                            DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(d.Centre.X, d.Centre.Y - d.Half.Y * 0.3f, front), Quaternion.Euler(0f, 0f, -40f), new Vector3(d.Half.X * 1.6f, 0.06f, 0.04f)), new Color(0.12f, 0.1f, 0.1f));
                        }
                        if (on) DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(d.Centre.X, d.Min.Y + 0.03f, d.Centre.Z), Quaternion.identity, new Vector3(d.Half.X * 2f, 0.06f, d.Half.Z * 2f)), c * pulse);
                        else DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(d.Centre.X, d.Centre.Y, front), Quaternion.identity, new Vector3(d.Half.X * 0.8f, d.Half.Y * 1.6f, 0.04f)), c * 0.75f);
                    }
                    else
                    {
                        var pose = t.MoverCentre(p.Mover);   // 球面上的平台：它那块弯方块的中心（ARC-R166）
                        SetMechFrame(pose);   // 球面上的平台：标记绕它的中心立到那里的“上”（平的房间不变）
                        at = new Vector3(pose.X, pose.Y - 0.2f, pose.Z); front = pose.Z - 1.53f;
                        Color c = MechColors[colourOf[p.Inputs[0]]];
                        DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(pose.X, pose.Y - 0.2f, front), Quaternion.identity, new Vector3(2.4f, 0.12f, 0.04f)), on ? c * pulse : c * 0.55f);
                    }
                    // 对局里不画联动的线，也不画标签（ARC-R136：“对局里不需要显示连线和数字标签，只需要在蓝图阶段显示就可以”）
                }
            }
            mechFrame = Matrix4x4.identity;
            FlushBatches();   // 尖刺、横杆这些同一种颜色的方块一次画完
        }
    }
}
