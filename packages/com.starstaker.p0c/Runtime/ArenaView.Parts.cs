// 画面：沿弧画的东西、成批绘制、载具与堡垒的零件（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：DrawAlong、DrawMovers、WaterColour、Batch、FlushBatches、DrawMany、DrawBar、DrawUnit、DrawVehicle、PartMatrix……
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using StarStaker.Sim;

namespace StarStaker.P0c
{
    public sealed partial class ArenaView
    {
        /// <summary>
        /// 沿第 k 件机关坐标系里从 a 到 b 的一段（取其中 from 到 to 的部分），画一串方块连起来：关卡坐标里是一整根；球面房间里分成小段沿着弧（ARC-R169）。
        /// size：x 是长度方向的倍数（1 就是正好连上），y、z 是粗细。
        /// </summary>
        void DrawAlong(StarStaker.Sim.Terrain t, int k, Vec3 a, Vec3 b, float from, float to, Vector3 size, Color c)
        {
            mechFrame = Matrix4x4.identity;
            int n = t.ViewCurved(k) ? Mathf.Clamp(Mathf.CeilToInt((b - a).Len / 1.5f), 2, 24) : 1;
            for (int i = 0; i < n; i++)
            {
                float f0 = Mathf.Lerp(from, to, i / (float)n), f1 = Mathf.Lerp(from, to, (i + 1) / (float)n);
                Vec3 q0 = t.ViewToLevel(k, a + (b - a) * f0), q1 = t.ViewToLevel(k, a + (b - a) * f1);
                Vector3 p0 = new Vector3(q0.X, q0.Y, q0.Z), p1 = new Vector3(q1.X, q1.Y, q1.Z), d = p1 - p0; float l = d.magnitude;
                if (l < 0.001f) continue;
                DrawLevel(box, lit, Matrix4x4.TRS((p0 + p1) * 0.5f, Quaternion.FromToRotation(Vector3.right, d / l), new Vector3(l * size.x, size.y, size.z)), c);
            }
        }


        public void DrawMovers(SolidMover[] movers)
        {
            // 球面上的会动的方块体（ARC-R166）：按此刻的位置建弯的网（与不动的弯方块同一个 AddBentBox）。
            // 每组一张网，只在这一组走动了（走到的几分之几变了）、或者地形重建过时重建；停着的、不动的水原样再画（2026-12-13 用户要的省法）
            if (terrain != null && terrain.HasCurvedMovers)
            {
                int n = terrain.CurvedMoverCount;
                while (moverMesh.Count < n) { moverMesh.Add(null); moverMeshU.Add(float.NaN); }
                if (moverMeshVersion != terrain.CurvedVersion) { moverMeshVersion = terrain.CurvedVersion; for (int c = 0; c < n; c++) moverMeshU[c] = float.NaN; }
                for (int c = 0; c < n; c++)
                {
                    int r; bool water; float u; int[] slots;
                    terrain.CurvedMoverInfo(c, out r, out water, out u, out slots);
                    var shape = terrain.ShapeOf(r);
                    if (!shape.Sphere || OtherRoom(r)) continue;
                    if (moverMesh[c] == null || moverMeshU[c] != u)
                    {
                        var boxes = terrain.BoxesIn(r);
                        Vector3 centre = U3(terrain.Rooms.World(r, new Vec2(0f, 0f), 0f) - shape.World(new Vec2(0f, 0f), 0f));
                        scratchV.Clear(); scratchN.Clear(); scratchI.Clear();   // 每帧重用同一份表，不新建（免得手机上回收垃圾时卡一下）
                        foreach (int slot in slots) AddBentBox(scratchV, scratchN, scratchI, boxes[slot], shape, centre);
                        moverMesh[c] = ToMesh(moverMesh[c], scratchV, scratchN, scratchI);
                        moverMeshU[c] = u;
                    }
                    DrawRaw(moverMesh[c], lit, Matrix4x4.identity, water ? WaterColour() : MoverColour);
                }
            }
            // 平的地方：同一种颜色的方块一次画完（instancing）；画面不支持时一块一块画
            instNormal.Clear(); instWater.Clear();
            for (int m = 0; m < movers.Length; m++)
            {
                var g = movers[m].Group;
                var pose = Matrix4x4.TRS(new Vector3(g.Pose.Pos.X, g.Pose.Pos.Y, g.Pose.Pos.Z), Quaternion.Euler(0f, g.Pose.YawDeg, 0f), Vector3.one);
                for (int i = 0; i < g.Local.Items.Length; i++)
                {
                    var s = g.Local.Items[i];
                    var rot = Quaternion.LookRotation(new Vector3(s.AxisZ.X, s.AxisZ.Y, s.AxisZ.Z), new Vector3(s.AxisY.X, s.AxisY.Y, s.AxisY.Z));
                    (movers[m].Water ? instWater : instNormal).Add(mechFrame * pose * Matrix4x4.TRS(new Vector3(s.Centre.X, s.Centre.Y, s.Centre.Z), rot, new Vector3(s.Half.X * 2f, s.Half.Y * 2f, s.Half.Z * 2f)));
                }
            }
            DrawMany(box, instNormal, MoverColour);
            DrawMany(box, instWater, WaterColour());
        }

