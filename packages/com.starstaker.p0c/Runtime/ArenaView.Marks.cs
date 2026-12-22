// 画面：降落伞、弹道、标记等小件（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：DrawChute、PartColor、DrawFort、DrawProjectile、DrawWindup、DrawStun、DrawBeam、DrawBlast、DrawOccluded……
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using StarStaker.Sim;

namespace StarStaker.P0c
{
    public sealed partial class ArenaView
    {
        /// <summary>降落伞（ARC-R245）：头顶上一块扁的伞面加四根伞绳。占位画法。</summary>
        public void DrawChute(Vector3 p, int faction)
        {
            Vector3 top = p + Vector3.up * 4f;
            Draw(box, lit, Matrix4x4.TRS(top, Quaternion.identity, new Vector3(3.2f, 0.35f, 3.2f)), Color.Lerp(FactionColor(faction), Color.white, 0.45f));
            for (int k = 0; k < 4; k++)
            {
                Vector3 corner = top + new Vector3((k & 1) == 0 ? -1.4f : 1.4f, -0.2f, (k & 2) == 0 ? -1.4f : 1.4f), hand = p + Vector3.up * 1.6f;
                Draw(box, unlit, Matrix4x4.TRS((corner + hand) * 0.5f, Quaternion.LookRotation(corner - hand), new Vector3(0.04f, 0.04f, (corner - hand).magnitude)), new Color(0.15f, 0.15f, 0.15f));
            }
        }

        // 占位颜色，按 VehicleKind：车身、驾驶座、轮子、步足、履带、浮空器、转动关节、伸缩
        /// <summary>零件的占位颜色（编辑器与对局里的堡垒同一份）：外墙蓝灰、门木色、功能设施按种类（Facilities.All）；载具零件、堡垒上的攻击组件和机构按种类。</summary>
        static Color PartColor(BlueprintPart p)
        {
            if (p.Class == PartClass.Wall) return new Color(0.55f, 0.62f, 0.68f);
            if (p.Class == PartClass.Door) return new Color(0.45f, 0.35f, 0.25f);   // 门：深一点的木色（占位）
            if (p.Class == PartClass.Facility) { var f = Facilities.Of(p.Kind); return new Color(f.R, f.G, f.B); }
            return VehiclePartCol[Mathf.Clamp((int)p.Vehicle, 0, VehiclePartCol.Length - 1)];
        }

        static readonly Color[] VehiclePartCol = { new Color(0.55f, 0.56f, 0.6f), new Color(0.3f, 0.45f, 0.75f), new Color(0.12f, 0.12f, 0.13f), new Color(0.4f, 0.36f, 0.3f), new Color(0.2f, 0.2f, 0.18f), new Color(0.35f, 0.8f, 0.9f), new Color(0.95f, 0.55f, 0.15f), new Color(0.9f, 0.75f, 0.2f), new Color(0.22f, 0.24f, 0.28f), new Color(0.85f, 0.25f, 0.65f), new Color(0.82f, 0.82f, 0.85f), new Color(0.55f, 0.45f, 0.3f), new Color(0.85f, 0.2f, 0.15f), new Color(0.75f, 0.9f, 0.95f), new Color(0.22f, 0.24f, 0.28f), new Color(0.3f, 0.95f, 0.45f) };   // 火炮、激光炮、锯齿、铁笼、火箭、风扇、摆动（同关节）、机器人核心（亮绿，占位）


