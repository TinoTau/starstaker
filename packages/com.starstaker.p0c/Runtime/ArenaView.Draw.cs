// 画面：单位、堡垒等的绘制（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：Draw、DrawLevel、SetMechFrame、DrawUpright、DrawRaw、Trs、DrawWorld、Ease、Limb、DrawPlayer
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using StarStaker.Sim;

namespace StarStaker.P0c
{
    public sealed partial class ArenaView
    {
        // ------------------------------------------------------------------ 绘制
        /// <summary>trs 是“地面坐标 + 高度”里的摆放；壳体上换到真实空间：位置弯到内壁上，朝向跟着当地的“上”。</summary>
        void Draw(Mesh m, Material mat, Matrix4x4 trs, Color c)
        {
            if (ShapeOf(drawRoom).Shell)
            {
                Vector3 p = trs.GetColumn(3);
                Matrix4x4 rs = trs; rs.SetColumn(3, new Vector4(0, 0, 0, 1));
                trs = Matrix4x4.TRS(ToWorld(drawRoom, p), FrameRot(drawRoom, p), Vector3.one) * rs;
            }
            DrawRaw(m, mat, trs, c);
        }

        /// <summary>关卡里写的东西（方块体、机关、起终点、编辑器）：关卡坐标就是画面坐标（RoomTable.World 让所有房间画在关卡空间里），不按房间换算。</summary>
        void DrawLevel(Mesh m, Material mat, Matrix4x4 trs, Color c) { DrawRaw(m, mat, mechFrame * trs, c); }

        /// <summary>
        /// 画机关时的“立着”：机关在星球、壳房间里时，它的标记绕它那一点转到球面那一处的上（ARC-R167）；平的房间是单位矩阵（画法与原来相同）。
        /// 每件机关的标记照旧按关卡坐标写（以关卡的上为上），由这一处统一转过去，不必每种机关各写一套。
        /// </summary>
        Matrix4x4 mechFrame = Matrix4x4.identity;

        /// <summary>第 k 件机关挪到 q（写在它自己的坐标系里）那一处立着：和模拟里它的坐标系同一套轴，带着它自己的水平朝向（STN-R153.3）。</summary>
        void SetMechFrame(int k, Vec3 q)
        {
            mechFrame = Matrix4x4.identity; V3 up, e2; if (!terrain.ViewAxes(k, q, out up, out e2)) return;
            Vector3 a = V3v(terrain.ViewToLevel(k, q));
            mechFrame = Matrix4x4.Translate(a) * Matrix4x4.Rotate(Quaternion.LookRotation(U3(e2), U3(up))) * Matrix4x4.Translate(-a);
        }

        void SetMechFrame(Vec3 at)
        {
            mechFrame = Matrix4x4.identity;
            if (terrain == null) return;
            int room; V3 e1, up, e2;
            terrain.MechAxes(at, out room, out e1, out up, out e2);   // 与模拟里机关的坐标系同一套轴（关卡 X → 长边方向，Y → 上，Z → 宽边方向）
            if (terrain.LevelSpace(room)) return;
            Vector3 a = new Vector3(at.X, at.Y, at.Z);
            mechFrame = Matrix4x4.Translate(a) * Matrix4x4.Rotate(Quaternion.LookRotation(U3(e2), U3(up))) * Matrix4x4.Translate(-a);
        }

        /// <summary>
        /// 关卡里写在一点上、要“立着”的标记（检查点、终点、传送装置的两头）：画在 at（关卡坐标就是画面坐标），按那里的“上”立着——
        /// 平的房间是关卡的上；星球、壳房间是球面那一处的上（ARC-R165）。local 是标记自己的摆放（以 at 为原点、y 朝上）。
        /// </summary>
        void DrawUpright(Mesh m, Material mat, Vec3 at, Matrix4x4 local, Color c)
        {
            Quaternion up = Quaternion.identity;
            if (terrain != null)
            {
                var spot = terrain.Rooms.ToRoom(at);
                if (!terrain.LevelSpace(spot.Room)) up = FrameRot(spot.Room, new Vector3(spot.Pos.X, spot.Y, spot.Pos.Z));
            }
            DrawRaw(m, mat, Matrix4x4.TRS(new Vector3(at.X, at.Y, at.Z), up, Vector3.one) * local, c);
        }

        /// <summary>只画给这一台镜头（null：所有镜头）。停车场菜单的模型图用它画进一张图里（TPL-R48、R49）。</summary>
        public Camera OnlyFor;