        readonly List<Mesh> moverMesh = new List<Mesh>();
        readonly List<float> moverMeshU = new List<float>();
        int moverMeshVersion = -1;
        readonly List<Vector3> scratchV = new List<Vector3>(), scratchN = new List<Vector3>();
        readonly List<int> scratchI = new List<int>();
        readonly List<Matrix4x4> instNormal = new List<Matrix4x4>(), instWater = new List<Matrix4x4>();
        Matrix4x4[] instBuf = new Matrix4x4[0];
        static readonly Color MoverColour = new Color(0.40f, 0.62f, 0.85f);
        static Color WaterColour() { return new Color(0.15f, 0.45f, 0.8f) * (0.9f + 0.1f * Mathf.Sin(Time.unscaledTime * 2f)); }

        // 攒起来一次画的小方块（同一张 box 网）：按颜色分堆，FlushBatches 时每堆一次（instancing）。横版、平地、球面上都一样
        readonly List<Color> batchColour = new List<Color>();
        readonly List<List<Matrix4x4>> batchList = new List<List<Matrix4x4>>();
        int batchUsed;

        /// <summary>和 DrawLevel 一样（套上机关的“立着”），只是先攒起来。</summary>
        void Batch(Matrix4x4 trs, Color c)
        {
            int at = -1;
            for (int b = 0; b < batchUsed; b++) if (batchColour[b] == c) { at = b; break; }
            if (at < 0)
            {
                at = batchUsed++;
                if (at == batchList.Count) { batchList.Add(new List<Matrix4x4>()); batchColour.Add(c); }
                batchColour[at] = c; batchList[at].Clear();
            }
            batchList[at].Add(mechFrame * trs);
        }

        void FlushBatches()
        {
            for (int b = 0; b < batchUsed; b++) DrawMany(box, batchList[b], batchColour[b]);
            batchUsed = 0;
        }

        /// <summary>同一张网、同一种颜色的一堆：支持 instancing 时每 1023 个一次画完，不支持时一个一个画。</summary>
        void DrawMany(Mesh m, List<Matrix4x4> list, Color c)
        {
            if (list.Count == 0 || m == null || lit == null) return;
            if (!SystemInfo.supportsInstancing || !lit.enableInstancing) { foreach (var trs in list) DrawRaw(m, lit, trs, c); return; }
            mpb.SetColor(BaseColor, c); mpb.SetColor(ColorId, c);
            for (int at = 0; at < list.Count; at += 1023)
            {
                int k = Mathf.Min(1023, list.Count - at);
                if (instBuf.Length < k) instBuf = new Matrix4x4[1023];
                list.CopyTo(at, instBuf, 0, k);
                if (lensMode == LensOut) for (int i = 0; i < k; i++) Lensed(m, ref instBuf[i], c);   // 成批画的（方块体）都在屋外：往外看时跟着缩小
                Graphics.DrawMeshInstanced(m, 0, lit, instBuf, k, mpb, ShadowCastingMode.Off, false, 0, OnlyFor);
            }
        }