        /// <summary>
        /// 堡垒的围墙（ARC-R40、R41）：每一栋外墙按它定型出来的方块体画（与挡人的是同一份数据）。
        /// 破损分四个阶段，由剩余耐久决定（BuildingHealth.Stage）：完好是墙的颜色；75%、50%、25% 以下逐级变深变红，表示露出了更多内部；
        /// 被摧毁的画成贴在地上的一层深色废墟，不挡路。**占位画法**：真正的“露出内部世界的贴图”“地基废墟”需要美术定。
        /// </summary>
        /// <param name="arm01">每栋上的攻击组件展开了几成（ARC-R300）；null（闲逛、没有对局）当作收着。收着的画成沉进它下面的墙里（占位画法，没有展开的动画）。</param>
        /// <param name="posed">机关此刻摆成的样子（FortMechanisms.Pose，ARC-R389 闲逛时自己来回动）；null 是都收着。只是画面：被机关带着的零件画在摆到的地方，挡人的还是原处。</param>
        public void DrawFort(StarStaker.Sim.Terrain t, float[] wall01, float[] arm01 = null, Blueprint posed = null, Matrix4x4[] tilt = null, Matrix4x4[] tumble = null, BuildingDown[] down = null, float[] build01 = null)
        {
            if (wall01 == null || t.Fort == null) return;
            var baked = t.Fort;
            for (int i = 0; i < baked.Solids.Items.Length; i++)
            {
                int w = baked.UnitOfSolid[i];
                if (w >= wall01.Length) continue;
                if (t.FortFloatGone(i)) continue;   // 被单独打掉的浮空组件（ARC-R409）
                var s = baked.Solids.Items[i];
                if (posed != null && !ReferenceEquals(posed.Parts, baked.Parts))
                {
                    var p0 = baked.Parts[i]; var p1 = posed.Parts[i];
                    if (p1.Pos.X != p0.Pos.X || p1.Pos.Y != p0.Pos.Y || p1.Pos.Z != p0.Pos.Z || p1.Yaw != p0.Yaw || p1.Pitch != p0.Pitch || p1.Roll != p0.Roll)
                        s = StarStaker.Sim.Solid.Turned(new Vec3(s.Centre.X + p1.Pos.X - p0.Pos.X, s.Centre.Y + p1.Pos.Y - p0.Pos.Y, s.Centre.Z + p1.Pos.Z - p0.Pos.Z), p1.Half, p1.Yaw, p1.Pitch, p1.Roll);
                }
                var rot = Quaternion.LookRotation(new Vector3(s.AxisZ.X, s.AxisZ.Y, s.AxisZ.Z), new Vector3(s.AxisY.X, s.AxisY.Y, s.AxisY.Z));
                int stage = BuildingHealth.Stage(wall01[w]);
                // 浮空组坠落的半路上歪着晃（只是画面，ARC-R48）：整组绕同一个中心转
                int lg = tilt != null ? baked.LiftGroup[i] : -1; var lean = lg >= 0 && lg < tilt.Length ? tilt[lg] : Matrix4x4.identity;
                if (tumble != null && i < tumble.Length && !tumble[i].isIdentity) lean = tumble[i];   // 正在滚落的设施（ARC-R434）：走它自己的那一路，不跟着整组晃
                bool arm = baked.Parts != null && i < baked.Parts.Length && Bake.IsAttachment(baked.Parts[i]);   // 攻击组件、门和机关：那一栋被毁时一起没了
                bool deploys = arm && VehicleSpec.IsArm(baked.Parts[i].Vehicle);   // 只有攻击组件收起、展开（ARC-R300）；门和机关对局里收着不动（R296）
                if (arm && stage == 4) continue;   // 墙上的攻击组件（ARC-R298）跟着那一栋一起没了，不留废墟
                if (stage == 4)
                {
                    // 废墟：同样的占地，高 0.2 米
                    Draw(box, lit, Matrix4x4.TRS(new Vector3(s.Centre.X, baked.Units[w].Min.Y + 0.1f, s.Centre.Z), rot, new Vector3(s.Half.X * 2f, 0.2f, s.Half.Z * 2f)), new Color(0.22f, 0.20f, 0.19f));
                    continue;
                }
                // 占位的颜色（PartColor，与编辑器同一份）；受损越重越偏红
                Color whole = baked.Parts != null && i < baked.Parts.Length ? PartColor(baked.Parts[i]) : new Color(0.55f, 0.62f, 0.68f);
                Color col = Color.Lerp(whole, new Color(0.70f, 0.28f, 0.22f), stage / 3f);
                // 还在建（当场建造，TPL-R15；占位画法）：脚手架的黄色，建到多少就有多少变回它本来的颜色
                // 断电（电不够、地主关着、电力系统重启中；STN-R119.2“电力不足就显现出来”）：整栋暗下去（占位画法）
                if (down != null && w < down.Length && (down[w] & BuildingDown.Unpowered) != 0) col = Color.Lerp(col, new Color(0.12f, 0.12f, 0.16f), 0.6f);
                if (down != null && w < down.Length && (down[w] & BuildingDown.Constructing) != 0) col = Color.Lerp(new Color(0.95f, 0.80f, 0.25f), whole, Mathf.Clamp01(build01 != null && w < build01.Length ? build01[w] : wall01[w]) * 0.7f);   // build01：建到几成（游历里没有血可看，STN-R72.2）；不给就看血
                float sink = 0f;
                // 开着的门（ARC-R305）：沉进地里（占位画法，没有开门的动画）
                if (baked.Parts != null && i < baked.Parts.Length && baked.Parts[i].Class == PartClass.Door)
                {
                    int dk = System.Array.IndexOf(t.FortDoorPart, i);
                    if (dk >= 0 && t.FortDoorIsOpen(dk)) sink = s.Max.Y - s.Min.Y - 0.15f;
                }
                if (deploys) { float d = arm01 != null && w < arm01.Length ? Mathf.Clamp01(arm01[w]) : 0f; sink = (1f - d) * (s.Max.Y - s.Min.Y + 0.05f); }
                int fr = i < t.FortRoomOfPart.Length ? t.FortRoomOfPart[i] : -1;
                if (fr >= 0 && t.FortRooms[fr].Open)
                {
                    // 港口（STN-R40）：一座带斜坡的高台——台面、斜坡各按自己的朝向画（斜坡是斜的），台面上画停机坪的标志
                    DrawPortDeck(t.FortRooms[fr], lean, col);
                    continue;
                }
                if (fr >= 0)
                {
                    // 功能设施（指挥室 ARC-R370，其余 ARC-R358）：画它的壳——四面墙、大门、屋顶（与挡人的是同一份）；看的人俯视着在这间屋里时不画屋顶
                    var shell = t.FortRooms[fr].Shell; bool cut = InsideRoom == fr;
                    for (int k = 0; k < shell.Length; k++)
                    {
                        if (cut && k == shell.Length - 1) continue;
                        var q = shell[k];
                        // 看的人在屋里：墙只画下面一截（人变小了多少就画多高），不然靠近镜头的墙把屋里挡住（2026-12-14 Unity 里看到）。挡人的还是整面墙
                        float hgt = q.Half.Y * 2f, cy = q.Centre.Y;
                        if (cut) { hgt *= t.CommandScale; cy = q.Centre.Y - q.Half.Y + hgt * 0.5f; }
                        DrawRoomShell(fr, lean * Matrix4x4.TRS(new Vector3(q.Centre.X, cy, q.Centre.Z), rot, new Vector3(q.Half.X * 2f, hgt, q.Half.Z * 2f)), k == shell.Length - 1 ? col * 0.85f : col);
                    }
                    // 大门的门槛（占位画法：一个绿色的圆）
                    DrawMarker(new Vector3(t.FortRooms[fr].Door.X, shell[0].Centre.Y - shell[0].Half.Y, t.FortRooms[fr].Door.Z), new Color(0.35f, 0.9f, 0.45f), t.FortRooms[fr].DoorHalf * 1.6f);
                    continue;
                }
                Draw(box, lit, lean * Matrix4x4.TRS(new Vector3(s.Centre.X, s.Centre.Y - sink, s.Centre.Z), rot, new Vector3(s.Half.X * 2f, s.Half.Y * 2f, s.Half.Z * 2f)), col);
            }
        }

