// 蓝图试验场的拼装台在客户端的那一半（STN-R61“照《王国之泪》：举起、旋转、拼上……拼装位置在大厅中央，别的玩家走近能看到他在拼的东西”、R85、R86；
// ARC-R228 粘表面、R412 45 度一档、5 度微调；TPL-R170、R171 按钮为主、触屏和手柄都能用，不靠快捷键）。
// 走到大厅中央的拼装台跟前按交互键开始拼（再按一下不拼了）：零件库一排按钮挑一件“举起”，它跟着人走——手在人面前（推远、拉近、举高、放低），
// 离已有零件最近的那个面就是它会粘上去的地方（半透明的预览；拼不上偏红）；屏幕上的旋转键三个轴各转 45 度或微调 5 度；“拼上”；拼错了“撤销”；
// 空着手时对着一件按“拿下来”，它从车上拿下来回到手上重举。每一步走对局消息（ArenaHost.Assembly.cs），存在服务器上；旁观的人看到一步一步拼起来。
// 拼好“保存”成自己的蓝图；到房间另一头的试验台试。载具、建筑（STN-R126）共用这一套，不一样的（零件库、名字、还差什么、存哪、怎么试）在 P0cApp.AssemblyKinds.cs；
// 手在哪、点画面、镜头在 P0cApp.AssemblyHand.cs；界面在 P0cApp.AssemblyGui.cs。
using System.Collections.Generic;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        struct AsmStep { public int Kind, At; public BlueprintPart Part; public string Text, Name; }   // 撤销用：Kind 1 拼上了第 At 件、2 拆掉了第 At 件（Part 是它；建筑的 Text 是拆以前挂的关卡和家具）、3 整份换了、4 关卡或家具换了（Text 是原来的）；Name：连名字也换了的（清空、打开一份），原来叫什么
        const int AsmAdded = 1, AsmRemoved = 2, AsmReplaced = 3, AsmExtraStep = 4;

        int asmPiece = -1;                       // 手上拿着零件库里的哪一件（-1 空着手）
        float asmYaw, asmPitch, asmRoll, asmTravel;   // 手上那一件转成的角度；是机构（转动关节、伸缩、摆动）的话开着时转多少、伸多少（ARC-R270，原来编辑器里的 travel -/+）
        float exitCarUntil;                      // 屏幕上的“下车”：到这个时刻以前当作按住后退再跳（P0cApp.Input.cs）
        bool asmFits; BlueprintPart asmPose; int asmLift = -1;   // 此刻拿着的会放成什么样、拼不拼得上；空着手时对着的那一件（拿下来用）
        int asmTapped = -1;   // 在画面上点中的那一件（Unity 第十三次查看：靠手去对准很难，STN-R110.1）；点空处、零件件数变了、拿下来以后清掉
        readonly List<AsmStep> asmUndo = new List<AsmStep>();
        int asmSeqSeen = -1; VehicleEditor asmEd;     // 台子上那一份的编辑器（算粘在哪、验证）；收到新的一份时重建
        VehicleSpec asmSpec; FortSpec asmFort;   // 台子上那一份合不合规：拼载具时是 asmSpec，拼建筑时是 asmFort，另一个是 null
        bool asmHeldSent; BlueprintPart asmHeldWas; float asmHoldAt;       // 发给旁观的人的“手上拿着的”：变了才发，最快 0.15 秒一次
        string asmMsg = "", asmSavedId; bool asmBusy;
        bool lastBlueprintWasAssembly;           // 试验台试的是哪一份：最后一次碰的是拼装台（是），还是蓝图台的编辑器（否）
        readonly byte[] asmBuf = new byte[Proto.MaxMessage];

        bool Assembling { get { return core != null && core.Rules != null && AssemblyPad.Possible(core.Rules) && core.AsmMode == Proto.AsmOwn; } }

        /// <summary>
        /// 台子在哪：在拼、在看别人拼时是服务器说的那一处（蓝图试验场那一处，或者游历里那个人脚前的那一块，STN-R93）；
        /// 都不是时，在空间站里是人所在那间房的那一处（摆自己上次拼的；不在这两间里算蓝图试验场的，反正看不见）。
        /// </summary>
        bool AsmSpot(out AssemblySpot spot)
        {
            spot = default(AssemblySpot);
            if (core.Rules == null || !AssemblyPad.Possible(core.Rules)) return false;
            if (core.AsmMode != Proto.AsmNone) { spot = core.AsmAt; return true; }
            if (!InStation) return false;
            spot = InLevelRoom ? AssemblyPad.Levels : AssemblyPad.Lab; return true;
        }

        /// <summary>游历里能随地拼（STN-R93）：活着、没在开车。屏幕上出“拼装”键。</summary>
        bool FieldAssemblyShown { get { return core.Rules != null && AssemblyPad.Field(core.Rules) && core.Entity >= 0 && core.Alive && !AsmDriving && phase == Phase.Playing; } }

        /// <summary>拼装台跟前按交互键：没在拼就开始拼，在拼就不拼了（手上的放下）。</summary>
        void AssemblyToggle()
        {
            GUIUtility.keyboardControl = 0;   // 名字那一栏不再收键盘
            if (Assembling) { AsmDrop(); NetSend(asmBuf, core.WriteAsmClose(asmBuf)); return; }
            AsmBegin(InStation ? AsmLabKind : AsmFieldKind);   // 产区里能建的人也能现场拼建筑（STN-R126.2，P0cApp.Loose.cs）
        }

        void AsmBegin(AssemblyKind kind)
        {
            asmMsg = ""; if (InStation && !AssemblyDraft.IsLevel(kind)) lastBlueprintWasAssembly = true;
            AsmHandStart();
            NetSend(asmBuf, core.WriteAsmOpen(asmBuf, kind));
        }

        /// <summary>每帧（空间站里）：收到新的一份就重建编辑器；拼着的时候算手在哪、拿着的会放成什么样、对着哪一件，读手柄；画台子上的东西。</summary>
        void AssemblyFrame()
        {
            lvTagsOf = null;
            LooseFrame();   // 产区里还没粘在地上的建筑（P0cApp.Loose.cs）
            if (core.AsmSeq != asmSeqSeen)
            {
                asmSeqSeen = core.AsmSeq;
                AsmReceived();
                if (core.AsmNote.Length > 0) asmMsg = AsmSaid(core.AsmNote);
                if (core.AsmMode == Proto.AsmNone && core.AsmNote.Length > 0) Notice(AsmSaid(core.AsmNote), 6f);   // 不拼了、上车开走了：拼的界面没了，消息照游历里别的提示写（Unity 查看 r573：上车以后什么都没写；r574：写进左上的消息栏压在标题框上）
                if (core.AsmNote.StartsWith("glued to the ground", System.StringComparison.Ordinal)) StartCoroutine(Http("GET", "/zone?" + SlotQuery(landedSlot), SetZone, why => { }));   // 粘住了：本机那份产区跟着换（接着摆蓝图、看管理面板时是新的）
                if (core.AsmMode != Proto.AsmOwn) { asmPiece = -1; if (!AsmLevel) asmUndo.Clear(); }   // 关卡的每一步都是整份：去试玩一趟回来，台子上还是那一份就还能撤销（LevelReceived）
                if (asmEd.Parts.Count != asmPartsSeen) { asmTapped = asmJustPut < asmEd.Parts.Count ? asmJustPut : -1; asmJustPut = -1; }   // 刚拼上的那一件选中着（接着“拿下来”拿的就是它，Unity 第二十八次查看）；别的时候零件件数变了：下标不再对得上（只是收到服务器又发了一遍、件数没变的不清，Unity 第十四次查看）
                asmPartsSeen = asmEd.Parts.Count;
            }
            AssemblySpot spot;
            if (!AsmSpot(out spot)) return;
            var origin = new Vector3(spot.Centre.X, spot.Top, spot.Centre.Z);
            if (core.AsmMode == Proto.AsmNone)
            {
                // 自己没在拼、也没人可看：在蓝图试验场里时台子上摆着自己上次拼的（Unity 查看 r567：松手以后台子是空的）。车间门口不摆（那里是真的场地）
                if (AssemblyDraft.IsLevel(AsmLabKind))
                {
                    var ed = LevelOf(asmMine[(int)AsmLabKind]);
                    if (spot.Lab && ed.Items.Count > 0 && core.Entity >= 0 && spot.Watches(core.Predicted.Pos)) view.DrawLevelModel(origin, LevelFit.Of(ed, spot.Half), ed, null, 0, seenBy: cam);
                    return;
                }
                var mine = asmMine[(int)AsmLabKind].Parts;
                if (spot.Lab && mine.Count > 0 && core.Entity >= 0 && spot.Watches(core.Predicted.Pos)) view.DrawAssembly(origin, spot.Fit(AsmLabKind, mine), mine, false, default(BlueprintPart), true, -1, null);
                return;
            }
            if (asmEd == null) return;
            if (AsmLevel) { LevelFrame(spot, origin); return; }   // 关卡（P0cApp.AssemblyLevel.cs）
            asmFit = spot.Fit(AsmKind, AsmFitParts());   // 拼得超出台子就整个缩小、摆正（STN-R126.1）
            view.Alpha = AsmFortress && !spot.Lab ? LooseOwnAlpha : 1f;   // 没粘地的是半透明的
            AssemblyDraw(spot, origin);
            view.Alpha = 1f;
        }

        void AssemblyDraw(AssemblySpot spot, Vector3 origin)
        {
            if (!Assembling) { view.DrawAssembly(origin, asmFit, core.AsmDraft.Parts, core.AsmDraft.Held, core.AsmDraft.HeldPart, true, -1, null); return; }
            AsmKeepHand();
            AsmPad();
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (!spot.Lab && kb != null && kb.spaceKey.wasPressedThisFrame && !Typing && asmSpec != null && asmSpec.Valid) AsmBoard();   // 游历里合规了：在车旁跳一下就上车（和平时上车一样）
            if (asmTapPending) AsmTapped(origin);   // 点在画面上（不在按钮上）：举着就是手过去，空着手是选那一件
            asmTapPending = false;
            Vec3 hand = asmHandAt = asmFit.Hand(core.Predicted.Pos, asmSwing, asmOut, asmUp);
            asmLift = -1; asmFits = false;
            var shown = AsmShownParts();   // 看机关动、看升起来时画的是那个样子（P0cApp.AssemblyTools.cs）
            if (AsmFurnishing) { AsmFurnitureFrame(origin, hand); return; }   // 摆家具（P0cApp.AssemblyFurniture.cs）
            if (asmPiece >= 0)
            {
                asmFits = asmEd.HeldPose(asmPiece, hand, asmYaw, asmPitch, asmRoll, out asmPose, out asmTarget);
                asmPose.Travel = asmTravel;
                if (AsmBackAsItWas(hand)) { asmPose = asmLifted; asmFits = true; }   // 刚拿下来、还没动：“拼上”就回到原来的地方
                asmBuried = !asmFits && AsmFortress && asmEd.Buried(asmPose);
                AsmSendHeld(true, asmPose);
            }
            else
            {
                Vec3 n, hit; float d;
                int t = asmEd.NearestFace(hand, out n, out hit, out d);
                if (t >= 0 && d <= asmEd.SnapReach) asmLift = t;
                if (asmTapped >= 0 && asmTapped < asmEd.Parts.Count) asmLift = asmTapped;   // 点中的优先（手柄没有点，照旧靠手对准）
                AsmSendHeld(false, new BlueprintPart());
            }
            view.DrawAssembly(origin, asmFit, shown, asmPiece >= 0, asmPose, asmFits, asmLift, hand);
        }

        int asmPartsSeen;

        // ---- 几样操作：按钮、手柄都走这里 ----

        /// <summary>从零件库举起第 k 件（再点手上那一件：放下）。</summary>
        void AsmPick(int k) { if (AsmLevel) { LevelPick(k); return; } if (asmPiece == k) { AsmDrop(); return; } asmPiece = k; asmLiftedOn = asmTookOff = false; asmYaw = asmPitch = asmRoll = 0f; asmTravel = AsmPieces[k].Travel; }

        /// <summary>手上的机构改行程：转动关节、摆动一下 15 度，伸缩一下 0.25 米，夹在能调的范围里（与原来编辑器同一套，VehicleEditor.TravelRange）。</summary>
        void AsmChangeTravel(int dir)
        {
            float lo, hi;
            if (!AsmMech(out lo, out hi)) return;
            asmTravel = Mathf.Clamp(asmTravel + dir * (AsmPieces[asmPiece].Kind == VehicleKind.Slider ? VehicleEditor.SliderStep : VehicleEditor.HingeStep), lo, hi);
        }
        /// <summary>手上拿着的是机构（转动关节、伸缩、摆动）：行程能调到多少；不是返回 false。</summary>
        bool AsmMech(out float lo, out float hi) { lo = hi = 0f; return asmPiece >= 0 && AsmPieces[asmPiece].Class == PartClass.Vehicle && VehicleEditor.TravelRange(AsmPieces[asmPiece].Kind, out lo, out hi); }
        void AsmDrop() { LevelDrop(); asmPiece = -1; asmLiftedOn = false; asmFurnKind = -1; }
        void AsmTurn(int axis, bool fine, bool back) { if (AsmLevel) { LevelTurn(axis == 0 && BoxBuilding, fine, back); return; } if (AsmFurnishing) { if (axis == 0) asmFurnTurns = (asmFurnTurns + (back ? 3 : 1)) & 3; } else if (asmPiece >= 0) VehicleEditor.Turn(ref asmYaw, ref asmPitch, ref asmRoll, axis, fine, back); }

        /// <summary>“拼上”：拿着的拼得上就拼上（手上空了）；空着手、对着一件：把它拿下来重举。</summary>
        void AsmConfirm()
        {
            if (AsmLevel) { LevelConfirm(); return; }
            if (AsmFurnishing) { AsmFurnitureConfirm(); return; }
            if (asmPiece >= 0)
            {
                if (asmBuried) { asmMsg = T("something is already there", "这里已经有一件了，叠不上去：换个地方"); return; }
                if (!asmFits) { asmMsg = T("bring it closer to a part: it sticks to the face nearest your hand", "靠近已有的零件：离手最近的那个面就是粘上去的地方"); return; }
                int at = asmEd.Parts.Count;
                NetSend(asmBuf, core.WriteAsmAdd(asmBuf, at, asmPose));
                asmUndo.Add(new AsmStep { Kind = AsmAdded, At = at }); AsmRemember(); asmPiece = -1; asmMsg = ""; asmJustPut = at;
                return;
            }
            AsmLiftOff();
        }

        /// <summary>“拿下来”：对着的那一件从车上拿下来，回到手上（原来的角度），可以重新举着拼。</summary>
        void AsmLiftOff()
        {
            if (asmLift < 0 || asmLift >= asmEd.Parts.Count) { asmMsg = T("tap the part you want on the screen first (or bring your hand close to it)", "先在画面上点一下要拿的那一件（或者把手靠近它）"); return; }
            var p = asmEd.Parts[asmLift];
            int k = VehicleEditor.PieceIndex(AsmPieces, p);
            NetSend(asmBuf, core.WriteAsmRemove(asmBuf, asmLift));
            asmUndo.Add(new AsmStep { Kind = AsmRemoved, At = asmLift, Part = p, Text = core.AsmDraft.ExtrasText() });
            if (k >= 0) { asmPiece = k; asmYaw = p.Yaw; asmPitch = p.Pitch; asmRoll = p.Roll; asmTravel = p.Travel; asmLifted = p; asmLiftedOn = asmTookOff = true; asmLiftedHand = new Vec3(0f, 0f, 0f); AsmHandTo(p.Pos); }   // 手跟到它原来的地方（原来手还在别处，拿下来就跳走了）
            asmMsg = ""; asmTapped = -1;
        }

        /// <summary>“撤销”：退回上一步（拼上的拆掉、拆掉的放回原来的位置、清空的换回来）。</summary>
        void AsmUndoStep()
        {
            if (asmUndo.Count == 0) { asmMsg = T("nothing to undo", "没有可以撤销的"); return; }
            asmMsg = "";
            var s = asmUndo[asmUndo.Count - 1]; asmUndo.RemoveAt(asmUndo.Count - 1);
            if (s.Kind == AsmAdded) NetSend(asmBuf, core.WriteAsmRemove(asmBuf, s.At));
            else if (s.Kind == AsmRemoved) { NetSend(asmBuf, core.WriteAsmAdd(asmBuf, s.At, s.Part)); if (AsmFortress) NetSend(asmBuf, core.WriteAsmExtras(asmBuf, s.Text)); asmPiece = -1; }   // 拿下来的放回车上：手上那一件也放下（Unity 第十四次查看：撤销以后手上还举着）
            else if (s.Kind == AsmExtraStep) { NetSend(asmBuf, core.WriteAsmExtras(asmBuf, s.Text)); asmFurnKind = -1; }
            else { NetSend(asmBuf, core.WriteAsmSet(asmBuf, s.Text)); if (s.Name != null) AsmRename(AsmKind, s.Name); }
        }

        /// <summary>“清空”：整份拆掉（撤销能换回来）。</summary>
        void AsmClear()
        {
            if (AsmLevel ? lv == null || lv.Items.Count == 0 : asmEd.Parts.Count == 0) return;
            asmMsg = ""; asmUndo.Add(new AsmStep { Kind = AsmReplaced, Text = AsmLevel ? lvText : core.AsmDraft.ToText(), Name = asmNames[(int)AsmKind] });
            if (AsmLevel) AsmRename(AsmKind, AsmFirstNames[(int)AsmKind]);   // 清空就是新的一关：不留着上一关的名字
            lvOpened = true; NetSend(asmBuf, core.WriteAsmClear(asmBuf)); asmUp = 0.3f;   // 手回到台面附近（原来停在拆掉的墙顶那么高）
        }

        /// <summary>手柄（TPL-R171）：十字键左右偏航、上下俯仰，两个肩键滚转，按住左扳机是 5 度微调；× 拼上（空着手是拿下来）、□ 撤销、△ 换下一件、按下右摇杆是再来一件；右摇杆推远拉近、举高放低（拼箱庭：右摇杆左右前后，左摇杆举高放低，右扳机转视角）。○ 是交互键（不拼了）。</summary>
        void AsmPad()
        {
            var pad = Pad;
            if (pad == null) return;
            bool fine = pad.leftTrigger.isPressed;
            if (pad.dpad.left.wasPressedThisFrame) AsmTurn(0, fine, true);
            if (pad.dpad.right.wasPressedThisFrame) AsmTurn(0, fine, false);
            if (pad.dpad.up.wasPressedThisFrame) AsmTurn(1, fine, false);
            if (pad.dpad.down.wasPressedThisFrame) AsmTurn(1, fine, true);
            if (pad.leftShoulder.wasPressedThisFrame) AsmTurn(2, fine, true);
            if (pad.rightShoulder.wasPressedThisFrame) AsmTurn(2, fine, false);
            if (pad.buttonSouth.wasPressedThisFrame) AsmConfirm();
            if (pad.buttonWest.wasPressedThisFrame) AsmUndoStep();
            if (pad.buttonNorth.wasPressedThisFrame && AsmFurnishing) AsmPickFurniture((asmFurnKind + 1) % Furnishings.All.Length);
            else if (pad.buttonNorth.wasPressedThisFrame && AsmLevel) LevelPick((lvPiece + 1) % LevelEditor.Catalogue.Length);
            else if (pad.buttonNorth.wasPressedThisFrame) { AsmPick((asmPiece + 1) % AsmPieces.Length); asmPage = AsmPageOf(AsmPieces[asmPiece]); }
            if (pad.rightStickButton.wasPressedThisFrame) AsmAgain();
            if (pad.leftStickButton.wasPressedThisFrame && AsmOnSite) LooseLift();   // 现场拼的建筑：抬起整体
            if (pad.selectButton.wasPressedThisFrame) { AssemblySpot here; if (AsmSpot(out here) && !here.Lab && asmSpec != null && asmSpec.Valid) AsmBoard(); else AssemblyToggle(); }   // 小键（View）：游历里合规了是上车开走，不然是不拼了
            if (BoxBuilding)
            {
                if (pad.rightTrigger.wasPressedThisFrame) LevelTurnView(1);
                float lift = pad.leftStick.ReadValue().y; if (Mathf.Abs(lift) > 0.2f) LevelMoveHand(0f, lift * Time.unscaledDeltaTime * lvTall * 0.5f);   // 人站着不动，左摇杆空着
            }
            var rs = pad.rightStick.ReadValue();
            if (rs.sqrMagnitude > 0.01f && AsmLevel) LevelMoveHand(rs.x * Time.unscaledDeltaTime * lvTall, BoxBuilding ? 0f : rs.y * Time.unscaledDeltaTime * lvTall, rs.y * Time.unscaledDeltaTime * lvTall);
            else if (rs.sqrMagnitude > 0.01f) AsmMoveHand(rs.x * Time.unscaledDeltaTime * 2f / asmFit.Scale, 0f, rs.y * Time.unscaledDeltaTime * 2f / asmFit.Scale);
        }

        // ---- 打开存过的、保存、试开 ----

        readonly List<string[]> asmList = new List<string[]>(); string asmListMsg = "";

        /// <summary>“打开存过的”：列出自己存过的（正在拼的那一种）。</summary>
        void AsmOpenList()
        {
            asmListOf = asmOpenList ? AsmListNone : AsmListSaved; asmListPage = 0; asmListDelete.Reset(); if (!asmOpenList) return;
            asmList.Clear(); asmListMsg = T("loading...", "正在取……");
            StartCoroutine(Http("GET", AsmPath + "?", text => { if (asmListOf != AsmListSaved) return; asmList.AddRange(Rows(text, 2)); if (AsmLevel) for (int k = 0; k < LevelSamples.Length; k++) asmList.Add(new[] { LevelSample + k, T("sample: " + LevelSamples[k]().Name, LevelSampleZh[k]) }); asmListMsg = asmList.Count == 0 ? T("nothing saved yet", "还没有存过") : ""; }, why => asmListMsg = why));
        }

        TwoTap asmListDelete;   // 点过一下“删除”、等再点一下的那一份

        /// <summary>删掉自己存过的一份（ARC-R337、R338；和旧编辑器同一个接口）：只删存着的蓝图，台子上正拼着的、产区里已经摆下的都不动。</summary>
        void AsmDelete(string[] row)
        {
            asmMsg = T("deleting...", "正在删……");
            StartCoroutine(Http("DELETE", AsmPath + "/" + row[0] + "?", _ =>
            {
                asmMsg = T("deleted: ", "删掉了：") + row[1];
                if (asmListOf != AsmListSaved || !asmList.Remove(row)) return;   // 列表关了、换了一张
                if (asmList.Count == 0) asmListMsg = T("nothing saved yet", "还没有存过");
            }, why => asmMsg = T("not deleted: ", "没删掉：") + why));
        }

        /// <summary>打开一份存过的：取它的蓝图，整份换到台子上接着拼（撤销能换回原来的）。</summary>
        void AsmOpen(string id, string name)
        {
            asmMsg = T("opening...", "正在打开……"); var kind = AsmKind;
            if (id.StartsWith(LevelSample, System.StringComparison.Ordinal)) { AsmUse(kind, LevelSamples[int.Parse(id.Substring(LevelSample.Length))]().ToText(), name); return; }
            StartCoroutine(Http("GET", AsmPath + "/" + id + "?", text => AsmUse(kind, text, name), why => asmMsg = why));
        }

        /// <summary>整份换成 text 这一份（存过的、内置的样子）。</summary>
        void AsmUse(AssemblyKind kind, string text, string name)
        {
            if (!Assembling || AsmKind != kind) return;   // 不拼了、换了一种
            // 先照服务器的同一套规矩查一遍（AssemblyDraft.Set）：不是零件库里的零件（内置的样车、别处来的）打不开，名字也不换（Unity 查看 r569：打开 warbuggy 失败了名字却换了）
            string why = new AssemblyDraft(kind).Set(text);
            if (why != null) { asmMsg = T("cannot open that one here: ", "这一份不能在拼装台上打开：") + AsmSaid(why); return; }
            asmUndo.Add(new AsmStep { Kind = AsmReplaced, Text = AsmLevel ? lvText : core.AsmDraft.ToText(), Name = asmNames[(int)kind] });
            AsmRename(kind, name); asmMsg = AsmOnSite ? T("paid from your warehouse; undo gives it back", "素材从你的仓库扣了；“撤销”就退回") : "";
            lvOpened = true; NetSend(asmBuf, core.WriteAsmSet(asmBuf, text)); LevelDrop();
        }
        // 内置的关卡：列在自己存过的后面，打开了照着改（旧编辑器里也有这几张）
        const string LevelSample = "sample:";
        static readonly System.Func<LevelBlueprint>[] SideSamples = { Levels.SideTest, Levels.PuzzleTest, Levels.LiftTest, Levels.Showcase }, BoxSamples = { Levels.BoxTest, Levels.RoomsTest, Levels.PlanetsTest, Levels.CurvedMechsTest };
        static readonly string[] SideSampleZh = { "样子：横版测试", "样子：解谜测试", "样子：升降测试", "样子：展示关" }, BoxSampleZh = { "样子：箱庭测试", "样子：两个房间", "样子：三个星球穿梭", "样子：星球上的机关" };
        System.Func<LevelBlueprint>[] LevelSamples { get { return AsmKind == AssemblyKind.BoxLevel ? BoxSamples : SideSamples; } }
        string[] LevelSampleZh { get { return AsmKind == AssemblyKind.BoxLevel ? BoxSampleZh : SideSampleZh; } }

        // ---- 保存、试开 ----

        /// <summary>“保存”：存成自己的蓝图（和原来的编辑器同一个接口；不合规的照样存，只是不能分享，TPL-R53）。then：存好以后拿编号做什么（试开）。拼和保存都不收素材（STN-R86.3）。</summary>
        void AsmSave(AssemblyKind kind, System.Action<string> then)
        {
            if (asmBusy) return;
            var mine = AsmDraftOf(kind);
            if (AssemblyDraft.IsLevel(kind) ? LevelOf(mine).Items.Count == 0 : mine.Parts.Count == 0) { asmMsg = T("nothing assembled yet", "还没有拼任何东西"); Feed(asmMsg); return; }
            string text = AssemblyDraft.IsLevel(kind) ? mine.Level.Named(asmNames[(int)kind]).ToText() : AsmBlueprint(kind).ToText();
            asmBusy = true; asmMsg = T("saving...", "正在保存……");
            StartCoroutine(Http("POST", AsmPathOf(kind) + "?",
                said =>
                {
                    asmBusy = false;
                    string first = said.Split('\n')[0];
                    asmSavedId = first.StartsWith("ok ", System.StringComparison.Ordinal) ? first.Substring(3).Trim() : null;
                    asmMsg = said.Contains("\nlooks removed") ? T("saved; looks that are not yours were taken off", "存了；不是你自己的外观换回了占位的样子") : said.Contains("\nincomplete") && AssemblyDraft.IsLevel(kind) ? (LevelClearedNow ? T("saved on the server; UPLOAD lets others play it", "存在服务器上了；点“上传”才给别人玩") : T("saved on the server; clear it yourself before others can play it", "存在服务器上了；自己通关以后才能给别人玩")) : said.Contains("\nincomplete") ? T("saved, but not valid yet: only you can use it", "存了，但还不合规：只有你自己能用") : T("saved as your blueprint", "存成了你的蓝图");
                    if (then != null && asmSavedId != null) then(asmSavedId);
                },
                why => { asmBusy = false; asmMsg = T("not saved: ", "没存上：") + why; Feed(asmMsg); },
                text));
        }

        /// <summary>“上车开走”（STN-R93.3“拼上驾驶座就能开”）：游历里拼的、合规了的，就在那一块变成一辆真车，人坐进去；素材这时由服务器一次扣（STN-R93.2），车存进这个产区的停车场（STN-R94.1）。</summary>
        void AsmBoard()
        {
            if (asmSpec == null || !asmSpec.Valid) { asmMsg = T("it cannot drive yet: ", "还开不了：") + (asmSpec != null && asmSpec.Problems.Count > 0 ? AsmProblem(asmSpec.Problems[0]) : ""); return; }
            AsmDrop();
            NetSend(asmBuf, core.WriteAsmBoard(asmBuf));
        }

        bool asmTesting;   // 从试验台去试开拼好的车：在载具试验场里标出自己的那一辆、写怎么上车（回到空间站就没了）

        /// <summary>
        /// 载具试验场里：自己拼的那辆停在出生点南边约 20 米（Battlefield 的 Yard.Parks，最后一辆），要走过去、在车旁跳一下才上车（ARC-R241）——
        /// Unity 查看 r569 时不知道，以为没开成。没上车时在它头顶画一个黄色标记。
        /// </summary>
        void AssemblyYardMark()
        {
            if (!asmTesting || core.Rules == null) return;
            if (InStation) { asmTesting = false; return; }
            if (!core.Rules.Yard.Enabled || AsmDriving) return;
            int mine = core.Rules.Yard.Units[core.Rules.Yard.Units.Length - 1];
            for (int id = 0; id < core.EntityCount; id++)
            {
                RemoteEntity e;
                if (!core.GetRemote(id, clockMs, out e) || !e.Alive || e.Unit != mine) continue;
                view.DrawMarker(new Vector3(e.Pos.X, e.Y + 3.5f, e.Pos.Z), new Color(0.98f, 0.85f, 0.3f), 2.5f);
            }
        }
        bool AsmDriving { get { return core.Entity >= 0 && core.Unit >= 0 && core.Unit < core.Rules.Units.Length && core.Rules.Units[core.Unit].Vehicle != null; } }

        /// <summary>服务器说的那句话（英文）：常见的翻成中文。</summary>
        string AsmSaid(string note)
        {
            string fort = AsmFortProblem(note);   // 粘到地上时服务器按产区的规矩查出来的（和“还差什么”同一张翻译）
            if (fort != null) return T(note, fort);
            string zh = ZhOf(asmZh, note);
            if (zh != null) return T(note, zh);
            if (note.StartsWith("you walked away", System.StringComparison.Ordinal)) return T(note, core.Rules != null && AssemblyPad.Field(core.Rules) && asmOwnKind == (int)AssemblyKind.Fort ? "走开了：不拼了（那一座留在原地，回来能接着拼）" : "走开了：不拼了（拼好的都存着）");
            if (note.Contains("parts library")) return T(note, "这不是零件库里的零件");
            if (note.Contains("too far")) return T(note, "离台子正中太远了");
            if (note.Contains("draft is too large")) return T(note, "太大了，存不下：少拼几件");
            if (note.Contains("at most")) return T(note, "一份最多 " + core.AsmDraft.Limit + " 件");
            if (note.StartsWith("not enough materials", System.StringComparison.Ordinal)) return T(note, "仓库里的素材不够" + note.Substring(note.IndexOf(':') >= 0 ? note.IndexOf(':') : note.Length).Replace(":", "：").Replace(" more ", " 份 "));
            return ServerSays(note);
        }
        static readonly string[][] asmZh =
        {
            new[] { "glued to the ground", "粘住了：20 秒建成。走到墙根（3 米以内）站定 3 秒能加快" },
            new[] { "someone else is working", "有人正在拼它、抬它" },
            new[] { "levels are assembled only", "关卡只能在空间站的内部世界安保测试房间里拼" },
            new[] { "that level is not a side-scroller", "这是箱庭关卡：换到“箱庭关卡”再打开" },
            new[] { AssemblyDraft.NotBox, "这是横版关卡：换到“横版关卡”再打开" },
            new[] { "you let go", "松手了：它回到了抬起来以前的地方" },
            new[] { "a match starts here", "这里开打了：没粘地的建筑收走了，素材退给了地主" },
            new[] { "put it down first", "先放下再拼" },
            new[] { "nothing is assembled", "还没有拼任何东西" },
            new[] { "there is no unfinished building", "身边没有还没粘地的建筑" },
            new[] { "too many unfinished", "没粘地的建筑太多了（最多 " + LooseFort.MaxInZone + " 座）：先粘一座" },
            new[] { "walk up to the assembly pad in the middle of the inner-world", "走到内部世界安保测试房间正中的拼装台跟前" },
            new[] { "walk up to", "走到蓝图试验场大厅中央的拼装台跟前" },
            new[] { "it is made: nobody drives it", "造出来了：没人开，停在这里等你的指令" },
            new[] { "there is no open ground", "身边四周都没有空地：走到空一点的地方再拼" },
            new[] { "get out of the vehicle", "先下车再拼" },
            new[] { "you are driving", "开着你拼的车了（它存进了这个产区的停车场）" },
            new[] { "there is not enough open ground", "这里放不下这辆车" },
            new[] { "drive it at the test rig", "到房间另一头的试验台试开" },
        };
    }
}
