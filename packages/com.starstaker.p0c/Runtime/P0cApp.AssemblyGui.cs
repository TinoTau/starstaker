// 拼装台的界面（P0cApp.Assembly.cs；TPL-R170、R171 按钮为主、触屏和手柄都能用，不靠快捷键）：
// 底部（技能栏上面）两排零件库；左边一列：三个轴的旋转键（45 度、5 度）、手的位置（推远、拉近、举高、放低）、拼上、拿下来、放下、撤销、清空、保存；
// 顶上一条：手上是什么、会不会拼上、这辆车还缺什么、服务器说的话。在看别人拼时只在顶上写“在看谁拼”。按钮上写着手柄的键。
using StarStaker.Sim;
using StarStaker.Sim.Net;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        /// <summary>“打开存过的”那一块：自己存过的载具一行一个，点一个就换到台子上。</summary>
        void AsmListPanel(float w, float h)
        {
            var box = new Rect(Mathf.Max(272f, w * 0.5f - 200f), 140f, 400f, Mathf.Min(h - 420f, 40f + 40f * Mathf.Max(1, asmList.Count)));
            Panel(box);
            float y = box.y + 8f;
            if (asmListMsg.Length > 0) { GUI.Label(new Rect(box.x + 10f, y, box.width - 20f, 24f), asmListMsg, ink); return; }
            foreach (var row in asmList)
            {
                if (y + 36f > box.yMax) break;
                if (DeskButton(new Rect(box.x + 10f, y, box.width - 20f, 34f), row[1] + (row.Length > 2 && row[2] == "incomplete" ? T("  (not valid)", "（不合规）") : ""), Color.white)) AsmOpen(row[0], row[1]);
                y += 38f;
            }
        }

        // 零件库里每一件的中文名（和 VehicleEditor.Catalogue 一一对应）
        static readonly string[] AsmPieceZh = { "方块", "平板", "长条", "驾驶座", "轮子", "腿", "履带", "浮空器", "转动关节", "伸缩", "摆动", "火炮", "激光炮", "锯片", "铁笼", "火箭", "风扇" };
        static readonly string[] AsmPieceEn = { "block", "plate", "beam", "seat", "wheel", "leg", "track", "hover", "hinge", "slider", "swing", "cannon", "laser", "saw", "cage", "rocket", "fan" };
        /// <summary>走法（VehicleSpec.Move）的中文名。</summary>
        string AsmMoveName(VehicleKind k)
        {
            int i = k == VehicleKind.Wheel ? 4 : k == VehicleKind.Leg ? 5 : k == VehicleKind.Track ? 6 : k == VehicleKind.Hover ? 7 : -1;
            return i >= 0 ? AsmPieceName(i) : k.ToString().ToLowerInvariant();
        }
        string AsmPieceName(int k) { return k >= 0 && k < AsmPieceZh.Length ? T(AsmPieceEn[k], AsmPieceZh[k]) : VehicleEditor.Catalogue[k].Name; }

        void AssemblyHud(float w, float h)
        {
            if (asmTesting && !InStation && core.Rules != null && core.Rules.Yard.Enabled)
            {
                var tip = new Rect(w * 0.5f - 330f, 56f, 660f, 30f); Panel(tip);
                GUI.Label(tip, AsmDriving ? T("driving your vehicle: hold back (S) and jump to get out; leave (top right) goes back to the proving ground", "在开你拼的车：按住后退（S）再跳就下车；右上 leave 回蓝图试验场")
                    : T("your vehicle is under the yellow marker (about 20 m south): walk up and jump beside it to get in", "你拼的车在黄色标记那里（出生点南边约 20 米）：走到车旁跳一下就上车"), inkCentre);
                return;
            }
            if (core.Rules == null) return;
            if (!AssemblyPad.Possible(core.Rules))
            {
                if (AsmDriving && phase == Phase.Playing && DeskButton(new Rect(KeysLeft(w) - 110f, h * 0.5f - 60f, 100f, 36f), T("GET OUT", "下车"), Color.white)) exitCarUntil = Time.unscaledTime + 0.2f;   // 对局里、试验场里开着车也有
                return;
            }
            if (core.AsmMode == Proto.AsmNone)
            {
                // 游历里随时随地拼（STN-R93.4“屏幕上一个‘拼装’键”）：在右边那一列功能键的左边；按一下就在脚前的空地上开始拼。手柄是小键（View）
                // 放在右边那一列功能键的左边、偏上（Unity 查看 r573：原来和“拖框、双击”那行字叠着）；开着别的面板时不画
                // 整列再往下挪（Unity 查看 r574：上半截被右上角的“build a vehicle”压住）：拼装（开着车时是下车）一格，下面一排拉远、拉近
                bool panels = AnyPanelOpen;
                float y0 = h * 0.5f - 80f;
                if (FieldAssemblyShown && !panels && DeskButton(new Rect(KeysLeft(w) - 110f, y0, 100f, 40f), T("ASSEMBLE", "拼装") + (Pad != null ? "  View" : ""), new Color(0.82f, 0.9f, 1f))) AssemblyToggle();
                // 游历里俯视镜头拉远、拉近（STN-R94.2 最远 6 倍）：滚轮之外屏幕上也有（触屏没有滚轮；Unity 编辑器里滚轮可能被 Game 视图自己的缩放吃掉）
                if (TopPullAllowed && core.Entity >= 0 && !panels)
                {
                    if (DeskButton(new Rect(KeysLeft(w) - 110f, y0 + 46f, 48f, 34f), T("far", "拉远"), Color.white)) TopPullWheel(-1f);
                    if (DeskButton(new Rect(KeysLeft(w) - 58f, y0 + 46f, 48f, 34f), T("near", "拉近"), Color.white)) TopPullWheel(1f);
                }
                // 开着车：屏幕上的“下车”（等于按住后退再跳，ARC-R95）
                if (AsmDriving && phase == Phase.Playing && DeskButton(new Rect(KeysLeft(w) - 110f, y0, 100f, 36f), T("GET OUT", "下车"), Color.white)) exitCarUntil = Time.unscaledTime + 0.2f;
                return;
            }
            if (core.AsmMode == Proto.AsmWatch)
            {
                var top = new Rect(w * 0.5f - 230f, 56f, 460f, 30f); Panel(top);
                GUI.Label(top, T("watching ", "在看 ") + (core.NameOf(core.AsmOwner) ?? "#" + core.AsmOwner) + T(" assemble (", " 拼（") + core.AsmDraft.Parts.Count + T(" parts)", " 件）"), inkCentre);
                return;
            }
            bool pad = Pad != null;
            // 顶上：手上是什么、拼不拼得上、还缺什么、服务器说的话
            bool perf = asmSpec != null && asmSpec.Valid;
            var bar = new Rect(w * 0.5f - 330f, 52f, 660f, perf ? 82f : 58f); Panel(bar);
            string where = T("  (hand " + asmUp.ToString("0.00") + " m up, " + asmOut.ToString("0.0") + " m out)", "（手高 " + asmUp.ToString("0.00") + " 米、伸出 " + asmOut.ToString("0.0") + " 米）");   // 俯视看不出高低（Unity 查看 r573）
            string hand = asmPiece >= 0 ? T("holding: ", "举着：") + AsmPieceName(asmPiece) + "  " + Mathf.RoundToInt(asmYaw) + "° / " + Mathf.RoundToInt(asmPitch) + "° / " + Mathf.RoundToInt(asmRoll) + "°   " + (asmFits ? T("it will stick where the ghost is", "会拼在半透明的那个位置") : T("too far: bring your hand close to a part", "离零件太远：把手靠近一件零件")) + where
                : asmLift >= 0 ? T("hand on a part: TAKE OFF lifts it back into your hand", "手对着一件零件：“拿下来”就回到手上重举") : T("pick a part from the library below", "从下面的零件库挑一件举起来");
            GUI.Label(new Rect(bar.x + 10f, bar.y + 4f, bar.width - 20f, 24f), hand, ink);
            string state = asmMsg.Length > 0 ? asmMsg : asmSpec != null && asmSpec.Valid ? (InStation ? T("ready to drive: SAVE, then the test rig at the far end", "能开了：保存，再到房间另一头的试验台试开") : T("ready to drive: GET IN AND DRIVE (paid from your warehouse now)", "能开了：上车开走（这时从仓库扣素材）")) : asmSpec != null && asmSpec.Problems.Count > 0 ? T("still missing: ", "还差：") + AsmProblem(asmSpec.Problems[0]) : "";
            GUI.Label(new Rect(bar.x + 10f, bar.y + 30f, bar.width - 20f, 24f), state, ink);   // 用深色的字（Unity 查看 r567：small 的淡字看不清）
            // 能开的时候：性能（原来编辑器右边那几行，缩成一行；在顶上那一块里面，Unity 查看 r569：原来写在框外、和左边的标题挤在一起）
            if (perf)
                GUI.Label(new Rect(bar.x + 10f, bar.y + 56f, bar.width - 20f, 22f), T("moves on ", "走法 ") + AsmMoveName(asmSpec.Move) + T("   speed ", "   速度 ") + asmSpec.Speed.ToString("0.0") + " m/s" + T("   mass ", "   重 ") + asmSpec.Mass.ToString("0.0") + " t" + T("   load ", "   载重 ") + (asmSpec.Load * 100f).ToString("0") + "%" + T("   shield ", "   护盾 ") + asmSpec.MaxShield.ToString("0"), ink);   // 深色的字（Unity 查看 r570：small 的淡字看不清）

            // 左边一列（行高跟着画面高矮变：最下面一行在底部护盾条上面，小窗口里也放得下；Unity 查看 r567：原来“不拼了”被护盾条压住一半）
            float lx = 14f, y = 140f, bh = Mathf.Clamp((h - 364f) / 11f, 22f, 34f), cw = 58f, gap = 4f;
            GUI.Label(new Rect(lx, y, 260f, 20f), T("turn (45° / fine 5°)", "转（45 度 / 微调 5 度）") + (pad ? T("  pad: D-pad, LB RB, hold LT", "  手柄：十字键、LB RB，按住 LT 微调") : ""), small); y += 20f;
            string[] axes = { T("yaw", "左右"), T("pitch", "前后"), T("roll", "侧翻") };
            for (int a = 0; a < 3; a++)
            {
                GUI.Label(new Rect(lx, y + bh * 0.5f - 10f, 40f, 20f), axes[a], ink);
                if (DeskButton(new Rect(lx + 40f, y, cw, bh), "-45", Color.white)) AsmTurn(a, false, true);
                if (DeskButton(new Rect(lx + 40f + cw, y, cw - 10f, bh), "-5", Color.white)) AsmTurn(a, true, true);
                if (DeskButton(new Rect(lx + 30f + cw * 2f, y, cw - 10f, bh), "+5", Color.white)) AsmTurn(a, true, false);
                if (DeskButton(new Rect(lx + 20f + cw * 3f, y, cw, bh), "+45", Color.white)) AsmTurn(a, false, false);
                y += bh + gap;
            }
            GUI.Label(new Rect(lx, y, 260f, 20f), T("hand", "手的位置") + (pad ? T("  pad: right stick", "  手柄：右摇杆") : ""), small); y += 20f;
            if (DeskButton(new Rect(lx, y, 59f, bh), T("further", "推远"), Color.white)) AsmMoveHand(0.25f, 0f);
            if (DeskButton(new Rect(lx + 61f, y, 59f, bh), T("closer", "拉近"), Color.white)) AsmMoveHand(-0.25f, 0f);
            if (DeskButton(new Rect(lx + 124f, y, 59f, bh), T("higher", "举高"), Color.white)) AsmMoveHand(0f, 0.25f);
            if (DeskButton(new Rect(lx + 185f, y, 59f, bh), T("lower", "放低"), Color.white)) AsmMoveHand(0f, -0.25f);
            y += bh + gap;
            // 机构（转动关节、伸缩、摆动）：开着时转多少、伸多少（ARC-R270）；手上不是机构时灰着
            float lo, hi; bool mech = asmPiece >= 0 && VehicleEditor.TravelRange(VehicleEditor.Catalogue[asmPiece].Kind, out lo, out hi);
            GUI.enabled = mech;
            if (DeskButton(new Rect(lx, y, 70f, bh), T("travel -", "行程 -"), Color.white)) AsmChangeTravel(-1);
            GUI.Label(new Rect(lx + 74f, y + bh * 0.5f - 11f, 96f, 22f), mech ? (VehicleEditor.Catalogue[asmPiece].Kind == VehicleKind.Slider ? asmTravel.ToString("0.00") + " m" : asmTravel.ToString("0") + "°") : "", inkCentre);
            if (DeskButton(new Rect(lx + 174f, y, 70f, bh), T("travel +", "行程 +"), Color.white)) AsmChangeTravel(1);
            GUI.enabled = true;
            y += bh + gap + 4f;
            string ok = asmPiece >= 0 ? T("STICK IT ON", "拼上") : T("TAKE OFF", "拿下来");
            if (DeskButton(new Rect(lx, y, 244f, bh + 6f), ok + (pad ? "  ×" : ""), asmPiece >= 0 ? (asmFits ? new Color(0.75f, 0.95f, 0.78f) : new Color(0.85f, 0.85f, 0.85f)) : new Color(0.82f, 0.9f, 1f))) AsmConfirm();
            y += bh + 6f + gap;
            if (DeskButton(new Rect(lx, y, 80f, bh), T("put down", "放下"), Color.white)) AsmDrop();
            if (DeskButton(new Rect(lx + 82f, y, 80f, bh), T("undo", "撤销") + (pad ? " □" : ""), Color.white)) AsmUndoStep();
            if (DeskButton(new Rect(lx + 164f, y, 80f, bh), T("clear", "清空"), new Color(1f, 0.85f, 0.8f))) AsmClear();
            y += bh + gap;
            GUI.enabled = !asmBusy;
            if (DeskButton(new Rect(lx, y, 120f, bh), T("SAVE", "保存"), new Color(0.98f, 0.9f, 0.6f))) AsmSave(null);
            GUI.enabled = true;
            if (DeskButton(new Rect(lx + 124f, y, 120f, bh), T("open saved", "打开存过的"), Color.white)) AsmOpenList();
            y += bh + gap;
            AssemblySpot here;
            if (AsmSpot(out here) && !here.Lab)
            {
                // 游历里：合规了就能开（STN-R93.3）——上车开走，这时才按价钱表从仓库一次扣（STN-R93.2）
                GUI.enabled = asmSpec != null && asmSpec.Valid;
                if (DeskButton(new Rect(lx, y, 244f, bh + 6f), T("GET IN AND DRIVE (space)", "上车开走（空格）") + (Pad != null ? "  View" : ""), new Color(0.75f, 0.95f, 0.78f))) AsmBoard();
                GUI.enabled = true;
                y += bh + 6f + gap;
            }
            GUI.Label(new Rect(lx, y + bh * 0.5f - 11f, 40f, 22f), T("name", "名字"), ink);
            asmName = VehicleEditor.SafeName(GUI.TextField(new Rect(lx + 44f, y, 200f, bh), asmName, 24));
            y += bh + gap;
            if (DeskButton(new Rect(lx, y, 244f, bh), T("stop assembling", "不拼了") + (pad ? "  ○" : touchUi ? "" : "  G"), Color.white)) AssemblyToggle();

            // 底部两排零件库（技能栏上面）：在左边那一列和右边功能键中间
            int n = VehicleEditor.Catalogue.Length, perRow = (n + 1) / 2;
            float left = lx + 258f, room = Mathf.Max(200f, KeysLeft(w) - left), bw = Mathf.Min(92f, room / perRow), x0 = left + (room - bw * perRow) * 0.5f;
            for (int k = 0; k < n; k++)
            {
                var r = new Rect(x0 + (k % perRow) * bw, h - 262f + (k / perRow) * 46f, bw - 4f, 42f);
                if (DeskButton(r, AsmPieceName(k), asmPiece == k ? new Color(0.98f, 0.85f, 0.45f) : Color.white)) AsmPick(k);
            }
            if (asmOpenList) AsmListPanel(w, h);   // 最后画：在左边那一列和零件库上面（Unity 查看 r569：原来被左边的按钮压着）
        }
    }
}
