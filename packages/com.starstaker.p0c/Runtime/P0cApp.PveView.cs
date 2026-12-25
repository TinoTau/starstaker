// 客户端：PvE 对局的画面文字、进出建筑的过场与镜头（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：PartName、ZoneText、Name、LeaveMatch、EnterBuildingIfInside、StartTransit、TransitStep、CamFollow、ApplyTransitCamera、RenderEntrances……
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
        // ------------------------------------------------------------------ PvE 对局的画面（全部是占位画法；数据来自 ClientCore.Pve，即服务器的对局状态段）
        string PartName(int entity, uint part)
        {
            RemoteEntity e;
            if (!core.GetRemote(entity, clockMs, out e)) return "part " + part;
            var parts = core.Rules.UnitDefAt(e.Unit).Parts;
            return part < parts.Length ? parts[part].Name : "part " + part;
        }

        string ZoneText(int kind, int stage)
        {
            switch ((ZoneEvent)kind)
            {
                case ZoneEvent.Hurricane: return stage == (int)ZoneStage.Start ? T("HURRICANE: take shelter next to a wall", "飓风来了：躲到墙边") : T("the hurricane has passed", "飓风过去了");
                case ZoneEvent.Sandworm: return stage == (int)ZoneStage.Warning ? T("the sand is swelling: sandworm in 10 s", "沙地在隆起：10 秒后沙虫经过") : stage == (int)ZoneStage.Start ? T("SANDWORM passing: stay off the quicksand", "沙虫经过：别踩流沙") : T("the sandworm is gone", "沙虫走了");
                case ZoneEvent.Flood: return T("RAINSTORM: everyone is washed down to the canyon mouth", "暴雨：所有人被冲到峡谷口");
                case ZoneEvent.Tide: return stage == (int)ZoneStage.Start ? T("LOW TIDE: land bridges link the islands, ground monsters attack", "退潮：陆桥连起各岛，地面怪物来袭") : T("the tide returns: land bridges are cut again", "涨潮：陆桥又断了");
                case ZoneEvent.RoofBreak: return T("THE ROOF BREAKS: flying monsters pour in", "穹顶破了：飞行怪物涌入");
            }
            return T("zone event", "地貌事件");
        }

        string Name(int id) { return id == core.Entity ? T("you", "你") : core.NameOf(id) ?? ("#" + id); }   // 登录的玩家用昵称（TPL-R177）
        /// <summary>消息栏里写是谁打倒了谁：登录的玩家写昵称，别的写是哪一种（代打、机器人、土著、建筑），不写编号。</summary>
        string Fighter(int id)
        {
            if (id >= 0 && (id == core.Entity || core.NameOf(id) != null)) return Name(id);
            RemoteEntity e;
            if (id < 0 || !core.GetRemote(id, clockMs, out e)) return T("something", "场地");
            return e.Kind == EntityKind.Player ? T("a bot", "代打") : e.Kind == EntityKind.Robot ? T("a robot", "机器人") : e.Kind == EntityKind.Monster ? T("a native", "土著") : T("a building", "建筑");
        }
        /// <summary>离开这一局：联网的存一下战绩、断开、回大厅；试玩的回安保测试房间。右上角的 leave 和通关后的“离开关卡”都是它。</summary>
        /// 从堡垒外面闯进来的（outerQuery 不为空）：连回外面那一局，回到入口处（ARC-R212）。
        void LeaveMatch()
        {
            CineStop(); bool test = localMatch != null;
            if (!test && outerQuery != null) { string back = outerQuery; outerQuery = null; StartTransit(false); NetClose(); ConnectTo(back, false); return; }   // 回外面：也走通道（ARC-R215）
            if (!test && zoneBackMode >= 0) { BackToZoneVisit(); return; }   // 从自己产区的游历里开的 PvE：回那个产区接着游历（STN-R87）
            if (test) { LocalLeave(); return; }
            SaveStats(); NetClose(); phase = Phase.Menu; status = "";   // 联网打完一局：回空间站（STN-R30）
            // 回空间站的过场（STN-R38）：运输船从宇宙进机库，下船走进传送装置，传送到指挥室
            BeginTravel(T("transport ship: back into the hangar... through the teleporter to the command bridge", "运输船：飞回空间站，驶入机库……走进传送装置，传送到指挥室"));
            GoStation();
        }

        /// <summary>
        /// 外面那一局里，自己站满了入口的倒计时、进了第 b 栋（ARC-R210）：断开外面（服务器把身体停放着），连这一栋的内部房间，按这一栋的方式播闯入镜头（ARC-R211）。
        /// </summary>
        /// <para>ARC-R215：先在外面那栋建筑真实的墙上播闯入镜头的前半段（摸暗门、拆墙板、贴炸药，到穿过墙为止），穿过墙的那一刻才断开外面、连里面，
        /// 连的这段时间走通道（走廊或者爬洞），连好了从出口出来，接着播后半段、落到起点身后。</para>
        void EnterBuildingIfInside()
        {
            if (outerQuery != null || localMatch != null || core.Rules == null || core.Rules.Infiltration.Mode == InfiltrationMode.None || core.Entity < 0 || core.Terrain == null || !core.Terrain.HasFort) return;
            if (enteringBuilding >= 0)
            {
                // 前半段播完（或按空格、点鼠标跳过）：穿过墙了
                float t = Time.unscaledTime - cineStart;
                bool skip = t > CineSkipGraceSec && ((Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame) || (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame));
                if (t < InnerCinematic.CutTime(innerEntry) && !skip) return;
                enteringBuilding = -1;
                CineStop();
                outerQuery = lastQuery;
                StartTransit(true);
                NetClose();
                ConnectTo("?mode=fortinner&bots=0", true);
                return;
            }
            int b = -1;
            for (int k = 0; k < core.InfEntity.Length; k++) if (core.InfEntity[k] == core.Entity) b = core.InfBuilding[k];
            if (b < 0 || b >= core.Terrain.Fort.Units.Length) return;
            innerEntry = core.Terrain.Fort.Units[b].InnerEntry;
            // 前半段的锚点：墙在锚点后面 WallBack 米（InnerCinematic 的约定），这里的墙就是这栋建筑朝外的那一面；F 朝里
            var inf = core.Rules.Infiltration;
            var at = core.Terrain.FortEntrance(b, inf.EntranceGap); var u = core.Terrain.Fort.Units[b];
            var outward = new Vector3(at.X - (u.Min.X + u.Max.X) * 0.5f, 0f, at.Z - (u.Min.Z + u.Max.Z) * 0.5f).normalized;
            Vector3 wallFace = view.ToWorld(new Vector3(at.X, GroundY(at.X, at.Z), at.Z)) - outward * inf.EntranceGap;
            cine = InnerCinematic.Entry(innerEntry, wallFace - outward * InnerCinematic.WallBack, -outward, Vector3.up);
            cineStart = Time.unscaledTime;
            enteringBuilding = b;
        }

        /// <summary>开始走通道（ARC-R215）。toInner：去建筑里面（否则是回外面那一局）。</summary>
        void StartTransit(bool toInner)
        {
            transit = new InnerTransit(innerEntry); transitStart = Time.unscaledTime; transitToInner = toInner; transitArrived = false;
        }

        /// <summary>
        /// 每帧：走通道。要去的那一局连好了（里面：有关卡、有第一份快照；外面：重新入场了），并且至少走了 MinSec 秒，前面就出现出口；走到出口就出来。
        /// 连不上（回到大厅、断线）就收掉。镜头在这里摆；对局画面的镜头代码之后由 CineCamera 再摆一次（ApplyTransitCamera）。
        /// </summary>
        void TransitStep()
        {
            if (transit == null) return;
            if (phase == Phase.Menu || phase == Phase.Lost) { transit = null; cineArt.Clear(); return; }
            float t = Time.unscaledTime - transitStart;
            bool ready = core.Welcomed && core.ServerTick > 0 && (transitToInner ? core.Terrain != null && core.Terrain.Course != null : core.Entity >= 0);
            if (ready && t >= InnerTransit.MinSec) transit.Open(t);
            cineArt.Transit(transit, t);
            ApplyTransitCamera();
            if (transit.Done(t)) { transitArrived = transitToInner; transit = null; cineArt.Clear(); camSnap = true; }
        }

        bool camSnap;   // 下一帧镜头直接到位、不慢慢跟过去（从通道出来：镜头还在通道那边很远的地方，ARC-R215）

        /// <summary>跟随镜头往 want 靠过去；刚从通道出来时直接到位。</summary>
        Vector3 CamFollow(Vector3 want)
        {
            if (camSnap) { camSnap = false; return want; }
            return Vector3.Lerp(cam.transform.position, want, 1f - Mathf.Exp(-Time.unscaledDeltaTime * CamFollowRate));
        }

        void ApplyTransitCamera()
        {
            if (transit == null || cam == null) return;
            Vector3 pos; Quaternion rot; float fov;
            transit.Camera(Time.unscaledTime - transitStart, out pos, out rot, out fov);
            cam.transform.position = pos; cam.transform.rotation = rot; cam.fieldOfView = fov;
        }

        /// <summary>入口（ARC-R210）：每栋挂了关卡、此刻开着的建筑，按它的方式画一个占位的入口（裂缝、炸弹按钮、暗门），地上一圈表示站进来就开始倒计时。</summary>
        /// health01、down：每栋的耐久与状态（PvE 对局的快照里带；闲逛时没有对局，建筑都好好的）。
        void RenderEntrances(float[] health01, BuildingDown[] down)
        {
            var t = core.Terrain; var inf = core.Rules.Infiltration;
            if (inf.Mode == InfiltrationMode.None || t == null || !t.HasFort || health01 == null) return;
            for (int b = 0; b < t.Fort.Units.Length && b < health01.Length; b++)
            {
                if (!Simulation.EntranceOpenFor(core.Rules, t, b, health01[b] > 0f, down != null && b < down.Length ? down[b] : BuildingDown.None)) continue;
                if (!t.FortEntranceReachable(b)) continue;   // 浮着的建筑里只有粘着浮空组件的外墙能从地面进（ARC-R419）
                var c = new Vec2((t.Fort.Units[b].Min.X + t.Fort.Units[b].Max.X) * 0.5f, (t.Fort.Units[b].Min.Z + t.Fort.Units[b].Max.Z) * 0.5f);
                int g; bool aloft = t.FortLift.Length > 0 && t.FortBuildingAloft(b, out g);
                // 浮空的外墙：它的每件浮空组件底下都是入口（ARC-R420），各画一处；别的建筑就一处
                for (int k = aloft ? 0 : -1; k < (aloft ? t.FortColumns : 0); k++)
                {
                    if (k >= 0 && (t.Fort.UnitOfSolid[t.FortFloatPart[k]] != b || (t.FortFloatsGone & (1 << k)) != 0)) continue;
                    var at = k >= 0 ? t.FortColumnBase(k) : t.FortEntrance(b, inf.EntranceGap);
                    var outward = new Vector3(at.X - c.X, 0f, at.Z - c.Z).normalized;
                    float gy = k >= 0 ? t.FortColumnBaseY(k) : GroundY(at.X, at.Z);   // 光柱处的入口可以在房顶上（ARC-R426）
                    view.DrawMarker(new Vector3(at.X, gy, at.Z), new Color(0.95f, 0.85f, 0.4f, 1f) * 0.45f, inf.EntranceRadius * 2f);
                    view.DrawEntrance(new Vector3(at.X, gy, at.Z) - outward * (inf.EntranceGap - 0.05f), outward, t.Fort.Units[b].InnerEntry);
                }
            }
        }

        /// <summary>自己在哪一间设施的室内（Terrain.FortRooms 里的编号）；不在是 -1。指挥室是其中一间（InCommandRoom）。</summary>
        int IndoorRoom { get { return core.Entity >= 0 && core.Alive && core.Terrain != null ? core.Terrain.FortRoomAt(core.Predicted.Room, core.Predicted.Pos, core.Predicted.Y) : -1; } }
        /// <summary>自己在第几间指挥室里（Terrain.CommandRooms 里的序号；加建出来的每一间都算，全功能，STN-R80）；不在是 -1。</summary>
        int CommandHere { get { return core.Entity >= 0 && core.Alive && core.Terrain != null ? core.Terrain.CommandAt(core.Predicted.Room, core.Predicted.Pos, core.Predicted.Y) : -1; } }
        /// <summary>自己此刻在指挥室里（ARC-R370、R371）：人变小，镜头拉近，屋顶不画；屋外照样看得见。</summary>
        bool InCommandRoom { get { return CommandHere >= 0; } }

        /// <summary>第 room 间指挥室里能用的传送门（位掩码）：服务器发来的是“绑的车在场、至少一间能用”的那几扇（Simulation.PortalMask）；这一间自己断电了就一扇都不能用（Simulation.PortalWorks 同一句）。</summary>
        int PortalsIn(int room)
        {
            if (!core.Pve.Seen) return 0;
            int b = core.Terrain.CommandBuildingOf(room); var down = core.Pve.FortDown;
            return down != null && b < down.Length && (down[b] & BuildingDown.Unpowered) != 0 ? 0 : core.Pve.Portals;
        }

        /// <summary>指挥室还在时，画它里面的东西（复活点、储物箱、门槛）。</summary>
        void RenderCommandInside()
        {
            var t = core.Terrain;
            view.DrawFacilityProps(t, t.CommandScale);   // 各设施室内摆的样子（ARC-R382）
            for (int n = 0; n < t.CommandRooms.Length; n++)   // 每一间还在的指挥室里各有一套（STN-R80）
            {
                if (!t.CommandAlive(n)) continue;
                Vec2 at = t.CommandRespawn(n);
                view.DrawCommandInside(t, core.Rules.Pve.Fort.Command, n, t.Fort.LiftGroups > 0 ? t.StandHeight(StarStaker.Sim.Terrain.MainRoom, at.X, at.Z) : GroundY(at.X, at.Z),   // 指挥室浮在空中时画在它的地板上（ARC-R398）
                    Simulation.VehicleSlotCount(core.Rules), PortalsIn(n));
            }
        }

        /// <summary>在指挥室里站在储物箱旁、传送门上时的提示（交互键 G，ARC-R375）；别处是 null。与模拟里 AtCommandBox、PortalUnder 同一个判断。</summary>
        string CommandHint()
        {
            var t = core.Terrain; var c = core.Rules.Pve.Fort.Command; Vec2 me = core.Predicted.Pos;
            int room = CommandHere;
            if (room < 0) return null;
            if (Vec2.DistSq(me, t.CommandBox(room)) <= c.BoxReach * c.BoxReach) return T("storage box: G stores the materials you carry, C changes gear", "储物箱：G 把背包里的素材存进去，C 换装");
            int n = Simulation.VehicleSlotCount(core.Rules);
            for (int k = 0; k < n; k++)
                if (Vec2.DistSq(me, t.CommandPortal(room, k, n)) <= c.PortalReach * c.PortalReach)
                    return (PortalsIn(room) & (1 << k)) != 0 ? T("portal " + (k + 1) + ": G takes you to that vehicle", "传送门 " + (k + 1) + "：G 传送到那辆载具旁")
                        : T("portal " + (k + 1) + ": no vehicle bound (or no power)", "传送门 " + (k + 1) + "：还没有绑载具（或者没电）");
            return null;
        }

        /// <summary>这个单位画多大：躲在指挥室里的守方玩家变小（ARC-R371，与模拟里的 Simulation.Sheltered 同一个判断）。</summary>
        float CommandScaleOf(EntityKind kind, int faction, int room, Vec2 pos, float y)
        {
            var t = core.Terrain;
            return t != null && t.FortRooms.Length > 0 && kind == EntityKind.Player && faction == core.Rules.Pve.Defenders && t.FortRoomAt(room, pos, y) >= 0 ? t.CommandScale : 1f;
        }

        float[] visitHealth, visitBuild; BuildingDown[] visitDown;
        Baked visitRigOf; VehicleRig visitRig; readonly VehicleRig.PoseBuffer visitPose = new VehicleRig.PoseBuffer();
        /// <summary>闲逛时的堡垒（ARC-R216）：没有对局的快照——耐久是开局的，在建看 SBuildPace，断电看 SFortPower（STN-R119.2）。</summary>
        void RenderVisitFort()
        {
            var t = core.Terrain;
            // 游历里没有战斗，每栋的耐久就是开局的（STN-R43：上一局打成废墟、还没修的，游历时画成废墟）
            if (visitHealth == null || visitHealth.Length != t.Fort.Units.Length) visitHealth = new float[t.Fort.Units.Length];
            if (visitDown == null || visitDown.Length != visitHealth.Length) { visitDown = new BuildingDown[visitHealth.Length]; visitBuild = new float[visitHealth.Length]; }
            for (int k = 0; k < visitHealth.Length; k++)
            {
                visitHealth[k] = t.FortStartHealth != null ? t.FortStartHealth[k] : 1f;
                // 地主落下的还在建的（STN-R72.2）：画成在建的样子，入口不画（没建成不算数）
                float done = BuildDone01(k);
                visitDown[k] = done >= 0f ? BuildingDown.Constructing : BuildingDown.None; visitBuild[k] = done >= 0f ? done : 1f;
                if (k < core.VisitDown.Length) visitDown[k] |= core.VisitDown[k] & (BuildingDown.Unpowered | BuildingDown.SwitchedOff);   // 游历也供电（STN-R119.2）：断电的画暗
            }
            view.InsideRoom = CloseView ? -1 : IndoorRoom;
            // 闲逛时堡垒上的机关自己来回动（ARC-R389）：只是画面，按 tick 摆，看同一个产区的人看到的一样
            if (visitRigOf != t.Fort) { visitRigOf = t.Fort; visitRig = FortMechanisms.Rig(t.Fort); }
            view.DrawFort(t, visitHealth, null, FortMechanisms.Pose(visitRig, core.RenderTick(clockMs), core.Rules, visitPose), null, null, visitDown, visitBuild);
            view.DrawLightColumns(t, core.Rules.Pve.Fort.ColumnRadius);   // 升降光柱在地上的图案；闲逛时浮空的外墙的入口也在这里（ARC-R411、R419）
            RenderCommandInside();
            RenderEntrances(visitHealth, visitDown);
        }

        /// <summary>入口的倒计时（ARC-R210）：站在入口旁边的人头上一个饼图（占位：一圈点，走过的亮）。</summary>
        void DrawEntrancePies(float w, float h)
        {
            if (core.Rules == null || core.Rules.Infiltration.Mode == InfiltrationMode.None || cam == null) return;
            for (int k = 0; k < core.InfEntity.Length; k++)
            {
                if (core.InfBuilding[k] >= 0 || core.InfProgress[k] <= 0f) continue;
                int id = core.InfEntity[k]; Vector3 at;
                if (id == core.Entity) at = view.ToWorld(SelfRenderPos());
                else { RemoteEntity e; if (!core.GetRemote(id, clockMs, out e)) continue; at = view.ToWorld(new Vector3(e.Pos.X, e.Y, e.Pos.Z)); }
                Vector2 g;
                if (!GuiPointOf(at + Vector3.up * 2.6f, out g)) continue;
                float x = g.x, y = g.y, r = 15f; const int dots = 20;
                var keep = GUI.color;
                for (int d = 0; d < dots; d++)
                {
                    float a = d * Mathf.PI * 2f / dots;   // 从正上方开始顺时针走
                    GUI.color = d < core.InfProgress[k] * dots ? new Color(1f, 0.9f, 0.35f, 1f) : new Color(0.1f, 0.1f, 0.12f, 0.7f);
                    GUI.DrawTexture(new Rect(x + Mathf.Sin(a) * r - 3f, y - Mathf.Cos(a) * r - 3f, 6f, 6f), Texture2D.whiteTexture);
                }
                GUI.color = keep;
            }
        }

        /// <summary>这个实体此刻在建筑的内部世界里（身体留在外面、半透明，ARC-R214）。</summary>
        bool AwayInside(int id)
        {
            for (int k = 0; k < core.InfEntity.Length; k++) if (core.InfEntity[k] == id) return core.InfBuilding[k] >= 0;
            return false;
        }

        /// <summary>停止按钮已经被按下（快照里带的，中途进来的人也知道）。第一次看到的时刻记下来，金光从那时起闪。</summary>
        bool InnerAlarmOn
        {
            get
            {
                bool on = core.InnerClearedBy >= 0 && core.Terrain != null && core.Terrain.Course != null;
                if (on && !ReferenceEquals(innerAlarmCore, core)) { innerAlarmCore = core; innerAlarmAt = Time.unscaledTime; }
                return on;
            }
        }

        const float GhostAlpha = 0.35f;   // 人在建筑的内部世界里时，留在外面的身体有多透明（ARC-R214，占位）
        const float CineSkipGraceSec = 0.4f;   // 闯入的镜头开始这么久之内按键、点鼠标不算跳过（占位）

        void CineStop() { if (cine != null) cineArt.Clear(); cine = null; }

        /// <summary>
        /// 闯入（ARC-R196）：连上、拿到关卡以后，从起点后面的墙外播一段（三种方式之一），播完或按空格、点鼠标跳过就进场。
        /// 起点在星球、壳的房间里时不播（墙外是哪一边还没有定义），直接进场。
        /// </summary>
        void InnerEntryStep()
        {
            if (!innerJoinPending || core.Terrain == null || core.Terrain.Course == null || core.Rules == null || core.ServerTick == 0) return;   // 等第一份快照：要知道全队开到哪个检查点
            if (transit != null) return;   // 还在通道里（ARC-R215）
            var course = core.Terrain.Course;
            // 从哪里出现：全队开到的最新检查点，还没开过就是起点（ARC-R201：中途进来的人从最新的检查点加入）
            var spot = core.Terrain.Rooms.ToRoom(core.InnerCheckpoint >= 0 ? course.Checkpoints[core.InnerCheckpoint] : course.Start);
            if (cine == null)
            {
                Vector3 chart = new Vector3(spot.Pos.X, spot.Y, spot.Pos.Z), at = view.ToWorld(spot.Room, chart);
                if (core.Terrain.LevelSpace(spot.Room))
                {
                    // 横版：墙在关卡平面背后，人从背后破墙冲向镜头；箱庭：墙在出现点西边（占位，以后按建筑的哪一面墙进来定）
                    cine = InnerCinematic.Entry(innerEntry, at, course.Side ? Vector3.back : Vector3.right, Vector3.up);
                }
                else
                {
                    // 星球、壳的房间（ARC-R202）：从一个传送装置里出现
                    Quaternion fr = view.FrameRot(spot.Room, chart);
                    cine = InnerCinematic.Entry(InnerEntry.Teleporter, at, fr * Vector3.forward, fr * Vector3.up);
                }
                cineStart = Time.unscaledTime;
                // 从通道出来（ARC-R215）：前半段已经在外面那栋建筑的墙上播过了，从穿过墙的那一刻接着播；传送装置整段都在这边播
                if (transitArrived) { cineStart -= InnerCinematic.CutTime(cine.Kind); transitArrived = false; }
            }
            // 跳过：空格或点鼠标；刚开始的一小会儿不算（2026-12-13 Unity 里看到：点“BOX TEST LEVEL”的那一下被当成了跳过）
            bool skip = cine != null && Time.unscaledTime - cineStart > CineSkipGraceSec
                && ((Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame) || (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame));
            if (cine != null && Time.unscaledTime - cineStart < cine.Length && !skip) return;
            CineStop();
            innerJoinPending = false;
            int n = core.WriteJoin(sendBuf, Proto.SideAuto);
            NetSend(sendBuf, n);
        }

        /// <summary>撤离（ARC-R196）：从人站的地方破墙出去。横版破的是关卡平面背后的墙，箱庭破的是镜头朝着的那一面。</summary>
        void ExitStart()
        {
            if (core.Entity < 0 || !core.Terrain.LevelSpace(core.Predicted.Room)) { LeaveMatch(); return; }
            Vector3 at = view.ToWorld(SelfRenderPos());
            Vector3 outward = SideView ? Vector3.forward : Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
            if (outward.sqrMagnitude < 1e-4f) outward = Vector3.forward;
            cine = InnerCinematic.Exit(at, outward, Vector3.up);
            cineStart = Time.unscaledTime;
        }

        /// <summary>每帧：播着镜头时由它摆镜头、画占位的墙和碎块；撤离播完就离开。</summary>
        void CineCamera()
        {
            cineArt.Alarm(InnerAlarmOn, Time.unscaledTime - innerAlarmAt);
            if (transit != null) { ApplyTransitCamera(); return; }   // 通道里（ARC-R215）：镜头归通道
            if (cine == null) return;
            float t = Time.unscaledTime - cineStart;
            if (cine.IsExit && t >= cine.Length) { LeaveMatch(); return; }
            Vector3 pos; Quaternion rot; float fov;
            cine.Camera(Mathf.Min(t, cine.Length), out pos, out rot, out fov);
            cam.transform.position = pos; cam.transform.rotation = rot; cam.fieldOfView = fov;
            if (cine.IsExit) cineArt.Exit(t, cine.Anchor, cine.F, cine.U, cine.R);
            else cineArt.Entry(cine.Kind, t, cine.Anchor, cine.F, cine.U, cine.R);
        }

        /// <summary>画面上的那几层：闪白、变黑、按下停止按钮以后一明一暗的金光（ARC-R196；美术做好以后金光改成场景里的灯）。</summary>
        void CineOverlay(float w, float h)
        {
            var keep = GUI.color;
            if (InnerAlarmOn)
            {
                float a = 0.08f + 0.12f * (0.5f + 0.5f * Mathf.Sin((Time.unscaledTime - innerAlarmAt) * 6f));   // 每秒一明一暗约一次（占位）
                GUI.color = new Color(1f, 0.78f, 0.2f, a);   // 金光（STN-R140.2，原来是红的：看着像失败）
                GUI.DrawTexture(new Rect(0, 0, w, h), Texture2D.whiteTexture);
            }
            if (cine != null)
            {
                float t = Time.unscaledTime - cineStart, fl = cine.Flash(t), fd = cine.Fade(t);
                if (fl > 0f) { GUI.color = new Color(1f, 1f, 1f, fl); GUI.DrawTexture(new Rect(0, 0, w, h), Texture2D.whiteTexture); }
                if (fd > 0f) { GUI.color = new Color(0f, 0f, 0f, fd); GUI.DrawTexture(new Rect(0, 0, w, h), Texture2D.whiteTexture); }
                GUI.color = keep;
                if (!cine.IsExit) GUI.Label(new Rect(w - 260f, h - 30f, 250f, 22f), T("space or click: skip", "空格或点击：跳过"), small);
            }
            GUI.color = keep;
        }

        /// <summary>通道快到出口时画面渐白（ARC-R215）。</summary>
        void TransitOverlay(float w, float h)
        {
            float fl = transit.Flash(Time.unscaledTime - transitStart);
            if (fl <= 0f) return;
            var keep = GUI.color; GUI.color = new Color(1f, 1f, 1f, fl); GUI.DrawTexture(new Rect(0, 0, w, h), Texture2D.whiteTexture); GUI.color = keep;
        }

        void Feed(string s) { feed.Remove(s); if (feed.Count == 0) feedTimer = 3f; feed.Add(s); if (feed.Count > 5) feed.RemoveAt(0); }   // 一样的一句只留最新的一条（Unity 第二十三次查看：连改 5 次供电摞了 5 条“电力系统重启中”）
    }
}
