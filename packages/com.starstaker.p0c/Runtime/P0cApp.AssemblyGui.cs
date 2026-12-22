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
        /// <summary>左边那一列和右边功能键中间，不压住它们。</summary>
        Rect AsmListBox(float w, float h) { return new Rect(274f, 174f, Mathf.Clamp(KeysLeft(w) - 282f, 180f, 400f), Mathf.Clamp(20f + 38f * Mathf.Max(1, asmList.Count), 60f, h - 350f)); }

        /// <summary>列表那一块：“打开存过的”、挂哪张关卡、绑哪个外观（asmListOf）一行一个，点一个就用它；一页放不下时最后一行是翻页。</summary>
        void AsmListPanel(float w, float h)
        {
            var box = AsmListBox(w, h);
            Panel(box);
            float y = box.y + 8f;
            if (asmListMsg.Length > 0) { GUI.Label(new Rect(box.x + 10f, y, box.width - 20f, 24f), asmListMsg, ink); return; }
            int fits = Mathf.Max(1, (int)((box.height - 12f) / 38f)), rows = asmList.Count <= fits ? fits : Mathf.Max(1, fits - 1), pages = (asmList.Count + rows - 1) / rows;
            for (int i = asmListPage * rows; i < asmList.Count && i < (asmListPage + 1) * rows; i++, y += 38f)
            {
                var row = asmList[i];
                if (ClayButton(new Rect(box.x + 10f, y, box.width - 20f, 34f), row[1] + (row.Length > 2 && row[2] == "incomplete" ? T("  (not valid)", "（不合规）") : ""))) { AsmListPick(row); return; }
            }
            if (pages > 1 && ClayButton(new Rect(box.x + 10f, y, box.width - 20f, 34f), T("next page  ", "下一页  ") + (asmListPage + 1) + "/" + pages)) asmListPage = (asmListPage + 1) % pages;
        }

        float asmColumnEnd;   // 左边那一列画到哪（上一次画的）

        /// <summary>“拉远”“拉近”两个按钮并排（first 是左边那个；中间空 4）：俯视镜头。</summary>
        void FarNearButtons(Rect first)
        {
            if (ClayButton(first, T("far", "拉远"))) TopPullWheel(-1f);
            if (ClayButton(new Rect(first.xMax + 4f, first.y, first.width, first.height), T("near", "拉近"))) TopPullWheel(1f);
        }

        /// <summary>开着车：屏幕上的“下车”（等于按住后退再跳，ARC-R95）。</summary>
        void GetOutButton(float w, float y) { if (AsmDriving && phase == Phase.Playing && ClayButton(new Rect(KeysLeft(w) - 110f, y, 100f, 36f), T("GET OUT", "下车"))) exitCarUntil = Time.unscaledTime + 0.2f; }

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
                GetOutButton(w, h * 0.5f - 60f);   // 对局里、试验场里开着车也有
                return;
            }
            if (core.AsmMode == Proto.AsmNone)
            {
                // 游历里随时随地拼（STN-R93.4“屏幕上一个‘拼装’键”）：在右边那一列功能键的左边；按一下就在脚前的空地上开始拼。手柄是小键（View）
                // 放在右边那一列功能键的左边、偏上（Unity 查看 r573：原来和“拖框、双击”那行字叠着）；开着别的面板时不画
                // 整列再往下挪（Unity 查看 r574：上半截被右上角的“build a vehicle”压住）：拼装（开着车时是下车）一格，下面一排拉远、拉近
                bool panels = AnyPanelOpen;
                LooseHud(w, h);   // 身边的、抬着的没粘地的建筑（P0cApp.Loose.cs）
                if (LooseCarrying) return;
                float y0 = h * 0.5f - 80f;
                if (FieldAssemblyShown && !panels && ClayButton(new Rect(KeysLeft(w) - 110f, y0, 100f, 40f), T("ASSEMBLE", "拼装") + (Pad != null ? "  View" : ""), ClayCool)) AssemblyToggle();
                // 游历里俯视镜头拉远、拉近（STN-R94.2 最远 6 倍）：滚轮之外屏幕上也有（触屏没有滚轮；Unity 编辑器里滚轮可能被 Game 视图自己的缩放吃掉）
                if (TopPullAllowed && core.Entity >= 0 && !panels)
                {
                    FarNearButtons(new Rect(KeysLeft(w) - 110f, y0 + 46f, 48f, 34f));
                }
                GetOutButton(w, y0);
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
            string figures = AsmFigures();
            float bw0 = Mathf.Min(660f, w - 20f);   // 画面窄时不出框
            var bar = new Rect((w - bw0) * 0.5f, 52f, bw0, 82f); Panel(bar);   // 总是三行高：下面的按钮不上下跳
            string where = T("  (hand " + asmUp.ToString("0.0#") + " m up)", "（手高 " + asmUp.ToString("0.0#") + " 米）");   // 俯视看不出高低（Unity 查看 r573）；伸出多远看得见，不写（缩小以后写几十米反而糊涂）
            string hand = AsmFurnishing ? AsmFurnitureLine() : asmPiece >= 0 ? T("holding: ", "举着：") + AsmPieceName(asmPiece) + "  " + Mathf.RoundToInt(asmYaw) + "° / " + Mathf.RoundToInt(asmPitch) + "° / " + Mathf.RoundToInt(asmRoll) + "°   " + (asmBuried ? T("something is already there", "这里已经有一件了") : asmFits ? T("it will go where the ghost is", "会拼在半透明的那个位置") : T("too far: tap a part to bring your hand there", "离零件太远：点一下要粘的零件")) + where
                : asmLift >= 0 ? T("part picked (lit up): TAKE OFF lifts it back into your hand", "选中了一件（亮着的那件）：“拿下来”就回到手上重举") : T("pick a part from the library below; to take one off, tap it on the screen", "从下面的零件库挑一件举起来；要拿下一件，在画面上点它");
            GUI.Label(new Rect(bar.x + 10f, bar.y + 4f, bar.width - 20f, 24f), hand, ink);
            GUI.Label(new Rect(bar.x + 10f, bar.y + 30f, bar.width - 20f, 24f), AsmState(), ink);   // 用深色的字（Unity 查看 r567：small 的淡字看不清）
            // 第三行：性能、几段墙几座设施（在顶上那一块里面，Unity 查看 r569：原来写在框外、和左边的标题挤在一起）
            if (figures.Length > 0) GUI.Label(new Rect(bar.x + 10f, bar.y + 56f, bar.width - 20f, 22f), figures, ink);
            // 拼哪一种（STN-R126.3 第 2 条）：只有蓝图试验场的台子上能换
            AssemblySpot here;
            bool lab = AsmSpot(out here) && here.Lab;
            if (lab || LooseMayBuild)   // 产区里能建的人也能换（STN-R126.2）
            {
                float kx = Mathf.Max(276f, w * 0.5f - 104f);   // 在左边那一列右边
                if (ClayButton(new Rect(kx, bar.yMax + 4f, 100f, 28f), T("VEHICLE", "载具"), !AsmFortress)) AsmSwitch(AssemblyKind.Vehicle);
                if (ClayButton(new Rect(kx + 108f, bar.yMax + 4f, 100f, 28f), T("BUILDING", "建筑"), AsmFortress)) AsmSwitch(AssemblyKind.Fort);
                if (AsmOnSite && TopPullAllowed)   // 产区里是真的大小：拼大了要退远看（滚轮之外屏幕上也有）
                {
                    FarNearButtons(new Rect(kx + 224f, bar.yMax + 4f, 60f, 28f));
                }
            }

            // 左边一列（行高跟着画面高矮变：最下面一行在底部护盾条上面，小窗口里也放得下；Unity 查看 r567：原来“不拼了”被护盾条压住一半）
            float lx = 14f, y = 140f, bh = Mathf.Clamp((h - 364f) / 11f, 22f, 34f), cw = 58f, gap = 4f;
            if (asmColumnEnd > 0f) Panel(new Rect(6f, y - 6f, 262f, asmColumnEnd - y + 12f));   // 浅色的底：字原来写在画面上看不清
            GUI.Label(new Rect(lx, y, 260f, 20f), T("turn (45° / fine 5°)", "转（45 度 / 微调 5 度）") + (pad ? T("  pad: D-pad, LB RB, hold LT", "  手柄：十字键、LB RB，按住 LT 微调") : ""), ink); y += 20f;
            string[] axes = { T("yaw", "左右"), T("pitch", "前后"), T("roll", "侧翻") };
            for (int a = 0; a < 3; a++)
            {
                GUI.Label(new Rect(lx, y + bh * 0.5f - 10f, 40f, 20f), axes[a], ink);
                if (ClayButton(new Rect(lx + 40f, y, cw, bh), "-45")) AsmTurn(a, false, true);
                if (ClayButton(new Rect(lx + 40f + cw, y, cw - 10f, bh), "-5")) AsmTurn(a, true, true);
                if (ClayButton(new Rect(lx + 30f + cw * 2f, y, cw - 10f, bh), "+5")) AsmTurn(a, true, false);
                if (ClayButton(new Rect(lx + 20f + cw * 3f, y, cw, bh), "+45")) AsmTurn(a, false, false);
                y += bh + gap;
            }
            GUI.Label(new Rect(lx, y, 260f, 20f), T("hand (or tap the pad)", "手的位置（或者点一下台面）") + (pad ? T("  pad: right stick", "  手柄：右摇杆") : ""), ink); y += 20f;
            float m = AsmStepSize, hw = 40f;   // 一下挪多远：载具 0.25 米、建筑 1 米
            if (ClayButton(new Rect(lx, y, hw, bh), T("out", "推远"))) AsmMoveHand(m, 0f, 0f);
            if (ClayButton(new Rect(lx + 41f, y, hw, bh), T("in", "拉近"))) AsmMoveHand(-m, 0f, 0f);
            if (ClayButton(new Rect(lx + 82f, y, hw, bh), T("left", "左移"))) AsmMoveHand(0f, m, 0f);
            if (ClayButton(new Rect(lx + 123f, y, hw, bh), T("right", "右移"))) AsmMoveHand(0f, -m, 0f);
            if (ClayButton(new Rect(lx + 164f, y, hw, bh), T("up", "举高"))) AsmMoveHand(0f, 0f, m);
            if (ClayButton(new Rect(lx + 205f, y, hw, bh), T("down", "放低"))) AsmMoveHand(0f, 0f, -m);
            y += bh + gap;
            // 机构（转动关节、伸缩、摆动）：开着时转多少、伸多少（ARC-R270）；手上不是机构时灰着
            float lo, hi; bool mech = AsmMech(out lo, out hi);
            GUI.enabled = mech;
            if (ClayButton(new Rect(lx, y, 70f, bh), T("travel -", "行程 -"))) AsmChangeTravel(-1);
            GUI.Label(new Rect(lx + 74f, y + bh * 0.5f - 11f, 96f, 22f), mech ? (AsmPieces[asmPiece].Kind == VehicleKind.Slider ? asmTravel.ToString("0.00") + " m" : asmTravel.ToString("0") + "°") : "", inkCentre);
            if (ClayButton(new Rect(lx + 174f, y, 70f, bh), T("travel +", "行程 +"))) AsmChangeTravel(1);
            GUI.enabled = true;
            y += bh + gap + 4f;
            string ok = AsmFurnishing ? (AsmHolding ? T("PUT IT HERE", "摆上") : T("PICK UP", "拿起来")) : asmPiece >= 0 ? T("STICK IT ON", "拼上") : T("TAKE OFF", "拿下来");
            if (ClayButton(new Rect(lx, y, 244f, bh + 6f), ok + (pad ? "  ×" : ""), AsmHolding ? (AsmHoldFits ? ClayGo : new Color(0.85f, 0.85f, 0.85f)) : ClayCool)) AsmConfirm();
            y += bh + 6f + gap;
            // 空着手、刚拼上过一件：再来一件同样的（STN-R126.3 第 5 条）；举着的时候是放下
            if (AsmHolding ? ClayButton(new Rect(lx, y, 100f, bh), asmTookOff ? T("discard", "不要了") : T("put down", "放下")) : ClayButton(new Rect(lx, y, 100f, bh), T("ONE MORE", "再来一件") + (pad ? " R3" : ""), AsmCanAgain ? ClayGo : ClayOff))
            { if (AsmHolding) AsmDrop(); else AsmAgain(); }
            if (ClayButton(new Rect(lx + 104f, y, 68f, bh), T("undo", "撤销") + (pad ? " □" : ""))) AsmUndoStep();
            if (ClayButton(new Rect(lx + 176f, y, 68f, bh), T("clear", "清空"), new Color(1f, 0.85f, 0.8f))) AsmClear();
            y += bh + gap;
            GUI.enabled = !asmBusy;
            if (ClayButton(new Rect(lx, y, 120f, bh), T("SAVE", "保存"), new Color(0.98f, 0.9f, 0.6f))) AsmSave(AsmKind, null);
            GUI.enabled = true;
            if (ClayButton(new Rect(lx + 124f, y, 120f, bh), T("open saved", "打开存过的"))) AsmOpenList();
            y += bh + gap;
            if (AsmOnSite)
            {
                // 现场拼的建筑（STN-R126.2）：抬起整体、粘到地上
                if (ClayButton(new Rect(lx, y, 120f, bh + 6f), T("LIFT IT", "抬起整体") + (pad ? " L3" : ""), ClayCool)) LooseLift();
                if (ClayButton(new Rect(lx + 124f, y, 120f, bh + 6f), T("GLUE DOWN", "粘到地上"), ClayGo)) LooseGlue();
                y += bh + 6f + gap;
            }
            else if (!lab)
            {
                // 游历里：合规了就能开（STN-R93.3）——上车开走，这时才按价钱表从仓库一次扣（STN-R93.2）
                GUI.enabled = asmSpec != null && asmSpec.Valid;
                if (ClayButton(new Rect(lx, y, 244f, bh + 6f), (asmSpec != null && asmSpec.Unmanned ? T("MAKE IT (space)", "造出来（空格）") : T("GET IN AND DRIVE (space)", "上车开走（空格）")) + (Pad != null ? "  View" : ""), ClayGo)) AsmBoard();
                GUI.enabled = true;
                y += bh + 6f + gap;
            }
            GUI.Label(new Rect(lx, y + bh * 0.5f - 11f, 40f, 22f), T("name", "名字"), ink);
            asmNames[(int)AsmKind] = VehicleEditor.SafeName(GUI.TextField(new Rect(lx + 44f, y, 200f, bh), asmNames[(int)AsmKind], 24));
            y += bh + gap;
            if (ClayButton(new Rect(lx, y, 244f, bh), T("stop assembling", "不拼了") + (pad ? "  ○" : touchUi ? "" : "  G"))) AssemblyToggle();

            float columnEnd = asmColumnEnd = y + bh;

            // 底部两排零件库（技能栏上面）：在左边那一列和右边功能键中间
            // 建筑的零件多，分四页（外墙、设施、武器和机关、家具），页签在零件库上面，再上面一排是用得上的几样（AsmTools）；载具只有一页
            var pieces = AsmPieces; int n = AsmFurnishing ? Furnishings.All.Length : 0;
            for (int k = 0; k < pieces.Length; k++) if (!AsmFortress || AsmPageOf(pieces[k]) == asmPage) n++;
            int perRow = Mathf.Max(6, (n + 1) / 2), at = 0;
            float left = lx + 258f, room = Mathf.Max(200f, KeysLeft(w) - left), bw = Mathf.Min(92f, room / perRow), x0 = left + (room - bw * perRow) * 0.5f;
            if (AsmFortress && !asmOpenList)
            {
                float tw = Mathf.Min(104f, room / 4f);
                for (int p = 0; p <= AsmFurniturePage; p++) if (ClayButton(new Rect(left + room * 0.5f + (p - 2) * tw, h - 294f, tw - 4f, 28f), AsmPageName(p), asmPage == p)) AsmSetPage(p);
                AsmTools(left, room, h - 326f);
            }
            for (int k = 0; AsmFurnishing && k < Furnishings.All.Length && !asmOpenList; k++)
                if (ClayButton(new Rect(x0 + (k % perRow) * bw, h - 262f + (k / perRow) * 46f, bw - 4f, 42f), AsmFurnitureName(k), asmFurnKind == k ? new Color(0.98f, 0.85f, 0.45f) : Color.white)) AsmPickFurniture(k);
            for (int k = 0; k < pieces.Length && !asmOpenList; k++)   // 开着“打开存过的”时不画零件库：两样叠在一起
            {
                if (AsmFortress && AsmPageOf(pieces[k]) != asmPage) continue;
                var r = new Rect(x0 + (at % perRow) * bw, h - 262f + (at / perRow) * 46f, bw - 4f, 42f); at++;
                if (ClayButton(r, AsmPieceName(k), asmPiece == k ? new Color(0.98f, 0.85f, 0.45f) : Color.white)) AsmPick(k);
            }
            // 点在界面空着的地方（字上、按钮缝里、零件库往下）不算点台面：不然手会跑过去
            var e = Event.current;
            if (e.type == EventType.MouseDown && (bar.Contains(e.mousePosition) || (e.mousePosition.x < lx + 258f && e.mousePosition.y > 130f && e.mousePosition.y < columnEnd + 6f)
                || e.mousePosition.y > h - (AsmFortress ? 332f : 266f) || (asmOpenList && AsmListBox(w, h).Contains(e.mousePosition)))) asmTapOnUi = true;
            if (asmOpenList) AsmListPanel(w, h);   // 最后画：在左边那一列和零件库上面（Unity 查看 r569：原来被左边的按钮压着）
        }
    }
}
