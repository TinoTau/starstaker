// 拼装台上拼关卡（横版、箱庭）的界面（P0cApp.AssemblyLevel.cs）：顶上一块、左边一列、底下零件库五页，摆法和拼载具、建筑的那一套一样（P0cApp.AssemblyGui.cs），种类、保存、名字那几行就是同一段。
using StarStaker.Sim;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        string LevelPieceName(int k) { return k < 0 ? "?" : T(LevelEditor.Catalogue[k].Name, LevelEditor.CatalogueZh[k]); }
        /// <summary>目录里第 k 件在不在翻开的这一页：星球、壳只有箱庭有。</summary>
        bool LevelOnPage(int k) { return LevelEditor.PageOf(LevelEditor.Catalogue[k].Kind) == asmPage && (BoxBuilding || LevelEditor.Catalogue[k].Floor == RoomFloor.Flat); }
        string LevelPageName(int p) { return p == 0 ? T("ground, walls", "地面和墙") : p == 1 ? T("mechanisms", "机关") : p == 2 ? T("traps", "陷阱") : p == 3 ? T("guards", "守卫") : T("start, rooms", "起点房间"); }

        void LevelHud(float w, float h)
        {
            if (lv == null) return;
            LevelTags(w, h);   // 最先画：按钮在标签上面
            bool pad = Pad != null; var held = LevelHeld();
            float bw0 = Mathf.Min(660f, w - 20f);
            var bar = new Rect((w - bw0) * 0.5f, 52f, bw0, 82f); Panel(bar);
            // 写对齐以后真会摆在哪，不是手的位置（Unity 第三十一次查看）
            var spot = LevelHandAt(held); bool box = BoxBuilding;
            bool ball = LevelOnBall, roomHeld = LevelRoomHeld; float high = lv.HighAt(spot, roomHeld);
            string where = ball ? T("   (", "   （离球面 ") + high.ToString("0.##") + T(" m above the ball)", " 米）") : T("   (", "   （横 ") + spot.X.ToString("0.##") + (box ? T(", deep ", " 米，深 ") + spot.Z.ToString("0.##") : "") + T(", up ", " 米，高 ") + spot.Y.ToString("0.##") + T(" m)", " 米）");
            if (box && held != null) { float land = lv.Under(spot, held, float.MinValue), clear = high - lv.HalfTall(held) - land; where += land == float.MinValue ? T("  nothing below", "  下面没有东西") : clear > 0.01f ? T("  floating ", "  悬空 ") + clear.ToString("0.##") + T(" m", " 米") : ""; }
            var sel = lv.Find(lvSel);
            string line = lvWire != 0 ? T("linking ", "连线：") + LevelNameOf(lvWire) + T(": now tap the part it controls (or is controlled by); tap empty space to stop", " → 点它要控制的那一件（或者控制它的那一件）；点空处不连了")
                : held != null ? (lvEnd == LevelFar ? T("the other end of ", "摆另一头：") : lvEnd == LevelNear ? T("this end of ", "只挪这一头：") : T("holding: ", "举着：")) + LevelPieceName(LevelEditor.PieceOf(held)) + (ball && lv.Faces(held.Kind) ? "" : box && lv.Faces(held.Kind) ? T("  turned ", "  水平 ") + Mathf.RoundToInt(held.Yaw) + T("°, tilted ", "°，歪 ") + Mathf.RoundToInt(held.Roll) + "°" : lv.Tilts(held.Kind) ? "  " + Mathf.RoundToInt(held.Roll) + "°" : "") + where
                : sel != null ? T("picked: ", "选中了：") + LevelPieceName(LevelEditor.PieceOf(sel)) + (sel.Kind == EditKind.Checkpoint ? T(" no. ", "（第 ") + (lv.CheckpointIndex(sel) + 1) + T("   PICK UP to move it; the console can start from here", " 个）   “拿起来”挪；到操作台可以从这里开始试玩") : LevelEditor.Links(sel) ? T("   PICK UP to move it; LINK, or drag from it, to wire it", "   “拿起来”挪；“连线”、或者按住它拖到另一件上，就连起来") : T("   PICK UP to move it", "   “拿起来”挪，或者“删掉”"))
                : T("pick a piece below; to move one, tap it on the screen", "从下面挑一件举起来；要挪哪一件，在画面上点它");
            GUI.Label(new Rect(bar.x + 10f, bar.y + 4f, bar.width - 20f, 24f), line, ink);
            GUI.Label(new Rect(bar.x + 10f, bar.y + 30f, bar.width - 20f, 24f), LevelState(), ink);
            GUI.Label(new Rect(bar.x + 10f, bar.y + 56f, bar.width - 20f, 22f), LevelFigures(), ink);
            float kx = AsmKindButtons(w, bar.yMax + 4f);
            if (ClayButton(new Rect(kx, bar.yMax + 4f, 60f, 28f), T("far", "拉远"))) LevelZoom(1.25f);
            if (ClayButton(new Rect(kx + 64f, bar.yMax + 4f, 60f, 28f), T("near", "拉近"))) LevelZoom(0.8f);
            if (box && ClayButton(new Rect(kx + 128f, bar.yMax + 4f, 76f, 28f), T("view <", "左转视角"))) LevelTurnView(-1);
            if (box && ClayButton(new Rect(kx + 208f, bar.yMax + 4f, 76f, 28f), T("view >", "右转视角"))) LevelTurnView(1);

            if (ball && ClayButton(new Rect(kx, bar.yMax + 36f, 156f, 32f), lv.OnPlanet(lvHand.At) ? T("DONE WITH THIS PLANET", "退出星球编辑") : T("DONE WITH THIS SHELL", "退出壳编辑"), ClayGo)) LevelLeaveBall();   // STN-R153.2
            if (box && LevelMoreBalls && ClayButton(new Rect(kx + (ball ? 160f : 0f), bar.yMax + 36f, 124f, 32f), ball ? T("NEXT BALL", "去下一个球") : T("TO THE BALL", "到球上去"), ClayCool)) LevelNextBall();

            float lx = 14f, y = 140f, bh = Mathf.Clamp((h - 364f) / (box ? 12f : 11f), 22f, 34f), gap = 4f;
            if (asmColumnEnd > 0f) Panel(new Rect(6f, y - 6f, 262f, asmColumnEnd - y + 12f));
            GUI.Label(new Rect(lx, y, 260f, 20f), T("turn (45° / fine 5°)", "转（45 度 / 微调 5 度）"), ink); y += 20f;
            const float tw = 61f; var kind = LevelHeldKind;
            if (box)
            {
                bool quarter = kind != null && lv.Quarters(kind.Value);   // 门、平台、陷阱：一次 90 度，没有微调
                LevelTurnRow(lx, y, bh, T("flat", "水平"), true, kind != null && (quarter || lv.Faces(kind.Value)), quarter); y += bh + gap;
            }
            LevelTurnRow(lx, y, bh, box ? T("tilt", "歪") : null, false, kind != null && lv.TiltsHere(kind.Value, lvHand.At), false); y += bh + gap;
            GUI.Label(new Rect(lx, y, 260f, 20f), T("hand (tap the screen, or hold to speed up)", "手的位置（点画面，或者按住加速）"), ink); y += 20f;
            float each = box ? 41f : tw; int nth = 0;   // 箱庭六个，横版四个
            System.Func<string, float> hold = label => LevelStep * HoldButton(new Rect(lx + each * nth++, y, each - (box ? 1f : 4f), bh), label);
            float right = -hold(box ? T("left", "左") : T("left", "左移")) + hold(box ? T("right", "右") : T("right", "右移")), ahead = box ? hold(T("away", "前")) - hold(T("near", "后")) : 0f, up = hold(T("up", "举高")) - hold(T("down", "放低"));
            LevelMoveHand(right, up, ahead);
            y += bh + gap + 4f;
            if (ClayButton(new Rect(lx, y, 244f, bh + 6f), (held != null ? lvEnd != 0 ? T("PUT THIS END HERE", "这一头摆在这") : T("PUT IT HERE", "摆上") : T("PICK UP", "拿起来")) + (pad ? "  ×" : ""), held != null ? lv.WhyNotHere(held) != null ? ClayOff : ClayGo : sel != null ? ClayCool : ClayOff)) LevelConfirm();
            y += bh + 6f + gap;
            if (held != null ? ClayButton(new Rect(lx, y, 120f, bh), T("put down", "放下")) : ClayButton(new Rect(lx, y, 120f, bh), T("ONE MORE", "再来一件") + (pad ? " R3" : ""), lvAgain ? ClayGo : ClayOff)) { if (held != null) LevelDrop(); else LevelAgain(); }
            if (ClayButton(new Rect(lx + 124f, y, 120f, bh), T("remove", "删掉"), lvTaken != 0 || (held == null && sel != null) ? ClayWarn : ClayOff)) LevelRemove();
            y += bh + gap;
            if (ClayButton(new Rect(lx, y, 120f, bh), T("undo", "撤销") + (pad ? " □" : ""))) AsmUndoStep();
            if (ClayButton(new Rect(lx + 124f, y, 120f, bh), T("clear", "清空"), ClayWarn)) AsmClear();
            y += bh + gap;
            y = AsmSaveRow(lx, y, bh) + gap;
            LevelUploadButton(new Rect(lx, y, 244f, bh)); y += bh + gap;   // P0cApp.LevelPlay.cs
            y = AsmNameRows(lx, y, bh, gap, pad);
            float columnEnd = asmColumnEnd = y;

            // 零件库五页
            float left = lx + 258f, room = Mathf.Max(200f, KeysLeft(w) - left); int n = 0;
            for (int k = 0; k < LevelEditor.Catalogue.Length; k++) if (LevelOnPage(k)) n++;
            if (!asmOpenList)
            {
                float pw = Mathf.Min(104f, room / LevelEditor.Pages);
                for (int p = 0; p < LevelEditor.Pages; p++) if (ClayButton(new Rect(left + (room - pw * LevelEditor.Pages) * 0.5f + p * pw, h - 294f, pw - 4f, 28f), LevelPageName(p), asmPage == p)) asmPage = p;
                var grid = new LibraryGrid(left, room, h - 262f, n); int at = 0;
                for (int k = 0; k < LevelEditor.Catalogue.Length; k++)
                    if (LevelOnPage(k) && ClayFit(grid.Cell(at++), LevelPieceName(k), lvPiece == k ? ClayPicked : Color.white)) { LevelPick(k); break; }
            }
            AsmTools(left, room, h - 326f);   // 选中的那一件：连线、设置、剪线（P0cApp.LevelLinks.cs）
            AsmBlockTaps(w, h, bar, columnEnd, asmOpenList ? h - 298f : asmToolsTop);
            if (asmOpenList) AsmListPanel(w, h);
        }

        /// <summary>转的一行：-45、-5、+5、+45；quarter：只有 -90、+90。name：箱庭里写是水平还是歪。</summary>
        void LevelTurnRow(float lx, float y, float bh, string name, bool flat, bool can, bool quarter)
        {
            float x = lx, tw = 61f; GUI.enabled = can;
            if (name != null) { GUI.Label(new Rect(lx, y + bh * 0.5f - 10f, 36f, 20f), name, ink); x += 36f; tw = 52f; }
            for (int k = 0; k < 4; k++)
            {
                bool fine = k == 1 || k == 2, back = k < 2;
                if (quarter && fine) continue;
                if (ClayButton(new Rect(x + tw * k, y, tw - 4f, bh), (back ? "-" : "+") + (quarter ? "90" : fine ? "5" : "45"))) LevelTurn(flat, fine, back);
            }
            GUI.enabled = true;
        }

        /// <summary>第二行：服务器说的话；还差什么；都不差是接着做什么。</summary>
        string LevelState()
        {
            var h = LevelHeld();
            if (lv.WhyNotHere(h) != null) return T(LevelEditor.NotHiddenOnBall, "隐形的方块还不能放在星球、壳上：离开这个球，或者换一件");
            if (h != null && h.Kind == EditKind.Block && lvRoll % 180f != 0f && LevelOnBall) return T("blocks on a planet or a shell follow the curve and cannot tilt: it goes on level", "星球、壳上的方块跟着球面弯，不能歪：按平的摆");
            string said = AsmSaying(); if (said.Length > 0) return said;
            if (lvProblemsOf != lvText) { lvProblemsOf = lvText; var list = lv.Problems(); lvProblem = list.Count > 0 ? list[0] : null; }
            return lvProblem != null ? T("still missing: ", "还差：") + LevelProblem(lvProblem) : LevelUploadedNow ? T("this one is uploaded: others can play it, and you can hang it on ", "这一份传上去了：别人能玩，也能挂到") + LevelHangsOn : LevelClearedNow ? T("you cleared this one: UPLOAD lets others play it and lets you hang it on ", "这一份你自己通关过了：点“上传”，别人就能玩，也能挂到") + LevelHangsOn
                : T("ready to play: clear it from the start at the level console, then UPLOAD", "能试玩了：到操作台，从起点自己通关一遍，就能上传");
        }
        string lvProblemsOf, lvProblem;

        string LevelFigures()
        {
            int blocks = 0, mech = 0, checkpoints = 0, guards = 0;
            foreach (var it in lv.Items)
            {
                if (it.Kind == EditKind.Block) blocks++;
                else if (it.Kind == EditKind.Checkpoint) checkpoints++;
                else if (it.Kind == EditKind.Guard || it.Kind == EditKind.GuardPatrol) guards++;
                else if (LevelEditor.PageOf(it.Kind) != 4) mech++;
            }
            return T("blocks ", "方块 ") + blocks + "/" + LevelBlueprint.MaxSolids + T("   mechanisms ", "   机关 ") + mech + "/" + LevelBlueprint.MaxMech + T("   checkpoints ", "   检查点 ") + checkpoints + "/" + LevelBlueprint.MaxCheckpoints + T("   guards ", "   守卫 ") + guards + "/" + LevelBlueprint.MaxGuards;
        }

        /// <summary>这一关还差什么（LevelBlueprint.Validate 的英文原因）：常见的翻成中文，别的原样写。</summary>
        string LevelProblem(string why)
        {
            string zh = ZhOf(levelZh, why);
            if (zh == null)
                foreach (var kv in levelZhInside) if (why.Contains(kv[0])) { zh = kv[1]; break; }
            if (zh != null) for (int k = 0; k < levelMechZh.Length; k++) if (why.StartsWith("mechanism ", System.StringComparison.Ordinal) && why.Contains(" (" + (MechKind)k + ")")) { zh = levelMechZh[k] + "：" + zh; break; }   // 说清楚是哪一种
            return zh != null ? T(why, BoxBuilding ? zh.Replace("（红线）", "（高 " + lv.FailBelowY.ToString("0.##") + " 米）") : zh) : why;   // 箱庭不画那条红线
        }
        // 和 MechKind 一一对应
        static readonly string[] levelMechZh = { "压力板", "开关", "门", "平台", "钥匙卡", "尖刺、横杆", "感应器", "线路", "定时器", "箱子", "发射器", "镜子", "接收器", "射击装置", "传送装置", "弹跳垫", "气流", "重力区", "滑轨", "摆荡点", "磁条", "磁力开关", "跷跷板" };
        static readonly string[][] levelZh =
        {
            new[] { "the level needs a start", "要有一个起点" }, new[] { "the level needs a goal", "要有一个终点" }, new[] { "the level needs a name", "名字不能是空的，两头不能有空格" }, new[] { "the level has no solids", "还没有地板" },
            new[] { "the start does not stand", "起点要站在方块顶上，上面不能有东西" }, new[] { "the goal is below", "终点低于失败线（红线）" }, new[] { "the start is below", "起点低于失败线（红线）" },
        };
        static readonly string[][] levelZhInside =
        {
            // 星球、壳里的（写在前面：有的话里也含着后面那几句）
            new[] { "a planet room reaches", "两个房间叠在一起了：星球上方 12 米以内都算它的，挪远一些" }, new[] { "cannot be tilted", "星球、壳上的方块、平台不能歪：拿起来转平" }, new[] { "it cannot be hidden there yet", "隐形的方块还不能放在星球、壳上" },
            new[] { "both of its ends must be in that room", "平台、水的两头要在同一个星球、壳里" }, new[] { "it cannot turn there yet", "会转的平台还不能放在星球、壳上" }, new[] { "cannot use it there yet", "有机关用不了星球、壳上的方块" },
            new[] { "for now only blocks", "有一件还不能放在星球、壳上" }, new[] { "does not stand on the planet floor", "起点、检查点要站在球面上，或者方块顶上；终点不能在球面底下" }, new[] { "does not stand on the shell floor", "起点、检查点要站在球面上，或者方块顶上；终点不能在球面底下" },
            new[] { "does not stand on top of a solid", "有东西没站在方块顶上，或者上面被挡住了" }, new[] { "below the fail line", "有东西低于失败线（红线）" }, new[] { "reaches outside the level", "有房间伸到场地外面了：挪进来，或者点空处把“场地”加大" }, new[] { "outside the level", "有东西出了场地的边：挪进来，或者点空处把“场地”加大" },
            new[] { "reads no other part", "还没连线：选中它点“连线”，再点控制它的开关" }, new[] { "an on time and an off time", "没连开关的定时器自己循环：定好通几秒、断几秒" }, new[] { "needs a hold time", "定好通几秒" },
            new[] { "at least 1 m long", "两头至少隔 1 米" }, new[] { "two radii apart", "两头太近了" }, new[] { "is a wall that blasts break", "可破坏的墙不接开关：剪断它的线" }, new[] { "but its mover does not travel", "两头要分开，还要定好来回几秒" },
            new[] { "patrol end is in another room", "巡逻的两头要在同一个房间里" }, new[] { "either a countdown plate", "倒计时和一直通只能选一样" }, new[] { "can chase players to", "有守卫离起点或检查点太近，会追过去" }, new[] { "overlap", "两个房间叠在一起了" },
            new[] { "starts inside a solid", "箱子卡在方块里了" }, new[] { "mechanism parts", "机关太多了" }, new[] { " solids; ", "方块太多了" },
        };
    }
}
