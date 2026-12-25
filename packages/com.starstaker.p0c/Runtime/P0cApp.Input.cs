// 客户端：输入（键鼠、触屏）（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：ReadInput、ReadTouch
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
        // ------------------------------------------------------------------ 输入
        void ReadInput()
        {
            inMove = new Vec2(0, 0); inButtons = 0; inMoveY = 0f; inAutoPitch = true; inPitch = 0f;
            UpdateFrames();
            FriendNotices();   // 好友的提示进消息栏（P0cApp.Friends.cs）
            if (cine != null || Arriving) return;   // 播镜头（含落地的镜头）的时候人不动（撤离的那一段还在房间里：发的是不动的输入）
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            var ts = Touchscreen.current;
            if (mouse != null) TrackPress(mouse);
            TrackCombatMouse(mouse);   // 鼠标按在屏幕上的战斗键上（P0cApp.CombatKeys.cs）
            if (accountPanel) { if (EscPressed(kb)) accountPanel = false; return; }   // 账号面板开着人不动（按住 W 也不走，Unity 查看 r537），Esc 关；好友面板一样
            if (friendsPanel) { if (EscPressed(kb)) friendsPanel = false; return; }
            if (ChatTyping) { showScore = false; Cursor.lockState = CursorLockMode.None; return; }   // 在聊天框里打字：人不动，字母不当作键（P0cApp.ChatGui.cs）
            bool mapKey = kb != null && !Typing && kb.mKey.wasPressedThisFrame;   // M：开、关大地图（也能点小地图、点大地图左上的 ×，P0cApp.MapView.cs）
            if (mapOpen) { if (EscPressed(kb) || mapKey) mapOpen = false; return; }   // 大地图开着人不动
            if (mapKey && core.Entity >= 0 && !AnyPanelOpen) OpenBigMap();
            if ((podsOpen || deskNaming || stationPanel == StationUse.Challenge) && Typing) return;   // 正在打编队的名字、产区的名字、操作台搜的字：键盘不当作操作（人不动、G 不关面板）
            if (parkingOpen) PrepareThumbs();   // 停车场菜单的模型图：每帧在这里备好（不靠键盘那一段：手机上没有键盘）
            // 交互键 G、或点屏幕上的“投入”按钮（P0cApp.Hud.cs）：在指挥室里，站在储物箱旁是存素材，站在传送门上是传送；占领时站在船边是把素材投进船（ARC-R375、TPL-R20）
            ZonePvpSend();   // 产区 PvP：屏幕上“投运兵舱”“从车间出兵”的按钮
            if (depositTap) { depositTap = false; if ((InCommandRoom || AtClaimShip) && core.Entity >= 0) { int gn = core.WriteInteract(sendBuf); NetSend(sendBuf, gn); } }
            // 交互键（键盘的 G、触屏的功能键是同一下，P0cApp.Interact.cs）：不放在下面键盘那一段里——手机上没有键盘
            {
                bool interact = InteractPressed(kb);
                if (interact && Assembling && !InStation) { AssemblyToggle(); interact = false; }   // 游历里拼着：交互键是不拼了（STN-R93）
                if (interact && !Driving && LyingCarBeside() >= 0) interact = false;   // 旁边有翻倒的车：按住 G 是推一把（下面），这一下不再进船、开菜单（Unity 查看 r578：车翻在运输船旁边，推车和进船撞在一起）
                if (!Assembling && FieldAssemblyShown && Pad != null && Pad.selectButton.wasPressedThisFrame) AssemblyToggle();   // 手柄的小键（View）：开始拼
                bool parkingKey = ParkingKeys(kb, interact);   // 产区的停车场：车位旁开菜单（TPL-R44）；这一下归停车场
                if (!parkingKey && interact && (InCommandRoom || AtClaimShip)) depositTap = true;   // 指挥室里站在储物箱旁是存素材，站在传送门上是传送（ARC-R375）
                if (InStation) StationKeys(kb, interact);   // 空间站：走到功能物件跟前用交互键（P0cApp.Station.cs）
                if (CameByShip && !parkingKey) ZoneShipKeys(kb, interact);   // 产区里：船边按 G 回空间站，指挥室里按 G 开 PvE（STN-R35、R37）
                if (!InStation && gearOpen && EscPressed(kb)) gearOpen = false;   // 对局里、产区里也能按 Esc 关背包（空间站里的在 StationKeys）
                if (BagPressed(kb)) gearOpen = !gearOpen;   // 背包键：键盘 C、手柄 +（TPL-R171；装备、背包与仓库，GearUi.cs）
            }
            if (kb != null)
            {
                float x = (kb.dKey.isPressed ? 1 : 0) - (kb.aKey.isPressed ? 1 : 0);
                float z = (kb.wKey.isPressed ? 1 : 0) - (kb.sKey.isPressed ? 1 : 0);
                inMove = new Vec2(x, z);
                // 空格跳跃（满级飞行时升空），左 Shift 降落（STN-R115：闪避、重击、副武器、血瓶四个键归 Q、E、F、R，P0cApp.CombatKeys.cs）
                if (kb.spaceKey.wasPressedThisFrame) jumpLatch = true;
                if (kb.bKey.wasPressedThisFrame && core.Rules != null && core.Rules.Pve.Active && core.Entity >= 0) { int bn = core.WriteBeacon(sendBuf, core.Predicted.Pos); NetSend(sendBuf, bn); } // PvE：把信标放到自己脚下
                if (kb.leftShiftKey.wasPressedThisFrame) flyDir = -1;
                // 降落途中按空格：恢复飞行，重新升回飞行高度，而不是继续降到落地（ARN-41）。在地面上按空格同样直接起飞
                if (kb.spaceKey.wasPressedThisFrame && core.Predicted.Flight >= MatchRuleSet.MaxFlight) flyDir = 1;
                if (!core.Alive || (flyDir < 0 && core.Predicted.Y <= GroundY(core.Predicted.Pos.X, core.Predicted.Pos.Z) + 0.01f)) flyDir = 0;
                // 俯视视角的飞行高度是固定的（ARN-24）：八角笼为天花板；壳体里没有天花板，占位取 12 米，不越过中心
                float mobaTop = core.OwnShape.Shell ? Mathf.Min(12f, core.OwnShape.Radius - 2.5f) : float.MaxValue;
                inMoveY = flyDir > 0 && core.Predicted.Y >= mobaTop ? 0 : flyDir;
                // 满级飞行：按住空格就是升空，俯冲途中按空格可以重新飞起来（ARN-40）。俯视视角到了固定高度就不再升
                bool canFly = core.Predicted.Flight >= MatchRuleSet.MaxFlight;
                bool capped = canFly && !CloseView && core.Predicted.Y >= mobaTop;
                if (capped) jumpLatch = false;
                else if (canFly && kb.spaceKey.isPressed) inButtons |= InputCmd.Jump;
                if ((kb.tKey.isPressed || transformTap) && Driving) inButtons |= InputCmd.Transform;   // 开着车：T（或驾驶室里的按钮）让全车的运动机构开、关一次（变形，ARC-R270）
                // 人在车外、旁边有翻倒的车：按住 G（或屏幕上的“推一把”）就是推（变形键那一位，STN-R96.3、R99.2；Simulation.StepPush）
                if (!Driving && (pushHeld || (kb.gKey.isPressed && LyingCarBeside() >= 0))) inButtons |= InputCmd.Transform;
                pushHeld = false;
                transformTap = false;
                // 局内成长：1、2、3 把带着的范围、速度、追踪元素用在主武器上，4、5、6 用在副武器上（副武器、血瓶的键在 P0cApp.CombatKeys.cs）
                if (core.Rules != null && core.Rules.Growth.Enabled && core.Entity >= 0)
                {
                    int use = kb.digit1Key.wasPressedThisFrame ? 0 : kb.digit2Key.wasPressedThisFrame ? 1 : kb.digit3Key.wasPressedThisFrame ? 2
                            : kb.digit4Key.wasPressedThisFrame ? 3 : kb.digit5Key.wasPressedThisFrame ? 4 : kb.digit6Key.wasPressedThisFrame ? 5 : -1;
                    if (use >= 0) { int un = core.WriteUseElement(sendBuf, use % 3, use >= 3); NetSend(sendBuf, un); }
                    // 7、8、9：把带着的范围、速度、追踪元素扔在脚下给队友（PVE-88）
                    int drop = kb.digit7Key.wasPressedThisFrame ? 0 : kb.digit8Key.wasPressedThisFrame ? 1 : kb.digit9Key.wasPressedThisFrame ? 2 : -1;
                    if (drop >= 0) { int dn = core.WriteDropElement(sendBuf, drop); NetSend(sendBuf, dn); }
                }
                showScore = kb.tabKey.isPressed;
                if (kb.vKey.wasPressedThisFrame && !touchUi)
                {
                    viewMode = (viewMode + 1) % (BoxView ? 2 : 3);   // 箱庭里没有第一人称
                    if (viewMode == 1) lookInit = false; // 从俯视切过来：朝角色面对的方向看
                }
            }
            // 指挥机器人（PVE-113）：指挥模式里鼠标、触摸归指挥用，不出手
            bool commanding = ReadCommandInput(kb, mouse, ts);
            bool close = CloseView && mouse != null && kb != null;
            if (mouse != null) { float wheel = mouse.scroll.ReadValue().y; if (wheel != 0f) TopPullWheel(Mathf.Sign(wheel)); }   // 游历时滚轮拉远、拉近俯视镜头（P0cApp.Render.cs）
            bool choosing = ColumnAsksMe() || (!core.Alive && SpawnPickShown);   // 站在光柱图案里等着点图示（ARC-R425、R427）：放开鼠标让他点，这时不出手
            bool freeLook = !showScore && !choosing && !ZonePvpOver && !stationLeaveOpen && !StationPanelOpen && !Assembling && !(InStation && gearOpen) && !zonePveOpen && !zonePvpOpen && !zoneDeskHere && !zoneShipOpen && !parkingOpen && !buildPanel && !BuildBusy;   // 没开面板的时候才转视角（原来的锁鼠标条件）
            // 第一、第三人称不再锁鼠标（STN-R114）：平时指针放开，屏幕上的键都点得到；按住右键拖才转视角，拖的时候藏起指针
            bool looking = close && freeLook && !commanding && mouse.rightButton.isPressed;
            Cursor.lockState = looking ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !looking;
            if (close)
            {
                // 鼠标转视线：左右绕镜头的“上”转，上下绕镜头的“右”转；俯仰限制在正负 80 度
                Vector2 md = mouse.delta.ReadValue();
                if (CarLook(md, looking)) { }   // 开着蓝图搭的载具：视线跟着车头，座位上摇头看（STN-R99.1，P0cApp.DriveView.cs）
                else if (looking)
                {
                    lookW = Quaternion.AngleAxis(md.x * LookSens, camUpW) * lookW;
                    Vector3 rt = Vector3.Cross(camUpW, lookW);
                    if (rt.sqrMagnitude > 1e-6f) lookW = Quaternion.AngleAxis(-md.y * LookSens, rt.normalized) * lookW;
                }
                float sinP = Mathf.Clamp(Vector3.Dot(lookW, camUpW), -0.985f, 0.985f);
                Vector3 flat = Vector3.ProjectOnPlane(lookW, camUpW);
                if (flat.sqrMagnitude > 1e-6f) lookW = (flat.normalized * Mathf.Sqrt(1f - sinP * sinP) + camUpW * sinP).normalized;
                // 视线换到脚下的坐标系里：x、z 在地面内，y 是朝上的分量
                Vector3 ll = Quaternion.Inverse(view.FrameRot(SelfRenderPos())) * lookW;
                Vector2 f2 = new Vector2(ll.x, ll.z);
                f2 = f2.sqrMagnitude > 1e-6f ? f2.normalized : new Vector2(1, 0);
                Vec2 fwd = new Vec2(f2.x, f2.y), right = new Vec2(f2.y, -f2.x);
                float mx = inMove.X, mz = inMove.Z;
                bool hover = core.Predicted.Hover;
                // 飞行中只有“前进”沿着视线走：抬头前进就上升，低头前进就下降（俯冲，ARN-20）。后退和左右平移保持当前高度，平行于地面
                bool along = hover && mz > 0f;
                // 开着蓝图搭的载具：前后、左右是油门和方向（相对车头，STN-R96.1），不跟着视线转
                if (!AsmDriving) inMove = right * mx + fwd * (along ? mz * Mathf.Sqrt(Mathf.Max(0f, 1f - ll.y * ll.y)) : mz);
                float camVert = mz > 0f ? mz * ll.y : 0f;
                // 刚越过中心时服务器会把升降输入反向，直到松开（按住空格就一路飞到对面）；视线的朝上分量已经随坐标系翻过来了，所以先抵消掉
                if (core.Predicted.FlipInvert) camVert = -camVert;
                inMoveY = Mathf.Clamp((core.Predicted.Flight >= MatchRuleSet.MaxFlight && kb.spaceKey.isPressed ? 1 : 0) - (kb.leftShiftKey.isPressed ? 1 : 0) + camVert, -1f, 1f);   // 升：空格（满级飞行），降：左 Shift（STN-R115）
                flyDir = 0;
            }
            else if (core.Entity >= 0 && core.OwnShape.Shell && lookInit && !AsmDriving)
            {
                // 俯视：WASD 相对屏幕方向；屏幕朝上的方向贴着地面、随移动连续地转，换到脚下的坐标系里交给模拟
                Vector3 mw = Quaternion.LookRotation(northW, lastUpW) * new Vector3(inMove.X, 0, inMove.Z);
                Vector3 ml = Quaternion.Inverse(view.FrameRot(SelfRenderPos())) * mw;
                inMove = new Vec2(ml.x, ml.z);
            }
            if (!touchUi && mouse != null && core.Entity >= 0)
            {
                // 瞄准点是鼠标指针（第一、第三人称也是，STN-R114）；按住右键转视角时指针藏起来，瞄屏幕中心。
                // 按着屏幕上的“重击”键时不跟指针（指针在键上）：瞄按下之前最后指着的地方
                Vector2 ptr = mouse.position.ReadValue();
                bool onCombatKey = ckMouse >= 0 || CombatKeyAt(ptr) >= 0;   // 指着、按着屏幕上的战斗键（P0cApp.CombatKeys.cs）
                if (ckMouse < 0) aimMp = ptr;
                Vector2 mp = close && looking ? new Vector2(Screen.width * 0.5f, Screen.height * 0.5f) : aimMp;
                var ray = cam.ScreenPointToRay(new Vector3(mp.x, mp.y, 0));
                float center = core.Rules.SightHeight;
                Vector3 me = SelfRenderPos(); me.y += center;
                // 下面的 la 是瞄准点相对自己身体中心的位置，按自己所在处的坐标系：x、z 在地面内，y 是高度差。壳体里各处的“上”不同，所以都换到自己这里来算
                Vector3 meW = view.ToWorld(me); Quaternion meInv = Quaternion.Inverse(view.FrameRot(me));
                Vector3 la = Vector3.zero;
                // 自动瞄准：准星、鼠标指着某个敌人或敌方打得中的真眼（按屏幕距离）就直接朝它瞄，不管它在地面还是空中，也不管自己在不在空中。
                // 选谁由 AimAssist.Pick 定（ROG-08、ROG-10；规则写在那里，有测试），这里只负责把候选和它们离准星的屏幕距离交过去
                var gw = core.Growth;
                int trackLv = gw.Seen && gw.Own && gw.Main != null ? gw.Main[Rog.Track] + (gw.BuffTicks > 0 ? 1 : 0) : 0;
                aimBodyPx.Clear(); aimBodyPos.Clear(); aimBodyAt.Clear(); aimEyePx.Clear(); aimEyePos.Clear(); aimEyeAt.Clear();
                for (int id = 0; id < core.EntityCount; id++)
                {
                    RemoteEntity e;
                    if (id == core.Entity || !core.GetRemote(id, clockMs, out e) || !e.Alive || e.Hidden || e.Room != view.Room || !core.Rules.IsHostile(core.Faction, e.Faction)) continue; // 中立的能源动物不是瞄准对象；别的房间里的打不着
                    Vector3 w = view.ToWorld(new Vector3(e.Pos.X, e.Y + center, e.Pos.Z));
                    Vector3 s = cam.WorldToScreenPoint(w);
                    aimBodyPx.Add(s.z > 0f ? Vector2.Distance(new Vector2(s.x, s.y), mp) : float.MaxValue); aimBodyPos.Add(e.Pos); aimBodyAt.Add(w);
                }
                for (int k = 0; gw.Seen && k < gw.Objects; k++)
                {
                    var o = gw.Obj[k];
                    if (o.Kind != SecondaryKind.Eye || (o.Flags & ObjFlags.Hittable) == 0 || (o.Flags & ObjFlags.Unseen) != 0 || o.Room != view.Room || !core.Rules.IsHostile(core.Faction, o.Faction)) continue;
                    Vector3 w = view.ToWorld(new Vector3(o.Pos.X, GroundY(o.Pos.X, o.Pos.Z) + o.Lift, o.Pos.Z));
                    Vector3 s = cam.WorldToScreenPoint(w);
                    aimEyePx.Add(s.z > 0f ? Vector2.Distance(new Vector2(s.x, s.y), mp) : float.MaxValue); aimEyePos.Add(o.Pos); aimEyeAt.Add(w);
                }
                int aimIndex;
                var aimKind = AimAssist.Pick(close, trackLv, core.Rules.Weapons[core.Rules.Units[core.Unit].Weapon].Class == DamageClass.Ranged, Screen.height * AimPickFrac, AimEyeOverDist,
                    aimBodyPx, aimBodyPos, aimEyePx, aimEyePos, out aimIndex);
                aimPick = (int)aimKind;
                bool picked = aimKind != AimPickKind.None;
                Vector3 aimAt = aimKind == AimPickKind.Body ? aimBodyAt[aimIndex] : aimKind == AimPickKind.Eye ? aimEyeAt[aimIndex] : Vector3.zero;
                // 否则：第一、第三人称朝准星方向远处的一点；俯视朝鼠标指着的地面点（身体中心的高度）
                if (!picked && close) { aimAt = ray.origin + ray.direction * 30f; picked = true; }
                if (picked) la = meInv * (aimAt - meW);
                else if (SideView)
                {
                    // 横版（ARC-R61）：鼠标在画面的那个竖直平面里 360 度瞄准。瞄准点是鼠标射线与“自己所在的那个平面”（z 不变）的交点
                    Vector3 ro = meInv * (ray.origin - meW), rd = meInv * ray.direction;
                    if (Mathf.Abs(rd.z) > 1e-4f)
                    {
                        float t = -ro.z / rd.z;
                        la = ro + rd * t; la.z = 0f; picked = t > 0f;
                    }
                }
                else
                {
                    // 鼠标射线与“自己身体中心所在的那层地面”的交点
                    Vector3 ro = meInv * (ray.origin - meW), rd = meInv * ray.direction;
                    if (Mathf.Abs(rd.y) > 1e-4f)
                    {
                        float t = -ro.y / rd.y;
                        la = ro + rd * t; picked = t > 0f;
                    }
                }
                // 当场建造的虚影放在哪（P0cApp.Build.cs）：鼠标射线和自己身体中心那层地面的交点。不用上面的瞄准吸附（TPL-R30：虚影不跟着准星吸到土著身上）
                Vector3 gro = meInv * (ray.origin - meW), grd = meInv * ray.direction;
                aimGroundOk = !SideView && Mathf.Abs(grd.y) > 1e-4f && -gro.y / grd.y > 0f;
                if (aimGroundOk)
                {
                    Vector3 g = gro + grd * (-gro.y / grd.y); float far = new Vector2(g.x, g.z).magnitude, k = far > 30f ? 30f / far : 1f;
                    aimGround = new Vec2(me.x + g.x * k, me.z + g.z * k);
                }
                if (picked)
                {
                    float dx = la.x, dz = la.z, h = Mathf.Sqrt(dx * dx + dz * dz);
                    inAim = Mathf.Atan2(dz, dx);
                    inPitch = Mathf.Atan2(la.y, Mathf.Max(h, SideView ? 0.02f : 0.5f));   // 横版里可以几乎笔直地朝上、朝下瞄
                    inAutoPitch = false;
                    // 榴弹：第一、第三人称由玩家自己抬头控制抛射角度，抬多高就抛多高，不替玩家换算（CMB-23）。
                    // 俯视视角不做高抛：固定落在前方一段距离，远近由玩家自己走位控制（CMB-25）
                    var aw = core.Rules.Weapons[core.Rules.UnitDefAt(core.Unit).Weapon];
                    if (aw.ArcGravity > 0f && !close)
                        inPitch = Ballistics.LowArc(aw.ProjectileSpeed, aw.ArcGravity, aw.MobaArcDistance, -core.Rules.SightHeight);
                }
                bool arcWeapon = core.Rules.Weapons[core.Rules.UnitDefAt(core.Unit).Weapon].ArcGravity > 0f;
                bool tap = TakeTapShot();   // 刚松开的一下点射（指挥那边先压着没开，RobotCommandUi.cs）
                if ((MouseFires(mouse) || tap) && !onCombatKey && !HandsBusy(commanding, choosing)) inButtons |= InputCmd.Light;
                if (mouse.rightButton.isPressed && !close && !arcWeapon && !HandsBusy(commanding, choosing)) inButtons |= InputCmd.Heavy; // 榴弹炮没有重击
#if UNITY_EDITOR
                // 测试键（只在编辑器里有）：J 等于按住左键
                if (kb != null && kb.jKey.isPressed && !gearOpen && !commanding) inButtons |= InputCmd.Light;
                // 测试键 N：等于同时按住 D 和空格（往右边走边跳）。远程操作一次只能按住一个键，横版关卡里不这样过不了缺口。
                // 原来是 G，和交互键撞了：在产区、停车场按住 G 人会往右跑（STN-R61“蓝图编辑器的测试按键需要改掉”）
                if (kb != null && kb.nKey.isPressed && !gearOpen && !commanding) { inMove = new Vec2(1f, 0f); inButtons |= InputCmd.Jump; }
#endif
            }
            bool readTouch = touchUi && ts != null && !commanding;
            if (readTouch) ReadTouch(ts);
            CombatTouchEnd(readTouch);
            ReadCombatKeys(kb, commanding, choosing);   // 闪避、重击、副武器、血瓶：键盘、鼠标点屏幕键、触屏合在一处（STN-R115）
            // 屏幕上的“下车”（P0cApp.AssemblyGui.cs）：等于按住后退再跳（ARC-R95；Unity 查看 r573：远程操作同时按不住两个键，触屏也没有），按住 0.2 秒
            if (Time.unscaledTime < exitCarUntil && AsmDriving) { inMove = new Vec2(0f, -1f); inButtons |= InputCmd.Jump; }
            // 触屏没有鼠标：虚影放在自己面前（瞄准摇杆指的方向），照《王国之泪》调用蓝图的办法（TPL-R30）
            if (touchUi && core.Entity >= 0) { aimGroundOk = true; aimGround = new Vec2(core.Predicted.Pos.X + Mathf.Cos(inAim) * BuildAhead, core.Predicted.Pos.Z + Mathf.Sin(inAim) * BuildAhead); }
            else if (mouse == null || core.Entity < 0) aimGroundOk = false;
            BuildKeys(kb, mouse);
            GroundPlaceKeys();   // 在产区里对着地面摆蓝图（P0cApp.ZonePlace.cs）
        }

        /// <summary>这时候按左键、按重击不出手：开着装备界面、兑换面板、空间站的面板（是在点界面），正在放建筑、拆建筑，在指挥、在选。</summary>
        bool HandsBusy(bool commanding, bool choosing) { return gearOpen || commanding || choosing || BuildBusy || buildPanel || StationUiOpen; }

        Vector2 aimMp;   // 瞄准点：鼠标指针；按着屏幕上的战斗键时停在按下前指着的地方（STN-R114、R115）
        /// <summary>第一、第三人称的准星在哪（界面坐标）：转视角时在正中，平时在鼠标指针上。</summary>
        Vector2 CrossAt(float w, float h)
        {
            if (touchUi || Cursor.lockState == CursorLockMode.Locked) return new Vector2(w * 0.5f, h * 0.5f);
            float k = w / Screen.width; return new Vector2(aimMp.x * k, (Screen.height - aimMp.y) * k);
        }

        void ReadTouch(Touchscreen ts)
        {
            bool moveSeen = false, aimSeen = false;
            float dead = Screen.height * 0.03f, full = Screen.height * 0.12f;
            foreach (var t in ts.touches)
            {
                if (!t.press.isPressed) continue;
                int id = t.touchId.ReadValue();
                Vector2 p = t.position.ReadValue();
                bool began = t.press.wasPressedThisFrame;
                if (began)
                {
                    if (OnPartyUi(p)) { uiTouch = id; continue; }   // 队伍框、菜单、邀请弹窗、能点的名字（P0cApp.PartyGui.cs）
                    if (OnBuildBar(p)) { uiTouch = id; continue; }   // 按在上方那排建造按钮上：这一下是点按钮，不当作摇杆
                    if (InteractKeyShown && InteractRect.Contains(p)) { interactTap = true; continue; }   // 功能键等于 G（TPL-R136；P0cApp.Interact.cs）
                    if (CombatTouchBegan(id, p)) continue;   // 闪避、重击、副武器、血瓶四个键（P0cApp.CombatKeys.cs）
                    if (BagKeyDrawn && GearRect.Contains(p)) { gearOpen = !gearOpen; continue; }
                    if (AccountKeyShown && AccountRect.Contains(p)) { accountPanel = !accountPanel; continue; }
                    if (FriendsKeyShown && FriendsRect.Contains(p)) { friendsPanel = !friendsPanel; frRefreshAt = 0f; continue; }
                    if (gearOpen) continue; // 装备界面开着：这一下是在点界面，不当作摇杆
                    if (p.x < Screen.width * 0.5f && moveTouch < 0) { moveTouch = id; moveOrigin = p; }
                    else if (p.x >= Screen.width * 0.5f && aimTouch < 0) { aimTouch = id; aimOrigin = p; }
                }
                if (id == uiTouch) { uiSeen = true; continue; }
                if (CombatTouchHeld(id)) continue;
                if (id == moveTouch)
                {
                    moveSeen = true;
                    Vector2 d = p - moveOrigin;
                    if (d.magnitude > dead) { Vector2 v = Vector2.ClampMagnitude(d / full, 1f); inMove = new Vec2(v.x, v.y); }
                }
                else if (id == aimTouch)
                {
                    aimSeen = true;
                    Vector2 d = p - aimOrigin;
                    if (d.magnitude > dead) { inAim = Mathf.Atan2(d.y, d.x); if (!BuildBusy && !buildPanel) inButtons |= InputCmd.Light; }   // 正在放、正在拆、开着兑换面板：瞄准摇杆只是转虚影的朝向，不出手（审查 12-17 第三节）
                }
            }
            if (!moveSeen) moveTouch = -1;
            if (!aimSeen) aimTouch = -1;
            if (!uiSeen) uiTouch = -1;
            uiSeen = false;
        }

        int uiTouch = -1; bool uiSeen;

        // ---- 左键出手（审查 12-17 第三节“点新按钮那一帧会开一枪”）
        // “这一下左键按下归界面还是归场地”只有这一处（TrackPress）：开火（MouseFires）、放下一栋、拆掉一栋、摆机器人（BuildClick）都问它。
        // 界面（OnGUI）收到按下和新输入系统报“这一帧按下”不一定在同一帧：Unity 里看到界面先收到、新输入系统晚一两帧（2026-12-18 r441 的 trace）。
        // 所以不按帧对，按时刻对：按下以后读到的那一帧，往前 GuiPressWindowSec 以内界面接走过一次按下，这一下就算点在界面上。
        int pressFrame = -1; bool pressOnGui, pressLanded; float guiPressAt = float.NegativeInfinity;
        const float GuiPressWindowSec = 0.2f;

        /// <summary>每帧一次（ReadInput 开头）。pressLanded：刚按下的那一下落在场地上（不在界面上），只在按下后紧接着的那一帧为真。</summary>
        void TrackPress(Mouse mouse)
        {
            var b = mouse.leftButton;
            pressLanded = false;
            if (b.wasPressedThisFrame) { pressFrame = Time.frameCount; pressOnGui = false; return; }   // 这一帧的界面还没画：下一帧再定
            if (pressFrame >= 0)
            {
                pressOnGui = GUIUtility.hotControl != 0 || Time.unscaledTime - guiPressAt <= GuiPressWindowSec;
                pressLanded = !pressOnGui && Time.frameCount == pressFrame + 1;   // 隔了几帧才读到（播镜头时不读输入）：这一下作废，不在很久以后补一枪
                pressFrame = -1;
            }
            else if (!b.isPressed) pressOnGui = false;
        }

        /// <summary>左键此刻算不算出手：落在场地上的那一下（按下又松开得很快的也算），或者不在界面上按住不放。</summary>
        bool MouseFires(Mouse mouse) { return pressLanded || (pressFrame < 0 && mouse.leftButton.isPressed && !pressOnGui && GUIUtility.hotControl == 0); }

        /// <summary>界面这一帧接走了一次鼠标按下（OnGUI 末尾调）：按钮接了按下的事件会把它标成 Used。</summary>
        void NoteGuiPress(bool mouseDown) { if (mouseDown && Event.current.type == EventType.Used) guiPressAt = Time.unscaledTime; }

        // ---- 输入法（中文）：只在正在打字的输入框里开。2026-12-23 编辑器里的日志：模式是 Auto 时，Game 窗口里点进输入框、按第一个字母就被关掉（变“英”、没有候选框）；
        // 改成 On 就正常（“你好”能进框）。Keyboard.SetIMEEnabled 不改这个模式，试过没用。
        static int imeKey; static TextEditor imeBox; static bool typingBox;
        /// <summary>正在输入框里打字。读输入（Update）时问它：那时 GUIUtility.keyboardControl 靠不住（Unity 第三十八次查看：操作台的搜索框里打 g，面板还是关了，同时输入法是开着的，说明画界面时知道在打字），所以记着上一次画界面时的答案。</summary>
        static bool Typing { get { return typingBox || GUIUtility.keyboardControl != 0; } }

        /// <summary>每帧一次（OnGUI 末尾，界面都画完了）：在打字就开输入法；没在打字就关，走路的键不弹候选条。</summary>
        static void ImeFollowsTextBox()
        {
            int k = GUIUtility.keyboardControl;
            if (k != imeKey)
            {
                imeKey = k; imeBox = null;
                if (k != 0) try { imeBox = GUIUtility.QueryStateObject(typeof(TextEditor), k) as TextEditor; } catch (KeyNotFoundException) { }   // 收键盘的不是输入框
            }
            // 输入框每次画都会重写 position：上一帧清掉的还是空的，就是这一帧没画（面板关了），键盘还给游戏
            bool typing = imeBox != null && imeBox.position != default(Rect);
            typingBox = typing;
            if (typing) imeBox.position = default(Rect);
            else if (imeBox != null) GUIUtility.keyboardControl = 0;
            var want = typing && !imeBox.isPasswordField ? IMECompositionMode.On : IMECompositionMode.Off;   // 密码框不要输入法
            if (Input.imeCompositionMode != want) Input.imeCompositionMode = want;
        }

        void OnDisable() { Input.imeCompositionMode = IMECompositionMode.Auto; }   // 退出 Play：还给编辑器自己的输入框
    }
}
