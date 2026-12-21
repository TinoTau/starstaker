// 对局里当场建造的界面（对局模版 5b-3，TPL-R15、R16、R24、R30）：占领无主产区时，屏幕上一直有“兑换建筑”的按钮，随时能开（不用在船边，TPL-R30）——
// 列出自己存的每座堡垒里的每一栋和价钱；点“放置”后面板收起，地上出现这一栋的虚影（绿的放得下、红的放不下并写出原因）：
// 有鼠标时虚影跟着鼠标指的地面走，左键放下；触屏时虚影在自己面前，走位来摆，点“放下”（“放下”按钮只在触屏，TPL-R61）。“转向”“取消”也都是屏幕上的按钮
//（TPL-R30“尽量用按键图标而不是快捷键，需要考虑移动端用户的操作”；H、T 只是电脑上的另一条路）。流程参考《王国之泪》调用蓝图。
// 拆：“兑换建筑”旁边有“拆除建筑”按钮（TPL-R31）——点了以后鼠标旁边带一个拆除的标记，指着哪一栋哪一栋就变红，有鼠标时点它就拆、触屏时点“拆掉这一栋”（TPL-R61），素材全退（TPL-R24）；
// 触屏时指的是自己面前的那一栋。界面是占位的（美术以后再定，按钮现在是字，不是图标）。
// 放不放得下在本机用 BuiltFort.Check 先算（和服务器同一个函数；场上有没有人挡着只有服务器知道，那一条等服务器回话）。
using System;
using System.Collections.Generic;
using System.Text;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using UnityEngine;
using UnityEngine.InputSystem;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        sealed class BuildRow { public string Label; public int[] Cost; }

        bool buildPanel; string buildMsg = ""; Vector2 buildScroll;
        readonly Dictionary<string, Blueprint> buildBp = new Dictionary<string, Blueprint>();
        readonly Dictionary<string, List<BuildRow>> buildRows = new Dictionary<string, List<BuildRow>>();
        string buildFort; int buildIndex = -1; Blueprint buildPiece; int buildTurn;   // 正在放的那一栋（buildPiece 不是 null：虚影跟着鼠标）
        Vec2 aimGround; bool aimGroundOk;                                             // 鼠标指着的地面点（ReadInput 每帧算）
        Vec2 buildAimKept; bool buildAimKeptOk;                                       // 鼠标去点上方那排建造按钮之前，最后指着的地面点
        ZonePlacement buildGhost; string buildWhy; int buildSeqSeen; bool buildPlaceTap;
        const float BuildAhead = 8f;   // 触屏：虚影在自己面前多远
        bool buildDemolish; int buildTarget = -1; bool buildRemoveTap;   // 拆除状态：正指着第几栋（-1：没指着）
        int buildRobot = -1;   // 正在摆机器人：这一局能出的第几种（-1：不在摆）。和摆建筑同一套虚影、同一组按钮（5e，TPL-R33“用虚影摆放”）
        /// <summary>正在放或正在拆：这时左键是放下、拆掉，不是开火。</summary>
        bool BuildBusy { get { return (BuildOn && (buildPiece != null || buildDemolish || buildRobot >= 0)) || groundPlacer != null; } }   // 在产区里对着地面摆蓝图也算（P0cApp.ZonePlace.cs）：左键是钉住，不出手

        bool BuildOn { get { return core.Rules != null && core.Rules.Pve.Active && core.Rules.Pve.Warehouse /* 产区 PvP 没有仓库：不能建造、不能摆机器人（TPL-R34） */ && core.Entity >= 0 && core.Terrain != null; } }   // 所有 PvE 对局：仓库带进来了，能摆机器人（TPL-R34）
        /// <summary>这一局能当场摆建筑、拆建筑（只有占领无主产区，TPL-R16）。</summary>
        bool BuildForts { get { return BuildOn && core.Rules.Pve.Build.Enabled; } }
        /// <summary>正在放一栋：这时左键是放下，不是开火。</summary>
        bool BuildPlacing { get { return buildPiece != null && BuildOn; } }

        /// <summary>建造的界面状态全清（不在能建造的对局里、换一局时 ConnectTo 也调：审查 12-17 第三节“换一局时拆除、摆机器人状态和 buildSeqSeen 没清”）。</summary>
        void BuildReset() { buildPanel = false; buildPiece = null; buildGhost = null; buildMsg = ""; buildSeqSeen = 0; buildDemolish = false; buildTarget = -1; buildRobot = -1; buildPlaceTap = false; buildRemoveTap = false; ghostPiece = null; }

        void BuildPanelToggle()
        {
            if (buildPiece != null || buildDemolish || buildRobot >= 0) { buildPiece = null; buildGhost = null; buildDemolish = false; buildRobot = -1; return; }   // 正在放、正在拆：H 是取消
            buildPanel = !buildPanel;
            if (buildPanel) StartCoroutine(BuildFetch());
        }

        System.Collections.IEnumerator BuildFetch()
        {
            if (!BuildForts) { buildMsg = ""; yield break; }   // 不能摆建筑的对局：面板里只有机器人，不用取堡垒
            buildMsg = T("loading your fortresses...", "正在取你存的堡垒……");
            yield return LoadFortList();
            if (pveForts == null) { buildMsg = pveFortMsg; yield break; }
            buildMsg = pveForts.Count == 0 ? T("you have not saved a fortress yet: build one in the editor (fortress mode) first", "你还没有存过堡垒：先在编辑器（堡垒模式）里搭一座存下来") : "";
            foreach (var f in pveForts.ToArray())
            {
                string id = f[0];
                if (buildBp.ContainsKey(id)) continue;
                yield return Http("GET", "/forts/" + id + "?", text =>
                {
                    var bp = Blueprint.Parse(text); var rows = new List<BuildRow>();
                    int n = BuildPiece.Count(bp);
                    for (int k = 0; k < n; k++) { var one = BuildPiece.Of(bp, k); rows.Add(new BuildRow { Label = BuildLabel(one), Cost = PartCost.Sum(one.Parts, core.Rules) }); }
                    buildBp[id] = bp; buildRows[id] = rows;
                }, why => { });   // 取不到的这一座就不列，下次打开再取
            }
        }

        /// <summary>一栋是什么：设施写它的种类；外墙写几段墙、带几件攻击组件、几扇门。</summary>
        string BuildLabel(Blueprint one)
        {
            int walls = 0, arms = 0, doors = 0, other = 0; FacilityKind kind = FacilityKind.None; bool facility = false;
            foreach (var p in one.Parts)
            {
                if (p.Class == PartClass.Facility) { facility = true; kind = p.Kind; }
                else if (p.Class == PartClass.Wall) walls++;
                else if (p.Class == PartClass.Door) doors++;
                else if (p.Class == PartClass.Vehicle && VehicleSpec.IsArm(p.Vehicle)) arms++;
                else other++;
            }
            var sb = new StringBuilder();
            if (facility) sb.Append(kind == FacilityKind.None ? T("plain room", "空屋") : T(Facilities.Of(kind).Short, Facilities.Of(kind).ShortZh));
            else sb.Append(T("wall x", "外墙 ×")).Append(walls);
            if (arms > 0) sb.Append(T(" +weapons x", " ＋武器 ×")).Append(arms);
            if (doors > 0) sb.Append(T(" +door x", " ＋门 ×")).Append(doors);
            if (other > 0) sb.Append(T(" +parts x", " ＋机关 ×")).Append(other);
            return sb.ToString();
        }

        /// <summary>场上第 k 栋是什么（外墙，或哪种设施）。</summary>
        string BuiltName(int k)
        {
            var u = core.Terrain.Fort.Units[k];
            return u.Class == PartClass.Facility && u.Kind != FacilityKind.None ? T(Facilities.Of(u.Kind).Short, Facilities.Of(u.Kind).ShortZh) : u.Class == PartClass.Facility ? T("plain room", "空屋") : T("wall", "外墙");
        }

        string BuildCostText(int[] cost)
        {
            var sb = new StringBuilder();
            for (int m = 0; m < cost.Length; m++) if (cost[m] != 0) sb.Append(cost[m]).Append(' ').Append(MaterialZh(m)).Append("  ");
            return sb.Length == 0 ? T("free", "不花素材") : sb.ToString();
        }

        /// <summary>素材的叫法（TPL-R19：普通、高级、稀有；其余是首领部位材料，写它的名字）。</summary>
        string MaterialZh(int m)
        {
            if (m == MatchRuleSet.MatHide) return T("common", "普通素材");
            if (m == MatchRuleSet.MatCore) return T("advanced", "高级素材");
            if (m == MatchRuleSet.MatHeart) return T("rare", "稀有素材");
            return ShortMaterial(m);
        }

        bool BuildAffordable(int[] cost)
        {
            var have = core.BuildFunds;
            for (int m = 0; m < cost.Length; m++) if (cost[m] > (have != null && m < have.Length ? have[m] : 0)) return false;
            return true;
        }

        /// <summary>
        /// 鼠标在屏幕上方那一排建造按钮上（BuildHud：兑换、拆除、转向、放下、取消都画在界面坐标 70 至 132 这一条里）。
        /// 按下的那一帧 Update 先跑、OnGUI 后跑，hotControl 还是 0：不挡这一条的话，点按钮的同时会在按钮底下的地上放下或拆掉一栋（审查 S7）。
        /// </summary>
        static bool OnBuildBar(Mouse mouse) { return OnBuildBar(mouse.position.ReadValue()); }
        const float BuildBarHalf = 220f;   // 那一排按钮从屏幕正中往两边各占多宽（界面坐标）：最多三个 124 宽的加两条 14 的缝，是 400；“兑换建筑”“拆除建筑”两个是 ±166

        /// <summary>同上，屏幕上的一点（原点左下；触屏的手指也用它）。</summary>
        static bool OnBuildBar(Vector2 screen)
        {
            float s = Mathf.Max(1f, Screen.height / 720f), y = (Screen.height - screen.y) / s, x = screen.x / s - Screen.width / s * 0.5f;   // 换成界面坐标（OnGUI 的 GUI.matrix 同一个缩放），y 从上往下，x 从屏幕正中算
            return y >= 64f && y <= 138f && Mathf.Abs(x) <= BuildBarHalf;   // 只算按钮那一段：两边的地面照样指得到、放得下
        }

        /// <summary>
        /// 这一帧左键在地上按下了（放下、拆掉、摆机器人都用这一条）：不在上方那排建造按钮上、界面没有占着鼠标。
        /// 看“这一帧按下过”，不看“此刻按着”：按下和松开落在同一帧（触控板轻点、掉帧时）也算一次；点界面按钮的那一下是在前几帧按下的，不会算到地上。
        /// </summary>
        bool BuildClick(Mouse mouse) { return !touchUi && mouse != null && pressLanded && !OnBuildBar(mouse); }   // 按钮那一段里虚影不跟过去（停在原处）：点在那一段的空隙里不算放下，不在远处放一栋

        /// <summary>每帧（ReadInput 里，鼠标点算完以后）：H 开关面板，放置时 T 转向、左键放下。</summary>
        void BuildKeys(Keyboard kb, Mouse mouse)
        {
            if (!BuildOn) { if (buildPanel || buildPiece != null) BuildReset(); return; }
            if (kb != null && kb.hKey.wasPressedThisFrame && GUIUtility.keyboardControl == 0) BuildPanelToggle();   // 随时能开（TPL-R30）
            if (core.BuildSeq != buildSeqSeen)
            {
                buildSeqSeen = core.BuildSeq;
                buildMsg = core.BuildOk ? (core.BuildAction == Proto.BuildPlace ? T("placed: it takes ", "放下了：") + core.Rules.Pve.Build.Seconds.ToString("0") + T(" s to build", " 秒建成")
                                            : core.BuildAction == Proto.BuildRobot ? T("placed: it lands in ", "摆下了：") + core.Rules.Pve.Build.RobotSeconds.ToString("0") + T(" s", " 秒后落地")
                                            : T("taken down: materials returned", "拆掉了：素材退回仓库"))
                                        : T("refused: ", "没成：") + core.BuildReason;
            }
            // 鼠标移到上方那排建造按钮上（去点“放下”“拆掉”）：虚影、拆除指着的那一栋停在原处，不跟到按钮底下
            //（原来虚影跟过去，点“放下”放的是按钮底下那块地；放下以后虚影压在新放的上面，冒出“这里放不了：it overlaps a building that is already there”）
            if (!touchUi && mouse != null && OnBuildBar(mouse)) { aimGround = buildAimKept; aimGroundOk = buildAimKeptOk; }
            else { buildAimKept = aimGround; buildAimKeptOk = aimGroundOk; }
            if (buildDemolish) { DemolishKeys(mouse); return; }
            if (buildRobot >= 0)
            {
                buildGhost = null;
                buildWhy = aimGroundOk ? Simulation.CheckRobot(core.Rules, core.Terrain, core.Rules.Pods.PodUnitDefs[buildRobot], aimGround.X, aimGround.Z, core.Predicted.Pos, core.BuildFunds) : T("point at the ground", "把鼠标指到地面上");
                if ((BuildClick(mouse) || buildPlaceTap) && aimGroundOk && buildWhy == null) { int n = core.WriteBuildRobot(gearBuf, buildRobot, aimGround.X, aimGround.Z); NetSend(gearBuf, n); }
                buildPlaceTap = false;
                return;
            }
            if (buildPiece == null) { buildGhost = null; buildPlaceTap = false; return; }
            if (kb != null && kb.tKey.wasPressedThisFrame && !Driving) buildTurn = (buildTurn + 1) & 3;
            if (!aimGroundOk) { buildGhost = null; buildWhy = T("point at the ground", "把鼠标指到地面上"); ghostPiece = null; }
            else if (GhostStale()) buildWhy = BuiltFort.Check(core.Rules, core.Terrain, core.FortLayout, null, buildPiece, aimGround.X, aimGround.Z, buildTurn, core.Predicted.Pos, core.BuildFunds, out buildGhost);
            if ((BuildClick(mouse) || buildPlaceTap) && buildGhost != null && buildWhy == null)
            {
                int n = core.WriteBuildPlace(gearBuf, buildFort, buildIndex, aimGround.X, aimGround.Z, buildTurn); NetSend(gearBuf, n);
                // 放了一栋以后留在放置状态：接着放同一种（外墙常常要连着放几段）；H 取消
            }
            buildPlaceTap = false;
        }

        // 虚影放不放得下只在有东西变了的时候重算（审查 12-17 第三节“放置虚影每帧对整座堡垒做检查”）：
        // 这一栋、指的地面点、转向、场上那一座（FortLayoutSeq）、地形（Version）、能花的素材（SFunds 每次换一份新的）、自己挪了 0.25 米以上
        Blueprint ghostPiece; Vec2 ghostAim, ghostFrom; int ghostTurn, ghostLayoutSeq, ghostTerrainVersion; int[] ghostFunds;
        const float GhostMoveEps = 0.25f;

        bool GhostStale()
        {
            var from = core.Predicted.Pos;
            if (ghostPiece == buildPiece && ghostAim.X == aimGround.X && ghostAim.Z == aimGround.Z && ghostTurn == buildTurn && ghostLayoutSeq == core.FortLayoutSeq
                && ghostTerrainVersion == core.Terrain.Version && ghostFunds == core.BuildFunds && Vec2.DistSq(ghostFrom, from) < GhostMoveEps * GhostMoveEps) return false;
            ghostPiece = buildPiece; ghostAim = aimGround; ghostTurn = buildTurn; ghostLayoutSeq = core.FortLayoutSeq; ghostTerrainVersion = core.Terrain.Version; ghostFunds = core.BuildFunds; ghostFrom = from;
            return true;
        }

        /// <summary>拆除状态的每一帧：鼠标（触屏：自己面前）指着哪一栋；左键或“拆掉这一栋”就拆。</summary>
        void DemolishKeys(Mouse mouse)
        {
            var t = core.Terrain; buildTarget = -1;
            if (aimGroundOk && t.HasFort && t.Fort != null)
            {
                float best = 1.5f * 1.5f;   // 没指在建筑上：离得最近、不超过 1.5 米的那一栋也算
                for (int k = 0; k < t.FortBuildings; k++)
                {
                    if (!t.FortBuildingAlive(k)) continue;
                    var u = t.Fort.Units[k];
                    float dx = Mathf.Max(0f, Mathf.Max(u.Min.X - aimGround.X, aimGround.X - u.Max.X)), dz = Mathf.Max(0f, Mathf.Max(u.Min.Z - aimGround.Z, aimGround.Z - u.Max.Z));
                    float d = dx * dx + dz * dz;
                    if (d < best || (d == 0f && buildTarget < 0)) { best = d; buildTarget = k; }
                }
            }
            if ((BuildClick(mouse) || buildRemoveTap) && buildTarget >= 0)
            {
                int n = core.WriteBuildRemove(gearBuf, buildTarget); NetSend(gearBuf, n);
                // 拆了一栋以后留在拆除状态，可以接着拆；点“取消”退出
            }
            buildRemoveTap = false;
        }

        /// <summary>虚影：这一栋新放的每块零件，绿的放得下、红的放不下。拆除状态：指着的那一栋罩一层红。</summary>
        void RenderBuildGhost()
        {
            if (BuildOn && buildDemolish && buildTarget >= 0 && core.FortLayout != null && core.Terrain.Fort != null && core.Terrain.Fort.UnitOfSolid.Length == core.FortLayout.Parts.Length)
            {
                for (int i = 0; i < core.FortLayout.Parts.Length; i++)
                    if (core.Terrain.Fort.UnitOfSolid[i] == buildTarget) view.DrawBuildGhost(core.FortLayout.Parts[i], false, 1.04f);
                return;
            }
            if (BuildOn && buildRobot >= 0 && aimGroundOk)
            {
                // 机器人的虚影（占位）：一个和它差不多大的方块，立在它要落的地方
                float rr = core.Rules.Units[core.Rules.Pods.PodUnitDefs[buildRobot]].Radius, gy = core.Terrain.FieldHeight(aimGround.X, aimGround.Z);
                view.DrawBuildGhost(new BlueprintPart { Pos = new Vec3(aimGround.X, gy + 0.9f, aimGround.Z), Half = new Vec3(rr, 0.9f, rr) }, buildWhy == null);
                return;
            }
            if (!BuildPlacing || buildGhost == null || buildGhost.Result == null) return;
            for (int i = 0; i < buildGhost.Result.Parts.Length; i++)
                if (buildGhost.OldIndex[i] < 0) view.DrawBuildGhost(buildGhost.Result.Parts[i], buildWhy == null);
        }

        /// <summary>
        /// 放置、拆除时上方那一排按钮的第 i 个（共 n 个，从中间往两边排）。
        /// TPL-R61“甲”：有鼠标时左键就是放下、拆掉，“放下”“拆掉这一栋”只在触屏上有——鼠标去点按钮时虚影总会跟到按钮附近，放下的就不是摆好的地方。
        /// </summary>
        static Rect BarButton(float w, int i, int n) { const float bw = 124f, gap = 14f; float x0 = w * 0.5f - (n * bw + (n - 1) * gap) * 0.5f; return new Rect(x0 + i * (bw + gap), 92f, bw, 40f); }

        /// <summary>顶部正中那一块下面有没有“兑换建筑”“拆除建筑”（或“摆机器人”）那一排按钮：指挥室的提示接在它下面（P0cApp.Menu.cs）。</summary>
        bool BuildButtonsShown { get { return BuildOn && !buildDemolish && !buildPanel && !gearOpen; } }

        void BuildHud(float w, float h)
        {
            if (!BuildOn) return;
            // 放置、拆除时的按钮是半透明的：压在虚影上面时两样都看得见（TPL-R31“至少应该能看到半透明的按钮”）
            var solid = GUI.color; var faint = new Color(1f, 1f, 1f, 0.72f);
            if (buildDemolish)
            {
                int n = touchUi ? 2 : 1, i = 0;
                GUI.color = faint;
                if (touchUi && GUI.Button(BarButton(w, i++, n), T("take it down", "拆掉这一栋"))) buildRemoveTap = true;
                if (GUI.Button(BarButton(w, i++, n), T("cancel", "取消"))) { buildDemolish = false; buildTarget = -1; GUI.color = solid; return; }
                GUI.color = solid;
                string what = buildTarget < 0 ? T("point at a building", "指着要拆的那一栋") : "#" + (buildTarget + 1) + "  " + BuiltName(buildTarget)
                    + (touchUi ? T(": press the button (materials come back)", "：点“拆掉这一栋”（素材全退）") : T(": click it (materials come back)", "：点它就拆（素材全退）"));
                GUI.Label(new Rect(w * 0.5f - 330f, 136f, 660f, 22f), what, small);
                if (buildMsg.Length > 0) GUI.Label(new Rect(w * 0.5f - 330f, 158f, 660f, 22f), buildMsg, small);
                // 鼠标旁边的拆除标记（占位：一个红叉，图标等美术）
                var ms = Mouse.current;
                if (!touchUi && ms != null) { var mp = ms.position.ReadValue(); float uiScale = Screen.width / w; var old = GUI.color; GUI.color = new Color(1f, 0.25f, 0.2f); GUI.Label(new Rect(mp.x / uiScale + 14f, (Screen.height - mp.y) / uiScale + 8f, 60f, 28f), T("X", "✕ 拆"), big); GUI.color = old; }
                return;
            }
            if (buildPiece != null || buildRobot >= 0)
            {
                // 放置时的按钮（占位：是字，图标等美术）：转向（机器人没有）、放下（只在触屏）、取消
                int n = (buildPiece != null ? 1 : 0) + (touchUi ? 1 : 0) + 1, i = 0;
                GUI.color = faint;
                if (buildPiece != null && GUI.Button(BarButton(w, i++, n), T("turn", "转向"))) buildTurn = (buildTurn + 1) & 3;
                if (touchUi && GUI.Button(BarButton(w, i++, n), T("place", "放下"))) buildPlaceTap = true;
                if (GUI.Button(BarButton(w, i++, n), T("cancel", "取消"))) { buildPiece = null; buildGhost = null; buildRobot = -1; GUI.color = solid; return; }
                GUI.color = solid;
                string cost = buildRobot >= 0 ? BuildCostText(Simulation.RobotCost(core.Rules)) : buildGhost != null && buildGhost.Pay != null ? BuildCostText(buildGhost.Pay) : "";
                GUI.Label(new Rect(w * 0.5f - 330f, 136f, 660f, 22f), (touchUi ? T("walk to move it, then press place  ", "走位来摆，点“放下”  ") : T("it follows the mouse; left click places it  ", "虚影跟着鼠标，左键放下  ")) + cost, small);
                if (buildWhy != null) GUI.Label(new Rect(w * 0.5f - 330f, 158f, 660f, 22f), T("cannot place here: ", "这里放不了：") + buildWhy, small);
                if (buildMsg.Length > 0) GUI.Label(new Rect(w * 0.5f - 330f, 180f, 660f, 22f), buildMsg, small);
                return;
            }
            if (!buildPanel)
            {
                // 两个按钮一直在屏幕上，随时能点（TPL-R30、R31）：兑换建筑、拆除建筑
                if (gearOpen) return;
                // 接在顶部正中那一块下面、不比那一列宽（Unity 查看 r564：Game 视图窄的时候夹在左上、右上两块面板中间被压着）
                float by = topColumnBottom + 4f, bw = Mathf.Min(160f, (TopColumnW(w) - 12f) * 0.5f);
                if (!BuildForts) { if (GUI.Button(new Rect(w * 0.5f - bw * 0.5f, by, bw, 34f), T("robots", "摆机器人"))) BuildPanelToggle(); return; }   // 别的 PvE 对局：只有机器人
                if (GUI.Button(new Rect(w * 0.5f - bw - 6f, by, bw, 34f), T("build", "兑换建筑"))) BuildPanelToggle();
                if (GUI.Button(new Rect(w * 0.5f + 6f, by, bw, 34f), T("take down", "拆除建筑"))) { buildDemolish = true; buildTarget = -1; buildMsg = ""; }
                return;
            }
            var r = new Rect(w * 0.5f - 280f, 90f, 560f, Mathf.Min(520f, h - 170f));
            GUILayout.BeginArea(r, boxStyle);
            GUILayout.Label(BuildForts ? T("exchange a building (paid from your warehouse; " + core.Rules.Pve.Build.Seconds.ToString("0") + " s to build)", "兑换建筑（从你的仓库扣；放下后 " + core.Rules.Pve.Build.Seconds.ToString("0") + " 秒建成）") : T("place robots (paid from your warehouse)", "摆机器人（从你的仓库扣）"), big);
            var have = core.BuildFunds; var fs = new StringBuilder(T("you can spend: ", "能花的素材："));
            if (have != null) for (int m = 0; m < have.Length; m++) if (m == MatchRuleSet.MatHide || m == MatchRuleSet.MatCore || m == MatchRuleSet.MatHeart) fs.Append(MaterialZh(m)).Append(' ').Append(have[m]).Append("  ");
            GUILayout.Label(fs.ToString(), small);
            GUILayout.Label(buildMsg.Length > 0 ? buildMsg : " ", small);   // 这一行一直占着：有没有话，下面的按钮都不挪位置
            buildScroll = GUILayout.BeginScrollView(buildScroll);
            if (pveForts != null && BuildForts)
                foreach (var f in pveForts)
                {
                    List<BuildRow> rows;
                    GUILayout.Label(f[1] + "  (" + f[0].Substring(0, 6) + ")", big);
                    if (!buildRows.TryGetValue(f[0], out rows)) { GUILayout.Label(T("loading...", "正在取……"), small); continue; }
                    for (int k = 0; k < rows.Count; k++)
                    {
                        GUILayout.BeginHorizontal();
                        GUILayout.Label(rows[k].Label, GUILayout.Width(200));
                        GUILayout.Label(BuildCostText(rows[k].Cost) + (BuildAffordable(rows[k].Cost) ? "" : T("(not enough)", "（不够）")), small, GUILayout.Width(230));
                        if (GUILayout.Button(T("place", "放置"), GUILayout.Width(70), GUILayout.Height(30)))
                        {
                            buildFort = f[0]; buildIndex = k; buildPiece = BuildPiece.Of(buildBp[f[0]], k); buildTurn = 0; buildRobot = -1; buildPanel = false;
                        }
                        GUILayout.EndHorizontal();
                    }
                }
            // 机器人（5e，TPL-R32、R33）：现有的两种占位机器人，用虚影摆，5 秒后落地；名额满了挤掉最早的一台（它的素材全退）
            if (core.Rules.Factions[core.Rules.Pve.Defenders].HasPods)
            {
                var rc = Simulation.RobotCost(core.Rules);
                GUILayout.Label(T("robots (land after ", "机器人（摆下后 ") + core.Rules.Pve.Build.RobotSeconds.ToString("0") + T(" s; at most ", " 秒落地；最多 ") + core.Rules.Pods.TotalUnits + T(")", " 台，满了挤掉最早的一台）"), big);
                for (int k = 0; k < core.Rules.Pods.PodUnitDefs.Length; k++)
                {
                    int unit = core.Rules.Pods.PodUnitDefs[k];
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(unit == MatchRuleSet.UnitRobotMelee ? T("melee robot", "近战机器人") : unit == MatchRuleSet.UnitRobotRanged ? T("ranged robot", "远程机器人") : core.Rules.Units[unit].Name, GUILayout.Width(200));
                    GUILayout.Label(BuildCostText(rc) + (BuildAffordable(rc) ? "" : T("(not enough)", "（不够）")), small, GUILayout.Width(230));
                    if (GUILayout.Button(T("place", "放置"), GUILayout.Width(70), GUILayout.Height(30))) { buildRobot = k; buildPiece = null; buildPanel = false; }
                    GUILayout.EndHorizontal();
                }
            }
            GUILayout.EndScrollView();
            if (GUILayout.Button(T("close", "关闭"), GUILayout.Height(34))) buildPanel = false;
            GUILayout.EndArea();
        }
    }
}