        /// <summary>每一帧由宿主写入：相机的朝向（头顶的条正对着它），和看的人自己的阵营（分己方、敌方的颜色；观战时是 -1）。</summary>
        public Quaternion BarFacing = Quaternion.identity;
        public int ViewerFaction = -1;
        public const float ChiefBarAbove = 0.95f, ChiefBarWidth = 2.0f, ChiefNameAbove = 0.55f;   // 没巨大化的首领头顶血条的高度与宽度；变身的读条紧贴在它下面、一样宽（ARC-R486）
        static readonly Color BarFriendly = new Color(0.35f, 0.85f, 0.4f), BarHostile = new Color(0.92f, 0.3f, 0.3f), BarBack = new Color(0.1f, 0.1f, 0.1f);

        /// <summary>
        /// 头顶的护盾条（UI-03、UI-04，用户 2026-12-11 21:37）：己方绿色、敌方红色；永远正对相机（一块跟着相机转的薄片，不是固定朝向的方块）。
        /// 玩家、机器人、怪物、运输船共用这一个画法。at 是条的中心，width 是满条的宽度（米）。
        /// </summary>
        void DrawBar(Vector3 at, float width, float v01, int faction)
        {
            float w = Mathf.Max(0.02f, width * Mathf.Clamp01(v01));
            Draw(box, unlit, Matrix4x4.TRS(at, BarFacing, new Vector3(width, 0.10f, 0.01f)), BarBack);
            // 填充靠左对齐，比底板朝相机近一点
            Vector3 fill = at + BarFacing * new Vector3(-(width - w) * 0.5f, 0f, -0.02f);
            Draw(box, unlit, Matrix4x4.TRS(fill, BarFacing, new Vector3(w, 0.13f, 0.01f)), faction == ViewerFaction ? BarFriendly : BarHostile);
        }

        /// <summary>
        /// 机器人与怪物的占位画法（等美术定稿）：一个带朝向的方块加护盾条。机器人用阵营色（偏灰），远程的比近战的高；怪物用紫色。
        /// </summary>
        public void DrawUnit(Vector3 p, float facing, EntityKind kind, int faction, int unit, float shield01, float radius)
        {
            bool ship = unit == MatchRuleSet.UnitShip;          // 运输船（战术小队，SQD-03）：用阵营色，画得高一些。占位，等美术
            bool monster = kind == EntityKind.Monster && !ship;
            Color body = monster ? new Color(0.62f, 0.30f, 0.78f) : Color.Lerp(FactionColor(faction), new Color(0.5f, 0.5f, 0.5f), 0.35f);
            float d = radius * 2f, h = ship ? 3f : monster ? 1.2f : unit == MatchRuleSet.UnitRobotRanged ? 1.6f : 1.3f;
            float wide = d; // 身体的横向宽度（飞行怪物是扁的）
            bool crest = false;
            // PvE 的土著与能源动物：各有一个占位的形状与颜色，一眼分得出（等美术定稿）
            if (unit == MatchRuleSet.UnitNativeFlyer) { body = new Color(0.45f, 0.75f, 0.95f); h = 0.5f; wide = d * 1.6f; }
            else if (unit == MatchRuleSet.UnitNativeShooter) { body = new Color(0.85f, 0.45f, 0.75f); h = 1.7f; d *= 0.7f; wide = d; }
            else if (unit == MatchRuleSet.UnitNativeElite) { body = new Color(0.95f, 0.75f, 0.2f); h = 3.6f; }
            else if (unit == MatchRuleSet.UnitNativeBoss) { body = new Color(0.75f, 0.18f, 0.18f); h = 3.6f; crest = true; }   // 没巨大化的首领：和精英一样大，红色、带头冠（ARC-R459，占位）
            else if (unit == MatchRuleSet.UnitNativeBossGiant) { body = new Color(0.75f, 0.18f, 0.18f); h = 9f; d = radius * 1.2f; wide = d; }
            else if (unit == MatchRuleSet.UnitAnimalLow) { body = new Color(0.3f, 0.85f, 0.55f); h = 0.9f; }
            else if (unit == MatchRuleSet.UnitAnimalHigh) { body = new Color(1f, 0.85f, 0.3f); h = 1.2f; }
            float yaw = -facing * Mathf.Rad2Deg;
            Draw(box, lit, Trs(p + Vector3.up * (h * 0.5f), yaw, new Vector3(d, h, wide)), body);
            // 朝向：正面伸出的一小块
            Draw(box, lit, Trs(p + Vector3.up * (h * 0.7f), yaw, Vector3.one) * Matrix4x4.TRS(new Vector3(radius, 0, 0), Quaternion.identity, new Vector3(d * 0.5f, 0.18f, 0.18f)), new Color(0.14f, 0.15f, 0.18f));
            if (crest) Draw(box, lit, Trs(p + Vector3.up * (h + 0.3f), yaw, new Vector3(d * 0.25f, 0.6f, d * 0.9f)), new Color(0.95f, 0.78f, 0.2f));   // 头冠
            if (shield01 >= 0f) DrawBar(p + Vector3.up * (h + (crest ? ChiefBarAbove : 0.35f)), crest ? ChiefBarWidth : 1.0f, shield01, faction);   // 小于 0：不画血条（展示位上的模特，TPL-R50）
        }

