// P0c 客户端：公共八角笼的可玩版本，同时是联网手感的测量工具。
// 操作（PC）：WASD 移动，鼠标瞄准，左键轻击，右键重击，空格闪避，Tab 计分牌。
// 操作（触屏）：左半屏拖动移动；右半屏拖动瞄准并自动轻击；右下两个按钮是闪避和重击。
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
    public sealed partial class P0cApp : MonoBehaviour
    {
        enum Phase { Menu, Connecting, Playing, Lost, Editor }
        Phase phase = Phase.Menu;
        string status = "";

        // 菜单选项
        string url = "ws://localhost:8080/ws";
        int side = Proto.SideAuto, tier = Proto.TierNone;
        // 玩法选择（服务器带 --rooms 启动时）：0 = 服务器启动时指定的那一个；其余由客户端在连接地址的查询串里选，换玩法不用重启服务器
        int mode = 0, pveLandform = 0, pveCiv = 1, pveCase = 0, pveMates = 0;
        string pveFort;                          // 建房时选的堡垒（ARC-R303）：null 是内置的，否则是自己存在服务器上的那一座的编号
        List<string[]> pveForts; string pveFortMsg = "";   // 自己存过的堡垒（编号、名字）
        Vector2 menuScroll;
        // 装备的属性、套装、副武器、滞空不再在大厅里用开关指定（EQP-60，用户 2026-12-10：“不要再用测试菜单来设定装备了，改成在装备栏里真正穿上装备”）：进了对局按 I 打开装备界面穿
        bool pvpGrowth;         // 测试用：PvP 玩法里开不开局内成长（房间选项 Growth.Enabled=true）
        int pveRogue = 0; // 测试用：开局的肉鸽等级（肉鸽等级是局内成长，不是装备）
        static readonly string[] SecondaryNames = { "tri-mine", "smoke", "true eye", "barrier", "energy station" };
        static readonly Color[] RogColors = { new Color(1f, 0.55f, 0.2f), new Color(0.3f, 0.9f, 1f), new Color(0.75f, 0.45f, 1f) }; // 范围、速度、追踪
        // 地上素材与装备的光柱，按稀有程度 0 到 3（占位配色：白、蓝、紫、橙，暗黑系列的惯例；正式的等美术定）
        static readonly Color[] LootColors = { new Color(0.95f, 0.95f, 0.95f), new Color(0.35f, 0.6f, 1f), new Color(0.72f, 0.4f, 1f), new Color(1f, 0.6f, 0.15f) };
        /// <summary>稀有程度（0 到 3）的颜色：地上的光柱与背包里的格子用同一份。</summary>
        public static Color LootColor(int rarity) { return LootColors[Mathf.Clamp(rarity, 0, LootColors.Length - 1)]; }
        // 六种玩法，两排各三个。原来还有一项“server default”（不带玩法、进服务器默认的那个房间）：服务器入口只剩一个之后它就是八角笼，留着只是多一个选项（2026-12-11 清掉）
        static readonly string[] ModeNames = { "octagon", "shell arena", "mini planet", "PvE match", "tactical squad", "dual ship", "solid test yard", "inner world: side test", "inner world: puzzle test", "inner world: box test", "player level (co-op)", "zone visit (security test)", "vehicle yard" }, ModeKeys = { "octagon", "shell", "planet", "pve", "squad", "dualship", "solidyard", "innerside", "innerpuzzle", "innerbox", "level", "visit", "vehicleyard" };
        /// <summary>主动 PvE 的那几种（大厅里给地貌、文明等级这些选项）。</summary>
        static bool PveModeKey(string k) { return k == "pve"; }
        static bool InnerModeKey(string k) { return k == "innerside" || k == "innerpuzzle" || k == "innerbox" || k == "level"; }
        static readonly string[] LandformKeys = { "plain", "desert", "canyon", "archipelago", "ruins" };
        bool wantRtc = NetSocket.RtcSupported; // 网页版默认同时开不可靠通道；编辑器里没有
        int rtcPhase;   // 0 未开始 1 已启动，等 offer 2 offer 已发出
        readonly byte[] sdpBuf = new byte[16384];
        bool touchUi;

        readonly NetSocket sock = new NetSocket();
        ClientCore core;
        readonly ArenaView view = new ArenaView();
        Camera cam;
        readonly byte[] sendBuf = new byte[256];
        readonly byte[] recvBuf = new byte[Proto.MaxMessage];

        // 客户端 tick（30Hz）
        double clockMs, nextTickMs;
        const double TickMs = 1000.0 / 30.0;
        float prevY, currY; float inMoveY; bool jumpLatch;
        int flyDir;                 // MOBA 视角：E 升到能到的最高处，Q 降回地面（ARN-23）
        Vec2 prevPos, currPos;      // 自己角色上一 tick 与这一 tick 的预测位置，帧间插值
        Vector3 smoothOffset;       // 被服务器校正时不瞬移，而是把差值在一小段时间内抹平
        // 简易人形的动作状态（ART-20）：每个实体一份。别人的动作由快照里的“前摇、硬直、闪避”标志推出来
        // 握手之后按服务器的实体总数分配（SizeAnim）
        float[] animPhase = new float[0], animMove = new float[0], animWindT = new float[0], animSwingT = new float[0];
        bool[] animWasWind = new bool[0], animHeavy = new bool[0], animSeen = new bool[0];
        Vector3[] animLast = new Vector3[0];
        void SizeAnim(int n)
        {
            animPhase = new float[n]; animMove = new float[n]; animWindT = new float[n]; animSwingT = new float[n];
            animWasWind = new bool[n]; animHeavy = new bool[n]; animSeen = new bool[n];
            animLast = new Vector3[n];
        }
        bool selfFired, selfFiredHeavy;
        float camHoldUntil;
        readonly List<float> aimBodyPx = new List<float>(), aimEyePx = new List<float>();
        readonly List<Vec2> aimBodyPos = new List<Vec2>(), aimEyePos = new List<Vec2>();
        readonly List<Vector3> aimBodyAt = new List<Vector3>(), aimEyeAt = new List<Vector3>();
        int aimPick;                            // 这一帧瞄准吸到了什么：0 没有，1 敌人的身体，2 敌方的真眼（试玩记录用）
        const float AimPickFrac = 0.07f;        // 准星、鼠标离目标不到屏幕高度的这么多就算指着它（原有数值）
        const float AimEyeOverDist = 1.5f;      // 俯视：真眼离鼠标指着的敌人水平不到这么远，就算在他头顶上（占位）
        const float CamLungeHoldSec = 0.25f;   // 突进后镜头停多久再跟（占位）
        const float CamFollowRate = 10f;       // 镜头跟上的快慢（每秒；原有数值）

        ArenaView.Pose Animate(int id, Vector3 pos, bool wind, bool known, float known01, bool knownHeavy, bool fired, bool firedHeavy, bool stagger, bool dodging, bool beam, double clockMs)
        {
            float dt = Mathf.Max(1e-4f, Time.unscaledDeltaTime);
            float speed = 0f;
            if (animSeen[id]) speed = core.OwnShape.Delta(new Vec2(animLast[id].x, animLast[id].z), new Vec2(pos.x, pos.z)).Len / dt;
            if (speed > 30f) speed = 0f; // 重生或传送
            animLast[id] = pos; animSeen[id] = true;
            animMove[id] = Mathf.Lerp(animMove[id], Mathf.Clamp01(speed / 6f), Mathf.Clamp01(dt * 12f));
            animPhase[id] += speed * dt * 2.4f;
            if (wind) { if (!animWasWind[id]) animWindT[id] = 0f; animWindT[id] += dt; animHeavy[id] = known ? knownHeavy : animWindT[id] > 0.24f; }
            // 出手：自己的以预测结果为准；别人的按“前摇刚结束，而且不是被硬直或闪避打断”来判断
            bool swingNow = known ? fired : (animWasWind[id] && !wind && !stagger && !dodging);
            if (swingNow) { animSwingT[id] = 0.28f; if (known) animHeavy[id] = firedHeavy; }
            animSwingT[id] = Mathf.Max(0f, animSwingT[id] - dt);
            animWasWind[id] = wind;
            var pose = new ArenaView.Pose { Move01 = animMove[id], Phase = animPhase[id], Time = (float)(clockMs * 0.001), Heavy = animHeavy[id], Stagger = stagger, Air = pos.y > 0.2f && !dodging };
            if (wind) pose.Wind01 = known ? known01 : Mathf.Clamp01(animWindT[id] / (animHeavy[id] ? 1.2f : 0.2f));
            pose.Swing01 = animSwingT[id] / 0.28f;
            if (beam && pose.Swing01 < 0.25f && !wind) pose.Swing01 = 0.25f; // 激光持续照射：保持举枪
            return pose;
        }

        float finisherTimer; int finisherLayers; // 终结技提示
        float swingTimer;           // 自己的挥砍动画
        int terrainSeen = -1;
        readonly List<RemoteProjectile> projs = new List<RemoteProjectile>();
        readonly List<Vec2> ownShots = new List<Vec2>();
        struct Carried { public Vector3 From, To; public double StartMs; public ZoneEvent Cause; public int Unit, Faction; public bool Self; public float Angle; }
        const float CarrySpinRadius = 4f, CarrySpinTurns = 3f, CarrySpinRise = 5f, CarryThrowArc = 6f; // 占位：在风里转的半径、圈数、升多高，抛出去的弧高
        readonly List<Carried> carried = new List<Carried>(); // 正被飓风、水卷走的玩家（PVE-61）：服务器上他这段时间不在场，这里画一个沿路移动的标记占位

        /// <summary>
        /// 被卷走的人现在画在哪。飓风（PVE-127）：先在风眼周围转 HurricaneSpinSec（风眼在动，跟着它），越转越高，再用 HurricaneThrowSec 沿一道弧线被抛到落点；
        /// 水：贴着地面直线带过去。过了时间返回 false。
        /// </summary>
        bool CarriedPos(Carried c, out Vector3 pos, out float facing)
        {
            var pr = core.Rules.Pve;
            float t = (float)((clockMs - c.StartMs) * 0.001), total = pr.CarrySec(c.Cause);
            pos = c.To; facing = 0f;
            if (t >= total) return false;
            if (c.Cause != ZoneEvent.Hurricane)
            {
                pos = Vector3.Lerp(c.From, c.To, t / total);
                pos.y = GroundY(pos.x, pos.z);
                return true;
            }
            float spin = pr.HurricaneSpinSec;
            float u = Mathf.Clamp01(t / spin);
            // 风眼：飓风还在就用它现在的位置，否则用被卷起来的地方
            Vector3 eye = core.Pve.Hurricane ? new Vector3(core.Pve.ZonePos.X, 0f, core.Pve.ZonePos.Z) : new Vector3(c.From.x, 0f, c.From.z);
            float ang = c.Angle + u * CarrySpinTurns * 6.2831853f;
            Vector3 swirl = eye + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * CarrySpinRadius;
            swirl.y = GroundY(swirl.x, swirl.z) + 1f + u * CarrySpinRise;
            facing = ang + 1.5708f;
            if (t < spin)
            {
                // 头半秒从原地被吸进风里
                pos = Vector3.Lerp(c.From, swirl, Mathf.Clamp01(t / 0.5f));
                return true;
            }
            float v = (t - spin) / Mathf.Max(0.01f, total - spin);
            pos = Vector3.Lerp(swirl, new Vector3(c.To.x, GroundY(c.To.x, c.To.z), c.To.z), v);
            pos.y += Mathf.Sin(v * 3.14159265f) * CarryThrowArc;
            return true;
        }

        readonly List<float> ownShotY = new List<float>();
        struct Blast { public Vector3 Pos; public float Radius; public double At; }
        readonly List<Blast> blasts = new List<Blast>();
        readonly List<string> feed = new List<string>();
        float feedTimer;
        double startedMs;
        float hitFlash;
        string lastSaved = "";

        // 输入
        Vec2 inMove; float inAim; byte inButtons; bool dodgeLatch;
        float inPitch; bool inAutoPitch = true; // 鼠标瞄准时由客户端算俯仰：朝鼠标指着的敌人或地面点；触屏仍由服务器取
        int moveTouch = -1, aimTouch = -1; Vector2 moveOrigin, aimOrigin;
        bool showScore;
        // 三种视角（GDD-01-R002.1）：0 俯视（MOBA），1 第三人称，2 第一人称。V 键切换；触屏只有俯视。切换视角不改变服务器的判定
        int viewMode;
        // 内部关卡的进度（全队开到的检查点、谁按下了停止按钮）以快照里带的为准：core.InnerCheckpoint、core.InnerClearedBy（ARC-R190、R201）
        float innerAlarmAt; ClientCore innerAlarmCore;   // 这一局里看到停止按钮被按下的时刻：红光从这时起闪（ARC-R196）
        // 进出内部世界的镜头调度（ARC-R196）：内部关卡先以观战身份连上，播完闯入的那一段（或跳过）再进场；点“离开关卡”时播撤离的那一段再离开
        InnerEntry innerEntry;                       // 这一次用哪一种方式闯入：从堡垒外面进去时按那一栋的（ARC-R211）；大厅里的测试关由测试开关选
        /// <summary>
        /// 人在建筑的内部世界里（ARC-R203、R212）：外面那一局的房间查询串；不在为 null。离开里面（通关后的“离开关卡”或右上角 leave）就连回它，
        /// 服务器把停放着的身体接回来、放到入口处。
        /// </summary>
        string outerQuery;
        string lastQuery = "";                       // 上一次连的房间查询串
        // ---- 进出建筑时的通道（ARC-R215）：穿过墙以后、要去的那一局还没连好时，镜头在走廊或者洞里往前走，代替黑屏 ----
        InnerTransit transit; float transitStart;
        bool transitToInner;                         // 通道通往建筑里面（true）还是外面那一局（false）
        bool transitArrived;                         // 刚从通道出来、进了里面：闯入镜头从穿墙那一刻接着播
        int enteringBuilding = -1;                   // 外面那一局里，正在播闯入镜头的前半段（在那栋建筑真实的墙上）；-1 没有
        bool innerJoinPending;                       // 连上了、还没进场：等闯入的镜头播完
        InnerCinematic cine; float cineStart;
        readonly IInnerCinematicArt cineArt = new PlaceholderCinematicArt();   // 美术做好以后换成真的（ARC-R196“留好接口”）
        // 顶部的用时（ARC-R191）：从自己进来那一刻算，到了终点停在服务器报的通关用时；换了局重新算
        float innerStartAt = -1f, innerMyTime = -1f; ClientCore innerTimeCore; string innerName = "";

        string InnerTop(ClientCore c)
        {
            if (!ReferenceEquals(innerTimeCore, c) || c.Entity < 0)
            {
                innerTimeCore = c.Entity >= 0 ? c : null; innerStartAt = c.Entity >= 0 ? Time.unscaledTime : -1f; innerMyTime = -1f;
                innerName = SolidLevels.Blueprint(c.Rules.SolidLevel).Name;   // 换了局才取一次（内置关卡每取一次都要重新搭）
            }
            string name = innerName;
            float t = innerMyTime >= 0f ? innerMyTime : innerStartAt >= 0f ? Time.unscaledTime - innerStartAt : 0f;
            return name + "      " + (innerMyTime >= 0f ? T("cleared in ", "通关用时 ") : T("time ", "用时 ")) + Clock((int)t) + "." + ((int)(t * 10f) % 10);
        }   // 这一局里第一个到终点的人（通关之后一直显示提示和离开按钮，ARC-R188）；换了局就不算
        bool[] unseenSolids;   // 这一刻看不见的隐形方块体（每帧重算）
        const float SideCamDist = 22f, SideCamLift = 2f;   // 横版镜头离平面多远、比人高多少（占位）
        // 视线和镜头的方向都记在真实空间里：壳体里脚下的“上”一直在变，记在真实空间里才能随着移动连续地转，不会在某些位置突然甩一下
        Vector3 lookW = Vector3.forward;   // 第一、第三人称的视线方向
        Vector3 camUpW = Vector3.up;       // 镜头的“上”：慢慢跟上脚下的“上”（越过中心后是倒着的，再转正）
        Vector3 lastUpW = Vector3.up;      // 上一帧脚下的“上”
        Vector3 northW = Vector3.forward;  // 俯视视角里屏幕朝上的方向（贴着地面）
        bool lookInit;
        ClientCore frameCore; int frameRoom;   // 上面这些方向是在哪一局、哪个房间里记的：换了局（重新试玩）或换了房间（传送）就重新从脚下取，不带过去

        /// <summary>每帧一次：脚下的“上”变了多少，视线和屏幕朝向就跟着转多少（平行移动）。</summary>
        void UpdateFrames()
        {
            if (core.Entity < 0 || core.Terrain == null) { lookInit = false; return; }
            if (!ReferenceEquals(frameCore, core) || frameRoom != view.Room) { lookInit = false; frameCore = core; frameRoom = view.Room; }
            Vector3 sp = SelfRenderPos();
            Quaternion F = view.FrameRot(sp);
            Vector3 U = F * Vector3.up;
            if (!lookInit)
            {
                float f = core.Predicted.Facing;
                lookW = F * new Vector3(Mathf.Cos(f), 0, Mathf.Sin(f)); camUpW = U; lastUpW = U; northW = F * Vector3.forward; lookInit = true;
            }
            if (Vector3.Dot(lastUpW, U) > -0.5f)
            {
                Quaternion q = Quaternion.FromToRotation(lastUpW, U);
                lookW = q * lookW; northW = q * northW;
            }
            lastUpW = U;
            Vector3 n = Vector3.ProjectOnPlane(northW, U);
            northW = n.sqrMagnitude > 1e-6f ? n.normalized : F * Vector3.forward;
            camUpW = Vector3.RotateTowards(camUpW, U, 6.2832f * Time.unscaledDeltaTime, 0f);
        }
        const float LookSens = 0.12f;
        /// <summary>横版的内部关卡（ARC-R60）：镜头固定从侧面看，没有第一、第三人称。</summary>
        bool SideView { get { return core.Terrain != null && core.Terrain.Course != null && core.Terrain.Course.Side; } }
        bool CloseView { get { return viewMode != 0 && !touchUi && core.Entity >= 0 && core.Alive && !SideView; } }
        /// <summary>箱庭的内部关卡：只有第三人称和 MOBA 两种视角，参考《双影奇境》（ARC-R193、R200：“箱庭里不要第一人称”）。</summary>
        /// <summary>
        /// 自己正开着载具（ARC-R95 内部世界的车、ARC-R229 蓝图搭的载具：单位是坐得进去开的，UnitDef.Drivable）。驾驶视角只看这一处。
        /// </summary>
        bool Driving { get { return core.Entity >= 0 && core.Alive && core.Rules != null && core.Unit >= 0 && core.Unit < core.Rules.Units.Length && core.Rules.Units[core.Unit].Drivable; } }
        bool wasDriving; int viewBeforeDriving;

        // ---- 一跃入舱（ARC-R241，用户 2026-12-13 18:45：“人在车旁跳起就默认要驾驶，不管车多高，都有一个一跃而起从顶部入舱的动画动作，夸张搞笑为宜”） ----
        // 模拟里一起跳就换成了车；这里只是画面：从起跳的地方高高地蹦过车顶、在空中翻两个跟头、头朝下栽进车顶的舱口。时长、高度、翻几圈都是占位
        struct Leap { public Vector3 From, To; public float Top, Start; }
        readonly Dictionary<int, Leap> leaps = new Dictionary<int, Leap>();
        readonly Dictionary<int, Vector3> lastOnFoot = new Dictionary<int, Vector3>();
        readonly Dictionary<int, bool> lastDriving = new Dictionary<int, bool>();
        const float LeapSec = 0.9f, LeapOver = 2.5f, LeapTurns = 2f;

        bool Leaping(int id) { Leap l; return leaps.TryGetValue(id, out l) && Time.unscaledTime - l.Start < LeapSec; }

        /// <summary>每帧对每个玩家调一次：刚从走路变成开车，就从上一帧站的地方开始一跃；跃着的时候画那个翻跟头的人。</summary>
        void LeapFor(int id, Vector3 pos, int unit, int faction)
        {
            if (!TrackLeap(id, pos, unit)) return;
            Leap l;
            if (!leaps.TryGetValue(id, out l)) return;
            float t = (Time.unscaledTime - l.Start) / LeapSec;
            if (t >= 1f) { leaps.Remove(id); return; }
            // 横着从起跳点挪到车顶正上方；高度是一条抛物线：起跳点 → 车顶以上 LeapOver → 落进车顶（最后一段栽进去、压扁）
            Vector3 flat = Vector3.Lerp(l.From, l.To, Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, t * 1.4f)));
            float peak = l.To.y + l.Top + LeapOver, y0 = l.From.y, y1 = l.To.y + l.Top * 0.6f;
            float y = t < 0.6f ? Mathf.Lerp(y0, peak, 1f - (1f - t / 0.6f) * (1f - t / 0.6f)) : Mathf.Lerp(peak, y1, ((t - 0.6f) / 0.4f) * ((t - 0.6f) / 0.4f));
            Vector3 dir = l.To - l.From; dir.y = 0f;
            float yaw = dir.sqrMagnitude > 1e-4f ? Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg : 0f;
            float spin = Mathf.Min(1f, t / 0.85f) * 360f * LeapTurns + (t > 0.85f ? 180f : 0f);   // 两个跟头，最后头朝下
            float squash = t > 0.85f ? 1f - (t - 0.85f) / 0.15f * 0.5f : 1f;
            view.DrawLeaper(new Vector3(flat.x, y, flat.z), yaw, spin, squash, faction);
        }

        /// <summary>记下这个玩家走路还是开车；刚换成开车就开始一跃。同一帧调几次都一样。返回他现在是不是在开车。</summary>
        bool TrackLeap(int id, Vector3 pos, int unit)
        {
            var def = core.Rules.Units[Mathf.Clamp(unit, 0, core.Rules.Units.Length - 1)];
            bool was, driving = def.Drivable;
            if (lastDriving.TryGetValue(id, out was) && driving && !was)
            {
                Vector3 from;
                if (!lastOnFoot.TryGetValue(id, out from)) from = pos;
                leaps[id] = new Leap { From = from, To = pos, Top = CarTop(def), Start = Time.unscaledTime };
            }
            lastDriving[id] = driving;
            if (!driving) { lastOnFoot[id] = pos; leaps.Remove(id); }
            return driving;
        }

        /// <summary>车顶离地多高：蓝图搭的载具按零件的最高处；内部世界的占位小车按它的身高。</summary>
        static float CarTop(UnitDef def)
        {
            if (def.Vehicle == null) return def.Height;
            float top = 0f;
            foreach (var part in def.Vehicle.Parts) top = Mathf.Max(top, part.Pos.Y + part.Half.Y);
            return top;
        }

        /// <summary>
        /// 第一、第三人称的眼睛离脚底多高：平时 1.5 米；开着蓝图搭的载具时在驾驶座上面（驾驶座的中心再往上 0.5 米，Claude 先定），从驾驶舱朝外看（ARC-R234）。
        /// 驾驶座在前后左右的偏移不算（眼睛在车的竖直中线上）。
        /// </summary>
        float EyeHeight()
        {
            var car = Driving && core.Rules.Units[core.Unit].Vehicle != null ? PosedVehicle(core.Entity, core.Unit, false) : null;   // 变形时眼睛跟着驾驶座升降
            if (car == null) return 1.5f;
            foreach (var part in car.Parts) if (part.Vehicle == VehicleKind.Seat) return part.Pos.Y + SeatEyeLift;
            return 1.5f;
        }
        const float SeatEyeLift = 0.5f;   // 占位

        /// <summary>
        /// 坐进载具就换成驾驶舱视角（ARC-R234“载具的驾驶视角应该是从驾驶舱朝外看”）：第一人称加上驾驶舱的窗框；下车换回原来的视角。
        /// 开车时照样可以按 V 换。箱庭、横版没有第一人称（旧规矩），那里开车照旧（Claude 先定）。
        /// </summary>
        void FollowDriving()
        {
            if (core.Entity >= 0 && core.Alive) TrackLeap(core.Entity, SelfRenderPos(), core.Unit);
            bool now = Driving && !Leaping(core.Entity);   // 一跃入舱的动画放完才进驾驶舱：先在外面看着自己跳进去（ARC-R241）
            if (now == wasDriving) return;
            wasDriving = now;
            if (now) { viewBeforeDriving = viewMode; if (!BoxView && !SideView && !touchUi) viewMode = 2; }
            else viewMode = viewBeforeDriving;
        }

        bool BoxView { get { return core.Terrain != null && core.Terrain.Course != null && !core.Terrain.Course.Side; } }
        // 箱庭的镜头（占位，手感以后调，ARC-R123）：第三人称在身后多远、比眼睛高多少；MOBA 是《超级马力欧 3D 世界》那样的斜俯视（ARC-R129）
        const float BoxChaseDist = 6f, BoxChaseLift = 1.2f, BoxChaseWallGap = 0.3f, BoxMobaPitch = 45f, BoxMobaDist = 16f;

        void Start()
        {
            Application.targetFrameRate = 60;
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            status = view.Init() ?? "";
            SetupCamera();
            touchUi = WebEnv.IsMobile;
            if (WebEnv.IsWeb)
            {
                url = (WebEnv.Https ? "wss://" : "ws://") + WebEnv.Host + "/ws";
                ParseQuery(WebEnv.Query);
            }
        }

        void ParseQuery(string q)
        {
            if (string.IsNullOrEmpty(q)) return;
            bool auto = false;
            foreach (var kv in q.TrimStart('?').Split('&'))
            {
                var p = kv.Split('=');
                if (p.Length != 2) continue;
                string k = p[0], v = Uri.UnescapeDataString(p[1]);
                if (k == "server") url = v;
                else if (k == "side") side = v == "red" ? 0 : v == "blue" ? 1 : v == "yellow" ? 2 : v == "green" ? 3 : v == "watch" ? Proto.SideSpectator : Proto.SideAuto;
                else if (k == "tier") { int t; if (int.TryParse(v, out t) && t >= 1 && t <= 5) tier = t - 1; }
                else if (k == "touch") touchUi = v == "1";
                else if (k == "rtc") wantRtc = v == "1" && NetSocket.RtcSupported;
                else if (k == "auto") auto = v == "1";
            }
            if (auto) Connect();
        }

        void SetupCamera()
        {
            cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Camera");
                cam = go.AddComponent<Camera>();
                go.tag = "MainCamera";
            }
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.06f, 0.07f, 0.09f);
            cam.fieldOfView = 50f;
            cam.farClipPlane = 300f;
            if (FindAnyObjectByType<Light>() == null)
            {
                var l = new GameObject("Sun").AddComponent<Light>();
                l.type = LightType.Directional;
                l.intensity = 1.2f;
                l.transform.rotation = Quaternion.Euler(55f, 30f, 0f);
                l.shadows = LightShadows.None;
            }
            RenderSettings.ambientLight = new Color(0.45f, 0.47f, 0.52f);
        }

        /// <summary>战术小队的目标（SQD-03 至 05）：每方运输船的耐久、占旗累计的时间、离决战还有多久；自己还剩几个升级道具。画在屏幕上方正中。</summary>
        void SquadHud(float w, float h)
        {
            var g = core.Growth;
            if (!g.Seen || !g.Squad || g.Ship == null) return;
            int need = Mathf.RoundToInt(core.Rules.Squad.FlagHoldSec);
            float pw = 150f * g.Ship.Length + 190f, x = w * 0.5f - pw * 0.5f;
            Panel(new Rect(x, 12f, pw, 74f));
            for (int f = 0; f < g.Ship.Length; f++)
            {
                float fx = x + 12f + f * 150f;
                Color fc = ArenaView.FactionColor(f);
                GUI.Label(new Rect(fx, 16f, 140f, 18f), (f == core.Faction ? T("our ship", "我方运输船") : T("enemy ship", "敌方运输船")), inkBold);
                Fill(new Rect(fx, 36f, 130f, 9f), ClayGrey);
                Fill(new Rect(fx, 36f, 130f * Mathf.Clamp01(g.Ship01[f]), 9f), fc);
                if (core.Rules.Squad.HasFlag) GUI.Label(new Rect(fx, 48f, 140f, 18f), T("flag ", "占旗 ") + (g.FlagHeldSec[f] / 60) + ":" + (g.FlagHeldSec[f] % 60).ToString("00") + " / " + (need / 60) + ":" + (need % 60).ToString("00") + (g.FlagHolder == f ? "  ●" : ""), ink);
            }
            float rx = x + 12f + g.Ship.Length * 150f;
            GUI.Label(new Rect(rx, 16f, 180f, 18f), g.Showdown ? T("SHOWDOWN: no respawn", "决战：不再复活") : T("showdown in ", "距离决战 ") + (g.ShowdownInSec / 60) + ":" + (g.ShowdownInSec % 60).ToString("00"), inkBold);
            if (g.Own) GUI.Label(new Rect(rx, 40f, 180f, 36f), T("upgrade items: ", "升级道具：") + g.UpgradeItems + T("\n1-3 main weapon, 4-6 secondary", "\n1-3 升主武器，4-6 升副武器"), ink);            // ---- 出生点（SQD-11）：随时可以选，下一次出生时生效；倒下的时候放大提醒。按从左到右的次序排（占位的版式） ----
            if (g.Own && g.SpawnPoints != null && g.SpawnPoints.Length > 1 && g.SquadWinner < 0)
            {
                bool dead = !core.Alive;
                float bw = dead ? 110f : 64f, bh = dead ? 34f : 22f, sx = w * 0.5f - bw * g.SpawnPoints.Length * 0.5f, sy = dead ? h * 0.5f + 30f : 92f;
                if (dead) GUI.Label(new Rect(w * 0.5f - 200f, sy - 24f, 400f, 20f), T("choose where to respawn", "选择出生点（被堵了就换一个）"), inkCentre);
                for (int k = 0; k < g.SpawnPoints.Length; k++)
                {
                    var r = new Rect(sx + k * bw, sy, bw - 4f, bh);
                    Panel(r, k == g.SpawnChoice ? new Color(0.75f, 0.95f, 0.78f) : Color.white);
                    GUI.Label(r, T("spawn ", "出生点 ") + (k + 1), inkCentre);
                    if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && r.Contains(Event.current.mousePosition))
                    {
                        int nb = core.WriteSpawnChoice(gearBuf, k); NetSend(gearBuf, nb);
                        Event.current.Use();
                    }
                }
            }
            // ---- 结算（占位的版式）：胜负、怎么赢的、双方的船与占旗、下一局 ----
            if (g.SquadWinner < 0) { squadEndedAt = -1f; return; }
            if (squadEndedAt < 0f) squadEndedAt = Time.unscaledTime;
            bool spectator = core.Faction < 0, won = g.SquadWinner == core.Faction;
            string why = g.SquadWonBy == WinReason.ShipDestroyed ? T("a transport ship was destroyed", "运输船被摧毁") : g.SquadWonBy == WinReason.FlagHeld ? T("the flag was held for 10 minutes", "占旗满 10 分钟") : T("the other side was wiped out in the showdown", "决战中对方全灭");
            string head = spectator ? T("side ", "第 ") + (g.SquadWinner + 1) + T(" wins: ", " 方获胜：") + why : (won ? T("VICTORY: ", "胜利：") : T("DEFEAT: ", "失败：")) + why;
            float ph = 70f + 22f * g.Ship.Length;
            Panel(new Rect(w * 0.5f - 300f, h * 0.3f, 600f, ph));
            var a0 = inkBig.alignment; inkBig.alignment = TextAnchor.MiddleCenter;
            GUI.Label(new Rect(w * 0.5f - 290f, h * 0.3f + 10f, 580f, 30f), head, inkBig);
            inkBig.alignment = a0;
            for (int f = 0; f < g.Ship.Length; f++)
                GUI.Label(new Rect(w * 0.5f - 290f, h * 0.3f + 44f + 22f * f, 580f, 20f),
                    (f == core.Faction ? T("our side", "我方") : spectator ? T("side ", "第 ") + (f + 1) + T("", " 方") : T("enemy", "敌方")) + T("    ship ", "    运输船 ") + Mathf.RoundToInt(g.Ship01[f] * 100f) + "%" + (core.Rules.Squad.HasFlag ? T("    flag ", "    占旗 ") + (g.FlagHeldSec[f] / 60) + ":" + (g.FlagHeldSec[f] % 60).ToString("00") : ""), inkCentre);
            float after = core.Rules.Squad.RematchAfterSec;
            if (after > 0f) GUI.Label(new Rect(w * 0.5f - 290f, h * 0.3f + 44f + 22f * g.Ship.Length, 580f, 20f), T("next match in about ", "下一局约 ") + Mathf.Max(0, Mathf.CeilToInt(after - (Time.unscaledTime - squadEndedAt))) + T(" s", " 秒后开始"), inkCentre);
        }
        float squadEndedAt = -1f; // 看到这一局分出胜负的时刻（画“下一局还有几秒”用）；-1：还没结束


        public static string PlayerKey()   // 编辑器菜单“把内置载具存进我的载具”也用它（同一个身份）
        {
            string key = PlayerPrefs.GetString("starstaker_player", "");
            if (key.Length == 0) { key = System.Guid.NewGuid().ToString("N"); PlayerPrefs.SetString("starstaker_player", key); PlayerPrefs.Save(); }
            return key;
        }

        /// <summary>
        /// 告诉服务器“我是谁”的那一段查询串（对局连接、上传关卡都用它；服务器那边是 IdentityOf）。它按这个存装备（EQP-69）、记关卡是谁传的（ARC-R186）。
        /// 占位：还没有登录界面，用本机记住的一串随机标识；接上账号之后只改这里，换成 "token=" + 登录拿到的令牌（ARC-R186：“留好换成账号的接口”）
        /// </summary>
        static string IdentityQuery() { return "player=" + PlayerKey(); }

        /// <summary>服务器的网页地址（由对局地址换来：ws→http，去掉 /ws）。不是这种写法的地址返回 null。</summary>
        string HttpBase()
        {
            string http = url.Replace("wss://", "https://").Replace("ws://", "http://");
            return http.EndsWith("/ws") ? http.Substring(0, http.Length - 3) : null;
        }

        void Connect() { outerQuery = null; ConnectTo(RoomQuery(), InnerModeKey(ModeKeys[mode])); }

        /// <summary>连一个房间。innerPending：是内部关卡，先观战、播完闯入的镜头再进场。</summary>
        void ConnectTo(string query, bool innerPending)
        {
            core = new ClientCore();
            terrainSeen = -1;
            feed.Clear();
            lastQuery = query;
            string target = url + query + (query.Length > 0 ? "&" : "?") + IdentityQuery();
            innerJoinPending = innerPending; CineStop();
            sock.Connect(target);
            phase = Phase.Connecting;
            status = "connecting " + target;
            helloSent = false;
            rtcPhase = 0;
        }

        bool helloSent;

        void Update()
        {
            float dtf = Time.unscaledDeltaTime;
            clockMs += dtf * 1000.0;
            TransitStep();   // 进出建筑的通道（ARC-R215）：连接中也要走，镜头在这里摆
            if (phase == Phase.Menu || phase == Phase.Lost) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; DrawIdle(); return; }
            if (phase == Phase.Editor) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; EditorUpdate(); return; }
            if (localMatch != null) { localMatch.Pump(clockMs); PlaytestWatch(); }   // 本机试玩：房间就开在这个进程里，按真实时间往前走
            if (localMatch != null && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) { NetClose(); phase = localBack; status = ""; return; }   // 试玩里按 Esc 回编辑器

            var st = NetStatus;
            if (st == NetSocket.State.Closed)
            {
                status = phase == Phase.Connecting ? "cannot join " + url + ": the server is not running, or it refused this room (the reason is in the server window)" : "connection closed";
                phase = Phase.Lost;
                return;
            }
            if (st == NetSocket.State.Open && !helloSent)
            {
                int n = core.WriteHello(sendBuf, innerJoinPending ? Proto.SideSpectator : side, tier, SystemInfo.deviceName ?? "player");   // 内部关卡：先观战，播完闯入的镜头再进场
                NetSend(sendBuf, n);
                helloSent = true;
            }

            // 收消息。记录校正前后的预测位置差，用于平滑
            int len;
            Vec2 before = core.Predicted.Pos;
            int corrBefore = core.M.Corrections, warpsBefore = core.M.Warps;
            while ((len = NetReceive(recvBuf)) > 0)
            {
                if (len >= 3 && recvBuf[0] == Proto.SRtcAnswer)
                {
                    int sn = recvBuf[1] | (recvBuf[2] << 8);
                    if (sn > 0 && sn <= len - 3) sock.RtcSetAnswer(Encoding.UTF8.GetString(recvBuf, 3, sn));
                    continue;
                }
                core.OnMessage(recvBuf, len, clockMs);
            }
            while ((len = sock.RtcReceive(recvBuf)) > 0) core.OnMessage(recvBuf, len, clockMs);
            { var before0 = core; EnterBuildingIfInside(); if (!ReferenceEquals(core, before0)) return; }   // 站满了入口的倒计时：换到那一栋的内部房间（ARC-R210）
            if (core.Rejected != 0 && !core.Welcomed)
            {
                // 服务器拒绝了握手（协议版本不符、单位或阵营无效）：它不会再发别的，停下来把原因显示出来
                status = core.RejectText; NetClose(); phase = Phase.Lost;
                return;
            }
            PumpRtc();
            if (core.M.Corrections != corrBefore || core.M.Warps != warpsBefore)
            {
                Vec2 d = before - core.Predicted.Pos;
                bool warped = core.M.Warps != warpsBefore;   // 被传送走了：直接到那一头，不抹平
                if (warped) smoothOffset = Vector3.zero;
                else if (d.LenSq < 9f && !core.OwnShape.Shell) smoothOffset += new Vector3(d.X, 0, d.Z);
                currPos = core.Predicted.Pos; prevPos = currPos;
                currY = prevY = core.Predicted.Y;
            }

            if (core.Welcomed && phase == Phase.Connecting)
            {
                phase = Phase.Playing; status = "";
                SizeAnim(core.EntityCount);
                nextTickMs = clockMs; startedMs = clockMs;
                prevPos = currPos = core.Predicted.Pos;
                prevY = currY = core.Predicted.Y;
            }
            if (phase != Phase.Playing) return;

            if (core.Terrain != null && core.TerrainVersionSeen != terrainSeen)
            {
                terrainSeen = core.TerrainVersionSeen;
                view.BuildTerrain(core.Terrain, core.Rules);
                smoothOffset = Vector3.zero;
            }

            InnerEntryStep();
            view.Room = core.Predicted.Room;   // 画面看的是自己所在的房间：镜头、瞄准按这个房间换算，只画这个房间里的（ARC-R146、R155）。预测不换房间，换房间只在读快照时（传送）
            ReadInput();

            // 固定 30Hz 的客户端 tick；掉帧时最多补 4 个，再多就放弃（例如切到后台回来）
            int guard = 0;
            while (clockMs >= nextTickMs && guard++ < 4)
            {
                nextTickMs += TickMs;
                bool wasAlive = core.Alive;
                byte b = inButtons;
                if (dodgeLatch) { b |= InputCmd.Dodge; dodgeLatch = false; }
                if (jumpLatch) { b |= InputCmd.Jump; jumpLatch = false; }
                prevPos = core.Predicted.Pos; prevY = core.Predicted.Y;
                // MOBA 视角：升降来自 E/Q 键（ARN-20）
                int n = core.Tick(clockMs, inMove, inAim, b, sendBuf, inMoveY, inPitch, inAutoPitch);
                if (n > 0) { if (core.Unreliable) sock.RtcSend(sendBuf, n); else NetSend(sendBuf, n); }
                currPos = core.Predicted.Pos; currY = core.Predicted.Y;
                TraceTick(b);
                if (!wasAlive || core.LastResult.Flipped || FarApart(prevPos, prevY, currPos, currY)) { prevPos = currPos; prevY = currY; }
                if (core.LastResult.FiredLight || core.LastResult.FiredHeavy) { swingTimer = 0.18f; selfFired = true; selfFiredHeavy = core.LastResult.FiredHeavy; }
                if (core.LastResult.Finisher > 0) { finisherTimer = 0.8f; finisherLayers = core.LastResult.Finisher; }
            }
            if (clockMs - nextTickMs > 500) nextTickMs = clockMs;

            core.SampleRender(clockMs, dtf * 1000.0);
            ConsumeEvents();

            smoothOffset = Vector3.Lerp(smoothOffset, Vector3.zero, 1f - Mathf.Exp(-dtf * 14f));
            swingTimer = Mathf.Max(0f, swingTimer - dtf);
            finisherTimer = Mathf.Max(0f, finisherTimer - dtf);
            hitFlash = Mathf.Max(0f, hitFlash - dtf);
            noteTimer = Mathf.Max(0f, noteTimer - dtf);
            feedTimer -= dtf;
            if (feedTimer <= 0f && feed.Count > 0) { feed.RemoveAt(0); feedTimer = 3f; }

            Render();
        }

        /// <summary>建立不可靠通道：握手完成后启动，offer 准备好就通过 WebSocket 发给服务器；通道打开后输入改走它。</summary>
        void PumpRtc()
        {
            if (localMatch != null || !wantRtc || !NetSocket.RtcSupported || !core.Welcomed) { core.Unreliable = false; return; }
            int st = sock.RtcState;
            if (rtcPhase == 0) { sock.RtcStart(); rtcPhase = 1; }
            else if (rtcPhase == 1 && st == 2)
            {
                int n = sock.RtcGetOffer(sdpBuf);
                if (n > 0 && n + 3 <= sendBuf2.Length)
                {
                    sendBuf2[0] = Proto.CRtcOffer; sendBuf2[1] = (byte)n; sendBuf2[2] = (byte)(n >> 8);
                    Buffer.BlockCopy(sdpBuf, 0, sendBuf2, 3, n);
                    NetSend(sendBuf2, n + 3);
                }
                rtcPhase = 2;
            }
            core.Unreliable = st == 3; // 通道断了就退回 WebSocket
        }
        readonly byte[] sendBuf2 = new byte[16384 + 3];

        void DrawIdle()
        {
            if (cam != null) { cam.transform.position = new Vector3(24, 40, -6); cam.transform.rotation = Quaternion.Euler(60, 0, 0); }
        }

        // ------------------------------------------------------------------ 输入
        void ReadInput()
        {
            inMove = new Vec2(0, 0); inButtons = 0; inMoveY = 0f; inAutoPitch = true; inPitch = 0f;
            UpdateFrames();
            if (cine != null) return;   // 播镜头的时候人不动（撤离的那一段还在房间里：发的是不动的输入）
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            var ts = Touchscreen.current;
            if (kb != null)
            {
                float x = (kb.dKey.isPressed ? 1 : 0) - (kb.aKey.isPressed ? 1 : 0);
                float z = (kb.wKey.isPressed ? 1 : 0) - (kb.sKey.isPressed ? 1 : 0);
                inMove = new Vec2(x, z);
                // 空格跳跃，左 Shift 闪避，E 升空，Q 降落
                if (kb.leftShiftKey.wasPressedThisFrame) dodgeLatch = true;
                if (kb.spaceKey.wasPressedThisFrame) jumpLatch = true;
                if (kb.eKey.wasPressedThisFrame) flyDir = 1;
                if (kb.bKey.wasPressedThisFrame && core.Rules != null && core.Rules.Pve.Active && core.Entity >= 0) { int bn = core.WriteBeacon(sendBuf, core.Predicted.Pos); NetSend(sendBuf, bn); } // PvE：把信标放到自己脚下
                if (kb.qKey.wasPressedThisFrame) flyDir = -1;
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
                transformTap = false;
                // 局内成长：F 用副武器（朝瞄准方向）；1、2、3 把带着的范围、速度、追踪元素用在主武器上，4、5、6 用在副武器上
                if (core.Rules != null && core.Rules.Growth.Enabled && core.Entity >= 0)
                {
                    if (kb.fKey.isPressed) inButtons |= InputCmd.Secondary;
                    if (kb.iKey.wasPressedThisFrame) gearOpen = !gearOpen; // 装备、背包与仓库（GearUi.cs）
                    if (kb.rKey.isPressed) inButtons |= InputCmd.Flask;      // 血瓶（EQP-33）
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
            bool wantLock = close && !showScore;
            Cursor.lockState = wantLock ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !wantLock;
            if (close)
            {
                // 鼠标转视线：左右绕镜头的“上”转，上下绕镜头的“右”转；俯仰限制在正负 80 度
                Vector2 md = mouse.delta.ReadValue();
                if (wantLock)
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
                inMove = right * mx + fwd * (along ? mz * Mathf.Sqrt(Mathf.Max(0f, 1f - ll.y * ll.y)) : mz);
                float camVert = mz > 0f ? mz * ll.y : 0f;
                // 刚越过中心时服务器会把升降输入反向，直到松开（按住 E 就一路飞到对面）；视线的朝上分量已经随坐标系翻过来了，所以先抵消掉
                if (core.Predicted.FlipInvert) camVert = -camVert;
                inMoveY = Mathf.Clamp((kb.eKey.isPressed ? 1 : 0) - (kb.qKey.isPressed ? 1 : 0) + camVert, -1f, 1f);
                flyDir = 0;
            }
            else if (core.Entity >= 0 && core.OwnShape.Shell && lookInit)
            {
                // 俯视：WASD 相对屏幕方向；屏幕朝上的方向贴着地面、随移动连续地转，换到脚下的坐标系里交给模拟
                Vector3 mw = Quaternion.LookRotation(northW, lastUpW) * new Vector3(inMove.X, 0, inMove.Z);
                Vector3 ml = Quaternion.Inverse(view.FrameRot(SelfRenderPos())) * mw;
                inMove = new Vec2(ml.x, ml.z);
            }
            if (!touchUi && mouse != null && core.Entity >= 0)
            {
                // 俯视：瞄准点是鼠标；第一、第三人称：瞄准点是屏幕中心的准星
                Vector2 mp = close ? new Vector2(Screen.width * 0.5f, Screen.height * 0.5f) : mouse.position.ReadValue();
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
                if (picked)
                {
                    float dx = la.x, dz = la.z, h = Mathf.Sqrt(dx * dx + dz * dz);
                    inAim = Mathf.Atan2(dz, dx);
                    inPitch = Mathf.Atan2(la.y, Mathf.Max(h, SideView ? 0.02f : 0.5f));   // 横版里可以几乎笔直地朝上、朝下瞄
                    inAutoPitch = false;
                    // 榴弹：第一、第三人称由玩家自己抬头控制抛射角度，抬多高就抛多高，不替玩家换算（CMB-23）。
                    // 俯视视角不做高抛：固定落在前方一段距离，远近由玩家自己走位控制（CMB-25）
                    var aw = core.Rules.Weapons[core.Rules.Units[Mathf.Clamp(core.Unit, 0, core.Rules.Units.Length - 1)].Weapon];
                    if (aw.ArcGravity > 0f && !close)
                        inPitch = Ballistics.LowArc(aw.ProjectileSpeed, aw.ArcGravity, aw.MobaArcDistance, -core.Rules.SightHeight);
                }
                bool arcWeapon = core.Rules.Weapons[core.Rules.Units[Mathf.Clamp(core.Unit, 0, core.Rules.Units.Length - 1)].Weapon].ArcGravity > 0f;
                // 装备界面开着的时候，鼠标是在点界面，不出手
                if (mouse.leftButton.isPressed && GUIUtility.hotControl == 0 && !gearOpen && !commanding) inButtons |= InputCmd.Light;
                if (mouse.rightButton.isPressed && !arcWeapon && !gearOpen && !commanding) inButtons |= InputCmd.Heavy; // 榴弹炮没有重击
#if UNITY_EDITOR
                // 测试键（只在编辑器里有）：J 等于按住左键，K 等于按住右键。远程操作电脑做测试时按不住鼠标右键，蓄力重击只能这样测
                if (kb != null && kb.jKey.isPressed && !gearOpen && !commanding) inButtons |= InputCmd.Light;
                // 测试键 G：等于同时按住 D 和空格（往右边走边跳）。远程操作一次只能按住一个键，横版关卡里不这样过不了缺口
                if (kb != null && kb.gKey.isPressed && !gearOpen && !commanding) { inMove = new Vec2(1f, 0f); inButtons |= InputCmd.Jump; }
                if (kb != null && kb.kKey.isPressed && !arcWeapon && !gearOpen && !commanding) inButtons |= InputCmd.Heavy;
#endif
            }
            if (touchUi && ts != null && !commanding) ReadTouch(ts);
        }

        Rect DodgeRect { get { float s = Screen.height * 0.16f; return new Rect(Screen.width - s * 1.25f, s * 0.35f, s, s); } }  // 屏幕坐标（原点左下）
        Rect HeavyRect { get { float s = Screen.height * 0.16f; return new Rect(Screen.width - s * 2.5f, s * 0.35f, s, s); } }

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
                    if (DodgeRect.Contains(p)) { dodgeLatch = true; continue; }
                    if (GearRect.Contains(p)) { gearOpen = !gearOpen; continue; }
                    if (SecondaryRect.Contains(p)) { secondaryTouch = id; continue; }
                    if (FlaskRect.Contains(p)) { inButtons |= InputCmd.Flask; continue; }
                    if (gearOpen) continue; // 装备界面开着：这一下是在点界面，不当作摇杆
                    if (HeavyRect.Contains(p)) { heavyTouch = id; continue; }
                    if (p.x < Screen.width * 0.5f && moveTouch < 0) { moveTouch = id; moveOrigin = p; }
                    else if (p.x >= Screen.width * 0.5f && aimTouch < 0) { aimTouch = id; aimOrigin = p; }
                }
                if (id == heavyTouch) { inButtons |= InputCmd.Heavy; heavySeen = true; continue; }
                if (id == secondaryTouch) { inButtons |= InputCmd.Secondary; secondarySeen = true; continue; }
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
                    if (d.magnitude > dead) { inAim = Mathf.Atan2(d.y, d.x); inButtons |= InputCmd.Light; }
                }
            }
            if (!moveSeen) moveTouch = -1;
            if (!aimSeen) aimTouch = -1;
            if (!heavySeen) heavyTouch = -1;
            heavySeen = false;
            if (!secondarySeen) secondaryTouch = -1;
            secondarySeen = false;
        }

        int heavyTouch = -1; bool heavySeen;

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
            return new Vector3(p.X, prevY + (currY - prevY) * a, p.Z) + smoothOffset;
        }

        /// <summary>(x,z) 处的地面高度（产区的高度场；八角笼、壳体为 0）。影子、镜头都以它为地面。</summary>
        float GroundY(float x, float z) { return core.Terrain != null ? core.Terrain.FieldHeight(x, z) : 0f; }

        void Render()
        {
            if (!view.Ready || core.Terrain == null) return;
            view.DrawWorld();
            bool shell = core.OwnShape.Shell;
            Vector3 focus = new Vector3(core.Rules.ArenaSize * 0.5f, GroundY(core.Rules.ArenaSize * 0.5f, core.Rules.ArenaSize * 0.5f), core.Rules.ArenaSize * 0.5f);
            if (shell && core.Rules.Zones.Count > 0) focus = new Vector3(core.Rules.Zones[0].Center.X, 0, core.Rules.Zones[0].Center.Z);
            if (shell && !core.OwnShape.Sphere) focus = new Vector3(4f, 0, core.OwnShape.Width * 0.5f);
            float dist = shell ? 30f : 46f, pitch = 68f;
            if (core.Entity >= 0) { focus = SelfRenderPos(); dist = touchUi ? 26f : 24f; pitch = 58f; }
            // 自己正被卷走：镜头跟着被卷走的自己（PVE-127），不停在原地等复活
            for (int k = 0; k < carried.Count; k++) { Vector3 cpos; float cf; if (carried[k].Self && CarriedPos(carried[k], out cpos, out cf)) focus = cpos; }
            if (cmdMode && core.Entity >= 0) { focus.x += camPan.x; focus.z += camPan.z; focus.y = GroundY(focus.x, focus.z); } // 指挥时拖动了地图
            // 镜头先在“脚下的坐标系”里摆好，再换到真实空间。俯视时屏幕朝上的方向用 northW（随移动连续地转）
            Quaternion frame = view.FrameRot(focus);
            if (core.Entity >= 0 && lookInit) frame = Quaternion.LookRotation(northW, lastUpW);
            FollowDriving();
            if (BoxView && viewMode == 2) viewMode = 1;   // 从别的玩法带着第一人称进了箱庭：换成第三人称
            if (CloseView)
            {
                // 第三人称：越肩；第一人称：眼睛的位置。箱庭的第三人称在身后正中、高一点（《双影奇境》那样），并且不穿墙
                Vector3 eye = view.ToWorld(SelfRenderPos() + Vector3.up * EyeHeight());
                var look = Quaternion.LookRotation(lookW, camUpW);
                Vector3 at = viewMode == 2 ? eye + look * Vector3.forward * 0.1f
                    : BoxView ? eye - look * Vector3.forward * BoxChaseDist + look * Vector3.up * BoxChaseLift
                    : eye - look * Vector3.forward * 5f + look * Vector3.right * 0.7f + look * Vector3.up * 0.3f;
                if (BoxView && core.Terrain.LevelSpace(core.Predicted.Room)) at = view.ToWorld(ChaseClear(view.ToChart(eye), view.ToChart(at)));
                // 镜头不钻到地面（内壁）下面
                Vector3 atC = view.ToChart(at);
                float camFloor = GroundY(atC.x, atC.z) + 0.3f;
                if (atC.y < camFloor) { atC.y = camFloor; at = view.ToWorld(atC); }
                cam.transform.position = at;
                cam.transform.rotation = look;
                cam.fieldOfView = 65f;
            }
            else if (SideView)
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

            CineCamera();
            if (CloseView && viewMode == 2 && Driving && transit == null && cine == null) view.DrawCockpit(cam);   // 驾驶舱的窗框（ARC-R234、R238）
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
                float radius = core.Rules.Units[Mathf.Clamp(e.Unit, 0, core.Rules.Units.Length - 1)].Radius * (e.Size > 0f ? e.Size : 1f); // 被缩小的画小一号
                if (id != core.Entity && (view.AboveFloor(e.Y) || view.OtherRoom(e.Room))) continue;   // 上面一层的人和守卫：俯视里不画（ARC-R124）
                view.DrawIn(id == core.Entity ? view.Room : e.Room);   // 按它所在的房间画（死了、观战时别的房间的也画）
                if (id == core.Entity)
                {
                    if (!core.Alive) continue;
                    Vector3 sp = SelfRenderPos();
                    LeapFor(id, sp, core.Unit, e.Faction);   // 在车旁跳起：一跃入舱的动画（ARC-R241）
                    float sg = GroundY(sp.x, sp.z);
                    if (sp.y > sg + 0.05f) view.DrawMarker(new Vector3(sp.x, sg, sp.z), new Color(0.15f, 0.15f, 0.18f), radius * 1.6f); // 离地时在地面画影子，俯视时好判断高度
                    if (viewMode == 2 && CloseView) continue; // 第一人称不画自己的身体
                    view.DrawOccluded(sp, e.Faction, radius); // 自己被掩体挡住时的提示（ARN-31）
                    var sw = core.Rules.Weapons[core.Rules.Units[Mathf.Clamp(e.Unit, 0, core.Rules.Units.Length - 1)].Weapon];
                    int shz = core.Rules.TickHz;
                    bool sCharge = core.Predicted.ChargeTicks > 0, sWind = core.Predicted.WindLeft > 0 || sCharge, sHeavy = sCharge || core.Predicted.WindHeavy;
                    float sTotal = Mathf.Max(1f, (core.Predicted.WindHeavy ? sw.HeavyWindupSec : sw.WindupSec) * shz);
                    float s01 = sCharge ? Mathf.Clamp01(core.Predicted.ChargeTicks / Mathf.Max(1f, sw.ChargeMaxSec * shz)) : Mathf.Clamp01(1f - core.Predicted.WindLeft / sTotal);
                    var sPose = Animate(id, sp, sWind, true, s01, sHeavy, selfFired, selfFiredHeavy, core.Predicted.StaggerLeft > 0, core.Predicted.InvulnLeft > 0, clockMs < core.OwnBeamUntilMs, clockMs);
                    selfFired = false;
                    view.Alpha = AwayInside(id) ? GhostAlpha : 1f;
                    var selfCar = core.Rules.Units[Mathf.Clamp(e.Unit, 0, core.Rules.Units.Length - 1)].Vehicle;
                    if (selfCar != null) DrawDriven(id, core.Unit, sp, core.Predicted.Facing, e.Faction, -1f, core.Predicted.DashLeft > 0, new Vector3(core.Predicted.DashDir.X, 0f, core.Predicted.DashDir.Z), core.Predicted.RocketJump && core.Predicted.VelY > 0f, core.Predicted.NoPower);   // 开着蓝图搭的载具：画车（ARC-R229），零件按机构此刻的位置（ARC-R270），移动组件动起来、火箭风扇（ARC-R289）
                    else view.DrawPlayer(sp, core.Predicted.Facing, e.Faction, e.Unit, e.Golden, core.Predicted.SafeLeft > 0, core.Predicted.InvulnLeft > 0, -1f, true, radius, sPose);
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
                    var parked = core.Rules.Units[Mathf.Clamp(e.Unit, 0, core.Rules.Units.Length - 1)].Vehicle;
                    if (parked != null)   // 停着的蓝图载具（ARC-R229）；对局里刚造的还在组装（ARC-R258）
                    {
                        float built = AssemblyDone(id);
                        if (built < 1f) view.DrawVehicleAssembling(unitPos, e.Facing, parked, e.Faction, built, (float)(clockMs * 0.001));
                        else view.DrawVehicle(unitPos, e.Facing, PosedVehicle(id, e.Unit, false), e.Faction, e.Shield01);
                        continue;
                    }
                    view.DrawUnit(unitPos, e.Facing, e.Kind, e.Faction, e.Unit, e.Shield01, radius);
                    if (core.Pve.Seen && id == core.Pve.Boss) view.DrawParts(unitPos, e.Facing, core.Rules.Units[e.Unit].Parts, core.Pve.PartStage); // 首领的部位：完好、已破坏、已断裂各一种颜色
                    if (e.Staggered) view.DrawStun(unitPos, (float)clockMs);
                    continue;
                }
                LeapFor(id, new Vector3(e.Pos.X, e.Y, e.Pos.Z), e.Unit, e.Faction);
                float eg = GroundY(e.Pos.X, e.Pos.Z);
                if (e.Y > eg + 0.05f) view.DrawMarker(new Vector3(e.Pos.X, eg, e.Pos.Z), new Color(0.15f, 0.15f, 0.18f), radius * 1.6f);
                if (e.Faction == core.Faction) view.DrawOccluded(new Vector3(e.Pos.X, e.Y, e.Pos.Z), e.Faction, radius); // 友军被挡住时的提示（ARN-31）
                var ep = new Vector3(e.Pos.X, e.Y, e.Pos.Z);
                view.Alpha = AwayInside(id) ? GhostAlpha : 1f;   // 人在建筑的内部世界里：留在外面的身体半透明（ARC-R214）
                var theirCar = core.Rules.Units[Mathf.Clamp(e.Unit, 0, core.Rules.Units.Length - 1)].Vehicle;
                if (theirCar != null) { DrawDriven(id, e.Unit, ep, e.Facing, e.Faction, e.Shield01, e.RocketDash, Vector3.zero, e.RocketUp, e.NoPower); view.Alpha = 1f; continue; }   // 别人开着蓝图搭的载具：和自己的同一段画法（ARC-R289）
                view.DrawPlayer(ep, e.Facing, e.Faction, e.Unit, e.Golden, e.Safe, e.Dodging, e.Shield01, false, radius,
                    Animate(id, ep, e.Windup, false, 0f, false, false, false, e.Staggered, e.Dodging, e.Beam && e.BeamTarget != -2, clockMs));
                view.Alpha = 1f;
                if (e.Chute) view.DrawChute(ep, e.Faction);   // 别人的降落伞（ARC-R245、R289）
                if (e.Windup) view.DrawWindup(new Vector3(e.Pos.X, e.Y, e.Pos.Z), radius); // 对手正在前摇或蓄力：看得见才有得博弈
                if (e.Staggered) view.DrawStun(new Vector3(e.Pos.X, e.Y, e.Pos.Z), (float)clockMs);
            }

            view.DrawIn(view.Room);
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
                    float range = core.Rules.Weapons[core.Rules.Units[Mathf.Clamp(e.Unit, 0, core.Rules.Units.Length - 1)].Weapon].Range;
                    Vec2 bp2; float bpy;
                    core.OwnShape.FromLocal(new Vec2(from.x, from.z), from.y, new Vec2(Mathf.Cos(facing), Mathf.Sin(facing)) * (Mathf.Cos(bpitch) * range), Mathf.Sin(bpitch) * range, out bp2, out bpy);
                    to = new Vector3(bp2.X, bpy, bp2.Z);
                }
                view.DrawBeam(from, to, Color.Lerp(new Color(0.3f, 0.8f, 1f), Color.white, glow), 0.05f + 0.07f * glow);
            }
            DrawArmFx();   // 激光炮的光、铁笼（ARC-R268、R269）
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
                    case MatchEventType.VehicleBuilt: VehicleBuiltEvent(e); break;
                    case MatchEventType.VehicleTransform: VehicleTransformEvent(e); break;   // 变形：机构真的动过去（ARC-R270）       // 对局里造载具（ARC-R258）：开始放组装动画
                    case MatchEventType.VehicleRefused: VehicleRefusedEvent(e); break;
                    case MatchEventType.VehicleFire: VehicleFireEvent(e); break;     // 车上的攻击组件开火（ARC-R269）
                    case MatchEventType.VehicleCage: VehicleCageEvent(e); break;     // 铁笼扔出去、落下（ARC-R268）
                    case MatchEventType.Kill:
                    {
                        if (core.Rules.Inner.Enabled && e.A < 0) break;   // 内部关卡里掉下去：不出文字，人回到检查点就是说明（ARC-R67）
                        // 只播报玩家被击杀：机器人与怪物成百上千，逐条播报会把这一栏刷满
                        RemoteEntity dead;
                        if (core.GetRemote(e.B, clockMs, out dead) && dead.Kind == EntityKind.Player) Feed(Name(e.A) + " killed " + Name(e.B));
                        break;
                    }
                    case MatchEventType.RoundStart: Feed("round " + e.A + " started"); break;
                    // ---- PvE 对局（占位文字）----
                    case MatchEventType.PvePhase:
                        if (e.A == (int)PvePhase.Boss) Feed("THE CHIEF HAS ARRIVED: kill it before the match ends");
                        else if (e.A == (int)PvePhase.Swarm && e.B > 0) Feed(e.B > 1 ? "an ELITE SQUAD has entered the zone" : "an ELITE has entered the zone");
                        break;
                    case MatchEventType.PartBroken: Feed("chief part BROKEN: " + PartName(e.B, e.C)); break;
                    case MatchEventType.PartSevered: Feed("chief part SEVERED: " + PartName(e.B, e.C)); break;
                    case MatchEventType.MaterialDrop: if (e.D != 255) Feed(T("the chief dropped ", "首领掉了 ") + ((int)e.C < core.Rules.Materials.Length ? core.Rules.Materials[(int)e.C] : "material")); break; // 只报首领部位掉的（落在地上，谁捡归谁）；小怪掉的太多
                    case MatchEventType.LootRefused:
                        if (e.A != core.Entity) break;
                        Feed((int)e.C == (int)LootRefusal.PackFull ? T("backpack is full: drop something (I, right-click)", "背包满了，捡不起来：按 I 打开背包，右键扔掉一些") : T("the ground here is full: cannot drop", "地上放满了，扔不下去"));
                        break;
                    case MatchEventType.InnerCleared:   // 每个人第一次到终点各一条；第一个到的那一下关卡通关，之后照常玩（ARC-R188）
                        if (e.A == core.Entity) innerMyTime = e.V;   // 自己的通关用时（服务器算的）：顶部的用时停在这里
                        Feed(e.C == 1 ? (e.A == core.Entity ? T("you reached the goal: level cleared", "你到达终点：通关") : T(Name(e.A) + " reached the goal: level cleared", Name(e.A) + " 到达终点：通关"))
                                      : (e.A == core.Entity ? T("you reached the goal too", "你也到达了终点") : T(Name(e.A) + " reached the goal too", Name(e.A) + " 也到达了终点")));
                        break;
                    // 机关的变化不给文字提示（ARC-R67，用户 2026-12-12 08:20）：靠画面自己说明——连线亮起来、板开过来、门打开
                    case MatchEventType.Showdown: Feed(T("SHOWDOWN: nobody respawns now. Wipe them out.", "决战开始：不再复活，先全灭对方的一方获胜")); break;
                    case MatchEventType.MatchEnd:
                        if (!core.Rules.Squad.Active) break;
                        Feed((e.A == core.Faction ? T("VICTORY: ", "胜利：") : T("DEFEAT: ", "失败：")) + (e.B == (int)WinReason.ShipDestroyed ? T("a transport ship was destroyed", "运输船被摧毁") : e.B == (int)WinReason.FlagHeld ? T("the flag was held for the full time", "占旗时间满了") : T("one side was wiped out", "一方被全灭")));
                        break;
                    case MatchEventType.LootSettled:
                        if ((int)e.B + (int)e.C == 0) break;
                        Feed((e.A != 0 ? T("left on the ground, sent to the landlord's warehouse: ", "地上没捡的已送进地主的仓库：") : T("left on the ground and lost: ", "没有打下产区，地上没捡的都消失了：")) + T("gear ", "装备 ") + (int)e.B + T(", materials ", "，素材 ") + (int)e.C);
                        break;
                    case MatchEventType.LootTaken:
                        if (e.A != core.Entity) break;
                        if (e.B == Pickup.Gear) Feed(T("picked up gear: ", "捡到装备：") + ((int)e.C < core.Rules.Equip.Catalogue.Length ? core.Rules.Equip.Catalogue[(int)e.C] : "?"));
                        else Feed(T("picked up ", "捡到 ") + (e.B - Pickup.MaterialBase < core.Rules.Materials.Length ? core.Rules.Materials[e.B - Pickup.MaterialBase] : "?") + " x" + (int)e.C);
                        break;
                    case MatchEventType.ElementTaken: if (e.A == core.Entity && e.B == Pickup.FlaskCharge) Feed(T("picked up a flask charge", "捡到一次血瓶充能")); else if (e.A == core.Entity) Feed("picked up a " + Rog.Names[e.B % Rog.Dims] + " element: " + (e.B % Rog.Dims + 1) + " = main weapon, " + (e.B % Rog.Dims + 4) + " = secondary"); break;
                    case MatchEventType.RogueLevel: if (e.A == core.Entity) Feed((e.D == 1 ? "secondary " : "main weapon ") + Rog.Names[e.B % Rog.Dims] + " is now level " + e.C); break;
                    case MatchEventType.StationBuff: if (e.A == core.Entity) Feed(T("energy station: every roguelike level +1 for a while", "能量站：一段时间内肉鸽等级全部 +1")); break;
                    case MatchEventType.FortBuildingDestroyed: Feed(core.Terrain.FortBuildingIsWall(e.B) ? T("a fortress wall has been reduced to ruins", "堡垒的一栋外墙被打成了废墟") : T("a fortress facility has been reduced to ruins", "堡垒的一座功能设施被打成了废墟")); break;
                    case MatchEventType.AnimalAppeared: Feed(T("an energy animal appeared: stay close to it to capture it", "出现了能源动物：靠近它就能捕获")); break;
                    case MatchEventType.AnimalCaptured: Feed(Name(e.A) + " captured an energy animal" + (e.C == 1 ? " (HIGH grade)" : "")); break;
                    case MatchEventType.BeaconPlaced: Feed(T("beacon placed: the next pod lands there", "信标已放下：下一个空投舱落在那里")); break;
                    case MatchEventType.PodRefused: Feed(T("beacons must be next to the fortress or to your own robots", "信标只能放在堡垒或己方机器人旁边")); break;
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
                    case MatchEventType.Removed: Feed(Name(e.A) + " held the gold edge two rounds in a row and was sent out"); break;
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

        // ------------------------------------------------------------------ PvE 对局的画面（全部是占位画法；数据来自 ClientCore.Pve，即服务器的对局状态段）
        string PartName(int entity, uint part)
        {
            RemoteEntity e;
            if (!core.GetRemote(entity, clockMs, out e)) return "part " + part;
            var parts = core.Rules.Units[Mathf.Clamp(e.Unit, 0, core.Rules.Units.Length - 1)].Parts;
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

        /// <summary>堡垒的八个象限（按耐久着色）、信标、飓风与沙虫的位置。</summary>
        void RenderPve()
        {
            var pv = core.Pve;
            var t = core.Terrain;
            if (t == null || !t.HasFort) return;
            view.DrawFort(t, pv.FortBuilding01, pv.FortArmDeploy01);
            // 正在修的建筑头上的维修标志（ARC-R328：己方玩家在附近才修）
            for (int k = 0; k < t.FortBuildings && k < 32; k++)
                if ((pv.FortRepairing & (1 << k)) != 0) { var u = t.Fort.Units[k]; view.DrawRepairSign(new Vector3((u.Min.X + u.Max.X) * 0.5f, u.Max.Y + 1.6f, (u.Min.Z + u.Max.Z) * 0.5f)); }
            RenderEntrances(pv.FortBuilding01, pv.FortDown);
            view.DrawMarker(new Vector3(pv.Beacon.X, GroundY(pv.Beacon.X, pv.Beacon.Z) + 0.05f, pv.Beacon.Z), ArenaView.Yellow, 1.2f);
            if (pv.Hurricane)
            {
                float gy = GroundY(pv.ZonePos.X, pv.ZonePos.Z);
                for (int k = 0; k < 4; k++) view.DrawBlast(new Vector3(pv.ZonePos.X, gy + 1f + k * 5f, pv.ZonePos.Z), core.Rules.Pve.HurricaneRadius * (0.5f + 0.15f * k), new Color(0.75f, 0.85f, 0.9f));
            }
            if (pv.Worm != ZoneStage.End && t.CurveCount > 0)
            {
                // 预兆：这一段流沙带上的一排标记；经过时：虫头处一个大标记。ZonePos.X 是虫头，ZonePos.Z 是这一段的中点（都是 x 坐标）
                float stretch = core.Rules.Pve.WormStretch;
                if (pv.Worm == ZoneStage.Warning)
                    for (float x = pv.ZonePos.Z - stretch; x <= pv.ZonePos.Z + stretch; x += 12f) view.DrawMarker(new Vector3(x, GroundY(x, t.Curve(0, x)) + 0.1f, t.Curve(0, x)), new Color(0.8f, 0.6f, 0.25f), 3f);
                else view.DrawBlast(new Vector3(pv.ZonePos.X, GroundY(pv.ZonePos.X, t.Curve(0, pv.ZonePos.X)) + 2f, t.Curve(0, pv.ZonePos.X)), 6f, new Color(0.7f, 0.4f, 0.15f));
            }
            if (core.Growth.Seen) RenderGrowth();
        }

        /// <summary>局内成长的占位画面（美术未定）：地上的元素是按维度上色的标记；三角雷是红色标记加爆炸范围；烟是一团灰；真眼是绿色标记；屏障是一排蓝色光束；能量站是黄色的球。</summary>
        void RenderGrowth()
        {
            var g = core.Growth;
            for (int k = 0; k < g.Pickups; k++)
            {
                if (view.OtherRoom(g.PickupRoom[k])) continue;   // 别的房间里的不画
                view.DrawIn(g.PickupRoom[k]);
                Vec2 p = g.PickupPos[k];
                byte dim = g.PickupDim[k];
                var at = new Vector3(p.X, GroundY(p.X, p.Z) + 0.4f + 0.15f * Mathf.Sin((float)clockMs * 0.005f + k), p.Z);
                if (dim == Pickup.Gear || dim >= Pickup.MaterialBase)
                {
                    // 素材与装备：一道光柱，颜色与高度按稀有程度（PVE-128、EQP-60；颜色是占位，等美术定）。素材的一堆越多，底下的标记越大
                    int extra = g.PickupExtra[k];
                    int rarity = dim == Pickup.Gear ? (extra < core.Rules.Equip.Catalogue.Length ? core.Rules.Equip.GearRarity(extra) : 0) : core.Rules.MaterialRarity[Mathf.Min(dim - Pickup.MaterialBase, core.Rules.MaterialRarity.Length - 1)];
                    Color c = LootColor(rarity);
                    Vector3 foot = new Vector3(p.X, GroundY(p.X, p.Z), p.Z);
                    view.DrawBeam(foot, foot + Vector3.up * (5f + 2.5f * rarity), c, dim == Pickup.Gear ? 0.35f : 0.2f);
                    view.DrawMarker(at, c, dim == Pickup.Gear ? 0.9f : Mathf.Min(1.2f, 0.5f + 0.05f * extra));
                    continue;
                }
                view.DrawMarker(at, dim == Pickup.FlaskCharge ? new Color(1f, 0.35f, 0.4f) : RogColors[dim % 3], 0.7f);
            }
            view.DrawIn(view.Room);
            if (g.Squad && g.SpawnPoints != null)
                for (int k = 0; k < g.SpawnPoints.Length; k++)   // 己方的出生点：地上一个标记，选中的那个更亮（占位的画法）
                    view.DrawMarker(new Vector3(g.SpawnPoints[k].X, GroundY(g.SpawnPoints[k].X, g.SpawnPoints[k].Z), g.SpawnPoints[k].Z), k == g.SpawnChoice ? new Color(0.4f, 1f, 0.5f) : new Color(0.8f, 0.8f, 0.8f), k == g.SpawnChoice ? 1.2f : 0.8f);
            if (g.Squad && core.Rules.Squad.HasFlag)
            {
                // 中场的旗（SQD-04）：一根柱子和一个标记，谁在占就是谁的颜色，没人占或双方都在是白的。占位的画法
                Color fc = g.FlagHolder >= 0 ? ArenaView.FactionColor(g.FlagHolder) : Color.white;
                Vector3 foot = new Vector3(g.FlagPos.X, GroundY(g.FlagPos.X, g.FlagPos.Z), g.FlagPos.Z);
                view.DrawBeam(foot, foot + Vector3.up * 9f, fc, 0.3f);
                for (int k = 0; k < 12; k++)
                {
                    float ang = k * Mathf.PI / 6f, rr = core.Rules.Squad.FlagRadius;
                    view.DrawMarker(foot + new Vector3(Mathf.Cos(ang) * rr, 0.2f, Mathf.Sin(ang) * rr), fc, 0.35f);
                }
            }
            var bar = core.Rules.Growth.Barrier;
            for (int k = 0; k < g.Objects; k++)
            {
                var o = g.Obj[k];
                float gy = GroundY(o.Pos.X, o.Pos.Z);
                if ((o.Flags & ObjFlags.Unseen) != 0 || view.OtherRoom(o.Room)) continue;   // 别的房间里的不画 // 看不见的引力雷：只用于预测自己被拉动，不画
                view.DrawIn(o.Room);
                var at = new Vector3(o.Pos.X, gy, o.Pos.Z);
                switch (o.Kind)
                {
                    case SecondaryKind.Mine:
                    {
                        // 占位画法：隐形的画淡；巨大化的掩体画成一个大球；不炸的不画爆炸范围
                        float alpha = (o.Flags & ObjFlags.Hidden) != 0 ? 0.35f : 1f;
                        bool solid = (o.Flags & ObjFlags.Solid) != 0;
                        float body = core.Rules.Growth.SetNumbers.GiantRadius;
                        if (solid) view.DrawBlast(at + Vector3.up * body * 0.5f, body, new Color(0.55f, 0.2f, 0.15f, 0.85f * alpha));
                        else view.DrawMarker(at + Vector3.up * 0.15f, new Color(1f, 0.2f, 0.15f, alpha), 0.8f);
                        if ((o.Flags & ObjFlags.NoBlast) == 0) view.DrawBlast(at + Vector3.up * 0.1f, o.Radius, new Color(1f, 0.3f, 0.2f, 0.12f * alpha));
                        break;
                    }
                    case SecondaryKind.Smoke:
                        view.DrawBlast(at + Vector3.up * 1f, o.Radius, new Color(0.6f, 0.6f, 0.62f, 0.45f));
                        break;
                    case SecondaryKind.Eye:
                        // 占位画法：隐形的画淡；头顶的眼（跟着主人、不隐形）画高一些
                        view.DrawMarker(at + Vector3.up * Mathf.Max(0.5f, o.Lift), new Color(0.3f, 1f, 0.5f, (o.Flags & ObjFlags.Hidden) != 0 ? 0.4f : 1f), 0.6f);
                        break;
                    case SecondaryKind.Afterimage:
                        // 残影（肉鸽速度 6 级）：和人物同样的模型（ROG-07，用户 2026-12-10：“残影先以人物同样的模型来展示”），头顶的条显示它自己的耐久
                        if (o.OwnerUnit < core.Rules.Units.Length)
                            view.DrawPlayer(at, o.Facing, o.Faction, o.OwnerUnit, false, false, false, o.Hp01, false, core.Rules.Units[o.OwnerUnit].Radius, new ArenaView.Pose { Time = (float)(clockMs * 0.001) });
                        break;
                    case SecondaryKind.Station:
                        view.DrawBlast(at + Vector3.up * 0.8f, 0.6f, new Color(1f, 0.9f, 0.3f, 0.8f));
                        view.DrawBlast(at + Vector3.up * 0.1f, o.Radius, new Color(1f, 0.9f, 0.3f, 0.12f));
                        break;
                    case SecondaryKind.Barrier:
                    {
                        var c = (o.Flags & ObjFlags.Solid) != 0 ? new Color(0.85f, 0.8f, 0.7f) : Color.Lerp(new Color(1f, 0.4f, 0.3f), new Color(0.4f, 0.75f, 1f), o.Hp01); // 物理掩体：不透明的浅色
                        int n = BarrierShape.Segments(o.Arc, bar);
                        for (int s = 0; s < n; s++)
                        {
                            Vec2 a, b;
                            BarrierShape.Segment(o.Pos, o.Facing, o.Width, o.Arc, bar, s, out a, out b);
                            for (int row = 0; row < 3; row++)
                                view.DrawBeam(new Vector3(a.X, GroundY(a.X, a.Z) + 0.4f + row * 0.8f, a.Z), new Vector3(b.X, GroundY(b.X, b.Z) + 0.4f + row * 0.8f, b.Z), c, 0.12f);
                        }
                        break;
                    }
                }
            }
            view.DrawIn(view.Room);
        }

        // ------------------------------------------------------------------ 对局信息界面（粘土风格的占位，UI-01）
        // 布局参照用户给的截图：左上对局状态，顶部居中堡垒与首领，右上战果，屏幕边缘精英与首领的方向，底部居中护盾与带按键的格子，右下按键提示与小地图，左下消息。
        static readonly Color Cream = new Color(0.957f, 0.937f, 0.902f), Ink = new Color(0.141f, 0.137f, 0.169f), InkSoft = new Color(0.333f, 0.325f, 0.373f);
        static readonly Color ClayGreen = new Color(0.184f, 0.561f, 0.357f), ClayAmber = new Color(0.851f, 0.651f, 0.169f), ClayRed = new Color(0.788f, 0.282f, 0.231f), ClayBlue = new Color(0.239f, 0.435f, 0.839f), ClayGrey = new Color(0.725f, 0.702f, 0.651f);
        GUIStyle ink, inkBold, inkBig, inkCentre, panelStyle;
        Texture2D panelTex;

        /// <summary>圆角、深色描边的浅色面板贴图（九宫格拉伸）。</summary>
        static Texture2D RoundedTex(int size, float radius, float edge)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float qx = Mathf.Max(0f, Mathf.Abs(x - half) - (half - radius)), qy = Mathf.Max(0f, Mathf.Abs(y - half) - (half - radius));
                    float d = Mathf.Sqrt(qx * qx + qy * qy) - radius; // 到圆角矩形边界的距离：负的在里面
                    float a = Mathf.Clamp01(0.5f - d);
                    Color c = d > -edge ? Ink : Cream;
                    t.SetPixel(x, y, new Color(c.r, c.g, c.b, a));
                }
            t.Apply();
            return t;
        }

        void ClayStyles()
        {
            if (panelStyle != null && panelTex != null) return;
            panelTex = RoundedTex(40, 12f, 2f);
            panelStyle = new GUIStyle { border = new RectOffset(14, 14, 14, 14) };
            panelStyle.normal.background = panelTex;
            // 字不裁剪（中文字体的行高比框高，原来上下被切掉）；鼠标移上去、按住时字的颜色不变（默认会变成白色，在浅色底上看不见）
            ink = new GUIStyle(GUI.skin.label) { fontSize = 13, clipping = TextClipping.Overflow }; ink.normal.textColor = Ink;
            ink.hover.textColor = ink.active.textColor = ink.focused.textColor = Ink;
            inkBold = new GUIStyle(ink) { fontStyle = FontStyle.Bold };
            inkBig = new GUIStyle(inkBold) { fontSize = 18 };
            inkCentre = new GUIStyle(inkBold) { alignment = TextAnchor.MiddleCenter };
            ApplyCjkFont();
        }

        void Panel(Rect r) { Panel(r, Color.white); }
        void Panel(Rect r, Color tint)
        {
            var c = GUI.color; GUI.color = tint;
            GUI.Box(r, GUIContent.none, panelStyle);
            GUI.color = c;
        }

        void Fill(Rect r, Color col)
        {
            var c = GUI.color; GUI.color = col;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = c;
        }

        /// <summary>一行“名称 数值”。</summary>
        void Row(float x, ref float y, float w, string label, string value)
        {
            var c = ink.normal.textColor; ink.normal.textColor = InkSoft;
            GUI.Label(new Rect(x, y, 80f, 20f), label, ink);
            ink.normal.textColor = c;
            GUI.Label(new Rect(x + 78f, y, w - 78f, 20f), value, inkBold);
            y += 20f;
        }

        /// <summary>底部的一格：上面是名字，中间是数值，下面是按键。</summary>
        void Slot(Rect r, string title, string value, string key, Color tint)
        {
            Panel(r, tint);
            GUI.Label(new Rect(r.x, r.y + 4f, r.width, 18f), title, inkCentre);
            var big2 = inkBig.alignment; inkBig.alignment = TextAnchor.MiddleCenter;
            GUI.Label(new Rect(r.x, r.y + 22f, r.width, 26f), value, inkBig);
            inkBig.alignment = big2;
            if (key.Length > 0)
            {
                var kr = new Rect(r.x + r.width * 0.5f - 22f, r.y + r.height - 24f, 44f, 18f);
                Fill(kr, Ink); Fill(new Rect(kr.x + 2f, kr.y + 2f, kr.width - 4f, kr.height - 4f), Color.white);
                GUI.Label(kr, key, inkCentre);
            }
        }



        /// <summary>底部居中的护盾条与带按键的格子（闪避、副武器、肉鸽三维、主武器、血瓶）。开了局内成长的对局都画：PvE，以及开了成长的 PvP。</summary>
        void HudBar(float w, float h)
        {
            var rules = core.Rules; var g = core.Growth; int hz = rules.TickHz;
            if (core.Entity >= 0)
            {
                var def = rules.Units[core.Unit];
                var wpn = rules.Weapons[def.Weapon];
                float bx = w * 0.5f - 300f;
                Panel(new Rect(bx, h - 126f, 600f, 30f));
                GUI.Label(new Rect(bx + 12f, h - 121f, 60f, 20f), T("shield", "护盾"), inkBold);
                Fill(new Rect(bx + 66f, h - 117f, 440f, 12f), ClayGrey);
                float maxShield = core.OwnMaxShield; // 自己的属性等级随快照下发；别人头顶的护盾条用服务器算好的比例（Shield01 = 护盾 ÷ 那个人的上限）
                Fill(new Rect(bx + 66f, h - 117f, 440f * Mathf.Clamp01(core.Shield / maxShield), 12f), ClayBlue);
                GUI.Label(new Rect(bx + 512f, h - 121f, 84f, 20f), Mathf.CeilToInt(core.Shield) + " / " + Mathf.RoundToInt(maxShield), inkBold);

                float sx = bx + 14f, sy = h - 88f;
                const float sw = 76f, gap = 8f;
                if (Driving && def.Vehicle != null) { VehicleSlots(sx, sy, sw, gap); return; }   // 开着车：载具自己的格子（ARC-R291）
                int dodge = core.Predicted.DodgeCd;
                Slot(new Rect(sx, sy, sw, sw), T("dodge", "闪避"), dodge > 0 ? (dodge / (float)hz).ToString("F1") : T("ready", "就绪"), "Shift", dodge > 0 ? new Color(0.85f, 0.85f, 0.85f) : Color.white);
                sx += sw + gap;
                if (g.Seen && g.Own)
                {
                    string sec = g.SecKind < 0 ? T("none", "无") : g.Charges + " / " + rules.Equip.Capacity(rules.Growth.Capacity((SecondaryKind)g.SecKind), g.Attrs != null ? g.Attrs[Attr.ChargeCount] : 0);
                    if (g.SecKind >= 0 && g.Charges == 0 && g.ReadyTicks > 0) sec = Mathf.CeilToInt(g.ReadyTicks / (float)hz) + " s";
                    Slot(new Rect(sx, sy, sw, sw), g.SecKind < 0 ? T("secondary", "副武器") : SecondaryTitle(g.SecKind), sec, "F", g.SecKind >= 0 && g.Charges > 0 ? new Color(1f, 0.93f, 0.75f) : Color.white);
                    sx += sw + gap + 10f;
                    for (int d = 0; d < Rog.Dims; d++)
                    {
                        // 带着元素的那一格用那个维度的颜色提示：按键即用
                        Color tint = g.Carry[d] ? Color.Lerp(Color.white, RogColors[d], 0.45f) : Color.white;
                        Slot(new Rect(sx, sy, sw, sw), RogTitle(d), "Lv " + g.Main[d] + (g.BuffTicks > 0 ? "+" : ""), (d + 1).ToString(), tint);
                        if (g.Carry[d]) Fill(new Rect(sx + sw - 16f, sy + 6f, 10f, 10f), RogColors[d]);
                        sx += sw + gap;
                    }
                    sx += 10f;
                }
                // 换弹中（原来八角笼左下角的 RELOADING）写在主武器那一格里
                bool reloading = wpn.MagSize > 0 && core.Predicted.AttackCd > wpn.CooldownSec * hz + 1 && wpn.ReloadSec > 0f && core.Predicted.AttackCd > wpn.HeavyCooldownSec * hz + 1;
                string ammo = reloading ? T("reloading", "换弹中") : wpn.MagSize > 0 ? (core.Predicted.Ammo == 0 ? wpn.MagSize : core.Predicted.Ammo) + " / " + wpn.MagSize : wpn.HeatMax > 0 ? "heat " + core.Predicted.Heat : "-";
                Slot(new Rect(sx, sy, sw, sw), wpn.Name, ammo, "", Color.white);
                if (rules.Growth.Enabled)
                {
                    // 血瓶（EQP-33）：剩几次；正在喝的时候变色
                    sx += sw + gap;
                    bool drinking = core.Predicted.FlaskLeft > 0;
                    Slot(new Rect(sx, sy, sw, sw), T("flask", "血瓶"), core.Predicted.FlaskCharges + " / " + rules.Growth.Flask.Charges, "R", drinking ? new Color(1f, 0.75f, 0.75f) : core.Predicted.FlaskCharges > 0 ? new Color(1f, 0.9f, 0.9f) : new Color(0.85f, 0.85f, 0.85f));
                }
            }
        }

        /// <summary>PvE 对局的信息界面。</summary>
        void HudPve(float w, float h)
        {
            ClayStyles();
            var pv = core.Pve;
            var rules = core.Rules;
            var g = core.Growth;
            int hz = rules.TickHz, left = pv.TicksLeft / hz;
            bool over = pv.Phase == PvePhase.Won || pv.Phase == PvePhase.Lost || pv.Phase == PvePhase.TimeUp;

            // ---- 左上：对局状态 ----
            Panel(new Rect(12f, 12f, 244f, 124f));
            float y = 22f;
            Row(24f, ref y, 220f, T("civ", "文明"), rules.Pve.CivLevel + "  " + rules.Landform);
            Row(24f, ref y, 220f, T("time left", "剩余时间"), (left / 60).ToString("00") + ":" + (left % 60).ToString("00"));
            Row(24f, ref y, 220f, T("chief", "首领"), pv.Phase == PvePhase.Swarm ? "in " + Clock(Mathf.Max(0, left - (int)rules.Pve.BossLastSec)) : pv.Phase == PvePhase.Boss ? "ON THE FIELD" : pv.Phase == PvePhase.None ? "waiting" : "-");
            Row(24f, ref y, 220f, T("monsters", "怪物"), pv.Monsters.ToString());
            Row(24f, ref y, 220f, T("robots", "机器人"), pv.Robots + " / " + rules.Pods.TotalUnits + "   pod " + pv.PodWaiting);

            // ---- 顶部居中：堡垒的八个象限；首领在场时加血条与部位 ----
            bool boss = pv.Boss >= 0;
            float cx = w * 0.5f - 260f;
            Panel(new Rect(cx, 12f, 520f, boss ? 112f : 54f));
            int standing = 0;
            for (int k = 0; k < pv.FortBuilding01.Length; k++) if (pv.FortBuilding01[k] > 0f) standing++;
            GUI.Label(new Rect(cx + 14f, 18f, 220f, 20f), T("fortress buildings  ", "堡垒建筑  ") + standing + " / " + pv.FortBuilding01.Length, inkBold);
            // 供电与耗电（统一架构 A3）：耗电超过供电时有建筑被断电
            GUI.Label(new Rect(cx + 240f, 18f, 270f, 20f), T("power  ", "电力  ") + pv.PowerSupply + " / " + T("needed ", "需要 ") + pv.PowerDemand, inkBold);
            // 每栋一格：外墙在前、设施在后；格子里的字是设施的种类；断电、被渗透的在格子下面标出来（占位的画法）
            float slot = Mathf.Min(62f, 492f / Mathf.Max(1, pv.FortBuilding01.Length));
            for (int k = 0; k < pv.FortBuilding01.Length; k++)
            {
                var r = new Rect(cx + 14f + k * slot, 42f, slot - 4f, 12f);
                Fill(r, ClayGrey);
                bool down = pv.FortDown != null && (pv.FortDown[k] & (StarStaker.Sim.BuildingDown.Unpowered | StarStaker.Sim.BuildingDown.Infiltrated)) != 0;
                if (pv.FortBuilding01[k] > 0f) Fill(new Rect(r.x, r.y, r.width * Mathf.Clamp01(pv.FortBuilding01[k]), r.height), down ? ClayGrey * 0.7f : pv.FortBuilding01[k] > 0.5f ? ClayGreen : ClayAmber);
                var unit = core.Terrain != null && core.Terrain.Fort != null && k < core.Terrain.Fort.Units.Length ? core.Terrain.Fort.Units[k] : null;
                string tag = unit == null ? "" : unit.Kind == StarStaker.Sim.FacilityKind.Energy ? T("energy", "能源") : unit.Kind == StarStaker.Sim.FacilityKind.Workshop ? T("workshop", "车间") : "";
                if (pv.FortDown != null && pv.FortBuilding01[k] > 0f)
                {
                    if ((pv.FortDown[k] & StarStaker.Sim.BuildingDown.Infiltrated) != 0) tag += T(" infiltrated", " 被渗透");
                    else if ((pv.FortDown[k] & StarStaker.Sim.BuildingDown.Unpowered) != 0) tag += T(" no power", " 断电");
                }
                if (tag.Length > 0) GUI.Label(new Rect(r.x + 2f, 38f, slot + 30f, 18f), tag, ink);   // 叠在这一格的耐久条上
            }
            if (boss)
            {
                GUI.Label(new Rect(cx + 14f, 58f, 200f, 20f), T("chief  ", "首领  ") + Mathf.RoundToInt(pv.Boss01 * 100f) + "%", inkBold);
                Fill(new Rect(cx + 14f, 80f, 492f, 12f), ClayGrey);
                Fill(new Rect(cx + 14f, 80f, 492f * Mathf.Clamp01(pv.Boss01), 12f), ClayRed);
                var parts = rules.Units[rules.Pve.NativeBoss].Parts;
                float pw = 492f / Mathf.Max(1, parts.Length);
                for (int k = 0; k < parts.Length && k < pv.PartStage.Length; k++)
                {
                    // 白：完好（按进度变黄）；橙：已破坏；红：已断裂
                    Color pc = pv.PartStage[k] == PartState.Severed ? ClayRed : pv.PartStage[k] == PartState.Broken ? new Color(0.88f, 0.47f, 0.17f) : Color.Lerp(Color.white, ClayAmber, pv.Part01[k]);
                    Fill(new Rect(cx + 14f + k * pw, 96f, pw - 4f, 8f), Ink);
                    Fill(new Rect(cx + 15f + k * pw, 97f, pw - 6f, 6f), pc);
                }
            }

            // ---- 右上：战果 ----
            int mats = 0;
            if (g.Seen && g.Materials != null) for (int k = 0; k < g.Materials.Length; k++) mats += g.Materials[k];
            Panel(new Rect(w - 256f, 12f, 244f, 84f));
            y = 22f;
            Row(w - 244f, ref y, 220f, T("kills", "击杀"), core.M.Kills + "  (team " + pv.Kills + ")");
            Row(w - 244f, ref y, 220f, T("materials", "材料"), mats.ToString());
            Row(w - 244f, ref y, 220f, T("animals", "能源动物"), pv.Captured.ToString());

            // ---- 屏幕边缘：画面外的精英、首领、能源动物 ----
            if (Event.current.type == EventType.Repaint) EdgeMarks(w, h);

            // ---- 底部居中：护盾与带按键的格子 ----
            HudBar(w, h);

            // ---- 左下：消息 ----
            if (feed.Count > 0)
            {
                float fh = feed.Count * 18f + 14f;
                // 放在底部那排槽位的上方，一行一条不折行（试玩时发现原来压在槽位上，长句折成两行叠在一起）
                float fy = h - 150f - fh;
                Panel(new Rect(12f, fy, 470f, fh));
                var keepWrap = ink.wordWrap; ink.wordWrap = false;
                for (int i = 0; i < feed.Count; i++) GUI.Label(new Rect(24f, fy + 6f + i * 18f, 450f, 20f), feed[i], ink);
                ink.wordWrap = keepWrap;
            }

            // ---- 右下：按键提示与小地图 ----
            Panel(new Rect(w - 196f, h - 300f, 184f, 92f));
            GUI.Label(new Rect(w - 184f, h - 294f, 170f, 20f), T("Tab  net stats, score", "Tab  网络与计分"), ink);
            GUI.Label(new Rect(w - 184f, h - 276f, 170f, 20f), T("B  beacon here", "B  在此放信标"), ink);
            GUI.Label(new Rect(w - 184f, h - 258f, 170f, 20f), T("4 5 6  level secondary", "4 5 6  升级副武器"), ink);
            GUI.Label(new Rect(w - 184f, h - 240f, 170f, 20f), T("7 8 9  drop element   V view", "7 8 9  丢下元素   V 视角"), ink);
            if (Event.current.type == EventType.Repaint) MiniMap(new Rect(w - 196f, h - 196f, 184f, 184f));

            // ---- 能源动物的捕获进度 ----
            for (int k = 0; k < pv.Animals; k++)
            {
                RemoteEntity a;
                if (!core.GetRemote(pv.AnimalId[k], clockMs, out a) || pv.Animal01[k] <= 0f) continue;
                Panel(new Rect(w * 0.5f - 130f, h * 0.5f + 70f + k * 30f, 260f, 26f), new Color(1f, 0.93f, 0.75f));
                GUI.Label(new Rect(w * 0.5f - 130f, h * 0.5f + 70f + k * 30f, 260f, 26f), T("energy animal  ", "能源动物  ") + Mathf.RoundToInt(pv.Animal01[k] * 100f) + "%  (stay within " + rules.Pve.Animals.FollowRange + " m)", inkCentre);
            }

            // ---- 结局与本局素材（PVE-75：只显示，不入库）----
            if (over)
            {
                string text = pv.Phase == PvePhase.Won ? T("VICTORY: the chief is dead", "胜利：首领被击杀") : pv.Phase == PvePhase.Lost ? (core.Terrain != null && !core.Terrain.HasFort ? T("DEFEAT: time is up and there is no fortress to hold", "失败：时间到，没有堡垒可守") : T("DEFEAT: the fortress has fallen", "失败：堡垒被毁")) : T("HELD: time is up, the chief retreats", "守住了：时间到，首领撤退");
                string list = "";
                if (g.Seen && g.Materials != null)
                    for (int k = 0; k < g.Materials.Length && k < rules.Materials.Length; k++) if (g.Materials[k] > 0) list += (list.Length > 0 ? "    " : "") + rules.Materials[k] + " x" + g.Materials[k];
                Panel(new Rect(w * 0.5f - 300f, h * 0.3f, 600f, 124f));
                var a0 = inkBig.alignment; inkBig.alignment = TextAnchor.MiddleCenter;
                GUI.Label(new Rect(w * 0.5f - 290f, h * 0.3f + 10f, 580f, 30f), text, inkBig);
                inkBig.alignment = a0;
                GUI.Label(new Rect(w * 0.5f - 290f, h * 0.3f + 42f, 580f, 20f), T("kills ", "击杀 ") + pv.Kills + T("    energy animals ", "    能源动物 ") + pv.Captured + (rules.Pve.RematchAfterSec > 0f ? T("    next match in about ", "    下一局约 ") + rules.Pve.RematchAfterSec + " s" : ""), inkCentre);
                GUI.Label(new Rect(w * 0.5f - 290f, h * 0.3f + 66f, 580f, 50f), T("materials in your pack (they go to your warehouse when the match ends): ", "背包里的素材（结算时带回你的仓库）：") + (list.Length > 0 ? list : T("none", "无")), ink);
            }
        }

        /// <summary>要几个人同时踩的压力板：板上方写出数字（ARC-R199）。写的是板上设的人数；这一局人少时实际按在场的人数开。</summary>
        void PlateNumbers(float w, float h)
        {
            var mech = core.Terrain != null ? core.Terrain.Mech : null;
            if (cam == null || view == null || mech == null) return;
            float scale = Mathf.Max(1f, Screen.height / 720f);
            ClayStyles();
            for (int k = 0; k < mech.Length; k++)
            {
                if (mech[k].Kind != MechKind.Plate || mech[k].People <= 1) continue;
                var spot = core.Terrain.Rooms.ToRoom(mech[k].Pos);
                if (spot.Room != view.Room) continue;
                Vector3 sp = cam.WorldToScreenPoint(view.ToWorld(spot.Room, new Vector3(spot.Pos.X, spot.Y + 0.9f, spot.Pos.Z)));
                if (sp.z <= 0f) continue;
                var r = new Rect(sp.x / scale - 16f, h - sp.y / scale - 14f, 32f, 28f);
                Panel(r); GUI.Label(r, mech[k].People.ToString(), inkCentre);
            }
        }

        /// <summary>画面外的精英、首领、能源动物：屏幕边缘一个带距离的标记，指它的方向。同一类太多时只标最近的几个。</summary>
        void EdgeMarks(float w, float h)
        {
            if (cam == null || view == null || core.Entity < 0) return;
            var rules = core.Rules;
            float scale = Mathf.Max(1f, Screen.height / 720f);
            const float m = 46f;
            int shown = 0;
            for (int id = 0; id < core.EntityCount && shown < 8; id++)
            {
                RemoteEntity e;
                if (id == core.Entity || !core.GetRemote(id, clockMs, out e) || !e.Alive || e.Hidden) continue;
                bool chief = e.Unit == rules.Pve.NativeBoss, elite = e.Unit == rules.Pve.NativeElite, animal = e.Unit == MatchRuleSet.UnitAnimalLow || e.Unit == MatchRuleSet.UnitAnimalHigh;
                if (!chief && !elite && !animal) continue;
                Vector3 sp = cam.WorldToScreenPoint(view.ToWorld(e.Room, new Vector3(e.Pos.X, e.Y + 1f, e.Pos.Z)));
                float gx = sp.x / scale, gy = h - sp.y / scale;
                bool behind = sp.z <= 0f;
                if (!behind && gx > m && gx < w - m && gy > m && gy < h - m) continue;
                var d = new Vector2(gx - w * 0.5f, gy - h * 0.5f);
                if (behind) d = -d;
                if (d.sqrMagnitude < 1e-4f) d = new Vector2(0f, 1f);
                float k = Mathf.Min((w * 0.5f - m - 30f) / Mathf.Max(1e-3f, Mathf.Abs(d.x)), (h * 0.5f - m) / Mathf.Max(1e-3f, Mathf.Abs(d.y)));
                Vector2 bp = new Vector2(w * 0.5f, h * 0.5f) + d * k;
                float dist = Mathf.Sqrt(Vec2.DistSq(e.Pos, core.Predicted.Pos));
                var r = new Rect(bp.x - 52f, bp.y - 13f, 104f, 26f);
                Panel(r, animal ? new Color(1f, 0.93f, 0.75f) : new Color(1f, 0.85f, 0.83f));
                GUI.Label(r, (chief ? "CHIEF " : elite ? "elite " : "animal ") + Mathf.RoundToInt(dist) + " m", inkCentre);
                shown++;
            }
        }

        /// <summary>小地图：以堡垒为中心、上北（Z 正向）。堡垒四角按那一角上下两层里较差的一层上色；点是自己（蓝）、队友（浅蓝）、怪（红）、精英与首领（大红）、能源动物（黄）、信标（白）。</summary>
        void MiniMap(Rect r)
        {
            var t = core.Terrain;
            Panel(r, new Color(0.35f, 0.34f, 0.4f));
            if (t == null || !t.HasFort) return;
            var rules = core.Rules;
            var pv = core.Pve;
            float range = t.FortHalf * 5f; // 地图边到堡垒中心的距离
            Vector2 mid = new Vector2(r.x + r.width * 0.5f, r.y + r.height * 0.5f);
            float px = (r.width * 0.5f - 8f) / range;
            float fh = t.FortHalf * px;
            // 四角：东西 × 南北，各取上下两层里耐久较少的
            for (int qx = 0; qx < 2; qx++)
                for (int qz = 0; qz < 2; qz++)
                {
                    float worst = 1f;
                    for (int k = 0; k < pv.FortBuilding01.Length; k++)
                    {
                        Vec2 corner = t.FortBuildingCorner(k, 0f);
                        if ((corner.X > t.FortCentre.X) != (qx == 1) || (corner.Z > t.FortCentre.Z) != (qz == 1)) continue;
                        worst = Mathf.Min(worst, pv.FortBuilding01[k]);
                    }
                    Fill(new Rect(mid.x + (qx == 1 ? 0f : -fh), mid.y + (qz == 1 ? -fh : 0f), fh, fh), worst <= 0f ? ClayRed : worst > 0.5f ? ClayGreen : ClayAmber);
                }
            Fill(new Rect(mid.x - fh + 4f, mid.y - fh + 4f, fh * 2f - 8f, fh * 2f - 8f), new Color(0.35f, 0.34f, 0.4f));
            Dot(r, mid, px, t.FortCentre, pv.Beacon, 5f, Color.white);
            for (int id = 0; id < core.EntityCount; id++)
            {
                RemoteEntity e;
                if (id == core.Entity || !core.GetRemote(id, clockMs, out e) || !e.Alive || e.Hidden) continue;
                bool chief = e.Unit == rules.Pve.NativeBoss, elite = e.Unit == rules.Pve.NativeElite, animal = e.Unit == MatchRuleSet.UnitAnimalLow || e.Unit == MatchRuleSet.UnitAnimalHigh;
                if (animal) Dot(r, mid, px, t.FortCentre, e.Pos, 6f, new Color(1f, 0.81f, 0.29f));
                else if (e.Faction == core.Faction) { if (e.Kind == EntityKind.Player) Dot(r, mid, px, t.FortCentre, e.Pos, 6f, new Color(0.6f, 0.8f, 1f)); }
                else Dot(r, mid, px, t.FortCentre, e.Pos, chief ? 10f : elite ? 7f : 3f, new Color(1f, 0.42f, 0.36f));
            }
            if (core.Entity >= 0) Dot(r, mid, px, t.FortCentre, core.Predicted.Pos, 8f, ClayBlue);
        }

        void Dot(Rect r, Vector2 mid, float px, Vec2 centre, Vec2 p, float size, Color col)
        {
            float x = mid.x + (p.X - centre.X) * px, y = mid.y - (p.Z - centre.Z) * px;
            x = Mathf.Clamp(x, r.x + 6f, r.xMax - 6f); y = Mathf.Clamp(y, r.y + 6f, r.yMax - 6f); // 地图外的贴在边上
            var c = GUI.color; GUI.color = col;
            if (bubbleTex != null) GUI.DrawTexture(new Rect(x - size * 0.5f, y - size * 0.5f, size, size), bubbleTex);
            else GUI.DrawTexture(new Rect(x - size * 0.5f, y - size * 0.5f, size, size), Texture2D.whiteTexture);
            GUI.color = c;
        }

        string Name(int id) { return id == core.Entity ? "you" : ("#" + id); }
        /// <summary>离开这一局：联网的存一下战绩、断开、回大厅；试玩的回到编辑器。右上角的 leave 和通关后的“离开关卡”都是它。</summary>
        /// 从堡垒外面闯进来的（outerQuery 不为空）：连回外面那一局，回到入口处（ARC-R212）。
        void LeaveMatch()
        {
            CineStop(); bool test = localMatch != null;
            if (!test && outerQuery != null) { string back = outerQuery; outerQuery = null; StartTransit(false); NetClose(); ConnectTo(back, false); return; }   // 回外面：也走通道（ARC-R215）
            if (!test) SaveStats(); NetClose(); phase = test ? localBack : driveBack ? Phase.Editor : Phase.Menu; status = ""; driveBack = false;   // 从载具编辑器去试开的：回编辑器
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
            if (phase == Phase.Menu || phase == Phase.Lost || phase == Phase.Editor) { transit = null; cineArt.Clear(); return; }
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
                if (!Simulation.EntranceOpenFor(inf.Mode, t.Fort.Units[b], health01[b] > 0f, down != null && b < down.Length ? down[b] : BuildingDown.None)) continue;
                var at = t.FortEntrance(b, inf.EntranceGap);
                var c = new Vec2((t.Fort.Units[b].Min.X + t.Fort.Units[b].Max.X) * 0.5f, (t.Fort.Units[b].Min.Z + t.Fort.Units[b].Max.Z) * 0.5f);
                var outward = new Vector3(at.X - c.X, 0f, at.Z - c.Z).normalized;
                float gy = GroundY(at.X, at.Z);
                view.DrawMarker(new Vector3(at.X, gy, at.Z), new Color(0.95f, 0.85f, 0.4f, 1f) * 0.45f, inf.EntranceRadius * 2f);
                view.DrawEntrance(new Vector3(at.X, gy, at.Z) - outward * (inf.EntranceGap - 0.05f), outward, t.Fort.Units[b].InnerEntry);
            }
        }

        float[] visitHealth;
        /// <summary>闲逛时的堡垒（ARC-R216）：没有对局的快照，每栋都是满耐久、没有停摆。</summary>
        void RenderVisitFort()
        {
            var t = core.Terrain;
            if (visitHealth == null || visitHealth.Length != t.Fort.Units.Length) { visitHealth = new float[t.Fort.Units.Length]; for (int k = 0; k < visitHealth.Length; k++) visitHealth[k] = 1f; }
            view.DrawFort(t, visitHealth);
            RenderEntrances(visitHealth, null);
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
                Vector3 s = cam.WorldToScreenPoint(at + Vector3.up * 2.6f);
                if (s.z <= 0f) continue;
                float scale = Screen.height / Mathf.Max(1f, h);   // 界面是按比例放大画的（GUI.matrix）：屏幕像素要换成界面的单位
                float x = s.x / scale, y = h - s.y / scale, r = 15f; const int dots = 20;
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

        /// <summary>停止按钮已经被按下（快照里带的，中途进来的人也知道）。第一次看到的时刻记下来，红光从那时起闪。</summary>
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

        /// <summary>画面上的那几层：闪白、变黑、按下停止按钮以后一明一暗的红光（ARC-R196；美术做好以后红光改成场景里的灯）。</summary>
        void CineOverlay(float w, float h)
        {
            var keep = GUI.color;
            if (InnerAlarmOn)
            {
                float a = 0.08f + 0.12f * (0.5f + 0.5f * Mathf.Sin((Time.unscaledTime - innerAlarmAt) * 6f));   // 每秒一明一暗约一次（占位）
                GUI.color = new Color(1f, 0.05f, 0.05f, a); GUI.DrawTexture(new Rect(0, 0, w, h), Texture2D.whiteTexture);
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

        void Feed(string s) { if (feed.Count == 0) feedTimer = 3f; feed.Add(s); if (feed.Count > 5) feed.RemoveAt(0); }

        // ------------------------------------------------------------------ 界面
        GUIStyle big, small, boxStyle;

        Texture2D bubbleTex;

        /// <summary>
        /// 敌方玩家被己方任何单位看到、但不在画面里时，在屏幕边缘画一个头像气泡指示他的方向（WLD-66）。
        /// 只提示玩家，不提示机器人与怪物（WLD-71）。看不看得见由服务器按己方共享视野与视线遮挡决定（WLD-65），这里只管画。
        /// 气泡是队伍颜色的圆，中间一个字母表示他拿的武器。
        /// </summary>
        void DrawEnemyBubbles(float w, float h, float scale)
        {
            if (cam == null || view == null || core == null || core.Entity < 0) return;
            if (bubbleTex == null)
            {
                const int n = 48;
                bubbleTex = new Texture2D(n, n, TextureFormat.RGBA32, false);
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float dx = x - (n - 1) * 0.5f, dy = y - (n - 1) * 0.5f;
                        float a = Mathf.Clamp01(n * 0.5f - Mathf.Sqrt(dx * dx + dy * dy));
                        bubbleTex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                    }
                bubbleTex.Apply();
            }
            const float m = 34f; // 离屏幕边缘的距离
            for (int id = 0; id < core.EntityCount; id++)
            {
                RemoteEntity e;
                if (id == core.Entity || !core.GetRemote(id, clockMs, out e) || !e.Alive || e.Hidden || e.Faction == core.Faction) continue;
                if (!MatchRuleSet.IsPlayerUnit(e.Unit)) continue;
                Vector3 sp = cam.WorldToScreenPoint(view.ToWorld(e.Room, new Vector3(e.Pos.X, e.Y + 1f, e.Pos.Z)));
                float gx = sp.x / scale, gy = h - sp.y / scale;
                bool behind = sp.z <= 0f;
                if (!behind && gx > m && gx < w - m && gy > m && gy < h - m) continue; // 已经在画面里，不用提示
                var d = new Vector2(gx - w * 0.5f, gy - h * 0.5f);
                if (behind) d = -d; // 在镜头后面时投影是反的
                if (d.sqrMagnitude < 1e-4f) d = new Vector2(0f, 1f);
                float k = Mathf.Min((w * 0.5f - m) / Mathf.Max(1e-3f, Mathf.Abs(d.x)), (h * 0.5f - m) / Mathf.Max(1e-3f, Mathf.Abs(d.y)));
                Vector2 bp = new Vector2(w * 0.5f, h * 0.5f) + d * k;
                string letter = e.Unit == MatchRuleSet.UnitSword ? "S" : e.Unit == MatchRuleSet.UnitHammer ? "H" : e.Unit == MatchRuleSet.UnitLaser ? "L" : e.Unit == MatchRuleSet.UnitGrenade ? "G" : "R";
                var oldCol = GUI.color;
                GUI.color = new Color(0f, 0f, 0f, 0.6f); GUI.DrawTexture(new Rect(bp.x - 19f, bp.y - 19f, 38f, 38f), bubbleTex);
                GUI.color = ArenaView.FactionColor(e.Faction); GUI.DrawTexture(new Rect(bp.x - 16f, bp.y - 16f, 32f, 32f), bubbleTex);
                GUI.color = Color.black; GUI.Label(new Rect(bp.x - 5f, bp.y - 10f, 20f, 20f), letter, small);
                GUI.color = oldCol;
            }
        }

        void OnGUI()
        {
            float s = Mathf.Max(1f, Screen.height / 720f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            float w = Screen.width / s, h = Screen.height / s;
            if (big == null)
            {
                big = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
                small = new GUIStyle(GUI.skin.label) { fontSize = 13 };
                boxStyle = new GUIStyle(GUI.skin.box);
            }
            if (phase == Phase.Menu || phase == Phase.Lost) { Menu(w, h); return; }
            if (phase == Phase.Editor) { EditorGui(w, h); return; }
            TraceGui(s);
            if (phase == Phase.Connecting) { if (transit != null) TransitOverlay(w, h); else GUI.Label(new Rect(12, 8, w - 24, 30), status, big); return; }   // 连接中：在通道里就不显示“connecting …”（ARC-R215）
            Hud(w, h);
        }

        /// <summary>连接地址后面的房间选择（服务器的 /ws 说明了各项）。选“server default”时为空。</summary>
        string RoomQuery()
        {
            string q = "?mode=" + ModeKeys[mode];
            bool pveMode = PveModeKey(ModeKeys[mode]);
            if (ModeKeys[mode] == "level") return q + "&level=" + levelPick + "&bots=0";
            if (ModeKeys[mode] == "visit") return q + (pveZone ? "&zone=mine" : "&landform=" + LandformKeys[pveLandform]) + "&bots=0" + (pveFort != null ? "&fort=" + pveFort : "");   // 也能逛自己搭的堡垒、闯它挂的内部关卡（安保测试）   // 在产区里闲逛（ARC-R216）：只选地貌   // 玩家传上来的关卡（ARC-R186）：和下面一样，多一个关卡编号
            if (InnerModeKey(ModeKeys[mode])) return q + "&bots=0";   // 内部关卡：合作闯关，没有代打；成长线由规则集关着，没有别的选项
            if (ModeKeys[mode] == "solidyard" || ModeKeys[mode] == "vehicleyard") return q + "&bots=0";   // 载具试验场（ARC-R229、R230）：一样不要代打   // 测试场用来试走方块体：不要代打（进去就被打死，什么也试不了）
            if (ModeKeys[mode] == "squad" || ModeKeys[mode] == "dualship") return q;   // 战术小队：成长线与 15 个升级道具是这个玩法自带的，没有别的选项
            if (!pveMode && !pvpGrowth) return q;
            if (pveMode)
            {
                q += (pveZone ? "&zone=mine" : "&landform=" + LandformKeys[pveLandform]) + "&civ=" + pveCiv + "&bots=" + pveMates;   // 我的产区：地貌按存着的（ARC-R316）
                foreach (string s in PveTestCases.Sets[pveCase].Split(' ')) if (s.Length > 0) q += "&set=" + System.Uri.EscapeDataString(s);
                if (pveFort != null) q += "&fort=" + pveFort;   // 自己搭的堡垒（ARC-R303）；不带就是内置的
            }
            else q += "&set=" + System.Uri.EscapeDataString("Growth.Enabled=true");   // PvP 里开局内成长（副武器、套装、肉鸽、血瓶、装备界面）
            if (pveRogue > 0) q += "&set=" + System.Uri.EscapeDataString("Growth.StartMainLevel=" + pveRogue) + "&set=" + System.Uri.EscapeDataString("Growth.StartSecLevel=" + Mathf.Min(pveRogue, 5));
            return q;
        }

        void Menu(float w, float h)
        {
            GUILayout.BeginArea(new Rect(14, 14, Mathf.Min(480, w - 28), h - 28), boxStyle);
            menuScroll = GUILayout.BeginScrollView(menuScroll); // 选项多了一屏放不下：整个菜单可以滚动
            GUILayout.Label("StarStaker - public arena (P0c)", big);
            if (status.Length > 0) GUILayout.Label(status);
            GUILayout.Space(6);
            GUILayout.Label("server");
            url = GUILayout.TextField(url);
            GUILayout.Label("side");
            side = Choice(new[] { "auto", "red", "blue", "watch" }, new[] { (int)Proto.SideAuto, 0, 1, (int)Proto.SideSpectator }, side);
            side = Choice(new[] { "yellow (4 teams)", "green (4 teams)" }, new[] { 2, 3 }, side); // 壳中斗和迷你星球有四支队伍；八角笼里选了也会自动分队
            GUILayout.Label("mode (start the server first: Unity menu StarStaker > 1 Start or restart the game server)");
            for (int row = 0; row < ModeNames.Length; row += 3)   // 每排三个；以后加玩法只改上面那张表
            {
                int n = Math.Min(3, ModeNames.Length - row);
                var names = new string[n]; var ids = new int[n];
                for (int k = 0; k < n; k++) { names[k] = ModeNames[row + k]; ids[k] = row + k; }
                mode = Choice(names, ids, mode);
            }
            if (ModeKeys[mode] == "vehicleyard")
                GUILayout.Label("vehicle yard: the built-in vehicles parked next to the spawn (four movers, strider transforms with T, warbuggy has weapons, rockets and a fan); jump next to one to get in, hold down + jump to get out. Ramps of 20/30/40/50 degrees in the north, steps of 0.25/0.5/1/1.5 m in the south, a low beam (2.3 m) east of the spawn, a pond in the east", small);
            if (ModeKeys[mode] == "visit")
            {
                GUILayout.Label("zone visit: walk around the zone; stand at a building's entrance for 5 s to enter its inner world (security test, no PvE match)", small);
                if (!pveZone) pveLandform = Choice(LandformKeys, new[] { 0, 1, 2, 3, 4 }, pveLandform);   // 我的产区：地貌按存着的
                FortList();
            }
            if (PveModeKey(ModeKeys[mode]))
            {
                GUILayout.Label("PvE: landform, civilisation level, bot teammates, test case", small);
                if (!pveZone) pveLandform = Choice(LandformKeys, new[] { 0, 1, 2, 3, 4 }, pveLandform);   // 我的产区：地貌按存着的
                pveCiv = Choice(new[] { "civ 1", "civ 2", "civ 3", "civ 4", "civ 5" }, new[] { 1, 2, 3, 4, 5 }, pveCiv);
                pveMates = Choice(new[] { "alone", "1 bot", "3 bots" }, new[] { 0, 1, 3 }, pveMates);
                for (int c = 0; c < PveTestCases.Names.Length; c += 2)
                    pveCase = c + 1 < PveTestCases.Names.Length ? Choice(new[] { PveTestCases.Names[c], PveTestCases.Names[c + 1] }, new[] { c, c + 1 }, pveCase) : Choice(new[] { PveTestCases.Names[c] }, new[] { c }, pveCase);
                FortList();
            }
            if (ModeKeys[mode] == "squad") GUILayout.Label("tactical squad: no robots, 15 upgrade items each (keys 1-6 spend them). Win: destroy the enemy ship, hold the flag 10 min in total, or wipe them after minute 20.", small);
            if (ModeKeys[mode] == "dualship") GUILayout.Label("dual ship: 100 robots a side from drop pods (B places the beacon), no items at the start: kill enemy robots to earn them (keys 1-6 spend them). Win: destroy the enemy ship, or wipe them after minute 20.", small);
            if (InnerModeKey(ModeKeys[mode]))
            {
                GUILayout.Label("inner world level: A/D walk, Space jump, mouse aims in the plane of the screen. Fall and you return to the last checkpoint. Press the red emergency stop to clear it.");
                GUILayout.Label("how you break in (test switch; later the fortress decides):", small);
                innerEntry = (InnerEntry)Choice(new[] { "hidden door", "wall panel", "blast" }, new[] { 0, 1, 2 }, (int)innerEntry);
            }
            if (ModeKeys[mode] != "pve" && ModeKeys[mode] != "squad" && ModeKeys[mode] != "dualship" && !InnerModeKey(ModeKeys[mode]))
                pvpGrowth = Choice(new[] { "PvP: no growth", "PvP: with growth (secondary, sets, roguelike, flask)" }, new[] { 0, 1 }, pvpGrowth ? 1 : 0) == 1;
            if (ModeKeys[mode] == "pve" || pvpGrowth)
            {
                GUILayout.Label("starting roguelike level (test switch). Armour, necklace and sets: wear them in the match (I opens the gear screen)", small);
                pveRogue = Choice(new[] { "level 0", "3", "5", "6" }, new[] { 0, 3, 5, 6 }, pveRogue);
            }
            if (ModeKeys[mode] == "level") LevelList();
            if (GUILayout.Button("JOIN  " + ModeNames[mode], GUILayout.Height(40))) // 放在玩法选择下面：选项多的时候不会被挤出屏幕
            {
                if ((PveModeKey(ModeKeys[mode]) || ModeKeys[mode] == "visit") && pveZone) { playingLevel = null; StartCoroutine(JoinMyZone()); }   // 先取回自己的产区、本机登记立着的那一座，再进房间
                else if ((PveModeKey(ModeKeys[mode]) || ModeKeys[mode] == "visit") && pveFort != null) { playingLevel = null; StartCoroutine(JoinWithFort(pveFort)); }   // 先取回那座堡垒、本机登记，再进房间
                else if (ModeKeys[mode] != "level") { playingLevel = null; Connect(); }
                else if (levelPick == null) levelMsg = "pick a level first";
                else StartCoroutine(JoinLevel(levelPick));
            }
            if (GUILayout.Button("EDITOR: inner-world levels and vehicles (levels need no server)", GUILayout.Height(30))) EditorOpen();
            if (GUILayout.Button("BOX TEST LEVEL (inner world, 3D rooms; no server needed)", GUILayout.Height(30))) StartLocal(Levels.BoxTest(), Phase.Menu);
            GUILayout.Label("You enter wearing what you wore at the end of your last match (first time: a one-handed sword). Change it inside the fortress or your safe zone: I opens the gear screen.", small);
            GUILayout.Label("simulated network (server side)");
            tier = Choice(new[] { "none", "T1 20ms", "T2 80ms 0.5%", "T3 150ms 1%" }, new[] { (int)Proto.TierNone, 0, 1, 2 }, tier);
            tier = Choice(new[] { "T4 250ms 3%", "T5 400ms 5%" }, new[] { 3, 4 }, tier);
            GUILayout.Label("transport");
            bool rtcSupported = NetSocket.RtcSupported; // 取到变量里再判断：它是按平台定的编译期常量，直接写在条件里另一支会被报“执行不到”
            if (rtcSupported) wantRtc = Choice(new[] { "websocket only", "websocket + unreliable channel" }, new[] { 0, 1 }, wantRtc ? 1 : 0) == 1;
            else GUILayout.Label("websocket only (the unreliable channel exists in the web build)", small);
            GUILayout.Label("controls");
            touchUi = Choice(new[] { "keyboard + mouse", "touch" }, new[] { 0, 1 }, touchUi ? 1 : 0) == 1;
            GUILayout.Space(8);
            GUILayout.Label("PC: WASD move, mouse aim, left click light attack, right click heavy, Space jump (flight level 10: hold Space to fly up, also out of a dive), Left Shift dodge, F secondary weapon, 1/2/3 use a carried element on the main weapon (4/5/6 on the secondary, 7/8/9 drop it for a teammate), E take off, Q land (flight level 10 only), V switch view (top-down, third person, first person), Tab scoreboard.\nTouch: left half moves, right half aims and fires, buttons for dodge and heavy.", small);
            if (lastSaved.Length > 0) GUILayout.Label(lastSaved, small);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        static int Choice(string[] names, int[] values, int current)
        {
            GUILayout.BeginHorizontal();
            for (int i = 0; i < names.Length; i++)
            {
                bool on = values[i] == current;
                if (GUILayout.Toggle(on, names[i], GUI.skin.button, GUILayout.Height(30)) && !on) current = values[i];
            }
            GUILayout.EndHorizontal();
            return current;
        }

        void Hud(float w, float h)
        {
            var c = core;
            if (c.Rules == null) return;
            if (transit != null) { TransitOverlay(w, h); return; }   // 通道里不画对局的界面
            if (enteringBuilding >= 0) { CineOverlay(w, h); return; }   // 在外面那栋建筑的墙上播闯入镜头的前半段：也不画对局的界面
            CineOverlay(w, h);
            DrawEntrancePies(w, h);
            int hz = c.Rules.TickHz;
            if (CloseView)
            {
                // 准星
                GUI.DrawTexture(new Rect(w * 0.5f - 1f, h * 0.5f - 9f, 2f, 18f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(w * 0.5f - 9f, h * 0.5f - 1f, 18f, 2f), Texture2D.whiteTexture);
            }
            // 画在角色身边的几样（聚焦、蓄力条、势能格、硬直）跟着角色在屏幕上的位置走：平时角色在屏幕中央；指挥机器人时拖动了地图（camPan），角色就不在中央了
            float pcx = w * 0.5f, pcy = h * 0.5f;
            if (c.Entity >= 0 && cam != null && camPan != Vector3.zero)
            {
                Vector3 self = SelfRenderPos();
                Vector3 a = cam.WorldToScreenPoint(view.ToWorld(self)), b = cam.WorldToScreenPoint(view.ToWorld(self + camPan));
                float gs = Mathf.Max(1f, Screen.height / 720f);
                pcx += (a.x - b.x) / gs; pcy -= (a.y - b.y) / gs;
            }
            if (c.Entity >= 0 && c.Rules.Weapons[c.Rules.Units[Mathf.Clamp(c.Unit, 0, c.Rules.Units.Length - 1)].Weapon].FocusSec > 0f)
                GUI.Label(new Rect(pcx - 60f, pcy + 40f, 160f, 22f), "focus " + Mathf.RoundToInt(c.Focus01 * 100f) + "%", small);
            DrawEnemyBubbles(w, h, Mathf.Max(1f, Screen.height / 720f));
            bool pve = c.Pve.Seen; // PvE 对局有自己的一套信息界面（HudPve）：下面八角笼的状态条、回合标题、消息列表在这时不画
            // 底部的护盾条与那排格子所有玩法共用一套（用户 2026-12-11 21:31：“请把所有PVE和PVP模式的UI都更新”）：八角笼原来左下角的三条不再画
            if (pve) HudPve(w, h);
            else if (c.Rules != null) { ClayStyles(); HudBar(w, h); }
            if (c.Rules != null && c.Rules.Growth.Enabled) { ClayStyles(); StatusRow(w, h); SquadHud(w, h); GearUi(w, h); }
            if (c.Entity >= 0 && c.Alive)
            {
                var hw = c.Rules.Weapons[c.Rules.Units[Mathf.Clamp(c.Unit, 0, c.Rules.Units.Length - 1)].Weapon];
                if (hw.ChargeMaxSec > 0f && c.Predicted.ChargeTicks > 0)
                {
                    // 蓄力条：蓄满变金色，此时松开命中会造成硬直
                    float c01 = Mathf.Clamp01(c.Predicted.ChargeTicks / (hw.ChargeMaxSec * hz));
                    var old = GUI.color;
                    GUI.color = new Color(0f, 0f, 0f, 0.6f); GUI.DrawTexture(new Rect(pcx - 61f, pcy + 43f, 122f, 10f), Texture2D.whiteTexture);
                    GUI.color = c01 >= 1f ? new Color(1f, 0.82f, 0.2f) : Color.white; GUI.DrawTexture(new Rect(pcx - 60f, pcy + 44f, 120f * c01, 8f), Texture2D.whiteTexture);
                    GUI.color = old;
                }
                if (hw.Momentum)
                {
                    // 势能：三个小格，攒到几层亮几格（GDD-02-R002）；刚放出终结技时闪一下字
                    var old2 = GUI.color;
                    for (int k = 0; k < c.Rules.MomentumMax; k++)
                    {
                        GUI.color = k < c.Predicted.Momentum ? new Color(1f, 0.82f, 0.2f) : new Color(0f, 0f, 0f, 0.5f);
                        GUI.DrawTexture(new Rect(pcx - 32f + k * 22f, pcy + 26f, 18f, 8f), Texture2D.whiteTexture);
                    }
                    GUI.color = old2;
                    if (finisherTimer > 0f) GUI.Label(new Rect(pcx - 60f, pcy - 60f, 200f, 22f), "FINISHER x" + finisherLayers, small);
                }
                if (c.Predicted.StaggerLeft > 0) GUI.Label(new Rect(pcx - 60f, pcy + 60f, 160f, 22f), "STAGGERED", small);
            }
            if (!touchUi && !pve) GUI.Label(new Rect(w - 250, h - 26, 240, 22), "view: " + (viewMode == 0 ? (BoxView ? "MOBA" : "top-down") : viewMode == 1 ? "third person" : "first person") + "  (V to switch)", small);
            // 顶部：回合与地形
            string top = "round " + c.RoundIndex + "   " + Clock(c.RoundTicksLeft / hz);
            if (c.Terrain != null && c.Terrain.Course != null) top = InnerTop(c);   // 内部关卡没有回合：关卡名和用时（ARC-R191）
            else if (c.TerrainTicksLeft >= 0)
            {
                int ts = c.TerrainTicksLeft / hz;
                top += ts <= 30 ? "      TERRAIN CHANGES IN " + ts + " s" : "      terrain " + Clock(ts);
            }
            // 顶部居中的黏土面板，与战术小队顶部那块同一种画法（UI-05）。小队、双船有自己的面板（SquadHud），那里不分回合，这一条不画
            bool squadMode = c.Rules != null && c.Rules.Squad.Active;
            if (!pve && !squadMode)
            {
                ClayStyles();
                var tr = new Rect(w * 0.5f - 230f, 12f, 460f, 34f);
                Panel(tr); GUI.Label(tr, top, inkCentre);
            }
            if (Event.current.type == EventType.Repaint) PlateNumbers(w, h);
            // 内部关卡通关以后（ARC-R188）：一直提示已通关，可以接着玩（等后面的人也到终点），想走就点这里离开
            if (InnerAlarmOn)
            {
                ClayStyles();
                var cr = new Rect(w * 0.5f - 230f, 52f, 460f, 34f);
                Panel(cr);
                GUI.Label(new Rect(cr.x + 10f, cr.y, cr.width - 140f, cr.height), T("LEVEL CLEARED by " + Name(c.InnerClearedBy) + ". Keep playing, or", "已通关（" + Name(c.InnerClearedBy) + "）。可以接着玩，或者"), ink);
                // 和装备界面的格子同一种画法（黏土面板 + 字 + 透明按钮）：GUI.Button 自带的字体在网页版里没有中文，字会是空的（2026-12-13 网页版里看到）
                var lr = new Rect(cr.xMax - 128f, cr.y + 4f, 118f, 26f);
                Panel(lr, lr.Contains(Event.current.mousePosition) ? ClayAmber : Color.white); GUI.Label(lr, T("leave level", "离开关卡"), inkCentre);
                if (GUI.Button(lr, GUIContent.none, GUIStyle.none) && cine == null) { ExitStart(); return; }   // 破墙离开（ARC-R196）：播完撤离的镜头再走
                // 自己到过终点、这是大厅里选进来的玩家关卡、还没点过：可以点赞（ARC-R16a、R192）
                if (playingLevel != null && innerMyTime >= 0f && likedLevel != playingLevel)
                {
                    var kr = new Rect(cr.xMax + 8f, cr.y + 4f, 80f, 26f);
                    Panel(kr, kr.Contains(Event.current.mousePosition) ? ClayAmber : Color.white); GUI.Label(kr, T("like", "点赞"), inkCentre);
                    if (GUI.Button(kr, GUIContent.none, GUIStyle.none)) StartCoroutine(LikeLevel(playingLevel));
                }
            }

            // 左下：自己的状态
            if (c.Entity >= 0)
            {
                bool sweptNow = false;
                for (int k = 0; k < carried.Count; k++) sweptNow |= carried[k].Self;
                if (!c.Alive) GUI.Label(new Rect(w * 0.5f - 160, h * 0.4f, 320, 30), sweptNow ? T("swept away...", "被卷走了……") : "respawn in " + (c.RespawnTicks / hz + 1) + " s", big);
                if (c.Predicted.SafeLeft > 0) GUI.Label(new Rect(14, h - 160f, 420, 24), "protected " + (c.Predicted.SafeLeft / hz + 1) + " s (cannot attack; ends when you leave)", small);
                if (hitFlash > 0f) { var col = GUI.color; GUI.color = new Color(1, 0.2f, 0.2f, hitFlash * 1.6f); GUI.DrawTexture(new Rect(0, 0, w, h), Texture2D.whiteTexture); GUI.color = col; }
            }
            else if (!innerJoinPending)   // 内部关卡还在播闯入的镜头：不显示“观战中”
            {
                ClayStyles();
                Panel(new Rect(8f, h - 78f, 520f, 74f));
                GUI.Label(new Rect(18, h - 72, 500, 26), c.RemovedReason != 0 ? "You held the gold edge two rounds in a row and were sent out." : c.Rejected != 0 ? c.RejectText : (c.Full ? "Arena is full: watching." : "Watching."), inkBold);
                var er = new Rect(18f, h - 44f, 160f, 32f);
                Panel(er, new Color(0.75f, 0.95f, 0.78f)); GUI.Label(er, T("enter arena", "进场"), inkCentre);
                if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && er.Contains(Event.current.mousePosition)) { Event.current.Use(); int n = c.WriteJoin(sendBuf, side == Proto.SideSpectator ? Proto.SideAuto : side); NetSend(sendBuf, n); }
            }

            if (noteTimer > 0f) GUI.Label(new Rect(w * 0.5f - 150, h * 0.5f - 90, 300, 30), note, big);
            if (c.ViewDelayOverCap) GUI.Label(new Rect(w * 0.5f - 260, 34, 520, 22), "HIGH LATENCY: what you see is " + Mathf.RoundToInt(c.ViewDelayMs) + " ms old, hits are only compensated up to " + Mathf.RoundToInt(c.Rules.LagCompMaxMs) + " ms", small);

            // 右上：联网数据
            var m = c.M;
            float frozen = m.RenderSamples > 0 ? 100f * m.RenderStarved / m.RenderSamples : 0f;
            int contact = m.ShotAgree + m.ShotClientOnly + m.ShotServerOnly;
            string net = (core.Unreliable ? "transport: unreliable channel\n" : (wantRtc && NetSocket.RtcSupported ? "transport: websocket (channel " + (sock.RtcState == 4 ? "FAILED" : "connecting") + ")\n" : "transport: websocket\n")) + "confirm " + NetMetrics.Pct(m.RttMs, 0.5).ToString("F0") + " ms (p95 " + NetMetrics.Pct(m.RttMs, 0.95).ToString("F0") + ")\n"
                + "corrections " + m.Corrections + " (large " + m.LargeCorrections + ")\n"
                + "others frozen " + frozen.ToString("F1") + "%\n"
                + "dodged " + m.ShotDodged + "  cover " + m.ShotBlocked + "\n"
                + "shots " + m.Shots + "  disputed " + (contact > 0 ? (100f * (m.ShotClientOnly + m.ShotServerOnly) / contact).ToString("F0") : "0") + "%\n"
                + "K " + m.Kills + "  D " + m.Deaths;
            // PvE 里右上角是战果面板：联网数据按住 Tab 才显示，按钮挪到面板下面
            float ny = pve ? 132f : 6f;
            if (!pve || showScore) GUI.Label(new Rect(w - 250, ny, 244, 132), net, small);
            float by = pve ? 100f : 136f;
            // 装备界面开着的时候不画这两个按钮：它们正好压在仓库的页签上，会把点击吃掉
            if (!gearOpen && GUI.Button(new Rect(w - 250, by, 116, 26), "save stats")) SaveStats();
            if (!gearOpen && GUI.Button(new Rect(w - 128, by, 116, 26), "leave")) { LeaveMatch(); return; }
            // 驾驶室：变形、闪避、近战、远程是护盾条下面载具自己的格子（VehicleSlots，ARC-R291）；断电的提示叠在护盾条上面
            if (Driving && core.Predicted.NoPower) GUI.Label(new Rect(w * 0.5f - 200f, h - 262f, 400f, 28f), "NO POWER: the fortress has no power left for this vehicle", big);   // 断电（ARC-R274）：开不动，浮空的落地
            if (!gearOpen && Simulation.VehicleSlotCount(core.Rules) > 0 && GUI.Button(new Rect(w - 250, by + 30, 238, 26), vehPanel ? "close vehicles [N]" : "build a vehicle [N]")) VehPanelToggle();   // 对局里造载具（ARC-R250）
            VehiclePanel(w, h);
            if (lastSaved.Length > 0 && !pve) GUI.Label(new Rect(w - 250, 164, 244, 22), lastSaved, small);

            // 击杀信息
            if (!pve && feed.Count > 0)
            {
                ClayStyles();
                Panel(new Rect(8f, squadMode ? 96f : 12f, 420f, 12f + feed.Count * 20f));
                for (int i = 0; i < feed.Count; i++) GUI.Label(new Rect(18, (squadMode ? 102f : 18f) + i * 20, 400, 22), feed[i], ink);
            }

            if (showScore || touchUi) Scoreboard(w, h);
            CommandHud(w, h, Mathf.Max(1f, Screen.height / 720f));
            if (touchUi) TouchButtons(w, h);
        }

        void Scoreboard(float w, float h)
        {
            float x = touchUi ? w - 250 : w * 0.5f - 170, y = touchUi ? 160 : 60;
            var sb = new StringBuilder("        K   D   round\n");
            int teams = 2;
            for (int id = 0; id < core.EntityCount; id++) { RemoteEntity te; if (core.GetRemote(id, clockMs, out te) && te.Kind == EntityKind.Player && te.Faction >= 2) teams = 4; }
            for (int f = 0; f < teams; f++)
            {
                sb.Append(f == 0 ? "RED\n" : f == 1 ? "BLUE\n" : f == 2 ? "YELLOW\n" : "GREEN\n");
                for (int id = 0; id < core.EntityCount; id++)
                {
                    RemoteEntity e;
                    if (!core.GetRemote(id, clockMs, out e) || e.Kind != EntityKind.Player || e.Faction != f) continue;
                    sb.Append("  ").Append((id == core.Entity ? "you" : "#" + id).PadRight(5)).Append(e.Kills.ToString().PadLeft(3)).Append(e.Deaths.ToString().PadLeft(4))
                      .Append(e.RoundKills.ToString().PadLeft(6)).Append(e.Golden ? "  GOLD" : "").Append(e.Alive ? "" : "  (dead)").Append('\n');
                }
            }
            GUI.Box(new Rect(x, y, 240, 230), "");
            GUI.Label(new Rect(x + 8, y + 4, 230, 226), sb.ToString(), small);
        }

        void TouchButtons(float w, float h)
        {
            float scale = Mathf.Max(1f, Screen.height / 720f);
            Rect d = DodgeRect, hv = HeavyRect;
            GUI.Box(new Rect(d.x / scale, (Screen.height - d.yMax) / scale, d.width / scale, d.height / scale), "DODGE");
            GUI.Box(new Rect(hv.x / scale, (Screen.height - hv.yMax) / scale, hv.width / scale, hv.height / scale), "HEAVY");
            if (core.Rules != null && core.Rules.Growth.Enabled)
            {
                Rect sc = SecondaryRect, gr = GearRect;
                GUI.Box(new Rect(sc.x / scale, (Screen.height - sc.yMax) / scale, sc.width / scale, sc.height / scale), "2ND");
                GUI.Box(new Rect(gr.x / scale, (Screen.height - gr.yMax) / scale, gr.width / scale, gr.height / scale), "GEAR");
                Rect fr = FlaskRect;
                GUI.Box(new Rect(fr.x / scale, (Screen.height - fr.yMax) / scale, fr.width / scale, fr.height / scale), "FLASK");
            }
        }

        static string Clock(int sec) { return (sec / 60) + ":" + (sec % 60).ToString("00"); }


        // ------------------------------------------------------------------ 结果导出
        static string N(double v) { return double.IsNaN(v) || double.IsInfinity(v) ? "0" : v.ToString("0.###", CultureInfo.InvariantCulture); }

        void SaveStats()
        {
            if (core == null || core.M.Snapshots == 0) return;
            var m = core.M;
            double sec = (clockMs - startedMs) / 1000.0;
            int contact = m.ShotAgree + m.ShotClientOnly + m.ShotServerOnly;
            var sb = new StringBuilder();
            sb.Append("{\"test\":\"P0c\",\"device\":\"").Append((SystemInfo.deviceModel ?? "").Replace("\"", "'")).Append("\",\"platform\":\"").Append(Application.platform)
              .Append("\",\"tier\":\"").Append(tier == Proto.TierNone ? "none" : NetTier.All[tier].Name).Append("\",\"transport\":\"").Append(core.Unreliable ? "unreliable" : "websocket").Append("\",\"touch\":").Append(touchUi ? "true" : "false")
              .Append(",\"seconds\":").Append(N(sec)).Append(",\"inputs\":").Append(m.Inputs).Append(",\"snapshots\":").Append(m.Snapshots)
              .Append(",\"corrections\":").Append(m.Corrections).Append(",\"largeCorrections\":").Append(m.LargeCorrections)
              .Append(",\"correctionMeanCm\":").Append(N(m.Corrections > 0 ? m.CorrectionSum / m.Corrections * 100 : 0)).Append(",\"correctionMaxCm\":").Append(N(m.CorrectionMax * 100))
              .Append(",\"confirmP50Ms\":").Append(N(NetMetrics.Pct(m.RttMs, 0.5))).Append(",\"confirmP95Ms\":").Append(N(NetMetrics.Pct(m.RttMs, 0.95)))
              .Append(",\"snapGapP95Ms\":").Append(N(NetMetrics.Pct(m.SnapGapMs, 0.95))).Append(",\"snapGapMaxMs\":").Append(N(NetMetrics.Pct(m.SnapGapMs, 1.0)))
              .Append(",\"frozenPct\":").Append(N(m.RenderSamples > 0 ? 100.0 * m.RenderStarved / m.RenderSamples : 0))
              .Append(",\"shots\":").Append(m.Shots).Append(",\"shotAgree\":").Append(m.ShotAgree).Append(",\"shotClientOnly\":").Append(m.ShotClientOnly).Append(",\"shotServerOnly\":").Append(m.ShotServerOnly).Append(",\"shotDodged\":").Append(m.ShotDodged).Append(",\"shotBlockedByCover\":").Append(m.ShotBlocked)
              .Append(",\"shotDisputePct\":").Append(N(contact > 0 ? 100.0 * (m.ShotClientOnly + m.ShotServerOnly) / contact : 0))
              .Append(",\"incomingAgree\":").Append(m.IncomingAgree).Append(",\"incomingDisagree\":").Append(m.IncomingDisagree).Append(",\"incomingUnseen\":").Append(m.IncomingUnseen).Append(",\"incomingPhantom\":").Append(m.IncomingPhantom)
              .Append(",\"kills\":").Append(m.Kills).Append(",\"deaths\":").Append(m.Deaths)
              .Append(",\"fpsAvg\":").Append(N(sec > 0 ? Time.frameCount / Math.Max(1.0, Time.realtimeSinceStartupAsDouble) : 0)).Append("}");
            string json = sb.ToString();
            string name = "p0c_client_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".json";
            if (WebEnv.IsWeb)
            {
                string post = (WebEnv.Https ? "https://" : "http://") + WebEnv.Host + "/p0c-result";
                StartCoroutine(Post(post, json));
                lastSaved = "stats sent to server";
            }
            else
            {
                try
                {
                    string dir = System.IO.Path.Combine(Application.persistentDataPath, "p0c");
                    System.IO.Directory.CreateDirectory(dir);
                    System.IO.File.WriteAllText(System.IO.Path.Combine(dir, name), json);
                    lastSaved = "saved " + System.IO.Path.Combine(dir, name);
                    // 同时发给服务器，结果集中在仓库的 results/ 下
                    string http = HttpBase();
                    if (http != null) StartCoroutine(Post(http + "/p0c-result", json));
                }
                catch (Exception e) { lastSaved = "save failed: " + e.Message; }
            }
        }

        System.Collections.IEnumerator Post(string to, string json)
        {
            using (var req = new UnityWebRequest(to, "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                yield return req.SendWebRequest();
            }
        }

        // ---- 玩家传上来的关卡（ARC-R186）：大厅里列出来，选一关和别人一起闯 ----
        // 服务器 GET /levels 的每一行：编号、种类、mine 或 -、名字、游玩次数、通关次数、点赞数、单人最快秒数（- 为没有）
        List<string[]> levelRows;
        string levelPick, levelMsg = "", levelDeleteAsk;   // levelDeleteAsk：点过一次“delete”、等再点一次确认的那一关
        int levelSort;   // 0 新传的在前（服务器的次序） 1 点赞多的在前 2 玩的人多的在前（ARC-R194）

        void LevelList()
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("refresh list", GUILayout.Width(100))) StartCoroutine(LoadLevelList());
            GUILayout.Label(levelMsg, small);
            GUILayout.EndHorizontal();
            if (levelRows == null) return;
            int sort = Choice(new[] { "newest", "most liked", "most played" }, new[] { 0, 1, 2 }, levelSort);
            if (sort != levelSort) { levelSort = sort; SortLevels(); }
            foreach (var row in levelRows)
            {
                long plays = long.Parse(row[4]), clears = long.Parse(row[5]);
                string stats = "played " + plays + ", cleared " + (plays > 0 ? (100 * clears / plays) + "%" : "-") + ", likes " + row[6] + (row[7] != "-" ? ", solo best " + row[7] + " s" : "");
                GUILayout.BeginHorizontal();
                if (GUILayout.Button((row[0] == levelPick ? "> " : "") + row[3] + "  (" + row[1] + (row[2] == "mine" ? ", yours" : "") + ")\n" + stats)) { levelPick = row[0]; levelDeleteAsk = null; }
                if (row[2] == "mine" && GUILayout.Button(levelDeleteAsk == row[0] ? "sure?" : "delete", GUILayout.Width(60), GUILayout.ExpandHeight(true)))
                {
                    if (levelDeleteAsk == row[0]) { levelDeleteAsk = null; StartCoroutine(DeleteLevel(row[0])); }
                    else levelDeleteAsk = row[0];   // 点两次才删：删了就没了（连同点赞和速通记录）
                }
                GUILayout.EndHorizontal();
            }
        }

        /// <summary>建 PvE、产区闲逛的房间时选堡垒（ARC-R303）：内置的，或者自己存在服务器上的（编辑器的堡垒模式存的）。</summary>
        void FortList()
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("fortress", small, GUILayout.Width(60));
            if (GUILayout.Toggle(pveFort == null && !pveZone, "built-in", GUI.skin.button, GUILayout.Width(80)) && (pveFort != null || pveZone)) { pveFort = null; pveZone = false; }
            // 我的产区（ARC-R314 至 R318）：服务器存着的地貌、种子和立着的那一座；仓库与落地在下面
            if (GUILayout.Toggle(pveZone, "my zone", GUI.skin.button, GUILayout.Width(80)) && !pveZone) { pveZone = true; pveFort = null; if (zone == null) StartCoroutine(LoadZone()); }
            if (GUILayout.Button("my fortresses", GUILayout.Width(110))) StartCoroutine(LoadFortList());
            GUILayout.Label(pveFortMsg, small);
            GUILayout.EndHorizontal();
            if (pveZone) { ZonePanel(); return; }
            if (pveForts == null) return;
            foreach (var row in pveForts)
                if (GUILayout.Toggle(pveFort == row[0], row[1] + "  (" + row[0].Substring(0, 6) + ")", GUI.skin.button) && pveFort != row[0]) pveFort = row[0];
        }

        System.Collections.IEnumerator LoadFortList()
        {
            string http = HttpBase();
            if (http == null) { pveFortMsg = "the server address must end in /ws"; yield break; }
            pveFortMsg = "loading...";
            using (var req = UnityWebRequest.Get(http + "/forts?" + IdentityQuery()))
            {
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) { pveFortMsg = "list failed: " + req.error + " " + req.downloadHandler.text; yield break; }
                pveForts = new List<string[]>();
                foreach (var line in req.downloadHandler.text.Split('\n')) { var f = line.Split('\t'); if (f.Length >= 2) pveForts.Add(f); }
                pveFortMsg = pveForts.Count == 0 ? "none yet: build one in the editor (fortress mode)" : "";
            }
        }

        /// <summary>进一个用自己堡垒的 PvE 房间：先把蓝图取回来、本机登记同一份（规则集用 Pve.Fort.Layout = fort:编号 选它，两边要一样），再连。</summary>
        System.Collections.IEnumerator JoinWithFort(string id)
        {
            string http = HttpBase();
            if (http == null) { pveFortMsg = "the server address must end in /ws"; yield break; }
            pveFortMsg = "fetching the fortress...";
            using (var req = UnityWebRequest.Get(http + "/forts/" + id))
            {
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) { pveFortMsg = "could not get the fortress: " + req.error + " " + req.downloadHandler.text; yield break; }
                try { Forts.Register(Blueprint.Parse(req.downloadHandler.text), MatchRuleSet.Create("pve-zone")); }
                catch (Exception e) { pveFortMsg = "the fortress could not be used: " + e.Message; yield break; }
            }
            pveFortMsg = "";
            Connect();
        }

        void SortLevels()
        {
            if (levelSort == 0) return;   // 服务器给的就是新传的在前；切回来要重新取（点 refresh list）
            int col = levelSort == 1 ? 6 : 4;
            levelRows.Sort((a, b) => long.Parse(b[col]).CompareTo(long.Parse(a[col])));
        }

        System.Collections.IEnumerator DeleteLevel(string id)
        {
            string http = HttpBase();
            if (http == null) { levelMsg = "the server address must end in /ws"; yield break; }
            using (var req = UnityWebRequest.Delete(http + "/levels/" + id + "?" + IdentityQuery()))
            {
                req.downloadHandler = new DownloadHandlerBuffer();
                yield return req.SendWebRequest();
                levelMsg = req.result == UnityWebRequest.Result.Success ? "deleted" : "not deleted: " + req.downloadHandler.text;
            }
            if (levelPick == id) levelPick = null;
            yield return LoadLevelList();
        }

        /// <summary>点赞（ARC-R16a、R192）：通关过这一关才能点，一人一次；结果写进左上角的消息。</summary>
        System.Collections.IEnumerator LikeLevel(string id)
        {
            string http = HttpBase();
            if (http == null) yield break;
            using (var req = new UnityWebRequest(http + "/levels/" + id + "/like?" + IdentityQuery(), "POST"))
            {
                req.downloadHandler = new DownloadHandlerBuffer();
                yield return req.SendWebRequest();
                Feed(req.result == UnityWebRequest.Result.Success ? T("liked", "已点赞") : T("not liked: ", "没点上：") + req.downloadHandler.text);
                if (req.result == UnityWebRequest.Result.Success) likedLevel = id;
            }
        }

        System.Collections.IEnumerator LoadLevelList()
        {
            string http = HttpBase();
            if (http == null) { levelMsg = "the server address must end in /ws"; yield break; }
            levelMsg = "loading...";
            using (var req = UnityWebRequest.Get(http + "/levels?" + IdentityQuery()))
            {
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) { levelMsg = "list failed: " + req.error + " " + req.downloadHandler.text; yield break; }
                levelRows = new List<string[]>();
                foreach (string line in req.downloadHandler.text.Split('\n'))
                {
                    if (line.Length == 0) continue;
                    var f = line.Split('\t');
                    if (f.Length != 8) { levelMsg = "the server sent a list this client cannot read (" + f.Length + " columns, wanted 8): update the client"; levelRows = null; yield break; }
                    levelRows.Add(f);
                }
                SortLevels();
                levelMsg = levelRows.Count + " level(s)";
                if (levelPick != null && !levelRows.Exists(r => r[0] == levelPick)) levelPick = null;
            }
        }

        /// <summary>先取蓝图、登记好（欢迎消息里的规则集名字就是它的指纹，客户端得认得），再连进房间。</summary>
        System.Collections.IEnumerator JoinLevel(string id)
        {
            string http = HttpBase();
            if (http == null) { levelMsg = "the server address must end in /ws"; yield break; }
            levelMsg = "fetching the level...";
            using (var req = UnityWebRequest.Get(http + "/levels/" + id))
            {
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) { levelMsg = "could not get the level: " + req.error + " " + req.downloadHandler.text; yield break; }
                try { SolidLevels.Register(LevelBlueprint.Parse(req.downloadHandler.text)); }
                catch (Exception e) { levelMsg = "the level could not be read: " + e.Message; yield break; }
            }
            levelMsg = "";
            playingLevel = id;
            Connect();
        }

        string playingLevel, likedLevel;   // 正在玩的玩家关卡（大厅里选进来的；本机试玩、内置关卡为 null）、点过赞的那一关

        /// <summary>把关卡和通关录像传上服务器（ARC-R186）。结果交给 done。</summary>
        System.Collections.IEnumerator UploadLevel(string body, Action<string> done)
        {
            string http = HttpBase();
            if (http == null) { done("not uploaded: the server address must end in /ws"); yield break; }
            using (var req = new UnityWebRequest(http + "/levels?" + IdentityQuery(), "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "text/plain; charset=utf-8");
                yield return req.SendWebRequest();
                string said = req.downloadHandler.text;
                if (req.result == UnityWebRequest.Result.Success) done("uploaded: anyone can now pick it under 'player level (co-op)' (" + said + ")");
                else done("not uploaded: " + (said.Length > 0 ? said : req.error) + (req.responseCode == 0 ? " (is the server running with --rooms?)" : ""));
            }
        }

        void OnDestroy() { TraceClose(); NetClose(); }
    }

    /// <summary>
    /// 测试用的 PvE 对局情况：每种是一组规则集的数值覆盖（空格分开的“路径=数值”，写法见 MatchRuleSet.ApplyTuning）。
    /// 客户端进入界面里的测试情况就是这张表（编辑器菜单里原来的那一组已经清掉，2026-12-11）。
    /// </summary>
    public static class PveTestCases
    {
        public static readonly string[] Names = { "normal (15 min)", "chief at once", "chief alone", "elite every 30 s", "event within 20 s", "no monsters", "heavy swarm", "fortress x10", "fortress weak", "short (3 min)", "short swarm (3 min)", "free vehicles, no monsters", "free vehicles, with monsters", "free vehicles, chief at once" };
        public static readonly string[] Sets =
        {
            "",
            "Pve.MatchSec=310 Pve.BossLastSec=300 Pve.HeavyEntryDist=70",
            "Pve.MatchSec=310 Pve.BossLastSec=300 Pve.HeavyEntryDist=70 Pve.SpawnBasePerSec=0 Pve.SpawnRampPerMin=0 Pve.EliteEverySec=100000",
            "Pve.EliteEverySec=30 Pve.HeavyEntryDist=70",
            "Pve.HurricaneEverySec=20 Pve.WormCycleSec=25 Pve.WormWarnSec=8 Pve.FloodAtSec=20 Pve.FloodHoldUntilSec=60 Pve.FloodFallUntilSec=80 Pve.Lands.Ruins.FlyersFromSec=20 Land.TideTurnSec=10 Land.TideLowSec=30 Land.TideHoldSec=60",
            "Pve.SpawnBasePerSec=0 Pve.SpawnRampPerMin=0 Pve.EliteEverySec=100000",
            "Pve.SpawnBasePerSec=8",
            "Pve.FortHealth=640000",
            "Pve.FortHealth=6400",
            "Pve.MatchSec=180 Pve.BossLastSec=60 Pve.EliteEverySec=60",
            "Pve.MatchSec=180 Pve.BossLastSec=60 Pve.EliteEverySec=60 Pve.SpawnBasePerSec=8",   // 测试用：三分钟打完（对局结束时才写装备数据），怪又来得多
            "Vehicles.BuildCostScale=0 Pve.SpawnBasePerSec=0 Pve.SpawnRampPerMin=0 Pve.EliteEverySec=100000",   // 测试用：造载具不花素材、没有怪，看组装动画、开出车间（ARC-R250 至 R258）
            "Vehicles.BuildCostScale=0 Pve.Animals.FirstSec=20",
            "Vehicles.BuildCostScale=0 Pve.MatchSec=310 Pve.BossLastSec=300 Pve.HeavyEntryDist=70 Pve.EliteEverySec=30",   // 测试用：造载具不花素材，首领马上来、精英 30 秒一个：变形以后用锯齿打首领小队（ARC-R285）   // 测试用：造载具不花素材，照常来怪，能源动物 20 秒就出现：试攻击组件、铁笼（ARC-R264 至 R269）
        };
    }
}