        public void DrawProjectile(Vector3 p, float angle, bool mine)
        {
            Draw(box, unlit, Trs(p, -angle * Mathf.Rad2Deg, new Vector3(1.1f, 0.10f, 0.10f)), mine ? new Color(1f, 0.95f, 0.5f) : new Color(1f, 0.55f, 0.2f));
        }

        /// <summary>前摇或蓄力提示：身体外面一圈橙色的光。</summary>
        public void DrawWindup(Vector3 p, float radius)
        {
            float d = radius * 2f;
            Draw(cyl, fx, Trs(p + Vector3.up * 1.0f, 0, new Vector3(d * 1.5f, 1.9f, d * 1.5f)), new Color(1f, 0.55f, 0.1f, 0.35f));
        }

        /// <summary>硬直提示：头顶三颗绕圈的黄色小块。</summary>
        public void DrawStun(Vector3 p, float clockMs)
        {
            for (int k = 0; k < 3; k++)
            {
                float an = clockMs * 0.008f + k * 2.094f;
                Draw(box, unlit, Trs(p + Vector3.up * 2.55f + new Vector3(Mathf.Cos(an), 0, Mathf.Sin(an)) * 0.4f, an * Mathf.Rad2Deg, new Vector3(0.16f, 0.16f, 0.16f)), new Color(1f, 0.85f, 0.2f));
            }
        }