        /// <summary>
        /// 蓝图搭的载具（ARC-R229）：按零件一块一块画（零件的位置相对车底中心，+x 朝车头），跟着车头转。颜色按零件的种类，占位（美术以后再说，R238）。
        /// 贴地在干活的移动组件让它动起来（ARC-R232“至少从外部能看到这个贴地组件在动”）放在 V1d。shield01 小于 0 时不画血条。
        /// </summary>
        public void DrawVehicle(Vector3 p, float facing, Blueprint bp, int faction, float shield01) { DrawVehicle(p, facing, bp, faction, shield01, null, 0f, 0f); }

        /// <summary>
        /// 同上；working 不为 null 时，在干活的移动组件动起来（ARC-R232“至少从外部能看到这个贴地组件在动”，ARC-R289；占位画法）：
        /// 轮子按走过的路程 travel 绕轴转（多画一根深色的辐条看得出转）、步足一条一条地抬起放下、履带上一块深色的履齿往后走、浮空器一明一暗。time 是秒。
        /// </summary>
        public void DrawVehicle(Vector3 p, float facing, Blueprint bp, int faction, float shield01, bool[] working, float travel, float time) { DrawVehicle(p, facing, bp, faction, shield01, working, travel, time, Matrix4x4.identity); }

        /// <summary>同上；tilt：车身在车头坐标里怎么歪（翻倒的车，STN-R96：转到倒向、抬到贴地的那一面上；正着是单位矩阵）。</summary>
        public void DrawVehicle(Vector3 p, float facing, Blueprint bp, int faction, float shield01, bool[] working, float travel, float time, Matrix4x4 tilt)
        {
            var at = Matrix4x4.TRS(p, Quaternion.Euler(0f, -facing * Mathf.Rad2Deg, 0f), Vector3.one) * tilt;
            float top = 0f;
            for (int i = 0; i < bp.Parts.Length; i++)
            {
                var part = bp.Parts[i];
                var c = VehiclePartCol[Mathf.Clamp((int)part.Vehicle, 0, VehiclePartCol.Length - 1)];
                if (part.Vehicle == VehicleKind.Body) c = Color.Lerp(c, FactionColor(faction), 0.3f);
                bool on = working != null && i < working.Length && working[i];
                var m = at * PartMatrix(part);
                if (on && part.Vehicle == VehicleKind.Leg) m = Matrix4x4.Translate(Vector3.up * (0.25f * Mathf.Max(0f, Mathf.Sin(travel * 2.5f + i * Mathf.PI)))) * m;   // 两两交替地抬起
                if (on && part.Vehicle == VehicleKind.Hover) c = Color.Lerp(c, Color.white, 0.35f * (0.5f + 0.5f * Mathf.Sin(time * 8f + i)));
                if (on && part.Vehicle == VehicleKind.Wheel)
                {
                    var spin = Matrix4x4.Rotate(Quaternion.Euler(0f, 0f, -travel / Mathf.Max(0.05f, part.Half.Y) * Mathf.Rad2Deg));
                    Draw(cyl, lit, m * spin * WheelTurn, c);
                    Draw(box, lit, m * spin * Matrix4x4.Scale(new Vector3(1.02f, 0.18f, 1.04f)), new Color(0.45f, 0.45f, 0.45f));
                    top = Mathf.Max(top, part.Pos.Y + VehicleEditor.Extent(part, new Vec3(0f, 1f, 0f)));
                    continue;
                }
                Draw(PartMesh(part), lit, m * PartTurn(part), c);
                if (on && part.Vehicle == VehicleKind.Track)
                {
                    float u = 0.5f - Mathf.Repeat(travel / Mathf.Max(0.1f, 2f * part.Half.X), 1f);   // 上面那一截往后走
                    Draw(box, lit, m * Matrix4x4.Translate(new Vector3(u, 0.5f, 0f)) * Matrix4x4.Scale(new Vector3(0.08f, 0.12f, 1.04f)), new Color(0.45f, 0.42f, 0.38f));
                }
                top = Mathf.Max(top, part.Pos.Y + VehicleEditor.Extent(part, new Vec3(0f, 1f, 0f)));
            }
            if (shield01 >= 0f) DrawBar(p + Vector3.up * (top + 0.4f), 1.2f, shield01, faction);
        }

