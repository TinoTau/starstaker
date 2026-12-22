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
        string joinMsg = "";                     // 点 JOIN 进不去的原因（堡垒用不了等），显示在 JOIN 按钮下面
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
        // 玩法的表。最后一项“space station”是进游戏就在的地方（STN-R30），不出现在运输船的去向里（Menu 里跳过）；八角笼不在这里——它就在空间站的公共大厅里（STN-R28）。
        // 六种玩法，两排各三个。原来还有一项“server default”（不带玩法、进服务器默认的那个房间）：服务器入口只剩一个之后它就是八角笼，留着只是多一个选项（2026-12-11 清掉）
        static readonly string[] ModeNames = { "shell arena", "mini planet", "PvE match", "tactical squad", "dual ship", "solid test yard", "inner world: side test", "inner world: puzzle test", "inner world: box test", "player level (co-op)", "zone visit (security test)", "vehicle yard", "air fortress falls (demo)", "landing test: port in ruins", "landing test: zone built full", "space station", "zone PvP (vs bots)" }, ModeKeys = { "shell", "planet", "pve", "squad", "dualship", "solidyard", "innerside", "innerpuzzle", "innerbox", "level", "visit", "vehicleyard", "airfort", "landruin", "landfull", "station", "pvp" };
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
            float swingDt = known && HitStopped ? 0f : dt;   // 卡肉（ARC-R456）：自己的挥砍这一帧定住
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
            animSwingT[id] = Mathf.Max(0f, animSwingT[id] - swingDt);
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
        string lastSaved = ""; float lastSavedUntil;   // 存统计的结果：在对局右上只显示 SavedShowSec 秒
        const float SavedShowSec = 5f;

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
            var def = core.Rules.UnitDefAt(unit);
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
        /// 第一、第三人称的眼睛离脚底多高：平时 1.5 米；开着蓝图搭的载具时在驾驶座上面（驾驶座的顶面再往上 SeatEyeLift，Claude 先定），从驾驶舱朝外看（ARC-R234）。
        /// 驾驶座在前后左右的偏移不算（眼睛在车的竖直中线上）。
        /// </summary>
        float EyeHeight()
        {
            var car = Driving && core.Rules.Units[core.Unit].Vehicle != null ? PosedVehicle(core.Entity, core.Unit, false) : null;   // 变形时眼睛跟着驾驶座升降
            if (car == null) return 1.5f;
            var lay = core.Predicted.Lay; var lays = core.Rules.Units[core.Unit].Lays;
            foreach (var part in car.Parts)
                if (part.Vehicle == VehicleKind.Seat)
                {
                    if (lays == null || lay == Lay.Upright) return part.Pos.Y + VehicleEditor.Extent(part, new Vec3(0f, 1f, 0f)) + SeatEyeLift;
                    return VehicleLays.Turn(lay, part.Pos).Y + lays[(int)lay].Lift + VehicleEditor.Extent(part, VehicleLays.Back(lay, new Vec3(0f, 1f, 0f))) * 0.5f;   // 翻倒了：眼睛在转过去的驾驶座那里（不往上加）
                }
            return 1.5f;
        }
        // 眼睛在驾驶座顶面再往上多少（占位）。原来是“驾驶座中心往上 0.5 米”，比座位方块的顶面还低，第一人称的镜头在座位里面、画面几乎全暗（Unity 查看 r574）
        const float SeatEyeLift = 0.35f;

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
            carLookOn = false;   // 上车、下车：开车的视线重新摆正（P0cApp.DriveView.cs）
            if (now) { viewBeforeDriving = viewMode; if (!BoxView && !SideView && !touchUi) viewMode = 2; }
            else viewMode = viewBeforeDriving;
        }

        /// <summary>箱庭的内部关卡：只有第三人称和 MOBA 两种视角，参考《双影奇境》（ARC-R193、R200：“箱庭里不要第一人称”）。</summary>
        bool BoxView { get { return core.Terrain != null && core.Terrain.Course != null && !core.Terrain.Course.Side; } }
        // 箱庭的镜头（占位，手感以后调，ARC-R123）：第三人称在身后多远、比眼睛高多少；MOBA 是《超级马力欧 3D 世界》那样的斜俯视（ARC-R129）
        const float BoxChaseDist = 6f, BoxChaseLift = 1.2f, BoxChaseWallGap = 0.3f, BoxMobaPitch = 45f, BoxMobaDist = 16f;

        void Start()
        {
            Application.targetFrameRate = 60;
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            status = view.Init() ?? "";
            view.LookOf = LookOf;   // 家具绑着的 AI 识别的物体（STN-R128）
            SetupCamera();
            touchUi = WebEnv.IsMobile;
            if (WebEnv.IsWeb)
            {
                url = (WebEnv.Https ? "wss://" : "ws://") + WebEnv.Host + "/ws";
                ParseQuery(WebEnv.Query);
            }
            if (phase == Phase.Menu) GoStation();   // 进入游戏直接进空间站、出现在指挥室（STN-R30）；网页地址里带了自动进某个玩法的参数时照参数来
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

    }

    /// <summary>
    /// 测试用的 PvE 对局情况：每种是一组规则集的数值覆盖（空格分开的“路径=数值”，写法见 MatchRuleSet.ApplyTuning）。
    /// 客户端进入界面里的测试情况就是这张表（编辑器菜单里原来的那一组已经清掉，2026-12-11）。
    /// </summary>
    public static class PveTestCases
    {
        public static readonly string[] Names = { "normal (15 min)", "chief at once", "chief alone", "elite every 30 s", "event within 20 s", "no monsters", "heavy swarm", "fortress x10", "fortress weak", "short (3 min)", "short swarm (3 min)", "free vehicles, no monsters", "free vehicles, with monsters", "free vehicles, chief at once", "weak elites only (coins)", "chief duel (tough chief, brittle parts)", "chief dummy (harmless, brittle parts)", "chief cast (small, harmless, 30 s cast)", "chief ride (harmless giant, jump 6 m)", "three chiefs (small, harmless, 30 s cast)", "claim test (invincible near the ship, few natives, weak buildings, instant infiltration)", "claim test, inner levels (same, but infiltrating goes through the test levels)", "claim test, can attack (no invincibility, harmless natives, no troops sent, thin native buildings)", "claim test, play to the win (player takes no damage, can attack; garrison as normal, no troops sent, thin native buildings)" };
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
            "Pve.SpawnBasePerSec=0 Pve.SpawnRampPerMin=0 Pve.EliteEverySec=20 Pve.Animals.FirstSec=100000 Units.native-elite.MaxShield=30",   // 测试用：只来一碰就倒的精英，看它掉的一堆钱和捡钱（ARC-R345）
            "Pve.MatchSec=910 Pve.BossLastSec=900 Pve.HeavyEntryDist=70 Pve.SpawnBasePerSec=0 Pve.SpawnRampPerMin=0 Pve.EliteEverySec=100000 Pve.NativeBoss=18 Units.native-chief-giant.MaxShield=300000 Pve.Boss.PartScale=0.01",   // 测试用：只有首领、马上来、血厚 20 倍（堡垒和机器人打不死它），部位几刀就破：练三招、看护甲掉落与断尾（ARC-R452）
            "Pve.MatchSec=910 Pve.BossLastSec=900 Pve.HeavyEntryDist=70 Pve.SpawnBasePerSec=0 Pve.SpawnRampPerMin=0 Pve.EliteEverySec=100000 Pve.NativeBoss=18 Units.native-chief-giant.MaxShield=300000 Pve.Boss.PartScale=0.01 Weapons.boss-fist.Damage=1",   // 测试用：同上，首领的每一下只有 1 点伤害：站着看动作、卡肉、护甲掉落、断尾
            "Pve.MatchSec=910 Pve.BossLastSec=900 Pve.HeavyEntryDist=70 Pve.SpawnBasePerSec=0 Pve.SpawnRampPerMin=0 Pve.EliteEverySec=100000 Units.native-chief.MaxShield=3000 Units.native-chief-giant.MaxShield=300000 Pve.Boss.GrowCastSec=30 Pve.Boss.PartScale=0.01 Weapons.boss-fist.Damage=1",   // 测试用：从没巨大化的首领打起，血薄（很快到 10%）、读条拉长到 30 秒、打人只有 1 点：看头顶的读条、打断与回退，或者放它巨大化（ARC-R475、R484）
            "Pve.MatchSec=910 Pve.BossLastSec=900 Pve.HeavyEntryDist=70 Pve.SpawnBasePerSec=0 Pve.SpawnRampPerMin=0 Pve.EliteEverySec=100000 Pve.NativeBoss=18 Units.native-chief-giant.MaxShield=300000 Pve.Boss.PartScale=0.01 Weapons.boss-fist.Damage=1 JumpHeight=6",   // 测试用：打不疼的巨大化首领，人一跳 6 米：跳上背看被带着走、从肚子底下走过去、在肚子底下起跳撞头（ARC-R513 至 R520）
            "Pve.MatchSec=910 Pve.BossLastSec=900 Pve.HeavyEntryDist=70 Pve.SpawnBasePerSec=0 Pve.SpawnRampPerMin=0 Pve.EliteEverySec=100000 Pve.BossSquad=3 Pve.BossSquadFromCiv=1 Units.native-chief.MaxShield=3000 Units.native-chief-giant.MaxShield=300000 Pve.Boss.GrowCastSec=30 Pve.Boss.PartScale=0.01 Weapons.boss-fist.Damage=1",   // 测试用：三只没巨大化的首领一起来：看三条血条、三个名字；带代打队友时看他们读条时停手（ARC-R498、R501、R508）
            "SafeInvulnSec=100000 Pve.ShipSafeRadius=60 Pve.SpawnBasePerSec=0.3 Pve.SpawnRampPerMin=0 Pve.EliteEverySec=100000 Pve.FortHealth=3000 Infiltration.InstantForTest=true",   // 测试用（用户 2026-12-17 23:08“减少测试用的土著，或者让玩家角色无敌”）：占领局里船边 60 米内一直无敌（无敌时不能出手，能建造）、土著少、建筑血薄，土著打得出废墟：测贴墙、接废墟、机器人进屋；渗透直接成功（用户 23:31“直接渗透建筑成功的开关”）：有土著堡垒的占领局里站在土著建筑的入口 5 秒就算渗透了
            "SafeInvulnSec=100000 Pve.ShipSafeRadius=60 Pve.SpawnBasePerSec=0.3 Pve.SpawnRampPerMin=0 Pve.EliteEverySec=100000 Pve.FortHealth=3000",   // 测试用：同上一条，但渗透照正式的走——站 5 秒进那一栋挂的内置测试关，通关出来才算渗透（第四步）
            "Pve.SpawnBasePerSec=0 Pve.SpawnRampPerMin=0 Pve.EliteEverySec=100000 Pve.NativeFortHealth=3000 Weapons.native-claw.Damage=1 Weapons.native-dart.Damage=1 Weapons.native-sling.Damage=1 Weapons.elite-maul.Damage=1 Weapons.boss-fist.Damage=1 Weapons.vehicle-cannon.Damage=1 Weapons.vehicle-laser.Damage=1 Infiltration.InstantForTest=true",   // 测试用（TPL-R68 第 5 条）：占领局里不无敌、能出手；不派兵，只有驻军（按人数打折），土著的每一下（含外墙上的攻击组件）只有 1 点；土著建筑血薄：测剑、激光打指挥室（TPL-R67），渗透直接成功
            "PlayersUnhurtForTest=true Pve.SpawnBasePerSec=0 Pve.SpawnRampPerMin=0 Pve.EliteEverySec=100000 Pve.NativeFortHealth=3000 Infiltration.InstantForTest=true",   // 测试用（用户 2026-12-18“有必要的话让玩家无敌来打完”）：玩家什么伤害都不受、能出手；驻军照正式的，不派兵（派来的兵三分半就把船打掉了）；土著建筑血薄、渗透直接成功：在 Unity 里把一局土著占领打到赢
        };
    }
}