        /// <summary>激光束：从 a 到 b 的一根细条。</summary>
        public void DrawBeam(Vector3 a, Vector3 b, Color c, float width)
        {
            a = ToWorld(a); b = ToWorld(b); // 真实空间里是一条直线
            Vector3 d = b - a; float len = d.magnitude;
            if (len < 0.05f) return;
            DrawRaw(box, unlit, Matrix4x4.TRS((a + b) * 0.5f, Quaternion.LookRotation(d / len), new Vector3(width, width, len)), c);
        }

        /// <summary>爆炸：半透明的圆柱，直径由调用者按时间放大。</summary>
        public void DrawBlast(Vector3 p, float radius, Color c)
        {
            Draw(cyl, fx, Trs(p, 0, new Vector3(radius * 2f, 0.5f, radius * 2f)), c);
        }

        /// <summary>自己或友军被掩体挡住时的提示（ARN-31）：被挡住的部分显示成半透明的阵营色轮廓。</summary>
        public void DrawOccluded(Vector3 p, int faction, float radius)
        {
            if (occluded == null) return;
            Color c = FactionColor(faction); c = Color.Lerp(c, Color.white, 0.35f); c.a = 0.55f;
            float d = radius * 2f * 1.12f;
            Draw(cyl, occluded, Trs(p + Vector3.up * 0.9f, 0, new Vector3(d, 1.9f, d)), c);
        }

        /// <summary>
        /// 驾驶舱（ARC-R234、R238：开车时从驾驶舱朝外看，看得到窗框；先做一个所有载具共用的，不要仪表盘）。
        /// 摆在眼睛前面一米左右、朝车头：下面一条台面，两边两根往里斜的窗柱，上面一根顶梁。造型、颜色都是占位（美术以后再说，R238）。
        /// 宽度按画面的宽高比放，窗柱总在画面两边。
        /// </summary>
        public void DrawCockpit(Camera cam, Matrix4x4 eye)
        {
            if (cam == null || box == null) return;
            float halfH = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), halfW = halfH * cam.aspect;   // 一米远处画面的一半高、一半宽
            // eye：眼睛的位置、朝车头（STN-R99.1：窗框、窗外始终朝车头，摇头时窗框不跟着转；原来 ARC-R239 跟着镜头）
            Color frame = CockpitFrameCol, dash = CockpitDashCol;
            float keepAlpha = Alpha; Alpha = 1f;
            // 台面：盖住画面下面约五分之一，朝外微微往下斜
            DrawRaw(box, lit, eye * Matrix4x4.TRS(new Vector3(0f, -halfH * 0.86f, 1.05f), Quaternion.Euler(-8f, 0f, 0f), new Vector3(halfW * 2.4f, halfH * 0.42f, 0.7f)), dash);
            // 两根窗柱：从台面两端往上、往里斜
            for (int side = -1; side <= 1; side += 2)
                DrawRaw(box, lit, eye * Matrix4x4.TRS(new Vector3(side * halfW * 0.86f, 0f, 1f), Quaternion.Euler(0f, 0f, side * 14f), new Vector3(halfW * 0.11f, halfH * 2.3f, 0.1f)), frame);
            // 顶梁
            DrawRaw(box, lit, eye * Matrix4x4.TRS(new Vector3(0f, halfH * 0.9f, 1f), Quaternion.identity, new Vector3(halfW * 2.4f, halfH * 0.24f, 0.25f)), frame);
            Alpha = keepAlpha;
        }

        static readonly Color CockpitFrameCol = new Color(0.17f, 0.18f, 0.2f), CockpitDashCol = new Color(0.24f, 0.24f, 0.26f);   // 占位颜色

