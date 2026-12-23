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
        Rect AsmListBox(float w, float h) { return new Rect(274f, 174f, Mathf.Clamp(KeysLeft(w) - 282f, 180f, 400f), Mathf.Clamp(20f + 38f * (Mathf.Max(1, asmList.Count) + 1), 98f, h - 350f)); }

        /// <summary>列表那一块：“打开存过的”、挂哪张关卡、绑哪个外观（asmListOf）一行一个，点一个就用它；最后一行是“关上”，一页放不下时左边是翻页。自己存过的那一张每行右边多一个“删除”，点两次才删（ARC-R338）。</summary>
        void AsmListPanel(float w, float h)
        {
            var box = AsmListBox(w, h);
            Panel(box);
            float y = box.y + 8f;
            if (ClayButton(new Rect(box.xMax - 98f, box.yMax - 42f, 88f, 34f), T("close", "关上"), ClayCool)) { asmListOf = AsmListNone; return; }
            if (asmListMsg.Length > 0) { GUI.Label(new Rect(box.x + 10f, y, box.width - 20f, 24f), asmListMsg, ink); return; }
            int rows = Mathf.Max(1, (int)((box.height - 12f) / 38f) - 1), pages = (asmList.Count + rows - 1) / rows;
            asmListPage = Mathf.Clamp(asmListPage, 0, Mathf.Max(0, pages - 1));   // 最后一页删空了：退回前一页
            float room = asmListOf == AsmListSaved ? 92f : 0f;   // “删除”那一格多宽（字变成“再点一次”也放得下）
            for (int i = asmListPage * rows; i < asmList.Count && i < (asmListPage + 1) * rows; i++, y += 38f)
            {
                var row = asmList[i]; float del = row[0].StartsWith(LevelSample, System.StringComparison.Ordinal) ? 0f : room;   // 内置的样子不能删
                if (ClayButton(new Rect(box.x + 10f, y, box.width - 20f - del, 34f), row[1] + AsmSavedAt(row) + (row.Length > 2 && row[2] == "incomplete" && !AsmLevel ? T("  (not valid)", "（不合规）") : ""))) { AsmListPick(row); return; }
                if (del <= 0f) continue;
                bool sure = asmListDelete.Armed(row[0]);
                if (ClayButton(new Rect(box.xMax - 6f - del, y, del - 4f, 34f), sure ? T("sure?", "再点一次") : T("delete", "删除"), sure ? ClayDanger : ClayWarn) && asmListDelete.Tap(row[0])) { AsmDelete(row); return; }
            }
            if (pages > 1 && ClayButton(new Rect(box.x + 10f, box.yMax - 42f, box.width - 112f, 34f), T("next page  ", "下一页  ") + (asmListPage + 1) + "/" + pages)) { asmListPage = (asmListPage + 1) % pages; asmListDelete.Reset(); }
        }

        /// <summary>有两份同名的（ARC-R337 以前存的）：名字后面写哪天几点存的，分得清要删哪一份。</summary>
        string AsmSavedAt(string[] row)
        {
            System.DateTime at;
            if (row.Length < 4 || asmList.FindAll(r => r[1] == row[1]).Count < 2 || !System.DateTime.TryParse(row[3], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out at)) return "";
            return at.ToLocalTime().ToString("  MM-dd HH:mm");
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

        static readonly Color ClayPicked = new Color(0.98f, 0.85f, 0.45f);   // 零件库里手上那一件

        /// <summary>零件库一页的格子：排在 left 起、room 宽的一块正中，一共占 92 高；一排放不下三四个字时多分几排、每排矮一些（Unity 第三十次查看）。</summary>
        struct LibraryGrid
        {
            readonly float x0, y0, cw, ch; readonly int per;
            public LibraryGrid(float left, float room, float y, int n)
            {
                int rows = Mathf.Clamp(Mathf.CeilToInt(n / Mathf.Max(1f, Mathf.Floor(room / 64f))), 2, 4);
                per = Mathf.Max(6, (n + rows - 1) / rows); cw = Mathf.Min(92f, room / per); ch = 92f / rows; x0 = left + (room - cw * per) * 0.5f; y0 = y;
            }
            public Rect Cell(int k) { return new Rect(x0 + (k % per) * cw, y0 + (k / per) * ch, cw - 4f, ch - 4f); }
        }

        string holdKey; HoldRepeat holdRun;   // 正按着的那个按钮
        /// <summary>按住越来越快的按钮（STN-R135）：这一下该走几步。只在画的那一遍数，一帧数一次。key：字一样的几个按钮（好几个“＋”）靠它分开。</summary>
        int HoldButton(Rect r, string label, string key = null)
        {
            Panel(r); GUI.Label(r, label, inkCentre);
            key = key ?? label;
            bool down = GUI.RepeatButton(r, GUIContent.none, GUIStyle.none);
            if (Event.current.type == EventType.Repaint)
            {
                if (!down) { if (holdKey == key) holdKey = null; return 0; }
                bool first = holdKey != key; holdKey = key;
                return holdRun.Steps(first, Time.unscaledDeltaTime);
            }
            if (!down) return 0;                       // 松开的那一下：按得太短、一遍都没画到的，补一步
            bool missed = holdKey != key; holdKey = null;
            return missed ? 1 : 0;
        }

        /// <summary>台子上方的种类按钮（STN-R126.3 第 2 条）：蓝图试验场、产区里是载具、建筑，安保测试房间里是横版、箱庭关卡（STN-R145）。返回右边接着摆东西的位置。</summary>
        float AsmKindButtons(float w, float y)
        {
            int first = AsmLevel ? (int)AssemblyKind.Level : 0; float x = Mathf.Max(276f, w * 0.5f - 108f);   // 在左边那一列右边
            for (int k = first; k < first + 2; k++, x += 108f)
                if (ClayButton(new Rect(x, y, 100f, 28f), k == 0 ? T("VEHICLE", "载具") : k == 1 ? T("BUILDING", "建筑") : k == 2 ? T("SIDE LEVEL", "横版关卡") : T("BOX LEVEL", "箱庭关卡"), (int)AsmKind == k)) AsmSwitch((AssemblyKind)k);
            return x + 8f;
        }

        /// <summary>“保存”“打开存过的”一行；返回它的下沿。</summary>
        float AsmSaveRow(float lx, float y, float bh)
        {
            GUI.enabled = !asmBusy;
            if (ClayButton(new Rect(lx, y, 120f, bh), T("SAVE", "保存"), new Color(0.98f, 0.9f, 0.6f))) AsmSave(AsmKind, null);
            GUI.enabled = true;
            if (ClayButton(new Rect(lx + 124f, y, 120f, bh), T("open saved", "打开存过的"))) AsmOpenList();
            return y + bh;
        }

        /// <summary>名字一行、“不拼了”一行；返回下沿。</summary>
        float AsmNameRows(float lx, float y, float bh, float gap, bool pad)
        {
            GUI.Label(new Rect(lx, y + bh * 0.5f - 11f, 40f, 22f), T("name", "名字"), ink);
            var field = new Rect(lx + 44f, y, 200f, bh); int k = (int)AsmKind;
            AsmRename(AsmKind, GUI.TextField(field, asmNames[k], 24));
            if (Event.current.type == EventType.MouseDown && !field.Contains(Event.current.mousePosition)) GUIUtility.keyboardControl = 0;   // 点别处：名字那一栏不再收键盘（不然走路的键进了输入法）
            y += bh + gap;
            if (ClayButton(new Rect(lx, y, 244f, bh), T("stop assembling", "不拼了") + (pad ? "  ○" : touchUi ? "" : "  G"))) AssemblyToggle();
            return y + bh;
        }

        /// <summary>点在界面空着的地方（字上、按钮缝里、libraryTop 往下）不算点台面：不然手会跑过去。</summary>
        void AsmBlockTaps(float w, float h, Rect bar, float columnEnd, float libraryTop)
        {
            var e = Event.current;
            if (e.type == EventType.MouseDown && (bar.Contains(e.mousePosition) || (e.mousePosition.x < 272f && e.mousePosition.y > 130f && e.mousePosition.y < columnEnd + 6f)
                || e.mousePosition.y > libraryTop || (asmOpenList && AsmListBox(w, h).Contains(e.mousePosition)))) asmTapOnUi = true;
        }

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
                if (AsmLevel) LevelTags(w, h);   // 旁观的人也看得到连线的标签（STN-R135）
                var top = new Rect(w * 0.5f - 230f, 56f, 460f, 30f); Panel(top);
                GUI.Label(top, T("watching ", "在看 ") + (core.NameOf(core.AsmOwner) ?? "#" + core.AsmOwner) + T(" assemble (", " 拼（") + (AsmLevel ? LevelOf(core.AsmDraft).Items.Count : core.AsmDraft.Parts.Count) + T(" parts)", " 件）"), inkCentre);
                return;
            }
            if (AsmLevel) { LevelHud(w, h); return; }   // 关卡（P0cApp.AssemblyLevelGui.cs）
            bool pad = Pad != null;
            // 顶上：手上是什么、拼不拼得上、还缺什么、服务器说的话
            string figures = AsmFigures();
            float bw0 = Mathf.Min(660f, w - 20f);   // 画面窄时不出框
            var bar = new Rect((w - bw0) * 0.5f, 52f, bw0, 82f); Panel(bar);   // 总是三行高：下面的按钮不上下跳
            string where = T("  (hand " + asmUp.ToString("0.0#") + " m up)", "（手高 " + asmUp.ToString("0.0#") + " 米）");   // 俯视看不出高低（Unity 查看 r573）；伸出多远看得见，不写（缩小以后写几十米反而糊涂）
            string hand = AsmFurnishing ? AsmFurnitureLine() : asmPiece >= 0 ? T("holding: ", "举着：") + AsmPieceName(asmPiece) + "  " + Mathf.RoundToInt(asmYaw) + "° / " + Mathf.RoundToInt(asmPitch) + "° / " + Mathf.RoundToInt(asmRoll) + "°   " + (asmBuried ? T("something is already there", "这里已经有一件了") : asmFits ? (asmTarget >= 0 ? T("it will stick to a part", "会粘在零件上") : T("it will stand on the ground", "会放在地上")) : T("too far: tap a part to bring your hand there", "离零件太远：点一下要粘的零件")) + where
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
                float kx = AsmKindButtons(w, bar.yMax + 4f);
                if (AsmOnSite && TopPullAllowed)   // 产区里是真的大小：拼大了要退远看（滚轮之外屏幕上也有）
                {
                    FarNearButtons(new Rect(kx, bar.yMax + 4f, 60f, 28f));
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
            System.Func<int, string, int> hold = (k, label) => HoldButton(new Rect(lx + 41f * k, y, hw, bh), label);   // 按住越来越快（STN-R135）
            float outward = hold(0, T("out", "推远")) - hold(1, T("in", "拉近")), leftward = hold(2, T("left", "左移")) - hold(3, T("right", "右移")), upward = hold(4, T("up", "举高")) - hold(5, T("down", "放低"));
            if (outward != 0f || leftward != 0f || upward != 0f) AsmMoveHand(outward * m, leftward * m, upward * m);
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
            if (ClayButton(new Rect(lx + 176f, y, 68f, bh), T("clear", "清空"), ClayWarn)) AsmClear();
            y += bh + gap;
            y = AsmSaveRow(lx, y, bh) + gap;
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
            y = AsmNameRows(lx, y, bh, gap, pad);

            float columnEnd = asmColumnEnd = y;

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
            var grid = new LibraryGrid(left, room, h - 262f, Furnishings.All.Length);
            for (int k = 0; AsmFurnishing && k < Furnishings.All.Length && !asmOpenList; k++)
                if (ClayFit(grid.Cell(k), AsmFurnitureName(k), asmFurnKind == k ? ClayPicked : Color.white)) AsmPickFurniture(k);
            for (int k = 0; k < pieces.Length && !asmOpenList; k++)   // 开着“打开存过的”时不画零件库：两样叠在一起
            {
                if (AsmFortress && AsmPageOf(pieces[k]) != asmPage) continue;
                var r = new Rect(x0 + (at % perRow) * bw, h - 262f + (at / perRow) * 46f, bw - 4f, 42f); at++;
                if (ClayFit(r, AsmPieceName(k), asmPiece == k ? ClayPicked : Color.white)) AsmPick(k);
            }
            AsmBlockTaps(w, h, bar, columnEnd, AsmFortress ? asmToolsTop : h - 266f);
            if (asmOpenList) AsmListPanel(w, h);   // 最后画：在左边那一列和零件库上面（Unity 查看 r569：原来被左边的按钮压着）
        }
    }
}
