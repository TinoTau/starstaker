// 客户端：对局的画面、事件的处理（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：FarApart、ChaseClear、SelfRenderPos、GroundY、Render、ConsumeEvents、Note
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;
using StarStaker.Sim;
using StarStaker.Sim.Net;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        // ------------------------------------------------------------------ 画面
        bool FarApart(Vec2 a, float ay, Vec2 b, float by)
        {
            if (!core.OwnShape.Shell) return Vec2.DistSq(a, b) > 4f;
            return (view.ToWorld(new Vector3(a.X, ay, a.Z)) - view.ToWorld(new Vector3(b.X, by, b.Z))).sqrMagnitude > 4f;
        }

        /// <summary>第三人称的镜头从眼睛往后退时碰到墙：停在墙前面一点（箱庭，ARC-R193）。坐标都是关卡坐标（平地房间）。</summary>
        Vector3 ChaseClear(Vector3 eye, Vector3 at)
        {
            var from = new Vec3(eye.x, eye.y, eye.z); var dir = new Vec3(at.x - eye.x, at.y - eye.y, at.z - eye.z);
            float len = Mathf.Sqrt(dir.X * dir.X + dir.Y * dir.Y + dir.Z * dir.Z);
            if (len < 1e-3f || core.Terrain.Solids == null) return at;
            float best = 1f, t;
            foreach (var sd in core.Terrain.Solids.Items) if (sd.Ray(from, dir, best, out t) && t < best) best = t;
            if (best >= 1f) return at;
            float keep = Mathf.Max(0f, best - BoxChaseWallGap / len);
            return eye + (at - eye) * keep;
        }

        Vector3 SelfRenderPos()
        {
            float a = Mathf.Clamp01((float)(1.0 - (nextTickMs - clockMs) / TickMs));
            if (core.OwnShape.Shell)
            {
                // 壳体：在真实空间里插值（地面坐标在接缝处不连续）
                Vector3 wa = view.ToWorld(new Vector3(prevPos.X, prevY, prevPos.Z)), wb = view.ToWorld(new Vector3(currPos.X, currY, currPos.Z));
                return view.ToChart(Vector3.Lerp(wa, wb, a));
            }
            Vec2 p = prevPos + (currPos - prevPos) * a;
            return OnColumn(core.Entity, new Vector3(p.X, prevY + (currY - prevY) * a, p.Z) + smoothOffset);   // 站在光柱里：原地升起（ARC-R417）
        }

        /// <summary>(x,z) 处的地面高度（产区的高度场；八角笼、壳体为 0）。影子、镜头都以它为地面。</summary>
        const float CommandZoomSec = 0.6f, CommandCamSlack = 1.6f;   // 占位：进出指挥室镜头拉近、拉远用多久；拉近以后比“正好抵消人变小”再远这么多倍
        float commandZoom;
        /// <summary>
        /// 在产区里游历时（坐船来的；不是对局）俯视镜头能用滚轮拉远到 TopPullMax 倍（Unity 查看 r554 至 r559：遗迹地貌里只看得到约 60 米，认路很难）。
        /// 对局里不行：看得远是优势。面板开着的时候滚轮归面板（滚列表）。占位：只有滚轮，触屏的双指缩放以后再做。
        /// </summary>
        float topPull = 1f; const float TopPullMax = 6f, TopPullStep = 0.25f;
        bool TopPullAllowed { get { return viewMode == 0 && CameByShip && !InStation && !SideView; } }
        void TopPullWheel(float notches) { if (TopPullAllowed && !zoneDeskHere && !zonePveOpen && !zonePvpOpen && !zoneShipOpen && !gearOpen && !buildPanel) topPull = Mathf.Clamp(topPull - notches * TopPullStep, 1f, TopPullMax); }
        int lastIndoorRoom = -1;
        float GroundY(float x, float z) { return core.Terrain != null ? core.Terrain.FieldHeight(x, z) : 0f; }

        void Render()
        {
            if (!view.Ready || core.Terrain == null) return;
            CommandLens();
            view.DrawWorld();
            bool shell = core.OwnShape.Shell;
            Vector3 focus = new Vector3(core.Rules.ArenaSize * 0.5f, GroundY(core.Rules.ArenaSize * 0.5f, core.Rules.ArenaSize * 0.5f), core.Rules.ArenaSize * 0.5f);
            if (shell && core.Rules.Zones.Count > 0) focus = new Vector3(core.Rules.Zones[0].Center.X, 0, core.Rules.Zones[0].Center.Z);
            if (shell && !core.OwnShape.Sphere) focus = new Vector3(4f, 0, core.OwnShape.Width * 0.5f);
            float dist = shell ? 30f : 46f, pitch = 68f;
            if (core.Entity >= 0) { focus = SelfRenderPos(); dist = touchUi ? 26f : 24f; pitch = 58f; }
            if (core.Entity >= 0 && TopPullAllowed) dist *= topPull;   // 在产区里游历：滚轮把俯视镜头拉远，好认路
            // 自己正被卷走：镜头跟着被卷走的自己（PVE-127），不停在原地等复活
            for (int k = 0; k < carried.Count; k++) { Vector3 cpos; float cf; if (carried[k].Self && CarriedPos(carried[k], out cpos, out cf)) focus = cpos; }
            if (cmdMode && core.Entity >= 0) { focus.x += camPan.x; focus.z += camPan.z; focus.y = GroundY(focus.x, focus.z); } // 指挥时拖动了地图
            // 镜头先在“脚下的坐标系”里摆好，再换到真实空间。俯视时屏幕朝上的方向用 northW（随移动连续地转）
            Quaternion frame = view.FrameRot(focus);
            if (core.Entity >= 0 && lookInit) frame = Quaternion.LookRotation(northW, lastUpW);
            FollowDriving();
            // 在指挥室里人变小了（ARC-R371）：镜头的各个尺寸跟着按同样的比例缩（进出各用 CommandZoomSec 过渡）
            int indoorNow = IndoorRoom;
            if (indoorNow >= 0) lastIndoorRoom = indoorNow;   // 出门以后镜头、透镜还要过渡一小会儿：记着刚才那一间
            commandZoom = Mathf.MoveTowards(commandZoom, indoorNow >= 0 ? 1f : 0f, Time.unscaledDeltaTime / CommandZoomSec);
            // 从指挥室里离开这一局：还没连上下一处的那几帧没有场地；连上以后的场地（空间站）没有指挥室——都不按指挥室的比例缩
            // （r367 只管了没有场地的那几帧；r383 在 Unity 里从指挥室点 leave 回空间站，这里仍报空引用：新场地没有指挥室的数值）
            if (core.Terrain == null || !core.Terrain.HasCommandRoom) commandZoom = 0f;
            float bodyScale = commandZoom > 0f ? Mathf.Lerp(1f, core.Terrain.CommandScale, Mathf.SmoothStep(0f, 1f, commandZoom)) : 1f;
            cam.nearClipPlane = Mathf.Lerp(0.3f, 0.05f, commandZoom);
            if (LevelBuilding) cam.nearClipPlane = 0.05f;   // 台子上的缩小模型：凑得近
            if (BoxView && viewMode == 2) viewMode = 1;   // 从别的玩法带着第一人称进了箱庭：换成第三人称
            bool asmCam = Assembling && core.Entity >= 0;   // 在拼装台上拼着：不管哪种视角，都从人这一侧斜着看台子正中（P0cApp.Assembly.cs）
            if (CloseView && !asmCam)
            {
                // 第三人称：越肩；第一人称：眼睛的位置。箱庭的第三人称在身后正中、高一点（《双影奇境》那样），并且不穿墙
                Vector3 eye = view.ToWorld(SelfRenderPos() + Vector3.up * EyeHeight() * bodyScale);
                var look = Quaternion.LookRotation(lookW, carLookOn ? CarUpW() : camUpW);   // 开着车：镜头的上是车身的上（翻倒了看出去是歪的）
                Vector3 at = viewMode == 2 ? eye + look * Vector3.forward * 0.1f
                    : BoxView ? eye - look * Vector3.forward * BoxChaseDist + look * Vector3.up * BoxChaseLift
                    : eye - look * Vector3.forward * 5f * bodyScale + look * Vector3.right * 0.7f * bodyScale + look * Vector3.up * 0.3f * bodyScale;
                if (BoxView && core.Terrain.LevelSpace(core.Predicted.Room)) at = view.ToWorld(ChaseClear(view.ToChart(eye), view.ToChart(at)));
                // 镜头不钻到地面（内壁）下面
                Vector3 atC = view.ToChart(at);
                float camFloor = GroundY(atC.x, atC.z) + 0.3f * bodyScale;
                if (atC.y < camFloor) { atC.y = camFloor; at = view.ToWorld(atC); }
                cam.transform.position = at;
                cam.transform.rotation = look;
                cam.fieldOfView = 65f;
            }
            else if (SideView && !asmCam)
            {
                // 横版：镜头在平面的外侧，正对着平面，跟着人左右、上下移（距离与抬高是占位）
                Vector3 want = view.ToWorld(focus) + new Vector3(0f, SideCamLift, -SideCamDist);
                cam.transform.position = CamFollow(want);
                cam.transform.rotation = Quaternion.identity;
                cam.fieldOfView = 50f;
            }
            else
            {
                if (BoxView && core.Entity >= 0) { pitch = BoxMobaPitch; dist = BoxMobaDist; }
                // 人在地面上、头顶附近有浮着的堡垒（r322）：镜头退远一些、看的点抬高一些，让头顶的堡垒也在画面里（原来它在画面上沿以外，只看得见地上的圈）
                if (core.Entity >= 0) { float up = AirFortOverhead(focus); dist += up * AirCamBack; focus.y += up * AirCamLift; }
                // 在指挥室里（ARC-R370、R371）：镜头拉近（人变小了多少就拉近多少，再略远一点好看全屋）；出来时放回去。CamFollow 是平滑跟的，所以进出有一个拉近、拉远的过程
                if (commandZoom > 0f) dist = Mathf.Lerp(dist, dist * core.Terrain.CommandScale * CommandCamSlack, Mathf.SmoothStep(0f, 1f, commandZoom));
                if (asmCam) AssemblyCamera(ref focus, ref dist, ref pitch, ref frame);
                var rot = Quaternion.Euler(pitch, 0, 0);
                Vector3 off = -(rot * Vector3.forward) * dist;
                // 壳体里镜头不能退到圆筒外面
                if (core.OwnShape.Inner && focus.y + off.y > 2f * core.OwnShape.Radius - 1.5f) off *= Mathf.Max(0.2f, (2f * core.OwnShape.Radius - 1.5f - focus.y) / off.y);
                Vector3 want = view.ToWorld(focus) + frame * off;
                // 突进时镜头先不动，人先冲出去，再跟上（CAM-01，用户 2026-12-10）；拖框选机器人的过程中也不动，否则框会偏
                if (core.Entity >= 0 && core.Alive && core.LastResult.Lunged > 0f) camHoldUntil = Time.unscaledTime + CamLungeHoldSec;
                bool camHeld = !shell && (Time.unscaledTime < camHoldUntil || BoxDragging);
                if (!camHeld) cam.transform.position = shell ? want : CamFollow(want);
                cam.transform.rotation = frame * rot;
                cam.fieldOfView = 50f;
            }

            cam.transform.position += HitCamShake();   // 卡肉时镜头震一下（ARC-R456）
            ArrivalShot();   // 飞到好友的最佳产区：落地的镜头（P0cApp.SpaceArrive.cs）
            var here = core; CineCamera();
            if (!ReferenceEquals(core, here) || phase != Phase.Playing) return;   // 撤离的镜头播完已经离开这一局：下面的规则、房间都没了（Unity 第三十二次查看：点“离开关卡”报空引用）
            if (CloseView && viewMode == 2 && Driving && transit == null && cine == null) view.DrawCockpit(cam, CockpitPose());   // 驾驶舱的窗框（ARC-R234、R238）
            DrawCommandMarkers();

            // 多层房间：俯视里只画当前这一层（ARC-R124）。“当前这一层”按脚下的地面算（跳起来不变）；第一、第三人称和横版不受影响
            view.HideFrom = float.PositiveInfinity;
            view.AllRooms = !(core.Entity >= 0 && core.Alive);   // 死了、观战：都画
            if (viewMode == 0 && !SideView && core.Terrain != null && core.Terrain.Course != null && core.Entity >= 0 && core.Alive && core.Terrain.LevelSpace(core.Predicted.Room))   // 球面房间没有“上面一层”
                view.HideFrom = core.Terrain.FloorBelow(core.Predicted.Room, core.Predicted.Pos.X, core.Predicted.Pos.Z, core.Predicted.Y) + core.Rules.Inner.FloorViewHeadroom;
            if (core.Terrain != null && core.Terrain.Solids != null && !core.Terrain.HasFort)   // 堡垒的围墙由 DrawFort 画（带破损的阶段）
            {
                var course = core.Terrain.Course;
                if (course != null && course.HiddenSolid.Length > 0)
                {
                    // 隐形的平台：己方的眼照到才画（ARC-R110）
                    unseenSolids = HiddenSolids.Unseen(course, core.Terrain.Solids, core.Growth.Obj, core.Growth.Seen ? core.Growth.Objects : 0, core.Rules, core.Faction, unseenSolids);
                    view.DrawSolids(core.Terrain.Solids, course.HiddenSolid, unseenSolids);
                }
                else view.DrawSolids(core.Terrain.Solids);
            }
            if (core.Terrain != null && core.Terrain.Movers.Length > 0) view.DrawMovers(core.Terrain.Movers);
            if (core.Terrain != null && core.Terrain.Course != null) view.DrawCourse(core.Terrain.Course, core.InnerCheckpoint, InnerAlarmOn ? Time.unscaledTime - innerAlarmAt : -1f, core.InnerCoverUp);
            if (core.Terrain != null && core.Terrain.Mech != null && core.MechState != null) view.DrawMech(core.Terrain, core.MechState, core.MechKeyAt, core.Rules.Inner, core.Rules.TickHz, core.FieldNow(), core.Rules);
            if (cam != null) view.BarFacing = cam.transform.rotation;   // 头顶的条正对相机（UI-04）
            view.ViewerFaction = core.Faction;
            for (int k = carried.Count - 1; k >= 0; k--)
            {
                float facing;
                Vector3 cp;
                if (!CarriedPos(carried[k], out cp, out facing)) { carried.RemoveAt(k); continue; }
                // 被卷走的人：画他本人的模型（飓风里转着、再被抛出去；水里贴着地面被带走）
                if (carried[k].Unit >= 0 && carried[k].Unit < core.Rules.Units.Length)
                    view.DrawPlayer(cp, facing, carried[k].Faction, carried[k].Unit, false, false, false, carried[k].Self ? -1f : 1f, false, core.Rules.Units[carried[k].Unit].Radius, new ArenaView.Pose { Time = (float)(clockMs * 0.001) });
                else view.DrawMarker(cp, new Color(0.85f, 0.92f, 1f), 2.4f);
            }
            for (int id = 0; id < core.EntityCount; id++)
            {
                RemoteEntity e;
                if (!core.GetRemote(id, clockMs, out e)) continue;
                if (id != core.Entity) OnColumn(id, ref e);   // 站在光柱里的人：原地升起（ARC-R417）
                // 躲在指挥室里的人变小（ARC-R371）：占的圈和整个人形都按这个比例
                // 自己按预测的运动状态（出了屋、身体还没放得下时仍是小的，MotorState.CommandSmall）；别人的快照里没有这一位，按位置
                view.BodySize = id == core.Entity ? (core.Predicted.CommandSmall ? core.Terrain.CommandScale : 1f) : CommandScaleOf(e.Kind, e.Faction, e.Room, e.Pos, e.Y);
                // 透镜按人本身在哪间屋里（或屋外）算，不按身上每一块的位置
                view.LensRoom = id == core.Entity ? core.Terrain.FortRoomAt(core.Predicted.Room, core.Predicted.Pos, core.Predicted.Y) : core.Terrain.FortRoomAt(e.Room, e.Pos, e.Y);
                view.LensSide = view.BodySize < 1f && view.LensRoom >= 0 ? ArenaView.LensInside : ArenaView.LensOutside;
                float radius = core.Rules.UnitDefAt(e.Unit).Radius * (e.Size > 0f ? e.Size : 1f) * view.BodySize; // 被缩小的画小一号
                if (id != core.Entity && (view.AboveFloor(e.Y) || view.OtherRoom(e.Room))) continue;   // 上面一层的人和守卫：俯视里不画（ARC-R124）
                view.DrawIn(id == core.Entity ? view.Room : e.Room);   // 按它所在的房间画（死了、观战时别的房间的也画）
                if (id == core.Entity)
                {
                    if (!core.Alive) continue;
                    Vector3 sp = SelfRenderPos();
                    LeapFor(id, sp, core.Unit, e.Faction);   // 在车旁跳起：一跃入舱的动画（ARC-R241）
                    float sg = GroundY(sp.x, sp.z);
                    if (sp.y > sg + 0.05f) view.DrawMarker(new Vector3(sp.x, sg, sp.z), new Color(0.15f, 0.15f, 0.18f), radius * 1.6f); // 离地时在地面画影子，俯视时好判断高度
                    if ((viewMode == 2 && CloseView) || LevelBuilding) continue; // 第一人称不画自己的身体；拼关卡时人站在镜头和模型之间，也不画
                    view.DrawOccluded(sp, e.Faction, radius); // 自己被掩体挡住时的提示（ARN-31）
                    var sw = core.Rules.Weapons[core.Rules.UnitDefAt(e.Unit).Weapon];
                    int shz = core.Rules.TickHz;
                    bool sCharge = core.Predicted.ChargeTicks > 0, sWind = core.Predicted.WindLeft > 0 || sCharge, sHeavy = sCharge || core.Predicted.WindHeavy;
                    float sTotal = Mathf.Max(1f, (core.Predicted.WindHeavy ? sw.HeavyWindupSec : sw.WindupSec) * shz);
                    float s01 = sCharge ? Mathf.Clamp01(core.Predicted.ChargeTicks / Mathf.Max(1f, sw.ChargeMaxSec * shz)) : Mathf.Clamp01(1f - core.Predicted.WindLeft / sTotal);
                    var sPose = Animate(id, sp, sWind, true, s01, sHeavy, selfFired, selfFiredHeavy, core.Predicted.StaggerLeft > 0, core.Predicted.InvulnLeft > 0, clockMs < core.OwnBeamUntilMs, clockMs);
                    selfFired = false;
                    view.Alpha = AwayInside(id) ? GhostAlpha : 1f;
                    var selfCar = core.Rules.UnitDefAt(e.Unit).Vehicle;   // 判断和画都用同一个单位：下车那一帧 core.Unit 已经换回人、快照里还是车（Unity 第十一次查看：DrawVehicle 空引用）
                    if (selfCar != null) DrawDriven(id, e.Unit, sp + HitCarShake(), core.Predicted.Facing, e.Faction, -1f, core.Predicted.DashLeft > 0, new Vector3(core.Predicted.DashDir.X, 0f, core.Predicted.DashDir.Z), core.Predicted.RocketJump && core.Predicted.VelY > 0f, core.Predicted.NoPower, core.Predicted.Lay);   // 开着蓝图搭的载具：画车（ARC-R229），零件按机构此刻的位置（ARC-R270），移动组件动起来、火箭风扇（ARC-R289）
                    else view.DrawPlayer(sp, core.Predicted.Facing, e.Faction, e.Unit, e.Golden, core.Predicted.SafeLeft > 0, core.Predicted.InvulnLeft > 0, -1f, true, radius * StationBodyScale(e.Faction, e.Golden), sPose);
                    if (core.Predicted.Chute) view.DrawChute(sp, e.Faction);   // 降落伞（ARC-R245）；别人的在下面画（ARC-R289）
                    view.Alpha = 1f;
                    if (core.Predicted.WindLeft > 0 || core.Predicted.ChargeTicks > 0) view.DrawWindup(sp, radius);
                    if (core.Predicted.StaggerLeft > 0) view.DrawStun(sp, (float)clockMs);
                    continue;
                }
                if (!e.Alive || e.Hidden) continue;
                if (e.Kind != EntityKind.Player)
                {
                    // 机器人与怪物：占位画法（一个带朝向的方块加护盾条），硬直照样提示
                    var unitPos = new Vector3(e.Pos.X, e.Y, e.Pos.Z);
                    var parked = core.Rules.UnitDefAt(e.Unit).Vehicle;
                    if (parked != null)   // 停着的蓝图载具（ARC-R229）；对局里刚造的还在组装（ARC-R258）
                    {
                        float built = AssemblyDone(id);
                        if (built < 1f) view.DrawVehicleAssembling(unitPos, e.Facing, parked, e.Faction, built, (float)(clockMs * 0.001));
                        else view.DrawVehicle(unitPos, e.Facing, PosedVehicle(id, e.Unit, false), e.Faction, e.Shield01, null, 0f, 0f, LayTilt(id, e.Unit, e.Lay));   // 停着的车翻倒着（STN-R96.3：等人推一把）
                        continue;
                    }
                    if (!DrawBossBody(id, in e, unitPos)) view.DrawUnit(unitPos, e.Facing, e.Kind, e.Faction, e.Unit, e.Shield01, radius);   // 首领是方块体（ARC-R452）：按姿势一块一块画，护甲、断尾都在里面
                    if (e.Kind == EntityKind.Robot) { DrawRobotWeapon(e.Unit, e.Facing, unitPos); DrawRobotCover(id, unitPos); }   // 手里的主武器；原地修理中、决战里当掩体的标记（P0cApp.RobotWorks.cs）
                    if (e.Staggered) view.DrawStun(unitPos, (float)clockMs);
                    DrawGrowBar(id, in e, unitPos);
                    continue;
                }
                LeapFor(id, new Vector3(e.Pos.X, e.Y, e.Pos.Z), e.Unit, e.Faction);
                float eg = GroundY(e.Pos.X, e.Pos.Z);
                if (e.Y > eg + 0.05f) view.DrawMarker(new Vector3(e.Pos.X, eg, e.Pos.Z), new Color(0.15f, 0.15f, 0.18f), radius * 1.6f);
                if (e.Faction == core.Faction) view.DrawOccluded(new Vector3(e.Pos.X, e.Y, e.Pos.Z), e.Faction, radius); // 友军被挡住时的提示（ARN-31）
                var ep = new Vector3(e.Pos.X, e.Y, e.Pos.Z);
                view.Alpha = AwayInside(id) ? GhostAlpha : 1f;   // 人在建筑的内部世界里：留在外面的身体半透明（ARC-R214）
                var theirCar = core.Rules.UnitDefAt(e.Unit).Vehicle;
                if (theirCar != null) { DrawDriven(id, e.Unit, ep, e.Facing, e.Faction, e.Shield01, e.RocketDash, Vector3.zero, e.RocketUp, e.NoPower, e.Lay); view.Alpha = 1f; continue; }   // 别人开着蓝图搭的载具：和自己的同一段画法（ARC-R289）
                view.DrawPlayer(ep, e.Facing, e.Faction, e.Unit, e.Golden, e.Safe, e.Dodging, e.Shield01, false, radius * StationBodyScale(e.Faction, e.Golden),
                    Animate(id, ep, e.Windup, false, 0f, false, false, false, e.Staggered, e.Dodging, e.Beam && e.BeamTarget != -2, clockMs));
                view.Alpha = 1f;
                if (e.Chute) view.DrawChute(ep, e.Faction);   // 别人的降落伞（ARC-R245、R289）
                if (e.Windup) view.DrawWindup(new Vector3(e.Pos.X, e.Y, e.Pos.Z), radius); // 对手正在前摇或蓄力：看得见才有得博弈
                if (e.Staggered) view.DrawStun(new Vector3(e.Pos.X, e.Y, e.Pos.Z), (float)clockMs);
            }
            view.BodySize = 1f; view.LensSide = ArenaView.LensByPlace; view.LensRoom = -1;

            view.DrawIn(view.Room);
            RenderStation();   // 空间站圆环中心的轮毂（V0.27.5）
            AssemblyYardMark();   // 从试验台去试开拼好的车：载具试验场里标出自己的那一辆（P0cApp.Assembly.cs）
            AssemblyFrame();      // 拼装台上的东西：自己在拼的、或者正在看的那个人的（空间站的蓝图试验场、自己产区的载具车间门口）
            RenderZoneShip();  // 产区里停在落点的运输船（STN-R33）
            RenderGroundPlaceGhost();   // 在产区里对着地面摆蓝图的虚影（STN-R67 第 2 步）
            RenderBuildGhost();   // 当场建造：正在放的那一栋的虚影（TPL-R15）
            if (core.Pve.Seen) RenderPve();
            else if (core.Terrain != null && core.Terrain.HasFort) RenderVisitFort();   // 闲逛（ARC-R216）：没有 PvE 对局，堡垒好好的，入口开着
            core.GetProjectiles(clockMs, projs);
            for (int i = 0; i < projs.Count; i++)
            {
                if (projs[i].Owner == core.Entity || view.OtherRoom(projs[i].Room)) continue; // 自己的子弹用本地预测的那一份，立即出现；别的房间里的不画
                view.DrawIn(projs[i].Room);
                view.DrawProjectile(new Vector3(projs[i].Pos.X, projs[i].Y, projs[i].Pos.Z), projs[i].Angle, false);
            }
            view.DrawIn(view.Room);
            // 激光束：自己的按本地预测立刻画，别人的按服务器给的状态画
            float bc = core.Rules.SightHeight;
            for (int id = 0; id < core.EntityCount; id++)
            {
                RemoteEntity e; Vector3 from, to; float facing, bpitch = 0f; int target; float glow = 0.5f;
                // 激光横扫：面前一个扇形（GDD-02-R006.3）
                bool sweep = false; Vector3 sFrom = Vector3.zero; float sFacing = 0f;
                if (id == core.Entity) { if (core.Alive && clockMs < core.OwnSweepUntilMs) { sweep = true; sFrom = SelfRenderPos() + Vector3.up * bc; sFacing = core.Predicted.Facing; } }
                else if (core.GetRemote(id, clockMs, out e) && e.Alive && !e.Hidden && e.Beam && e.BeamTarget == -2) { sweep = true; sFrom = new Vector3(e.Pos.X, e.Y + bc, e.Pos.Z); sFacing = e.Facing; }
                if (sweep)
                {
                    var lw = core.Rules.Weapons[4];
                    float half = Mathf.Acos(lw.SweepCos);
                    for (int k = -3; k <= 3; k++)
                    {
                        float an = sFacing + half * k / 3f;
                        Vec2 sp2; float spy;
                        core.OwnShape.FromLocal(new Vec2(sFrom.x, sFrom.z), sFrom.y, new Vec2(Mathf.Cos(an), Mathf.Sin(an)) * lw.SweepRange, 0f, out sp2, out spy);
                        view.DrawBeam(sFrom, new Vector3(sp2.X, spy, sp2.Z), new Color(0.6f, 0.95f, 1f), 0.09f);
                    }
                    continue;
                }
                if (id == core.Entity)
                {
                    if (!core.Alive || clockMs >= core.OwnBeamUntilMs) continue;
                    from = SelfRenderPos() + Vector3.up * bc; facing = core.Predicted.Facing; bpitch = core.OwnBeamPitch; target = core.OwnBeamTarget; glow = 0.4f + 0.6f * core.Focus01;
                    e = default(RemoteEntity); e.Unit = core.Unit;
                }
                else
                {
                    if (!core.GetRemote(id, clockMs, out e) || !e.Alive || e.Hidden || !e.Beam) continue;
                    from = new Vector3(e.Pos.X, e.Y + bc, e.Pos.Z); facing = e.Facing; target = e.BeamTarget;
                }
                RemoteEntity te;
                if (target == core.Entity && core.Alive) to = SelfRenderPos() + Vector3.up * bc;
                else if (target >= 0 && core.GetRemote(target, clockMs, out te) && te.Alive) to = new Vector3(te.Pos.X, te.Y + bc, te.Pos.Z);
                else
                {
                    float range = core.Rules.Weapons[core.Rules.UnitDefAt(e.Unit).Weapon].Range;
                    Vec2 bp2; float bpy;
                    core.OwnShape.FromLocal(new Vec2(from.x, from.z), from.y, new Vec2(Mathf.Cos(facing), Mathf.Sin(facing)) * (Mathf.Cos(bpitch) * range), Mathf.Sin(bpitch) * range, out bp2, out bpy);
                    to = new Vector3(bp2.X, bpy, bp2.Z);
                }
                view.DrawBeam(from, to, Color.Lerp(new Color(0.3f, 0.8f, 1f), Color.white, glow), 0.05f + 0.07f * glow);
            }
            DrawArmFx();   // 激光炮的光、铁笼（ARC-R268、R269）
            DrawShowcase();   // 机器人车间门口展示位上的模特（TPL-R50）
            // 爆炸：0.35 秒内从小放大
            for (int i = blasts.Count - 1; i >= 0; i--)
            {
                float t = (float)(clockMs - blasts[i].At) / 350f;
                if (t >= 1f) { blasts.RemoveAt(i); continue; }
                view.DrawBlast(blasts[i].Pos + Vector3.up * 0.25f, blasts[i].Radius * (0.3f + 0.7f * t), new Color(1f, 0.6f, 0.2f, 0.55f * (1f - t)));
            }

            core.GetOwnGhosts(ownShots, ownShotY);
            for (int i = 0; i < ownShots.Count; i++)
                view.DrawProjectile(new Vector3(ownShots[i].X, ownShotY[i], ownShots[i].Z), core.Predicted.Facing, true);
        }

        void ConsumeEvents()
        {
            for (int i = 0; i < core.Events.Count; i++)
            {
                var e = core.Events[i];
                TraceEvent(e);
                switch (e.Type)
                {
                    case MatchEventType.VehicleBuilt: VehicleBuiltEvent(e); break;   // 对局里造载具（ARC-R258）：开始放组装动画
                    case MatchEventType.VehicleTransform: VehicleTransformEvent(e); break;   // 变形：机构真的动过去（ARC-R270）
                    case MatchEventType.VehicleRefused: VehicleRefusedEvent(e); break;
                    case MatchEventType.VehicleFire: VehicleFireEvent(e); break;     // 车上的攻击组件开火（ARC-R269）
                    case MatchEventType.VehicleCage: VehicleCageEvent(e); break;     // 铁笼扔出去、落下（ARC-R268）
                    case MatchEventType.Kill:
                    {
                        if (core.Rules.Inner.Enabled && e.A < 0) break;   // 内部关卡里掉下去：不出文字，人回到检查点就是说明（ARC-R67）
                        // 只播报玩家被击杀：机器人与怪物成百上千，逐条播报会把这一栏刷满
                        RemoteEntity dead;
                        if (core.GetRemote(e.B, clockMs, out dead) && dead.Kind == EntityKind.Player) Feed(Fighter(e.A) + T(" killed ", " 打倒了 ") + Fighter(e.B));
                        break;
                    }
                    case MatchEventType.RoundStart: if (!InStation || InStationCage) Feed(T("round " + e.A + " started", "第 " + e.A + " 回合开始")); break;   // 空间站里只有在笼子里的人才提示（Unity 第三十一次查看）
                    // ---- PvE 对局（占位文字）----
                    case MatchEventType.PvePhase:
                        if (e.A == (int)PvePhase.Boss) Feed(T("THE CHIEF HAS ARRIVED: kill it before the match ends", "首领来了：在对局结束前打倒它"));
                        else if (e.A == (int)PvePhase.Swarm && e.B > 0) Feed(e.B > 1 ? T("an ELITE SQUAD has entered the zone", "一队精英进了产区") : T("an ELITE has entered the zone", "一只精英进了产区"));
                        break;
                    case MatchEventType.PartBroken: Feed("chief part BROKEN: " + PartName(e.B, e.C)); break;
                    case MatchEventType.BossHit: BossHitSeen(e.A, e.B, (int)e.C - 1, e.D, new Vector3(e.X, e.P * 0.01f, e.Z)); break;   // 卡肉的画面（ARC-R496）
                    case MatchEventType.BossGrow: Feed(e.B == 0 ? T("the chief is TRANSFORMING", "首领正在变身") : e.B == 1 ? T("the chief has GROWN", "首领巨大化了") : T("transformation INTERRUPTED", "变身被打断了")); break;
                    case MatchEventType.PartSevered: Feed("chief part SEVERED: " + PartName(e.B, e.C)); break;
                    case MatchEventType.MaterialDrop: if (e.D != 255) Feed(T("the chief dropped ", "首领掉了 ") + ((int)e.C < core.Rules.Materials.Length ? core.Rules.Materials[(int)e.C] : "material")); break; // 只报首领部位掉的（落在地上，谁捡归谁）；小怪掉的太多
                    case MatchEventType.LootRefused:
                        if (e.A != core.Entity) break;
                        Feed((int)e.C == (int)LootRefusal.PackFull ? T("backpack is full: drop something (C, then pick and drop)", "背包满了，捡不起来：按 C 打开背包，选中再扔掉一些") : T("the ground here is full: cannot drop", "地上放满了，扔不下去"));
                        break;
                    case MatchEventType.InnerCleared:   // 每个人第一次到终点各一条；第一个到的那一下关卡通关，之后照常玩（ARC-R188）
                        if (e.A == core.Entity) innerMyTime = e.V;   // 自己的通关用时（服务器算的）：顶部的用时停在这里
                        if (e.A == core.Entity && LevelTryGoal() != null) break;   // 自己的关卡试玩：顶上“离开关卡”那一条一直写着，不再弹一遍
                        Feed(e.C == 1 ? (e.A == core.Entity ? T("you reached the goal: level cleared", "你到达终点：通关") : T(Name(e.A) + " reached the goal: level cleared", Name(e.A) + " 到达终点：通关"))
                                      : (e.A == core.Entity ? T("you reached the goal too", "你也到达了终点") : T(Name(e.A) + " reached the goal too", Name(e.A) + " 也到达了终点")));
                        break;
                    // 机关的变化不给文字提示（ARC-R67，用户 2026-12-12 08:20）：靠画面自己说明——连线亮起来、板开过来、门打开
                    case MatchEventType.RobotRepair: { RemoteEntity fixing; RobotRepairSeen(e.A, core.GetRemote(e.A, clockMs, out fixing) && fixing.Faction == core.Faction); break; }
                    case MatchEventType.PowerRestart: powerRestartEnd = Time.unscaledTime + e.C / (float)core.Rules.TickHz; Feed(T("the power plan changed: the power system is restarting (" + Mathf.CeilToInt(e.C / (float)core.Rules.TickHz) + " s)", "供电计划改了：电力系统重启中（" + Mathf.CeilToInt(e.C / (float)core.Rules.TickHz) + " 秒）")); break;   // STN-R118.2
                    case MatchEventType.Showdown: Feed(T("SHOWDOWN: nobody respawns now. Wipe them out.", "决战开始：不再复活，先全灭对方的一方获胜")); break;
                    case MatchEventType.LootSettled:
                        if ((int)e.B + (int)e.C == 0) break;
                        Feed((e.A != 0 ? T("left on the ground, sent to the landlord's warehouse: ", "地上没捡的已送进地主的仓库：") : T("left on the ground and lost: ", "没有打下产区，地上没捡的都消失了：")) + T("gear ", "装备 ") + (int)e.B + T(", materials ", "，素材 ") + (int)e.C);
                        break;
                    case MatchEventType.LootTaken:
                        if (e.A != core.Entity) break;
                        if (e.B == Pickup.Coins) Feed(T("picked up coins: ", "捡到货币：") + (int)e.C);   // 一堆钱（ARC-R345）
                        else if (e.B == Pickup.Gear) Feed(T("picked up gear: ", "捡到装备：") + (core.GearText((int)e.C) != null ? ItemDetail(core.Rules, EquipRules.OneItem(core.GearText((int)e.C))) : "?"));
                        else
                        {
                            Feed(T("picked up ", "捡到 ") + (e.B - Pickup.MaterialBase < core.Rules.Materials.Length ? core.Rules.Materials[e.B - Pickup.MaterialBase] : "?") + " x" + (int)e.C);
                            if (RobotForge.IsPartMaterial(e.B - Pickup.MaterialBase)) RemindPassword("parts");   // 第一次拿到首领部位材料：没设密码的提醒一次（TPL-R176）
                        }
                        break;
                    case MatchEventType.ElementTaken: if (e.A == core.Entity && e.B == Pickup.FlaskCharge) Feed(T("picked up a flask charge", "捡到一次血瓶充能")); else if (e.A == core.Entity) Feed("picked up a " + RogTitle(e.B % Rog.Dims) + " element: " + (e.B % Rog.Dims + 1) + " = main weapon, " + (e.B % Rog.Dims + 4) + " = secondary"); break;
                    case MatchEventType.RogueLevel: if (e.A == core.Entity) Feed(T((e.D == 1 ? "secondary " : "main weapon ") + RogTitle(e.B % Rog.Dims) + " is now level " + e.C, (e.D == 1 ? "副武器" : "主武器") + RogTitle(e.B % Rog.Dims) + "升到 " + e.C + " 级")); break;
                    case MatchEventType.StationBuff: if (e.A == core.Entity) Feed(T("energy station: every roguelike level +1 for a while", "能量站：一段时间内肉鸽等级全部 +1")); break;
                    case MatchEventType.FortBuildingDestroyed: Feed(core.Terrain.FortBuildingIsWall(e.B) ? T("a fortress wall has been reduced to ruins", "堡垒的一栋外墙被打成了废墟") : T("a fortress facility has been reduced to ruins", "堡垒的一座功能设施被打成了废墟")); break;
                    case MatchEventType.AnimalAppeared: Feed(T("an energy animal appeared: stay close to it to capture it", "出现了能源动物：靠近它就能捕获")); break;
                    case MatchEventType.AnimalCaptured: Feed(Name(e.A) + " captured an energy animal" + (e.C == 1 ? " (HIGH grade)" : "")); break;
                    case MatchEventType.BeaconPlaced: if (ZonePvpMatch) break; Feed(T("beacon placed: the next pod lands there", "信标已放下：下一个空投舱落在那里")); break;
                    case MatchEventType.PodRefused: if (ZonePvpMatch && e.A != core.Faction) break;   // 对面被拒的不关我的事
                        Feed(ZonePvpMatch ? PodRefusedWhy(e.B) : T("beacons must be next to the fortress or to your own robots", "信标只能放在堡垒或己方机器人旁边")); break;
                    case MatchEventType.Displaced:
                    {
                        if (e.A == core.Entity) Feed(e.B == (int)ZoneEvent.Hurricane ? "swept away by the hurricane (no damage)" : "swept away by the water (no damage)");
                        RemoteEntity ce;
                        if (e.A == core.Entity) carried.Add(new Carried { From = new Vector3(core.Predicted.Pos.X, core.Predicted.Y, core.Predicted.Pos.Z), To = new Vector3(e.X, 0f, e.Z), StartMs = clockMs, Cause = (ZoneEvent)e.B, Unit = core.Unit, Faction = core.Faction, Self = true, Angle = (float)(clockMs * 0.001 % 6.28) });
                        else if (core.GetRemote(e.A, clockMs, out ce) && ce.Kind == EntityKind.Player) carried.Add(new Carried { From = new Vector3(ce.Pos.X, ce.Y, ce.Pos.Z), To = new Vector3(e.X, 0f, e.Z), StartMs = clockMs, Cause = (ZoneEvent)e.B, Unit = ce.Unit, Faction = ce.Faction, Angle = e.A * 1.7f });
                        break;
                    }
                    case MatchEventType.ZoneEvent: Feed(ZoneText(e.A, e.B)); break;
                    case MatchEventType.TerrainChanged: Feed("terrain changed: everyone back to the safe zone"); break;
                    case MatchEventType.Removed: Feed(Name(e.A) + (e.B == Simulation.RemovedToHall ? " held the gold edge two rounds in a row: out of the cage, golden and bigger for 10 minutes" : " held the gold edge two rounds in a row and was sent out")); break;
                    case MatchEventType.Explode:
                        blasts.Add(new Blast { Pos = new Vector3(e.X, e.P / 100f, e.Z), Radius = e.V, At = clockMs });
                        break;
                    case MatchEventType.Hit:
                        if (e.B == core.Entity && e.D == (int)HitVerdict.Hit) hitFlash = 0.25f;
                        // 自己瞄中的出手没有造成伤害时，明确告诉玩家原因（NET-02）
                        if (e.A == core.Entity)
                        {
                            if (e.D == (int)HitVerdict.Dodged) Note("DODGED");
                            else if (e.D == (int)HitVerdict.Blocked) Note("BLOCKED BY COVER");
                            else if (e.D == (int)HitVerdict.SafeZone) Note("PROTECTED");
                            else if (e.D == (int)HitVerdict.Hit) Note("HIT " + Mathf.RoundToInt(e.V));
                        }
                        else if (e.B == core.Entity && e.D == (int)HitVerdict.Dodged) Note("you dodged");
                        break;
                }
            }
            core.Events.Clear();
        }

        string note = ""; float noteTimer;
        void Note(string t) { note = t; noteTimer = 0.9f; }
    }
}