        /// <summary>
        /// 建筑的入口（ARC-R210，占位的方块，黏土美术以后做）：p 在墙脚、贴着墙面，outward 是朝外的方向。
        /// 裂缝（WallPanel）：墙上一道竖着的黑缝；炸弹按钮（Blast）：一根矮柱子顶着一个红按钮；暗门（HiddenDoor）：墙上一块颜色稍浅的门板。
        /// </summary>
        public void DrawEntrance(Vector3 p, Vector3 outward, InnerEntry kind)
        {
            float yaw = Mathf.Atan2(outward.x, outward.z) * Mathf.Rad2Deg;
            var rot = Quaternion.Euler(0f, yaw, 0f);
            switch (kind)
            {
                case InnerEntry.WallPanel:
                    Draw(box, lit, Matrix4x4.TRS(p + Vector3.up * 1.1f, rot * Quaternion.Euler(0f, 0f, 8f), new Vector3(0.25f, 2.2f, 0.12f)), new Color(0.08f, 0.07f, 0.07f));
                    Draw(box, lit, Matrix4x4.TRS(p + Vector3.up * 1.9f + rot * Vector3.right * 0.12f, rot * Quaternion.Euler(0f, 0f, -25f), new Vector3(0.12f, 0.7f, 0.12f)), new Color(0.08f, 0.07f, 0.07f));
                    break;
                case InnerEntry.Blast:
                    Draw(box, lit, Matrix4x4.TRS(p + outward * 0.5f + Vector3.up * 0.5f, rot, new Vector3(0.3f, 1f, 0.3f)), new Color(0.3f, 0.3f, 0.33f));
                    Draw(cyl, lit, Matrix4x4.TRS(p + outward * 0.5f + Vector3.up * 1.05f, rot, new Vector3(0.36f, 0.1f, 0.36f)), new Color(0.9f, 0.15f, 0.12f));
                    break;
                default:
                    Draw(box, lit, Matrix4x4.TRS(p + Vector3.up * 1.1f, rot, new Vector3(1.2f, 2.2f, 0.1f)), Color.Lerp(WallCol, Color.white, 0.25f));
                    Draw(box, lit, Matrix4x4.TRS(p + Vector3.up * 1.1f + rot * Vector3.right * 0.45f + outward * 0.06f, rot, new Vector3(0.08f, 0.08f, 0.06f)), new Color(0.25f, 0.22f, 0.18f));
                    break;
            }
        }

        /// <summary>看的人自己俯视着在哪一间设施的室内（Terrain.FortRooms 里的编号，不在是 -1）：DrawFort 不画那间的屋顶、把它的墙画矮（ARC-R370“能够透视屋顶”）。</summary>
        public int InsideRoom = -1;

        /// <summary>
        /// 指挥室里面的东西（ARC-R361 固定布局，占位画法）：传送门、复活点、储物箱（大门的门槛每间设施都有，在 DrawFort 里画）。屋里的东西按人在屋里的大小画（ARC-R371：scale）。
        /// 墙和屋顶由 DrawFort 画（指挥室那一块画成它的壳）。
        /// </summary>
        public void DrawCommandInside(StarStaker.Sim.Terrain t, CommandRoomRules c, int room, float y, int portals, int portalMask)
        {
            // 传送门（ARC-R30）：能用的是亮紫色，没绑载具的是暗的
            for (int d = 0; d < portals; d++)
            {
                Vec2 at = t.CommandPortal(room, d, portals); bool on = (portalMask & (1 << d)) != 0;
                DrawMarker(new Vector3(at.X, y, at.Z), on ? new Color(0.75f, 0.45f, 1f) : new Color(0.28f, 0.24f, 0.34f), c.PortalReach * (on ? 2f : 1.4f));
            }
            Vec2 respawn = t.CommandRespawn(room), chest = t.CommandBox(room);
            DrawMarker(new Vector3(respawn.X, y, respawn.Z), new Color(0.45f, 0.75f, 1f, 1f) * 0.6f, c.RespawnSpread * 2f + 0.5f);   // 复活点
            float k = c.Scale;
            Draw(box, lit, Trs(new Vector3(chest.X, y + 0.5f * k, chest.Z), 0, new Vector3(1.6f * k, 1f * k, 1f * k)), new Color(0.62f, 0.45f, 0.25f));   // 储物箱（第三步才有用）
        }

