// 拼装台上手在哪：绕着台子走、推远拉近、左移右移、举高放低，点一下台面手就过去（STN-R126.3 第 6 条）；“再来一件”（第 5 条）；空着手点中一件；拼的时候的镜头。
// 手的位置怎么算在模拟里（AssemblySpot.Hand、Aim、Scale，有测试）；这里只管按钮、点击。拼上、拿下来这些操作在 P0cApp.Assembly.cs。
using StarStaker.Sim;
using StarStaker.Sim.Net;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        // 手：离台面多高（拼的东西自己的米）、朝台子正中伸出去多远（世界里的米）、往左偏多少（弧度）
        float asmUp = 0.3f, asmOut = 1.6f, asmSwing;
        Vec3 asmHandAt; AssemblyFit asmFit, asmFitWas;   // 上一帧手在哪（拼的东西自己的坐标）；台上的东西怎么摆（画成多大、哪一点在正中），上一帧怎么摆的（Scale 是 0：刚开始拼）
        bool asmTookOff;   // 手上那一件是从台上拿下来的（不是从零件库挑的）：“放下”就是不要它了，按钮上写明白
        BlueprintPart asmLifted; bool asmLiftedOn; Vec3 asmLiftedHand;   // 刚从上面拿下来的那一件原来的样子
        int asmJustPut = -1; bool asmBuried;                      // 刚拼上的是第几件（等服务器发回来就选中它）；拿着的会和已有的叠在一起
        int asmTarget = -1;                       // 拿着的会粘在第几件上（-1 放在地上、拼不上）
        bool asmTapOnUi, asmTapPending; Vector2 asmTapAt;     // 界面这一帧收到一下没有被任何按钮接走的按下（鼠标、手指一样；屏幕像素），下一次 AssemblyFrame 处理
        bool asmAgain; int asmAgainPiece; BlueprintPart asmAgainPose; Vec3 asmAgainHand;   // 刚拼上的那一件：哪一种、什么角度、再来一件时手该在哪
        const float AsmReachMax = 16f, AsmHighMax = 4f;   // 手最远伸多远、举多高（世界里的米，占位）：够得着台子对面的外边

        const float AsmHighOnSite = 40f;   // 产区里按真的大小拼建筑：一段墙就有 6 米高，要够得着好几层上面（占位）

        /// <summary>开始拼、换了一种：手伸到台子正中附近（人站在台边，离正中四米上下；原来固定 1.6 米够不着零件）。游历里那一块就在脚前 FieldHalf + 1.5 米（服务器定，AssemblyPad.Here）。</summary>
        void AsmHandStart()
        {
            asmSwing = 0f; asmFitWas = default(AssemblyFit); asmViewSet = false; asmLiftedOn = false; asmJustPut = -1;   // 镜头重新按人站的这一侧摆（原来第二次从对面拼，镜头还在老地方，左右全反）
            asmOut = InStation ? Mathf.Clamp((core.Predicted.Pos - AssemblyPad.Lab.Centre).Len - 0.5f, 0.5f, 6f)
                : core.AsmMode == Proto.AsmOwn ? Mathf.Clamp((core.Predicted.Pos - core.AsmAt.Centre).Len - 0.5f, 0.5f, AsmReachMax) : AssemblyPad.FieldHalf + 1f;
            asmUp = 0.3f;   // 手先放低一点（车身侧面的高度）：原来 0.8 米常常高过平板，轮子都粘到顶上（Unity 查看 r573）
        }

        /// <summary>怎么摆变了（拼得超出台子、拿掉了最外面的）：手在拼的东西里的位置不变，不然手会一下子跑到别处。</summary>
        void AsmKeepHand()
        {
            if (asmFitWas.Scale > 0f && (asmFit.Scale != asmFitWas.Scale || asmFit.Mid.X != asmFitWas.Mid.X || asmFit.Mid.Z != asmFitWas.Mid.Z)) AsmHandTo(asmHandAt);
            asmFitWas = asmFit;
        }

        /// <summary>手到 at（拼的东西自己的坐标）那里去。</summary>
        void AsmHandTo(Vec3 at)
        {
            if (asmFit.Scale <= 0f) return;
            asmFit.Aim(core.Predicted.Pos, at, out asmSwing, out asmOut);
            asmOut = Mathf.Clamp(asmOut, 0.5f, AsmReachMax); asmUp = Mathf.Clamp(at.Y, 0f, AsmOnSite ? AsmHighOnSite : AsmHighMax / asmFit.Scale);
            asmHandAt = asmFit.Hand(core.Predicted.Pos, asmSwing, asmOut, asmUp);
        }

        /// <summary>挪手：往画面里头、往画面左边、往上各多少米（拼的东西自己的米）。按镜头的方向算，人绕到哪一边都不会反。</summary>
        void AsmMoveHand(float outward, float left, float up)
        {
            var d = asmViewDir;
            AsmHandTo(asmHandAt + new Vec3(d.x * outward - d.z * left, up, d.z * outward + d.x * left));
        }

        /// <summary>手上是刚拿下来的那一件，手和角度都没动过：它原来的样子还作数。动过一次就不算了。</summary>
        bool AsmBackAsItWas(Vec3 hand)
        {
            if (!asmLiftedOn) return false;
            if (asmLiftedHand.X == 0f && asmLiftedHand.Y == 0f && asmLiftedHand.Z == 0f) asmLiftedHand = hand;
            var d = hand - asmLiftedHand;
            if (d.X * d.X + d.Y * d.Y + d.Z * d.Z > 0.01f || asmYaw != asmLifted.Yaw || asmPitch != asmLifted.Pitch || asmRoll != asmLifted.Roll || asmTravel != asmLifted.Travel) asmLiftedOn = false;
            return asmLiftedOn;
        }

        /// <summary>界面画完以后（OnGUI 末尾）：拼着，这一下按下没有被任何按钮接走——是点在画面上，记下来。</summary>
        void AsmTapCheck(Event e)
        {
            bool onUi = asmTapOnUi; asmTapOnUi = false;   // 这一下落在拼装界面空着的地方（AssemblyHud 记下的）
            if ((!Assembling && !LooseCarrying) || onUi || e.type != EventType.MouseDown || e.button != 0) return;
            asmTapPending = true; asmTapAt = new Vector2(e.mousePosition.x * GuiScale, Screen.height - e.mousePosition.y * GuiScale);
        }

        /// <summary>
        /// 点在画面上：从镜头打一条线到拼的东西里（按零件真的形状，VehicleEditor.Ray）。举着一件：手到点中的那个面、那块台面上；空着手：选中点到的那一件，点空处不选。
        /// 空间站的房间是弯的（壳），东西画在哪、朝哪边按台子正中那一点换算（和 ArenaView.Draw 同一个 ToWorld、FrameRot）。
        /// </summary>
        void AsmTapped(Vector3 origin)
        {
            if (cam == null) return;
            var ray = cam.ScreenPointToRay(asmTapAt);
            var into = Matrix4x4.TRS(view.ToWorld(origin), view.FrameRot(origin), Vector3.one * asmFit.Scale).inverse;
            Vector3 o = into.MultiplyPoint3x4(ray.origin) + new Vector3(asmFit.Mid.X, 0f, asmFit.Mid.Z), d = into.MultiplyVector(ray.direction).normalized;
            if (AsmFurnishing) { AsmFurnitureTapped(new Vec3(o.x, o.y, o.z), new Vec3(d.x, d.y, d.z)); return; }
            Vec3 hit, normal;
            var ed = asmEd;
            if (asmShow == AsmShowLift && AsmCanLift) { ed = new VehicleEditor(true); ed.Parts.AddRange(asmEd.Lifted(asmFort.LiftGroup, asmFort.LiftHeight, asmLiftF)); }   // 升起来的样子：点看到的那个位置
            int part = ed.Ray(new Vec3(o.x, o.y, o.z), new Vec3(d.x, d.y, d.z), out hit, out normal);
            if (asmPiece < 0) { asmTapped = part; return; }
            if (part >= 0) { AsmHandTo(hit + normal * 0.05f); return; }
            if (d.y >= -1e-3f) return;   // 点在天上
            var at = o - d * (o.y / d.y);
            AsmHandTo(new Vec3(at.x, 0.3f, at.z));
        }

        // ---- 再来一件（STN-R126.3 第 5 条） ----

        /// <summary>
        /// 拼上了一件：记住它是哪一种、什么角度。墙、板、设施、方块接着拼的时候手跟到它前头（VehicleEditor.NextHand），
        /// 一段墙接一段墙只要“再来一件”“拼上”。
        /// </summary>
        void AsmRemember()
        {
            var c = AsmPieces[asmPiece];
            bool runs = AsmFortress ? c.Class == PartClass.Wall || c.Class == PartClass.Facility : c.Kind == VehicleKind.Body;
            asmAgain = true; asmAgainPiece = asmPiece; asmAgainPose = asmPose; asmAgainHand = runs ? asmEd.NextHand(asmPose, asmTarget) : asmHandAt;
        }

        /// <summary>再举起一件和刚才拼上的一样的（同一种、同样的角度和行程）。</summary>
        void AsmAgain()
        {
            if (AsmLevel) { LevelAgain(); return; }
            if (AsmFurnishing) { AsmFurnitureAgain(); return; }
            if (!asmAgain) return;
            asmLiftedOn = asmTookOff = false;
            asmPiece = asmAgainPiece; asmPage = AsmPageOf(AsmPieces[asmPiece]);
            asmYaw = asmAgainPose.Yaw; asmPitch = asmAgainPose.Pitch; asmRoll = asmAgainPose.Roll; asmTravel = asmAgainPose.Travel;
            AsmHandTo(asmAgainHand);
            asmMsg = "";
        }

        // ---- 镜头、发给旁观的人 ----

        /// <summary>拼着的时候的镜头（Unity 查看 r567：俯视时台子在人身后被底下的按钮挡住，第三人称背对着台子）：看着台子正中，从人这一侧斜着往下看，台子在画面中间偏上。</summary>
        void AssemblyCamera(ref Vector3 focus, ref float dist, ref float pitch, ref Quaternion frame)
        {
            if (AsmLevel) { LevelCamera(ref focus, ref dist, ref pitch, ref frame); return; }
            AssemblySpot spot; if (!AsmSpot(out spot)) return;
            var c = spot.Centre; var p = core.Predicted.Pos;
            // 从哪一边看：开始拼（换了一处台子）的那一刻人在哪一边就定下来，之后不跟着人转（Unity 查看 r574：走近台子正中时方向乱转、镜头翻过去）
            if (!asmViewSet || asmViewAt.X != c.X || asmViewAt.Z != c.Z)
            {
                var d = new Vector3(c.X - p.X, 0f, c.Z - p.Z);
                asmViewDir = d.sqrMagnitude < 1e-4f ? Vector3.forward : d.normalized; asmViewAt = c; asmViewSet = true;
            }
            var dir = asmViewDir;
            // 看的点在台子正中往人这边 2.6 米：台子在画面中间偏上，近的那一侧不被底下两排零件库盖住（Unity 查看 r569）
            focus = new Vector3(c.X - dir.x * 2.6f, spot.Top + 0.8f, c.Z - dir.z * 2.6f);
            var local = view.FrameRot(focus);
            frame = Quaternion.LookRotation(local * dir, local * Vector3.up);
            // 更往下俯着看、退得近一些（原来 12 米、俯 50 度）：身后是墙时镜头不退到墙外面去，画面里是台子不是墙（Unity 查看 r574）
            dist = 11f; pitch = 65f;
            if (!AsmFortress) return;
            // 建筑高（Unity 第二十九次查看：墙顶藏在顶上那块字后面，要往墙顶粘东西是盲点）：退远、更往下看，台子正中落在画面中间偏上那一块空的地方
            dist = 15f; pitch = 70f;
            focus = new Vector3(c.X - dir.x * 1.5f, spot.Top + 0.8f, c.Z - dir.z * 1.5f);
            if (AsmOnSite)
            {
                // 产区里是真的大小：退得更远，看着手和正中之间；滚轮、“拉远拉近”照样管用
                dist = 30f * topPull; pitch = 62f;
                focus = new Vector3(c.X + asmHandAt.X * 0.5f - dir.x * 3f, spot.Top + Mathf.Max(0.8f, asmHandAt.Y * 0.5f), c.Z + asmHandAt.Z * 0.5f - dir.z * 3f);
            }
            // 摆家具：凑近正在摆的那间屋（家具小，点不准）；换一间屋时镜头自己滑过去（CamFollow）
            Vector3 room;
            if (AsmFurnishing && AsmRoomLooked(out room)) { dist = 8f; focus = new Vector3(c.X, spot.Top, c.Z) + room - new Vector3(dir.x, 0f, dir.z) * 0.9f; }
        }
        Vector3 asmViewDir = Vector3.forward; Vec2 asmViewAt; bool asmViewSet;

        void AsmSendHeld(bool has, BlueprintPart p)
        {
            bool same = has == asmHeldSent && (!has || (p.Class == asmHeldWas.Class && p.Kind == asmHeldWas.Kind && p.Vehicle == asmHeldWas.Vehicle && p.Half.X == asmHeldWas.Half.X && p.Half.Z == asmHeldWas.Half.Z && p.Pos.X == asmHeldWas.Pos.X && p.Pos.Y == asmHeldWas.Pos.Y && p.Pos.Z == asmHeldWas.Pos.Z && p.Yaw == asmHeldWas.Yaw && p.Pitch == asmHeldWas.Pitch && p.Roll == asmHeldWas.Roll));
            if (same || Time.unscaledTime < asmHoldAt) return;
            asmHeldSent = has; asmHeldWas = p; asmHoldAt = Time.unscaledTime + 0.15f;
            NetSend(asmBuf, core.WriteAsmHold(asmBuf, has, p));
        }
    }
}