        void DrawRaw(Mesh m, Material mat, Matrix4x4 trs, Color c)
        {
            if (m == null || mat == null) return;
            if (modelFrame.HasValue) trs = modelFrame.Value * trs;   // 台子上的缩小模型（DrawLevelModel）
            if (Lensed(m, ref trs, c)) return;
            if (Alpha < 1f && ghost != null) { mat = ghost; c.a *= Alpha; }
            mpb.SetColor(BaseColor, c); mpb.SetColor(ColorId, c);
            Graphics.DrawMesh(m, trs, mat, 0, OnlyFor, 0, mpb, ShadowCastingMode.Off, false);
        }

        static Matrix4x4 Trs(Vector3 p, float yawDeg, Vector3 s) { return Matrix4x4.TRS(p, Quaternion.Euler(0, yawDeg, 0), s); }

        public void DrawWorld()
        {
            drawRoom = Room;
            // 关卡坐标里的地面、格子墙、高度场（平的房间、圆筒、0 号房间外面）：人在球面房间里时不画（只画所在的房间）
            bool level = AllRooms || terrain == null || terrain.LevelSpace(Room);
            if (level) DrawRaw(floor, lit, Matrix4x4.identity, FloorCol);
            if (terrain != null && terrain.CurvedVersion != curvedSeen) RebuildBentBlocks();
            for (int i = 0; i < sphereFloors.Count; i++)
            {
                if (OtherRoom(sphereFloors[i].Room)) continue;   // 别的房间不画
                DrawRaw(sphereFloors[i].Dark, lit, Matrix4x4.identity, FloorCol);
                DrawRaw(sphereFloors[i].Light, lit, Matrix4x4.identity, FloorCol * 1.25f);
                DrawRaw(sphereFloors[i].Blocks, lit, Matrix4x4.identity, WallCol);
            }
            if (level)
            {
                for (int i = 0; i < land.Length; i++) DrawRaw(land[i], lit, Matrix4x4.identity, landCol[i]);
                DrawRaw(walls, lit, Matrix4x4.identity, WallCol);
                DrawRaw(rim, lit, Matrix4x4.identity, RimCol);
            }
            for (int i = 0; i < zones.Count; i++)
            {
                var z = zones[i];
                if ((z.Flags & ZoneFlags.SafeZone) == 0 || z.Room != Room) continue; // 别的房间里的安全区不画
                Color c = FactionColor(z.Owner); c.a = 0.28f;
                if (z.Radius > 0f)
                {
                    // 圆形安全区：一个贴着地面的圆片
                    Draw(disc, fx, Trs(new Vector3(z.Center.X, 0.15f, z.Center.Z), 0, new Vector3(z.Radius * 2f, 1f, z.Radius * 2f)), c);
                    continue;
                }
                if (Shape.Shell)
                {
                    // 内壁是弯的：一格一格地铺
                    for (int zx = (int)z.Min.X; zx < (int)z.Max.X; zx++)
                        for (int zz = (int)z.Min.Z; zz < (int)z.Max.Z; zz++)
                            Draw(box, fx, Trs(new Vector3(zx + 0.5f, 0.03f, zz + 0.5f), 0, new Vector3(1f, 0.02f, 1f)), c);
                    continue;
                }
                var center = new Vector3((z.Min.X + z.Max.X) * 0.5f, 0.03f, (z.Min.Z + z.Max.Z) * 0.5f);
                Draw(box, fx, Trs(center, 0, new Vector3(z.Max.X - z.Min.X, 0.02f, z.Max.Z - z.Min.Z)), c);
            }
        }

        /// <summary>简易人形的姿势。Wind01：前摇或蓄力的进度；Swing01：出手后从 1 落到 0；Move01：移动快慢；Phase：步伐相位。</summary>
        public struct Pose { public float Wind01, Swing01, Move01, Phase, Time; public bool Heavy, Stagger, Air; }

        static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        /// <summary>一段肢体：从 pivot 出发，沿当地的“下”伸出 len。</summary>
        void Limb(Matrix4x4 frame, Vector3 pivot, Quaternion rot, float len, float thick, Color c)
        {
            Draw(box, lit, frame * Matrix4x4.TRS(pivot, rot, Vector3.one) * Matrix4x4.TRS(new Vector3(0, -len * 0.5f, 0), Quaternion.identity, new Vector3(thick, len, thick)), c);
        }