        /// <summary>按编号拿玩家的 AI 识别的物体（P0cApp.Looks.cs 给；STN-R128）：拿不到返回 null，画占位的样子。</summary>
        public System.Func<string, FurnitureLook> LookOf;
        FacilityProp Dressed(FacilityProp p) { return p.Look != null && LookOf != null ? Furnishings.Dressed(p, LookOf(p.Look)) : p; }

        /// <summary>
        /// 各设施室内摆的样子（ARC-R382“先只摆样子”；摆什么在 Facilities.All）：玩家摆的家具挡人（STN-R129，FacilityRoom.Blocks），固定的那几件不挡（STN-R130）；都不能用。
        /// 按屋里人的大小画（ARC-R371：scale），立在这间屋的地板上、跟着屋子转。被毁的那间不画。
        /// </summary>
        public void DrawFacilityProps(StarStaker.Sim.Terrain t, float scale)
        {
            for (int r = 0; r < t.FortRooms.Length; r++)
            {
                var room = t.FortRooms[r];
                var props = room.Props;   // 玩家摆的家具，没摆的是种类表里固定的那几件（ARC-R445、R382）
                if (props.Length == 0 || !t.FortBuildingAlive(room.Building)) continue;
                var b = room.Box;
                var rot = Quaternion.LookRotation(new Vector3(b.AxisZ.X, b.AxisZ.Y, b.AxisZ.Z), new Vector3(b.AxisY.X, b.AxisY.Y, b.AxisY.Z));
                foreach (var prop in props)
                {
                    var q = Dressed(prop);
                    Vec2 at = room.Point(q.X, q.Z);
                    float h = q.HalfY * scale;
                    Draw(box, lit, Matrix4x4.TRS(new Vector3(at.X, b.Centre.Y - b.Half.Y + h, at.Z), rot, new Vector3(q.HalfX * 2f * scale, h * 2f, q.HalfZ * 2f * scale)), new Color(q.R, q.G, q.B));
                }
            }
        }

        /// <summary>
        /// 编辑器里画一件家具（ARC-R446）：room 是那座设施的外形，位置是它自己的坐标；与对局里画摆设是同一种画法（半边长乘屋里的比例）。
        /// mark：0 平常，1 选中的（亮一些），2 拿在手上还没摆下的（偏绿）。
        /// </summary>
        public void DrawFurnishing(StarStaker.Sim.Solid room, Furnishing f, float scale, int mark)
        {
            var q = Dressed(Furnishings.Prop(f));
            var rot = Quaternion.LookRotation(new Vector3(room.AxisZ.X, room.AxisZ.Y, room.AxisZ.Z), new Vector3(room.AxisY.X, room.AxisY.Y, room.AxisY.Z));
            float px = room.Centre.X + room.AxisX.X * q.X + room.AxisZ.X * q.Z, pz = room.Centre.Z + room.AxisX.Z * q.X + room.AxisZ.Z * q.Z, h = q.HalfY * scale;
            var c = new Color(q.R, q.G, q.B);
            if (mark == 1) c = Color.Lerp(c, Color.white, 0.45f); else if (mark == 2) c = Color.Lerp(c, new Color(0.4f, 1f, 0.5f), 0.5f);
            DrawRaw(box, lit, Matrix4x4.TRS(new Vector3(px, room.Centre.Y - room.Half.Y + 0.06f + h, pz), rot, new Vector3(q.HalfX * 2f * scale, h * 2f, q.HalfZ * 2f * scale)), c);
        }

        /// <summary>
        /// 每件还在的浮空组件头上一条耐久条（ARC-R416“浮空组件的耐久应该能被看到”；与单位头顶的护盾条同一个画法，己方绿、敌方红）。
        /// float01 是快照里带的每件剩几成；没有（闲逛、没有对局）不画。
        /// </summary>
        public void DrawFloatBars(StarStaker.Sim.Terrain t, float[] float01, int fortFaction)
        {
            if (float01 == null || float01.Length != t.FortFloatPart.Length) return;
            for (int k = 0; k < float01.Length; k++)
            {
                int i = t.FortFloatPart[k];
                if (t.FortFloatGone(i) || !t.FortBuildingAlive(t.Fort.UnitOfSolid[i])) continue;
                var s = t.Fort.Solids.Items[i];
                DrawBar(new Vector3(s.Centre.X, s.Max.Y + 0.6f, s.Centre.Z), 2.4f, float01[k], fortFaction);
            }
        }