        /// <summary>
        /// 零件画成什么形状（Unity 查看 r574：轮子画成黑色小方块）：轮子是圆柱（轴沿零件自己的 z，和转动的轴一样），别的是方块。
        /// 只是画法；撞上去、定型还是零件的外包方块（ARC-R228、R248）。PartShape = PartMatrix 再转到形状自己的朝向。
        /// </summary>
        Mesh PartMesh(BlueprintPart part) { return part.Vehicle == VehicleKind.Wheel && part.Class == PartClass.Vehicle ? cyl : box; }
        static Matrix4x4 PartTurn(BlueprintPart part) { return part.Vehicle == VehicleKind.Wheel && part.Class == PartClass.Vehicle ? WheelTurn : Matrix4x4.identity; }
        static Matrix4x4 PartShape(BlueprintPart part) { return PartMatrix(part) * PartTurn(part); }
        static readonly Matrix4x4 WheelTurn = Matrix4x4.Rotate(Quaternion.Euler(90f, 0f, 0f));   // 圆柱的轴（y）转到零件的 z

        /// <summary>一个零件在车自己的坐标里的摆放（位置、三轴转过的朝向、大小）：朝向与模拟定型用的是同一个 Solid.Turned，画出来和撞上去的是同一个形状。</summary>
        static Matrix4x4 PartMatrix(BlueprintPart part)
        {
            var s = Solid.Of(part);
            var m = Matrix4x4.identity;
            m.SetColumn(0, new Vector4(s.AxisX.X, s.AxisX.Y, s.AxisX.Z, 0f) * (2f * part.Half.X));
            m.SetColumn(1, new Vector4(s.AxisY.X, s.AxisY.Y, s.AxisY.Z, 0f) * (2f * part.Half.Y));
            m.SetColumn(2, new Vector4(s.AxisZ.X, s.AxisZ.Y, s.AxisZ.Z, 0f) * (2f * part.Half.Z));
            m.SetColumn(3, new Vector4(part.Pos.X, part.Pos.Y, part.Pos.Z, 1f));
            return m;
        }