        /// <summary>
        /// 占位用的简易人形（ART-20）：头、躯干、背包、两臂、两腿和手里的武器，全部用方块拼成，动作按状态现算。
        /// 能看出走路、前摇（蓄力）、出手、后摇、闪避、硬直。等正式美术资源做出来后整体替换。
        /// facing 为模拟里的弧度（X 轴为 0，朝 +Z 增大）。人形自己的坐标：+X 朝前，+Y 朝上，-Z 是右手一侧。
        /// </summary>
        /// <summary>人形整个画多大（1 是原样）。躲在指挥室里的人变小（ARC-R371）：画之前设，画完放回 1。</summary>
        public float BodySize = 1f;
        public void DrawPlayer(Vector3 p, float facing, int faction, int unit, bool golden, bool safe, bool dodging, float shield01, bool self, float radius, Pose pose)
        {
            Color body = FactionColor(faction);
            if (dodging) body = Color.Lerp(body, Color.white, 0.75f);
            Color limb = Color.Lerp(body, Color.white, 0.45f), dark = new Color(0.14f, 0.15f, 0.18f);
            float yaw = -facing * Mathf.Rad2Deg;
            float d = radius * 2f;
            bool hammer = unit == MatchRuleSet.UnitHammer, sword = unit == MatchRuleSet.UnitSword, melee = hammer || sword;
            float wd = pose.Wind01, t = pose.Swing01;

            // ---- 由状态决定姿势：持武器手臂抬多高（0 垂下，90 平举向前，180 举过头顶）、往哪边摆，躯干前倾与扭转 ----
            float armA, armYaw = 0f, lean = 0f, twist = 0f, crouch = 0f;
            if (melee && pose.Heavy)
            {
                // 重击：举过头顶再砸下来。锤的蓄力就是慢慢举高
                float top = hammer ? 200f : 185f;
                armA = 80f;
                if (wd > 0f) { armA = Mathf.Lerp(80f, top, Ease(wd)); lean = -14f * Ease(wd); }
                if (t > 0f) { armA = Mathf.Lerp(30f, top, t * t); lean = Mathf.Lerp(24f, -14f, t); }
            }
            else if (melee)
            {
                // 轻击：先拉到身体右后方，再横扫到左边
                armA = 78f; armYaw = 30f;
                if (wd > 0f) { armYaw = Mathf.Lerp(30f, 120f, Ease(wd)); twist = 35f * Ease(wd); }
                if (t > 0f) { armYaw = Mathf.Lerp(-80f, 120f, t * t); twist = Mathf.Lerp(-30f, 35f, t); lean = 10f * (1f - t); }
            }
            else
            {
                // 枪：平时斜端着，前摇是抬枪瞄准，出手后枪口上跳
                armA = unit == MatchRuleSet.UnitGrenade ? 84f : 72f;
                if (wd > 0f) { armA = Mathf.Lerp(armA - 18f, 92f, Ease(wd)); lean = -5f * wd; }
                if (t > 0f) { armA = 92f + 24f * t; lean = -9f * t; }
            }
            float legA = Mathf.Sin(pose.Phase) * 38f * pose.Move01, legB = -legA;
            float offA = melee ? -legA * 0.8f + 10f : 58f; // 另一只手：近战随步伐摆，持枪托着枪
            if (pose.Air) { legA = -22f; legB = 14f; }
            if (dodging) { lean = 42f; crouch = 0.22f; legA = 62f; legB = -48f; armA = 40f; armYaw = 0f; twist = 0f; }
            if (pose.Stagger)
            {
                // 硬直：后仰，手臂垂下来乱晃
                float wob = Mathf.Sin(pose.Time * 22f);
                lean = -22f + 4f * wob; twist = 8f * wob; armA = 18f + 14f * wob; armYaw = 0f; offA = 18f - 14f * wob; legA = 8f; legB = -8f;
            }

            Matrix4x4 root = Matrix4x4.TRS(p + Vector3.up * -crouch * BodySize, Quaternion.Euler(0, yaw, 0), Vector3.one * BodySize);
            float hip = 0.64f;
            Matrix4x4 torso = root * Matrix4x4.TRS(new Vector3(0, hip, 0), Quaternion.Euler(0, twist, 0) * Quaternion.AngleAxis(-lean, Vector3.forward), Vector3.one);
            // 腿
            Limb(root, new Vector3(0, hip, -0.13f), Quaternion.AngleAxis(legA, Vector3.forward), 0.62f, 0.19f, limb);
            Limb(root, new Vector3(0, hip, 0.13f), Quaternion.AngleAxis(legB, Vector3.forward), 0.62f, 0.19f, limb);
            // 躯干、背包、头（头大一些：四到五头身，ART-03）、面罩
            Draw(box, lit, torso * Matrix4x4.TRS(new Vector3(0, 0.30f, 0), Quaternion.identity, new Vector3(0.34f, 0.62f, 0.50f)), body);
            Draw(box, lit, torso * Matrix4x4.TRS(new Vector3(-0.23f, 0.34f, 0), Quaternion.identity, new Vector3(0.14f, 0.36f, 0.32f)), dark);
            float nod = pose.Stagger ? -18f : 0f;
            Matrix4x4 head = torso * Matrix4x4.TRS(new Vector3(0, 0.62f, 0), Quaternion.AngleAxis(-nod, Vector3.forward), Vector3.one);
            Draw(box, lit, head * Matrix4x4.TRS(new Vector3(0, 0.23f, 0), Quaternion.identity, new Vector3(0.44f, 0.44f, 0.46f)), limb);
            Draw(box, lit, head * Matrix4x4.TRS(new Vector3(0.20f, 0.24f, 0), Quaternion.identity, new Vector3(0.08f, 0.17f, 0.36f)), dark);
            // 手臂
            Quaternion armR = Quaternion.Euler(0, armYaw, 0) * Quaternion.AngleAxis(armA, Vector3.forward);
            Quaternion offR = hammer ? armR : Quaternion.AngleAxis(offA, Vector3.forward);
            Vector3 shR = new Vector3(0, 0.52f, -0.32f), shL = new Vector3(0, 0.52f, 0.32f);
            Limb(torso, shR, armR, 0.50f, 0.14f, limb);
            Limb(torso, shL, offR, 0.50f, 0.14f, limb);
            // 武器：握在右手里，顺着手臂的方向伸出去，所以手臂怎么挥武器就怎么挥
            Matrix4x4 hand = torso * Matrix4x4.TRS(shR, armR, Vector3.one) * Matrix4x4.Translate(new Vector3(0, -0.50f, 0));
            if (hammer)
            {
                Draw(box, lit, hand * Matrix4x4.TRS(new Vector3(0, -0.55f, 0), Quaternion.identity, new Vector3(0.09f, 1.3f, 0.09f)), new Color(0.35f, 0.25f, 0.18f));
                Draw(box, lit, hand * Matrix4x4.TRS(new Vector3(0, -1.25f, 0), Quaternion.identity, new Vector3(0.50f, 0.42f, 0.70f)), new Color(0.55f, 0.57f, 0.62f));
            }
            else if (sword) Draw(box, lit, hand * Matrix4x4.TRS(new Vector3(0, -0.72f, 0), Quaternion.identity, new Vector3(0.20f, 1.4f, 0.06f)), new Color(0.85f, 0.88f, 0.92f));
            else if (unit == MatchRuleSet.UnitLaser) Draw(box, lit, hand * Matrix4x4.TRS(new Vector3(0, -0.42f, 0), Quaternion.identity, new Vector3(0.10f, 1.1f, 0.10f)), new Color(0.35f, 0.9f, 1f));
            else if (unit == MatchRuleSet.UnitGrenade) Draw(box, lit, hand * Matrix4x4.TRS(new Vector3(0, -0.22f, 0), Quaternion.identity, new Vector3(0.26f, 0.62f, 0.26f)), new Color(0.25f, 0.3f, 0.2f));
            else Draw(box, lit, hand * Matrix4x4.TRS(new Vector3(0, -0.32f, 0), Quaternion.identity, new Vector3(0.13f, 0.9f, 0.13f)), dark);
            // 脚下的圈：自己是白色，金边是金色（ARE-07，阵营颜色保留在身体上）
            if (golden) Draw(disc, unlit, Trs(p + Vector3.up * 0.05f, 0, new Vector3(d * 2.4f, 1, d * 2.4f)), Gold);
            if (self) Draw(disc, unlit, Trs(p + Vector3.up * 0.04f, 0, new Vector3(d * 1.7f, 1, d * 1.7f)), new Color(1, 1, 1, 1));
            if (safe) { Color c = new Color(1f, 1f, 1f, 0.22f); Draw(cyl, fx, Trs(p + Vector3.up * 1.0f * BodySize, 0, new Vector3(d * 1.9f, 2.2f * BodySize, d * 1.9f)), c); }
            // 头顶的护盾条：自己的不画（在底部的黏土界面里已经有了），别人的照画（UI-01）
            if (!self && shield01 >= 0f) DrawBar(p + Vector3.up * 2.25f * BodySize, 1.2f * BodySize, shield01, faction);
        }
    }
}
