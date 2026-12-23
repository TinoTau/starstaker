// 拼装台上拼关卡。横版（STN-R85.1 第三种，STN-R135）：台子上立起一块竖着的板，关卡是立在上面的缩小模型，拼的人看正侧面。
// 箱庭（STN-R142）：台子上是一个缩小的立体沙盘，拼的人斜着往下看、能转视角，手多一个前后。两种走同一段，不一样的只有镜头、点画面、往哪挪。旁观的人看那个模型。
// 摆、转、对齐、拿起来挪全是 LevelEditor 的（Held、Put，有测试），做完一步整份发给服务器（AsmSet）；手上那一件单独发给旁观的人（AsmHoldLevel）。
// 星球、壳（STN-R151 第 2、3 步）：手怎么走、点到哪、朝哪全是 LevelHand 和 LevelEditor.Hand.cs 的；镜头照旧摆，是沙盘自己转过来，让手那里永远朝上（看上去就是镜头绕着球转，又不会钻到台面底下）。
// 自己刚改的先在本机看到（lv），服务器发回来的和它一样就不重建：选中的那一件还选着。界面在 P0cApp.AssemblyLevelGui.cs。
using StarStaker.Sim;
using StarStaker.Sim.Net;
using UnityEngine;
using UnityEngine.InputSystem;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        AssemblyKind asmKindNow = AssemblyKind.Vehicle;   // 台子上那一份是哪一种（和 asmEd 一起换）
        /// <summary>台子上那一份是关卡（自己拼的或者在看的）。</summary>
        bool AsmLevel { get { return AssemblyDraft.IsLevel(asmKindNow); } }
        /// <summary>自己正在拼关卡：人站着不动，方向键归手用。</summary>
        bool LevelBuilding { get { return AsmLevel && Assembling; } }

        /// <summary>自己正在拼的是箱庭。</summary>
        bool BoxBuilding { get { return lv != null && !lv.Side; } }

        LevelEditor lv; string lvText = ""; int lvPending;     // 自己拼的那一份；它的文本；发出去还没回来的有几步
        LevelBlueprint lvSeenOf; LevelEditor lvSeen;           // 看别人的、台子上摆着自己上次拼的那一份（按收到的那一份缓存）
        LevelFit lvFit;
        int lvPiece = -1, lvTaken, lvSel; float lvRoll, lvYaw; // 举着零件库里第几件（-1 没有）、拿起来的是关卡里第几号（0 没有）、空着手时选中的是第几号；转成多少度（箱庭里 lvRoll 是歪、lvYaw 是水平朝向）
        LevelHand lvHand = LevelHand.On(new Vec3(8f, 5f, 8f)); float lvTall = 14f;    // 手在关卡里的哪里、朝哪（At.Y 是高度；横版不看 Z）；画面里看得到多高（米）
        int lvView; float lvViewNow;                           // 箱庭的镜头从第几个视角看（45 度一档）；镜头此刻转到了多少度
        Quaternion lvStand = Quaternion.identity;               // 手站着的那里，关卡的上和前此刻转成了什么样（平地上不转；在球面上时沙盘反着它转）
        float lvRest = float.NaN;                              // 箱庭：手放在多高的一个顶上（点画面点到的，球面上是离球面多高；NaN 不在顶上）：换一件、转一下，还是贴着那个顶
        bool lvAgain; int lvAgainPiece; float lvAgainRoll, lvAgainYaw; LevelHand lvAgainHand;   // 再来一件
        bool lvOpened;                                         // 刚打开了一份、清空了：手（镜头跟着它）回到起点那里
        LevelHold lvSent; bool lvSentHas; float lvSendAt;      // 发给旁观的人的手上那一件
        readonly HoldRepeat[] lvKeys = new HoldRepeat[4];
        const float LevelStep = 0.25f, LevelTallMin = 7f, LevelTallMax = 60f, BoxTallMax = 100f, BallTall = 40f;   // BallTall：举起、退出一个球时画面里至少看得到多高   // 手一下挪多远（STN-R135）、画面里最少最多看得到多高（占位）

        /// <summary>手上举着的是房间：按关卡的坐标挪，不算站在球面上。</summary>
        bool LevelRoomHeld { get { return LevelHeldKind == EditKind.Room; } }
        bool LevelOnBall { get { return lv != null && lv.OnBall(lvHand.At, LevelRoomHeld); } }
        bool LevelHolding { get { return lvPiece >= 0 || lvTaken != 0; } }

        /// <summary>收到台子上新的一份（AsmReceived）：自己的和本机这一份一样就留着；不一样（撤销、打开存过的、服务器没收）照服务器的重建。</summary>
        void LevelReceived(AssemblyDraft d)
        {
            if (core.AsmMode != Proto.AsmOwn) { lv = null; lvPending = 0; lvSentHas = false; lvWire = lvDrag = 0; LevelDrop(); return; }
            if (lvPending > 0) lvPending--;
            if (lvPending > 0 && lv != null) return;   // 后面还有几步没回来：等最后那一份
            string text = d.ToText();
            if (lv != null && text == lvText) { lvOpened = false; return; }
            if (lv == null && text != lvText) asmUndo.Clear();   // 不是离开时的那一份了：以前的步骤对不上
            bool first = lv == null || lvOpened || lv.Side != d.Level.Side;   // 横版、箱庭互相换也是从头来
            lv = LevelEditor.FromBlueprint(d.Level); lvText = text; lvSel = lvWire = lvDrag = 0; lvLiveFrom = null; LevelDrop();
            if (!first) return;
            lvAgain = lvOpened = false; lvRest = float.NaN; lvView = 0; lvViewNow = 0f;
            var start = lv.Items.Find(o => o.Kind == EditKind.Start);
            if (start == null && lv.Items.Count > 0) start = lv.Items[lv.Items.Count - 1];
            lvHand = LevelHand.On(start != null ? lv.Middle(start) : new Vec3(8f, 5f, 8f)); lvStand = Quaternion.identity;
        }
        void LevelDrop() { lvPiece = -1; lvTaken = lvEnd = 0; }

        /// <summary>一份草稿的编辑器（只看，不改）：同一份只建一次。</summary>
        LevelEditor LevelOf(AssemblyDraft d)
        {
            if (!ReferenceEquals(lvSeenOf, d.Level)) { lvSeenOf = d.Level; lvSeen = LevelEditor.FromBlueprint(d.Level); }
            return lvSeen;
        }

        /// <summary>改完一步：能撤销，整份发给服务器。before 是改以前的文本。</summary>
        void LevelSend(string before)
        {
            lvText = lv.ToBlueprint().ToText();
            if (lvText == before) return;
            if (lvText.Length > AssemblyDraft.MaxTextChars) { asmMsg = AsmSaid("the draft is too large"); lv = LevelEditor.FromBlueprint(LevelBlueprint.Parse(before)); lvText = before; lvSel = 0; return; }
            asmUndo.Add(new AsmStep { Kind = AsmReplaced, Text = before }); lvPending++; asmMsg = "";
            NetSend(asmBuf, core.WriteAsmSet(asmBuf, lvText));
        }

        string lvLiveFrom;   // 正按着“＋”“－”、拖着滑条：改以前的文本（没在改是 null）
        /// <summary>按住、拖着改一样设置：画面上马上变，松手才算一步（能撤销）、才发给服务器——不然按住一秒就发几十份。</summary>
        void LevelLive(System.Action change) { if (lvLiveFrom == null) lvLiveFrom = lvText; change(); }
        void LevelLiveDone()
        {
            if (lvLiveFrom == null || Pointer.current != null && Pointer.current.press.isPressed) return;
            string before = lvLiveFrom; lvLiveFrom = null; LevelSend(before);
        }

        /// <summary>手上那一件此刻会摆成什么样；空着手是 null。</summary>
        EditItem LevelHeld() { return lv == null ? null : lvEnd != 0 ? lv.HeldEnd(lvTaken, lvHand.At, lvEnd == LevelNear) : lvTaken != 0 ? lv.HeldAgain(lvTaken, lvHand, lvRoll, lvYaw) : lvPiece >= 0 ? lv.Held(lvPiece, lvHand, lvRoll, lvYaw) : null; }
        /// <summary>手上那一件是哪一种（能怎么转看它）；空着手、在单独挪一头时是 null：不能转。</summary>
        EditKind? LevelHeldKind { get { return lv == null || lvEnd != 0 ? (EditKind?)null : lvTaken != 0 ? (lv.Find(lvTaken) != null ? lv.Find(lvTaken).Kind : (EditKind?)null) : lvPiece >= 0 ? LevelEditor.Catalogue[lvPiece].Kind : (EditKind?)null; } }

        /// <summary>转手上那一件：flat 是水平转（只有箱庭有），不然是歪（横版就是在画面里转）。转不了的不动。</summary>
        void LevelTurn(bool flat, bool fine, bool back)
        {
            var kind = LevelHeldKind; if (kind == null) return;
            if (flat && !lv.Side) lvYaw = lv.TurnedYaw(kind.Value, lvYaw, fine, back);
            else if (lv.Tilts(kind.Value)) lvRoll = LevelEditor.Turned(lvRoll, fine, back);
        }

        // ---- 几样操作：按钮、手柄都走这里 ----

        void LevelPick(int k) { if (lvPiece == k) { LevelDrop(); return; } LevelDrop(); lvWire = 0; lvPiece = k; lvRoll = LevelEditor.FirstRoll(k); lvYaw = 0f; lvHand = lv.Faced(lv.Settled(lvHand, LevelRoomHeld), LevelRoomHeld); asmPage = LevelEditor.PageOf(LevelEditor.Catalogue[k].Kind); if (LevelEditor.Catalogue[k].Floor != RoomFloor.Flat) lvTall = Mathf.Max(lvTall, BallTall); if (BoxBuilding && float.IsNaN(lvRest)) lvRest = lv.Buried(lvHand.At, LevelHeld()); }   // 箱庭：手正埋在东西里，就举到它顶上

        /// <summary>“摆上”“拿起来”：举着就摆上，空着手就把选中的那一件拿起来（线和设置都跟着，摆上以前原处还在）。</summary>
        void LevelConfirm()
        {
            var h = LevelHeld();
            if (h != null)
            {
                if (lv.WhyNotHere(h) != null) return;   // 摆不了：为什么，举着的时候顶上一直写着（LevelState）
                string before = lvText; bool fresh = lvTaken == 0; int piece = lvPiece;
                if (lvEnd != 0) { lv.PutEnd(h); lvSel = h.Id; LevelDrop(); LevelSend(before); return; }   // 单独挪的那一头定下来
                var flat = h.Floor != RoomFloor.Flat ? lv.Items.FindAll(o => o.Kind != EditKind.Room && !lv.OnBall(o.Pos, false)) : null;
                var it = lv.Put(h); lvSel = it.Id;
                int taken = flat == null ? 0 : flat.FindAll(o => lv.OnBall(o.Pos, false)).Count;
                if (fresh) { lvAgain = true; lvAgainPiece = piece; lvAgainRoll = lvRoll; lvAgainYaw = lvYaw; lvAgainHand = lv.NextTo(h, lvHand, lvYaw); }   // 接着往右摆一排
                LevelDrop(); LevelSend(before);
                if (taken > 0) asmMsg = T(taken + " pieces of the flat ground are now inside this ball and follow its curve; UNDO puts them back", "平地上有 " + taken + " 件进了这个球的范围，跟着球面弯了；不想要就“撤销”，把球摆远一些");
                if (fresh && lv.Find(it.Id) == it && lv.AsksForEnd(it)) LevelTakeEnd(it.Id, LevelFar);   // 有两头的：接着摆另一头
                return;
            }
            var sel = lv != null ? lv.Find(lvSel) : null;
            if (sel == null) { asmMsg = T("tap the piece you want on the screen first", "先在画面上点一下要拿的那一件"); return; }
            lvWire = 0; lvTaken = sel.Id; lvRoll = sel.Roll; lvYaw = lv.YawOf(sel); lvHand = lv.TakenUp(sel, lvHand); lvRest = float.NaN; asmMsg = "";
        }

        /// <summary>“删掉”：拿着的（从关卡里拿起来的）、或者选中的那一件；连着它的线一起断。撤销能找回。</summary>
        void LevelRemove()
        {
            int id = lvTaken != 0 ? lvTaken : lvSel;
            if (lv == null || lv.Find(id) == null) { asmMsg = T("tap the piece you want on the screen first", "先在画面上点一下要删的那一件"); return; }
            string before = lvText; lv.Remove(id); lvSel = lvWire = 0; LevelDrop(); LevelSend(before);
        }

        void LevelAgain() { if (!lvAgain) return; LevelDrop(); lvWire = 0; lvPiece = lvAgainPiece; lvRoll = lvAgainRoll; lvYaw = lvAgainYaw; lvHand = lvAgainHand; lvRest = float.NaN; asmPage = LevelEditor.PageOf(LevelEditor.Catalogue[lvPiece].Kind); }

        /// <summary>挪手：往画面右边、往上、往画面里头（只有箱庭）各多少米；不出关卡。箱庭的左右前后按画面的方向算，转了视角也不会反；球面上沿球面走（LevelEditor.Moved）。</summary>
        void LevelMoveHand(float right, float up, float forward = 0f)
        {
            if (lv == null || right == 0f && up == 0f && forward == 0f) return;
            bool was = LevelOnBall; lvHand = lv.Moved(lvHand, lvView, right, up, forward, LevelRoomHeld);
            if (up != 0f || LevelOnBall != was) lvRest = float.NaN;   // 走上了球面：原来的高度对不上了
        }
        /// <summary>手直接到 at 去（点画面），朝向跟着平移；不出关卡、不在球面底下。</summary>
        void LevelHandTo(Vec3 at) { bool room = LevelRoomHeld; lvHand = lv.Settled(lv.Moved(lv.Carried(lvHand, at, room), 0, 0f, 0f, 0f, room), room); }
        /// <summary>“下一个球”：手跳过去，贴着球面；举着的东西跟着去（传送装置的另一头就是这样接到别的星球上）。</summary>
        void LevelNextBall()
        {
            var to = lv.NextBall(ref lvHand); if (to == null) return;
            lvRest = 0f; lvTall = Mathf.Max(lvTall, BallTall * 0.5f); asmMsg = T("now on ", "到了 ") + LevelEditor.RoomName(lv.RoomNumber(to) - 1) + (to.Floor == RoomFloor.Planet ? T(" (planet)", "（星球）") : T(" (shell)", "（壳）"));
        }
        /// <summary>还有没有别的球可以去；举着房间时没有。</summary>
        bool LevelMoreBalls { get { var h = lvHand; return !LevelRoomHeld && lv.NextBall(ref h) != null; } }
        /// <summary>“退出星球编辑”“退出壳编辑”（STN-R153.2）：手到平地上；镜头拉远一些，看得到球。</summary>
        void LevelLeaveBall() { lvHand = lv.OffBall(lvHand, lvView, out lvRest); lvTall = Mathf.Max(lvTall, BallTall); if (LevelOnBall) asmMsg = T("no flat ground beside this ball: make the ground larger first", "这个球旁边没有空的平地：先点空处把“场地”加大"); }
        /// <summary>箱庭：镜头水平转一档（45 度，ARC-R137）。</summary>
        void LevelTurnView(int by) { lvView = (lvView + by + LevelEditor.Views) % LevelEditor.Views; }
        void LevelZoom(float times) { lvTall = Mathf.Clamp(lvTall * times, LevelTallMin, BoxBuilding ? BoxTallMax : LevelTallMax); }

        // ---- 每帧 ----

        /// <summary>台子上的关卡：画模型；自己在拼时还有手上那一件、点画面、方向键和滚轮。</summary>
        void LevelFrame(AssemblySpot spot, Vector3 origin)
        {
            if (!Assembling)
            {
                var d = core.AsmDraft; var ed = LevelOf(d); var fit = LevelFit.Of(ed, spot.Half);
                var picked = d.Held ? ed.PickedBy(d.HeldLevel) : null;   // 他选中的那一件：白边和线旁观的人也看得到
                LevelShow(origin, fit, ed, d.Held && !d.HeldLevel.Picked ? ed.HeldFrom(d.HeldLevel) : null, picked != null ? picked.Id : 0);
                return;
            }
            if (lv == null) return;
            LevelLiveDone();
            lvFit = LevelFit.Of(lv, spot.Half);
            AsmPad();
            LevelKeys();
            if (asmTapPending) LevelTapped(origin);
            asmTapPending = false;
            LevelDragWire(origin);
            lvHand = lv.Settled(lvHand, LevelRoomHeld);   // 刚摆上一个球、放下了一间房间：手不留在球心、地里
            var h = LevelHeld();
            if (h != null && lvEnd == 0 && BoxBuilding && !float.IsNaN(lvRest)) { lvHand.At = lv.AtHeight(lvHand.At, lvRest + lv.HalfTall(h), LevelRoomHeld); h = LevelHeld(); }   // 贴着点到的那个顶
            LevelSendHeld(h);
            var spotOf = lv.Find(lvSel); if (spotOf != null && spotOf.Kind == EditKind.Checkpoint) lvCheckpoint = spotOf.Pos;   // 操作台的面板标出它（P0cApp.LevelPlay.cs）
            LevelShow(origin, lvFit, lv, h, h != null ? 0 : lvSel);
        }

        /// <summary>画台子上的模型，记下标签要写在哪（LevelTags）。</summary>
        void LevelShow(Vector3 origin, LevelFit fit, LevelEditor ed, EditItem held, int selected)
        {
            var turn = ed == lv ? LevelTurned : Quaternion.identity;   // 旁观的人看到的沙盘不转
            view.DrawLevelModel(origin, fit, ed, held, selected, lvDragOn && ed == lv ? lvDrag : -1, lvWireTo, ed == lv ? lvTall / 14f : 0.35f / fit.Scale, ed == lv && !ed.Side ? LevelHandAt(held) : (Vec3?)null, ed == lv && lvEnd == LevelFar, turn, cam);   // 退得远，线就画粗一些，不然时有时无
            lvTagsOf = ed; lvTagsSel = selected; lvTagsAt = view.LevelModelMatrix(origin, fit, turn);
        }

        /// <summary>方向键（WASD 也行）挪手，和按钮同一套“按住越来越快”；滚轮拉远拉近。人这时站着不动（P0cApp.Setup.cs）。</summary>
        void LevelKeys()
        {
            var mouse = Mouse.current;
            if (mouse != null) { float wheel = mouse.scroll.ReadValue().y; if (wheel != 0f) LevelZoom(wheel > 0f ? 0.88f : 1.14f); }
            var kb = Keyboard.current;
            if (kb == null || Typing) return;
            for (int k = 0; k < 4; k++)
            {
                var a = k == 0 ? kb.leftArrowKey : k == 1 ? kb.rightArrowKey : k == 2 ? kb.upArrowKey : kb.downArrowKey;
                var b = k == 0 ? kb.aKey : k == 1 ? kb.dKey : k == 2 ? kb.wKey : kb.sKey;
                if (!a.isPressed && !b.isPressed) continue;
                float d = lvKeys[k].Steps(a.wasPressedThisFrame || b.wasPressedThisFrame, Time.unscaledDeltaTime) * LevelStep;
                float ahead = k == 2 ? d : k == 3 ? -d : 0f;   // 上下键：横版是高低，箱庭是前后（高低用按钮）
                LevelMoveHand(k == 0 ? -d : k == 1 ? d : 0f, BoxBuilding ? 0f : ahead, ahead);
            }
        }

        /// <summary>手此刻在哪（写在顶上、画竖线都用它）：举着就是对齐以后那一件（或者正在挪的那一头）的中心，空着手就是手自己。</summary>
        Vec3 LevelHandAt(EditItem held)
        {
            return held == null ? lvHand.At : lv.Middle(held, lvEnd == LevelFar);
        }

        /// <summary>屏幕上这一点指着关卡里的哪一件（没有是 null）、哪一点：横版是侧视平面上那一点；箱庭见 LevelEditor.Tapped（东西的顶上、侧面，或者手那么高的平面上），rest 是点到的那个顶多高。指不到返回 false。</summary>
        bool LevelAtScreen(Vector2 screen, Vector3 origin, EditItem held, out EditItem it, out Vec3 at, ref float rest)
        {
            it = null; at = default(Vec3);
            if (cam == null) return false;
            var ray = cam.ScreenPointToRay(screen); var into = view.LevelModelMatrix(origin, lvFit, LevelTurned).inverse;
            Vector3 o = into.MultiplyPoint3x4(ray.origin), d = into.MultiplyVector(ray.direction).normalized;
            Vec3 from = new Vec3(o.x, o.y, o.z), dir = new Vec3(d.x, d.y, d.z);
            if (lv.Side && d.z < 1e-3f) return false;
            bool end; var gone = lv.InTheWay(from, lvHand.At, LevelRoomHeld); it = lv.AtRay(from, dir, out end, gone);
            if (!lv.Side) { bool spot = lv.Tapped(from, dir, held, lvHand.At, out at, ref rest, gone); if (!spot && it != null) at = lv.Middle(it); return spot || it != null; }
            at = from + dir * ((lv.PlaneZ - o.z) / d.z);
            return true;
        }

        /// <summary>点在画面上：举着就是手过去；点了“连线”就是连到点到的那一件（点空处不连了）；空着手是选中点到的那一件（点空处不选），手也过去——能连线的等松手才过去，按住拖就是拖线。</summary>
        void LevelTapped(Vector3 origin)
        {
            EditItem it; Vec3 at; float rest = lvRest;
            if (!LevelAtScreen(asmTapAt, origin, LevelHeld(), out it, out at, ref rest)) { if (LevelOnBall) asmMsg = T("that spot still belongs to this ball: tap further away, or press DONE", "那里还算这个球的范围：点远一些，或者按“退出编辑”"); return; }
            if (lvWire != 0) { if (it == null || LevelEditor.IsArea(it.Kind)) lvWire = 0; else LevelLink(lvWire, it.Id); return; }
            if (!LevelHolding)
            {
                lvSel = it != null ? it.Id : 0;
                if (it != null && LevelEditor.Links(it)) { lvDrag = it.Id; lvDragOn = false; lvDragFrom = asmTapAt; lvDragHand = at; lvDragRest = rest; return; }
            }
            LevelHandTo(at); lvRest = rest;
        }

        void LevelSendHeld(EditItem h)
        {
            var of = h ?? lv.Find(lvSel);   // 空着手：发选中的那一件
            var now = of == null ? default(LevelHold) : LevelEditor.HoldOf(of, h == null);
            if ((of != null) == lvSentHas && (of == null || now.Same(lvSent)) || Time.unscaledTime < lvSendAt) return;
            lvSentHas = of != null; lvSent = now; lvSendAt = Time.unscaledTime + 0.15f;
            NetSend(asmBuf, core.WriteAsmHoldLevel(asmBuf, lvSentHas, now));
        }

        /// <summary>沙盘此刻转成什么样：把手站着的那里转回朝上（平地上不转）。</summary>
        Quaternion LevelTurned { get { return Quaternion.Inverse(lvStand); } }
        const float BoxPitch = 50f, BoxViewTurn = 270f;   // 箱庭的镜头俯多少度（ARC-R137）、转视角每秒转多少度（占位）
        /// <summary>拼的时候的镜头：横版正侧面看着手（像《魂斗罗》，ARC-R218），箱庭斜着往下看。左边那一列按钮、底下的零件库压着画面，手落在剩下那一块的正中。</summary>
        void LevelCamera(ref Vector3 focus, ref float dist, ref float pitch, ref Quaternion frame)
        {
            var at = core.AsmAt; var origin = new Vector3(at.Centre.X, at.Top, at.Centre.Z);
            dist = lvTall * lvFit.Scale * 0.5f / Mathf.Tan(25f * Mathf.Deg2Rad);   // 镜头张角 50 度（P0cApp.Render.cs）
            if (BoxBuilding)
            {
                // 箱庭：斜着往下看 50 度，绕着手转；转视角时镜头自己转过去，不是一下跳过去
                lvViewNow = Mathf.MoveTowardsAngle(lvViewNow, lvView * 360f / LevelEditor.Views, BoxViewTurn * Time.unscaledDeltaTime); pitch = BoxPitch;
                var turn = Quaternion.Euler(0f, lvViewNow, 0f); Vec3 up = lv.UpAt(lvHand.At, LevelRoomHeld), ahead = lvHand.Ahead;
                lvStand = Quaternion.RotateTowards(lvStand, Quaternion.LookRotation(new Vector3(ahead.X, ahead.Y, ahead.Z), new Vector3(up.X, up.Y, up.Z)), BoxViewTurn * Time.unscaledDeltaTime);   // 手在球面上走：沙盘跟着转；回到平地就转回来
                focus = origin + ArenaView.LevelOnPad(lvFit, LevelTurned).MultiplyPoint3x4(new Vector3(lvHand.At.X, lvHand.At.Y, lvHand.At.Z)) + turn * Quaternion.Euler(pitch, 0f, 0f) * new Vector3(-0.12f, -0.12f, 0f) * (lvTall * lvFit.Scale);
                frame = view.FrameRot(origin) * turn;
                return;
            }
            var p = lvFit.OnPad(new Vec3(lvHand.At.X - lvTall * 0.12f, lvHand.At.Y - lvTall * 0.12f, lvFit.MidZ - LevelEditor.Depth));
            focus = origin + new Vector3(p.X, p.Y, p.Z);
            frame = view.FrameRot(origin);
            pitch = LevelFit.Tilt(p.Y, dist);   // 镜头不低过台面
        }
    }
}