        /// <summary>
        /// 空中堡垒的升降光柱（ARC-R400、R410；占位画法）：每件还在的浮空组件正下方的地面上一个图案，上面那一头的板上也一个；不真的打一束光
        /// （ARC-R420：“在地面给出光柱图案即可，不需要真的打一束光”）。位置与模拟里用的是同一份（Terrain.FortColumnBase、FortColumnTop）。
        /// </summary>
        public void DrawLightColumns(StarStaker.Sim.Terrain t, float radius)
        {
            for (int k = 0; k < t.FortColumns; k++)
            {
                Vec2 up; float upY;
                if (!t.FortColumnOn(k) || !t.FortColumnTop(k, out up, out upY)) continue;
                Vec2 b = t.FortColumnBase(k);
                DrawColumnPattern(new Vector3(b.X, t.FortColumnBaseY(k), b.Z), radius, k);   // 正下方有地面上的建筑时在它的房顶上（ARC-R426）
                DrawColumnPattern(new Vector3(up.X, upY, up.Z), radius, k);
            }
        }

        /// <summary>光柱的图案：一个暗的圈、里面一个一胀一缩的亮圆、中间一个亮点。</summary>
        void DrawColumnPattern(Vector3 p, float radius, int k)
        {
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 3f + k);
            DrawMarker(p, new Color(0.12f, 0.32f, 0.38f), radius * 2f);
            DrawMarker(p + Vector3.up * 0.02f, new Color(0.35f, 0.8f, 0.9f), radius * (1.0f + 0.6f * pulse));
            DrawMarker(p + Vector3.up * 0.04f, new Color(0.85f, 1f, 1f), radius * 0.4f);
        }

        /// <summary>当场建造的虚影（TPL-R15）：一块零件半透明地画在它要落的地方，绿的放得下、红的放不下。</summary>
        /// <param name="grow">放大一点（拆除时罩在已有的建筑外面，不和它的面重在一起）。</param>
        public void DrawBuildGhost(BlueprintPart part, bool ok, float grow = 1f)
        {
            float keep = Alpha; Alpha = 0.5f;
            Draw(PartMesh(part), lit, PartShape(part) * Matrix4x4.Scale(new Vector3(grow, grow, grow)), ok ? new Color(0.30f, 0.95f, 0.45f) : new Color(0.95f, 0.25f, 0.20f));
            Alpha = keep;
        }

        public void DrawMarker(Vector3 p, Color c, float size)
        {
            Draw(disc, unlit, Trs(p + Vector3.up * 0.06f, 0, new Vector3(size, 1, size)), c);
        }

        /// <summary>建筑头上的维修标志（ARC-R328，占位画法：一个慢慢转的绿色加号；美术以后再定）。</summary>
        public void DrawRepairSign(Vector3 p)
        {
            var rot = Quaternion.Euler(0f, Time.time * 90f, 0f);
            var c = new Color(0.35f, 0.95f, 0.45f);
            Draw(box, unlit, Matrix4x4.TRS(p, rot, new Vector3(1.6f, 0.45f, 0.2f)), c);
            Draw(box, unlit, Matrix4x4.TRS(p, rot, new Vector3(0.45f, 1.6f, 0.2f)), c);
        }

        /// <summary>
        /// 单位身上的一件占位道具（一个方块）：offset、size 按单位自己的朝向算（x 朝前、y 朝上、z 朝身侧）。
        /// 现在用来画机器人手里的主武器，让不同武器的机器人一眼分得出（TPL-R105；占位画法，等美术定稿）。
        /// </summary>
        public void DrawProp(Vector3 p, float facing, Vector3 offset, Vector3 size, Color c)
        {
            Draw(box, lit, Trs(p, -facing * Mathf.Rad2Deg, Vector3.one) * Matrix4x4.TRS(offset, Quaternion.identity, size), c);
        }
    }
}