        /// <summary>
        /// 正在组装的载具（ARC-R258“给一个组装动画，10秒后可以使用”）：零件一个一个从上面落下来装上（按蓝图里的先后），没装上的画成半透明的虚影；
        /// 下面一圈转着的光点，表示还在组装。t 是组装到几成（0 到 1），time 是秒（转圈用）。占位画法。
        /// </summary>
        public void DrawVehicleAssembling(Vector3 p, float facing, Blueprint bp, int faction, float t, float time)
        {
            var at = Matrix4x4.TRS(p, Quaternion.Euler(0f, -facing * Mathf.Rad2Deg, 0f), Vector3.one);
            int n = bp.Parts.Length;
            for (int k = 0; k < n; k++)
            {
                var part = bp.Parts[k];
                var c = VehiclePartCol[Mathf.Clamp((int)part.Vehicle, 0, VehiclePartCol.Length - 1)];
                if (part.Vehicle == VehicleKind.Body) c = Color.Lerp(c, FactionColor(faction), 0.3f);
                // 第 k 件在 [k/n, (k+1)/n] 这段时间里（压到前 85%，最后一段整辆亮一下）从 5 米高落到位
                float s0 = 0.85f * k / n, s1 = 0.85f * (k + 1) / n, f = Mathf.Clamp01((t - s0) / Mathf.Max(1e-4f, s1 - s0));
                if (f <= 0f) { float keep = Alpha; Alpha = 0.18f; Draw(PartMesh(part), lit, at * PartShape(part), c); Alpha = keep; continue; }
                float drop = (1f - f) * (1f - f) * 5f;
                Draw(PartMesh(part), lit, Matrix4x4.Translate(Vector3.up * drop) * at * PartShape(part), f < 1f ? Color.Lerp(Color.white, c, f) : c);
            }
            for (int k = 0; k < 8; k++)
            {
                float a = time * 3f + k * Mathf.PI / 4f;
                Draw(box, unlit, Matrix4x4.TRS(p + new Vector3(Mathf.Cos(a) * 2.2f, 0.15f, Mathf.Sin(a) * 2.2f), Quaternion.identity, Vector3.one * 0.18f), new Color(1f, 0.85f, 0.3f));
            }
        }

        /// <summary>
        /// 载具编辑器（V1c）：地面一块板加格子线、每个零件（选中的亮一点）、拿在手上的那一件会落在哪（半透明；ok 为假时是红的：放不下）。占位画法。
        /// </summary>
        /// <param name="plotHalf">堡垒模式（ARC-R299）：堡垒地块的半边长，地上画出地块的边；0 是载具（地上画车头朝向的箭头）。</param>
        public void DrawVehicleEditor(System.Collections.Generic.List<BlueprintPart> parts, int selected, bool hasGhost, BlueprintPart ghost, float plotHalf = 0f)
        {
            int g = plotHalf > 0f ? Mathf.CeilToInt(plotHalf) + 4 : 12;
            DrawRaw(box, lit, Matrix4x4.TRS(new Vector3(0f, -0.05f, 0f), Quaternion.identity, new Vector3(g * 2f, 0.1f, g * 2f)), new Color(0.32f, 0.34f, 0.36f));
            int step = plotHalf > 0f ? 2 : 1;
            for (int k = -g; k <= g; k += step)
            {
                Color line = k % 4 == 0 ? new Color(0.45f, 0.47f, 0.5f) : new Color(0.38f, 0.4f, 0.42f);
                DrawRaw(box, unlit, Matrix4x4.TRS(new Vector3(k, 0.002f, 0f), Quaternion.identity, new Vector3(0.02f, 0.004f, g * 2f)), line);
                DrawRaw(box, unlit, Matrix4x4.TRS(new Vector3(0f, 0.002f, k), Quaternion.identity, new Vector3(g * 2f, 0.004f, 0.02f)), line);
            }
            if (plotHalf > 0f)
            {
                // 内置那一座的大小（自己搭的可以更大，STN-R126.1）；中间一个小方块是堡垒的中心
                Color edge = new Color(0.95f, 0.8f, 0.3f);
                for (int sgn = -1; sgn <= 1; sgn += 2)
                {
                    DrawRaw(box, unlit, Matrix4x4.TRS(new Vector3(sgn * plotHalf, 0.01f, 0f), Quaternion.identity, new Vector3(0.2f, 0.01f, plotHalf * 2f)), edge);
                    DrawRaw(box, unlit, Matrix4x4.TRS(new Vector3(0f, 0.01f, sgn * plotHalf), Quaternion.identity, new Vector3(plotHalf * 2f, 0.01f, 0.2f)), edge);
                }
                DrawRaw(box, unlit, Matrix4x4.TRS(new Vector3(0f, 0.01f, 0f), Quaternion.identity, new Vector3(0.6f, 0.01f, 0.6f)), edge);
            }
            else
            {
                // 车头朝 +x（开起来的时候朝前的那一边）：地上一个箭头
                DrawRaw(box, unlit, Matrix4x4.TRS(new Vector3(9f, 0.01f, 0f), Quaternion.identity, new Vector3(3f, 0.01f, 0.25f)), new Color(0.95f, 0.8f, 0.3f));
                DrawRaw(box, unlit, Matrix4x4.TRS(new Vector3(10.3f, 0.01f, 0f), Quaternion.Euler(0f, 45f, 0f), new Vector3(0.8f, 0.01f, 0.8f)), new Color(0.95f, 0.8f, 0.3f));
            }
            for (int i = 0; i < parts.Count; i++)
            {
                var c = PartColor(parts[i]);
                if (i == selected) c = Color.Lerp(c, new Color(1f, 0.95f, 0.5f), 0.55f);
                DrawRaw(PartMesh(parts[i]), lit, PartShape(parts[i]), c);
                if (plotHalf > 0f) DrawDoorSpot(parts[i], Matrix4x4.identity, DrawRaw);
            }
            if (hasGhost)
            {
                float keep = Alpha; Alpha = 0.45f;
                DrawRaw(PartMesh(ghost), lit, PartShape(ghost), PartColor(ghost));
                Alpha = keep;
            }
        }

        /// <summary>编辑器里的堡垒（默认的数值，和规则集一样）：设施门口那一块多大。</summary>
        static readonly FortRules EditorFort = new FortRules();

        /// <summary>
        /// 编辑器、拼装台上画出载具车间门口的车位、机器人车间门口的展示位（TPL-R44、R50：别的零件不能压它们，FortParking）：地上一块淡色的方块，四边描黄边。
        /// </summary>
        void DrawDoorSpot(BlueprintPart p, Matrix4x4 at0, System.Action<Mesh, Material, Matrix4x4, Color> draw)
        {
            if (p.Class != PartClass.Facility || (p.Kind != FacilityKind.VehicleWorkshop && p.Kind != FacilityKind.Workshop)) return;
            var b = Solid.Of(p);
            FortParking.Spot s;
            if (!FortParking.SpotOf(b, -1, FortParking.SizeOf(p.Kind, EditorFort), out s)) return;
            float y = b.Min.Y + 0.02f, yaw = -Mathf.Atan2(s.Out.Z, s.Out.X) * Mathf.Rad2Deg, side = s.Half * 2f;
            var rot = Quaternion.Euler(0f, yaw, 0f);
            var at = new Vector3(s.Centre.X, y, s.Centre.Z);
            draw(box, unlit, at0 * Matrix4x4.TRS(at, rot, new Vector3(side, 0.01f, side)), p.Kind == FacilityKind.VehicleWorkshop ? new Color(0.42f, 0.5f, 0.56f) : new Color(0.52f, 0.46f, 0.4f));
            Color edge = new Color(0.95f, 0.8f, 0.3f);
            for (int k = 0; k < 4; k++)
            {
                var r2 = rot * Quaternion.Euler(0f, 90f * k, 0f);
                draw(box, unlit, at0 * Matrix4x4.TRS(at + r2 * new Vector3(s.Half, 0.005f, 0f), r2, new Vector3(0.12f, 0.012f, side)), edge);
            }
        }

        /// <summary>
        /// 一跃入舱的人（ARC-R241，夸张搞笑）：一个身体加一个头，绕横轴翻跟头（spin 度），squash 小于 1 时被压扁、横向变胖。占位画法。
        /// </summary>
        public void DrawLeaper(Vector3 p, float yawDeg, float spinDeg, float squash, int faction)
        {
            var at = Matrix4x4.TRS(p + Vector3.up * 0.8f, Quaternion.Euler(0f, yawDeg, 0f) * Quaternion.Euler(spinDeg, 0f, 0f), new Vector3(1f / Mathf.Sqrt(squash), squash, 1f / Mathf.Sqrt(squash)));
            Draw(box, lit, at * Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(0.6f, 1.1f, 0.45f)), FactionColor(faction));
            Draw(box, lit, at * Matrix4x4.TRS(new Vector3(0f, 0.8f, 0f), Quaternion.identity, new Vector3(0.45f, 0.45f, 0.45f)), new Color(0.95f, 0.85f, 0.7f));
            // 张开的四肢：两只手两条腿，伸得老长
            for (int side = -1; side <= 1; side += 2)
            {
                Draw(box, lit, at * Matrix4x4.TRS(new Vector3(side * 0.55f, 0.35f, 0f), Quaternion.Euler(0f, 0f, side * 50f), new Vector3(0.18f, 0.8f, 0.18f)), FactionColor(faction));
                Draw(box, lit, at * Matrix4x4.TRS(new Vector3(side * 0.25f, -0.8f, 0f), Quaternion.Euler(0f, 0f, side * 25f), new Vector3(0.2f, 0.8f, 0.2f)), new Color(0.2f, 0.2f, 0.24f));
            }
        }

        /// <summary>
        /// 蓝图试验场拼装台上的东西（STN-R61、R86.1；P0cApp.Assembly.cs）：origin 是台面正中（地面坐标 + 高度），零件按拼的东西自己的坐标摆上去，画成多大、哪一点在正中看 fit（AssemblySpot.Fit）。
        /// 手上拿着的那一件画成半透明的：拼得上是原色，拼不上偏红。lift 是被选中要拿下来的那一件（亮一点；-1 没有）。hand 不是 null 时在手的位置画一个小方块。
        /// </summary>
        public void DrawAssembly(Vector3 origin, AssemblyFit fit, System.Collections.Generic.List<BlueprintPart> parts, bool held, BlueprintPart heldPart, bool heldFits, int lift, Vec3? hand)
        {
            var at = PadMatrix(origin, fit);
            for (int i = 0; i < parts.Count; i++)
            {
                var c = PartColor(parts[i]);
                if (i == lift) c = Color.Lerp(c, new Color(1f, 0.95f, 0.5f), 0.55f);
                Draw(PartMesh(parts[i]), lit, at * PartShape(parts[i]), c);
                if (parts[i].Class == PartClass.Facility) DrawDoorSpot(parts[i], at, Draw);   // 车位、展示位（建筑）：这里要空着
            }
            if (held)
            {
                float keep = Alpha; Alpha = 0.5f;
                var c = PartColor(heldPart); if (!heldFits) c = Color.Lerp(c, new Color(1f, 0.3f, 0.25f), 0.6f);
                Draw(PartMesh(heldPart), lit, at * PartShape(heldPart), c);
                DrawDoorSpot(heldPart, at, Draw);
                Alpha = keep;
            }
            if (hand.HasValue) Draw(box, unlit, Matrix4x4.TRS(at.MultiplyPoint3x4(V3v(hand.Value)), Quaternion.identity, Vector3.one * 0.12f), new Color(0.95f, 0.85f, 0.3f));
        }

        /// <summary>产区里还没粘在地上的一座（零件已经在产区的坐标里）：半透明；bad：粘不下去，偏红。</summary>
        public void DrawLoose(System.Collections.Generic.List<BlueprintPart> parts, AssemblyFit fit, float alpha, bool bad)
        {
            float keep = Alpha; Alpha = alpha; var at = PadMatrix(Vector3.zero, fit);
            for (int i = 0; i < parts.Count; i++)
            {
                var c = PartColor(parts[i]); if (bad) c = Color.Lerp(c, new Color(1f, 0.3f, 0.25f), 0.6f);
                Draw(PartMesh(parts[i]), lit, at * PartShape(parts[i]), c);
            }
            Alpha = keep;
        }

        /// <summary>拼的东西自己的坐标到台面上（AssemblyFit 说缩多少、哪一点在正中）。</summary>
        static Matrix4x4 PadMatrix(Vector3 origin, AssemblyFit fit) { return Matrix4x4.Translate(origin) * Matrix4x4.Scale(Vector3.one * fit.Scale) * Matrix4x4.Translate(new Vector3(-fit.Mid.X, 0f, -fit.Mid.Z)); }

        /// <summary>台上多画一个方块（一件家具，VehicleEditor.FurnitureBox）。</summary>
        public void DrawAssemblyBox(Vector3 origin, AssemblyFit fit, BlueprintPart p, Color c, float alpha)
        {
            float keep = Alpha; Alpha = alpha;
            Draw(box, lit, PadMatrix(origin, fit) * PartShape(p), c);
            Alpha = keep;
        }
    }
}
