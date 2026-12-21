// 蓝图试验场的拼装台在客户端的那一半（STN-R61“照《王国之泪》：举起、旋转、拼上……拼装位置在大厅中央，别的玩家走近能看到他在拼的东西”、R85、R86；
// ARC-R228 粘表面、R412 45 度一档、5 度微调；TPL-R170、R171 按钮为主、触屏和手柄都能用，不靠快捷键）。
// 走到大厅中央的拼装台跟前按交互键开始拼（再按一下不拼了）：零件库一排按钮挑一件“举起”，它跟着人走——手在人面前（推远、拉近、举高、放低），
// 离已有零件最近的那个面就是它会粘上去的地方（半透明的预览；拼不上偏红）；屏幕上的旋转键三个轴各转 45 度或微调 5 度；“拼上”；拼错了“撤销”；
// 空着手时对着一件按“拿下来”，它从车上拿下来回到手上重举。每一步走对局消息（ArenaHost.Assembly.cs），存在服务器上；旁观的人看到一步一步拼起来。
// 拼好“保存”成自己的蓝图（和原来编辑器存的是同一个接口，/vehicles）；到房间另一头的试验台试开。界面在 P0cApp.AssemblyGui.cs。
using System.Collections.Generic;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        struct AsmStep { public int Kind, At; public BlueprintPart Part; public string Text; }   // 撤销用：Kind 1 拼上了第 At 件、2 拆掉了第 At 件（Part 是它）、3 整份换了（Text 是原来的）
        const int AsmAdded = 1, AsmRemoved = 2, AsmReplaced = 3;

        int asmPiece = -1;                       // 手上拿着零件库里的哪一件（-1 空着手）
        float asmYaw, asmPitch, asmRoll, asmTravel;   // 手上那一件转成的角度；是机构（转动关节、伸缩、摆动）的话开着时转多少、伸多少（ARC-R270，原来编辑器里的 travel -/+）
        float asmUp = 0.3f, asmOut = 1.6f;       // 手离台面多高、在人面前多远（米）
        float exitCarUntil;                      // 屏幕上的“下车”：到这个时刻以前当作按住后退再跳（P0cApp.Input.cs）
        bool asmFits; BlueprintPart asmPose; int asmLift = -1;   // 此刻拿着的会放成什么样、拼不拼得上；空着手时对着的那一件（拿下来用）
        readonly List<AsmStep> asmUndo = new List<AsmStep>();
        readonly List<BlueprintPart> asmMine = new List<BlueprintPart>();   // 自己的草稿（最后一次收到的；走到试验台试开用）
        int asmSeqSeen = -1; VehicleEditor asmEd; VehicleSpec asmSpec;     // 台子上那一份的编辑器（算粘在哪、验证）；收到新的一份时重建
        bool asmHeldSent; BlueprintPart asmHeldWas; float asmHoldAt;       // 发给旁观的人的“手上拿着的”：变了才发，最快 0.15 秒一次
        string asmName = "my-vehicle", asmMsg = "", asmSavedId; bool asmBusy;
        bool lastBlueprintWasAssembly;           // 试验台试的是哪一份：最后一次碰的是拼装台（是），还是蓝图台的编辑器（否）
        readonly byte[] asmBuf = new byte[Proto.MaxMessage];

        bool Assembling { get { return core.Rules != null && AssemblyPad.Possible(core.Rules) && core.AsmMode == Proto.AsmOwn; } }

        /// <summary>
        /// 台子在哪：在拼、在看别人拼时是服务器说的那一处（蓝图试验场那一处，或者游历里那个人脚前的那一块，STN-R93）；
        /// 都不是时，在空间站里是蓝图试验场那一处（摆自己上次拼的）。
        /// </summary>
        bool AsmSpot(out AssemblySpot spot)
        {
            spot = default(AssemblySpot);
            if (core.Rules == null || !AssemblyPad.Possible(core.Rules)) return false;
            if (core.AsmMode != Proto.AsmNone) { spot = core.AsmAt; return true; }
            if (!InStation) return false;
            spot = AssemblyPad.Lab; return true;
        }

        /// <summary>游历里能随地拼（STN-R93）：活着、没在开车。屏幕上出“拼装”键。</summary>
        bool FieldAssemblyShown { get { return core.Rules != null && AssemblyPad.Field(core.Rules) && core.Entity >= 0 && core.Alive && !AsmDriving && phase == Phase.Playing; } }

        /// <summary>拼装台跟前按交互键：没在拼就开始拼，在拼就不拼了（手上的放下）。</summary>
        void AssemblyToggle()
        {
            if (Assembling) { AsmDrop(); NetSend(asmBuf, core.WriteAsmClose(asmBuf)); return; }
            asmMsg = ""; lastBlueprintWasAssembly = true;
            // 手先伸到台子正中附近（人站在台边，离正中四米上下；原来固定 1.6 米够不着零件）。游历里那一块就在脚前 FieldHalf + 1.5 米（服务器定，AssemblyPad.Here）
            var p = core.Predicted.Pos; var c = InStation ? AssemblyPad.Lab.Centre : p;
            asmOut = InStation ? Mathf.Clamp(Mathf.Sqrt((p.X - c.X) * (p.X - c.X) + (p.Z - c.Z) * (p.Z - c.Z)) - 0.5f, 0.5f, 6f) : AssemblyPad.FieldHalf + 1f;
            asmUp = 0.3f;   // 手先放低一点（车身侧面的高度）：原来 0.8 米常常高过平板，轮子都粘到顶上（Unity 查看 r573）
            NetSend(asmBuf, core.WriteAsmOpen(asmBuf, AssemblyKind.Vehicle));
        }

        /// <summary>每帧（空间站里）：收到新的一份就重建编辑器；拼着的时候算手在哪、拿着的会放成什么样、对着哪一件，读手柄；画台子上的东西。</summary>
        void AssemblyFrame()
        {
            if (core.AsmSeq != asmSeqSeen)
            {
                asmSeqSeen = core.AsmSeq;
                asmEd = core.AsmDraft.Editor(asmName); asmSpec = asmEd.Spec(new VehicleRules());
                if (core.AsmMode == Proto.AsmOwn) { asmMine.Clear(); asmMine.AddRange(core.AsmDraft.Parts); }
                if (core.AsmNote.Length > 0) asmMsg = AsmSaid(core.AsmNote);
                if (core.AsmMode == Proto.AsmNone && core.AsmNote.Length > 0) Notice(AsmSaid(core.AsmNote), 6f);   // 不拼了、上车开走了：拼的界面没了，消息照游历里别的提示写（Unity 查看 r573：上车以后什么都没写；r574：写进左上的消息栏压在标题框上）
                if (core.AsmMode != Proto.AsmOwn) { asmPiece = -1; asmUndo.Clear(); }
            }
            AssemblySpot spot;
            if (!AsmSpot(out spot)) return;
            var origin = new Vector3(spot.Centre.X, spot.Top, spot.Centre.Z);
            if (core.AsmMode == Proto.AsmNone)
            {
                // 自己没在拼、也没人可看：在蓝图试验场里时台子上摆着自己上次拼的（Unity 查看 r567：松手以后台子是空的）。车间门口不摆（那里是真的场地）
                if (spot.Lab && asmMine.Count > 0 && core.Entity >= 0 && spot.Watches(core.Predicted.Pos)) view.DrawAssembly(origin, asmMine, false, default(BlueprintPart), true, -1, null);
                return;
            }
            if (asmEd == null) return;
            if (!Assembling) { view.DrawAssembly(origin, core.AsmDraft.Parts, core.AsmDraft.Held, core.AsmDraft.HeldPart, true, -1, null); return; }
            AsmPad();
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (!spot.Lab && kb != null && kb.spaceKey.wasPressedThisFrame && GUIUtility.keyboardControl == 0 && asmSpec != null && asmSpec.Valid) AsmBoard();   // 游历里合规了：在车旁跳一下就上车（和平时上车一样）
            Vec3 hand = AsmHand(spot);
            asmLift = -1; asmFits = false;
            if (asmPiece >= 0)
            {
                int target;
                asmFits = asmEd.HeldPose(asmPiece, hand, asmYaw, asmPitch, asmRoll, out asmPose, out target);
                asmPose.Travel = asmTravel;
                AsmSendHeld(true, asmPose);
            }
            else
            {
                Vec3 n, hit; float d;
                int t = asmEd.NearestFace(hand, out n, out hit, out d);
                if (t >= 0 && d <= VehicleEditor.HoldSnap) asmLift = t;
                AsmSendHeld(false, new BlueprintPart());
            }
            view.DrawAssembly(origin, asmEd.Parts, asmPiece >= 0, asmPose, asmFits, asmLift, origin + new Vector3(hand.X, hand.Y, hand.Z));
        }

        /// <summary>
        /// 手在哪（拼的东西自己的坐标，原点在台面正中）：从人朝台子正中伸出去 asmOut 米、台面以上 asmUp 米。
        /// 不跟人的朝向（Unity 查看 r567：俯视时朝向跟着鼠标，鼠标一挪到按钮上手就跑了）——绕着台子走到哪一边，就拼在哪一边。
        /// </summary>
        Vec3 AsmHand(AssemblySpot spot)
        {
            var p = core.Predicted.Pos; var c = spot.Centre;
            float dx = c.X - p.X, dz = c.Z - p.Z, d = Mathf.Max(0.01f, Mathf.Sqrt(dx * dx + dz * dz));
            var at = new Vec2(p.X + dx / d * asmOut, p.Z + dz / d * asmOut);
            return spot.ToDraft(at, spot.Top + asmUp);
        }

        /// <summary>拼着的时候的镜头（Unity 查看 r567：俯视时台子在人身后被底下的按钮挡住，第三人称背对着台子）：看着台子正中，从人这一侧斜着往下看，台子在画面中间偏上。</summary>
        void AssemblyCamera(ref Vector3 focus, ref float dist, ref float pitch, ref Quaternion frame)
        {
            AssemblySpot spot; if (!AsmSpot(out spot)) return;
            var c = spot.Centre; var p = core.Predicted.Pos;
            // 从哪一边看：开始拼（换了一处台子）的那一刻人在哪一边就定下来，之后不跟着人转（Unity 查看 r574：走近台子正中时方向乱转、镜头翻过去）
            if (!asmViewSet || asmViewAt.X != c.X || asmViewAt.Z != c.Z)
            {
                var d = new Vector3(c.X - p.X, 0f, c.Z - p.Z);
                asmViewDir = d.sqrMagnitude < 1e-4f ? Vector3.forward : d.normalized; asmViewAt = c; asmViewSet = true;
            }
            var dir = asmViewDir;
            // 看的点在台子正中往人这边 2 米：台子在画面中间偏上，近的那一侧不被底下两排零件库盖住（Unity 查看 r569）
            focus = new Vector3(c.X - dir.x * 2f, spot.Top + 0.8f, c.Z - dir.z * 2f);
            var local = view.FrameRot(focus);
            frame = Quaternion.LookRotation(local * dir, local * Vector3.up);
            // 更往下俯着看、退得近一些（原来 12 米、俯 50 度）：身后是墙时镜头不退到墙外面去，画面里是台子不是墙（Unity 查看 r574）
            dist = 11f; pitch = 65f;
        }
        Vector3 asmViewDir = Vector3.forward; Vec2 asmViewAt; bool asmViewSet;

        void AsmSendHeld(bool has, BlueprintPart p)
        {
            bool same = has == asmHeldSent && (!has || (p.Vehicle == asmHeldWas.Vehicle && p.Pos.X == asmHeldWas.Pos.X && p.Pos.Y == asmHeldWas.Pos.Y && p.Pos.Z == asmHeldWas.Pos.Z && p.Yaw == asmHeldWas.Yaw && p.Pitch == asmHeldWas.Pitch && p.Roll == asmHeldWas.Roll));
            if (same || Time.unscaledTime < asmHoldAt) return;
            asmHeldSent = has; asmHeldWas = p; asmHoldAt = Time.unscaledTime + 0.15f;
            NetSend(asmBuf, core.WriteAsmHold(asmBuf, has, p));
        }

        // ---- 几样操作：按钮、手柄都走这里 ----

        /// <summary>从零件库举起第 k 件（再点手上那一件：放下）。</summary>
        void AsmPick(int k) { if (asmPiece == k) { AsmDrop(); return; } asmPiece = k; asmYaw = asmPitch = asmRoll = 0f; asmTravel = VehicleEditor.Catalogue[k].Travel; }

        /// <summary>手上的机构改行程：转动关节、摆动一下 15 度，伸缩一下 0.25 米，夹在能调的范围里（与原来编辑器同一套，VehicleEditor.TravelRange）。</summary>
        void AsmChangeTravel(int dir)
        {
            float lo, hi;
            if (asmPiece < 0 || !VehicleEditor.TravelRange(VehicleEditor.Catalogue[asmPiece].Kind, out lo, out hi)) return;
            asmTravel = Mathf.Clamp(asmTravel + dir * (VehicleEditor.Catalogue[asmPiece].Kind == VehicleKind.Slider ? VehicleEditor.SliderStep : VehicleEditor.HingeStep), lo, hi);
        }
        void AsmDrop() { asmPiece = -1; }
        void AsmTurn(int axis, bool fine, bool back) { if (asmPiece >= 0) VehicleEditor.Turn(ref asmYaw, ref asmPitch, ref asmRoll, axis, fine, back); }

        /// <summary>“拼上”：拿着的拼得上就拼上（手上空了）；空着手、对着一件：把它拿下来重举。</summary>
        void AsmConfirm()
        {
            if (asmPiece >= 0)
            {
                if (!asmFits) { asmMsg = T("bring it closer to a part: it sticks to the face nearest your hand", "靠近已有的零件：离手最近的那个面就是粘上去的地方"); return; }
                int at = asmEd.Parts.Count;
                NetSend(asmBuf, core.WriteAsmAdd(asmBuf, at, asmPose));
                asmUndo.Add(new AsmStep { Kind = AsmAdded, At = at }); asmPiece = -1; asmMsg = "";
                return;
            }
            AsmLiftOff();
        }

        /// <summary>“拿下来”：对着的那一件从车上拿下来，回到手上（原来的角度），可以重新举着拼。</summary>
        void AsmLiftOff()
        {
            if (asmLift < 0 || asmLift >= asmEd.Parts.Count) { asmMsg = T("hold your hand close to a part to take it off", "手靠近一件零件，才拿得下来"); return; }
            var p = asmEd.Parts[asmLift];
            int k = System.Array.FindIndex(VehicleEditor.Catalogue, c => c.Kind == p.Vehicle && Mathf.Abs(c.Half.X - p.Half.X) < 1e-3f && Mathf.Abs(c.Half.Y - p.Half.Y) < 1e-3f && Mathf.Abs(c.Half.Z - p.Half.Z) < 1e-3f);
            NetSend(asmBuf, core.WriteAsmRemove(asmBuf, asmLift));
            asmUndo.Add(new AsmStep { Kind = AsmRemoved, At = asmLift, Part = p });
            if (k >= 0) { asmPiece = k; asmYaw = p.Yaw; asmPitch = p.Pitch; asmRoll = p.Roll; asmTravel = p.Travel; }
            asmMsg = "";
        }

        /// <summary>“撤销”：退回上一步（拼上的拆掉、拆掉的放回原来的位置、清空的换回来）。</summary>
        void AsmUndoStep()
        {
            if (asmUndo.Count == 0) { asmMsg = T("nothing to undo", "没有可以撤销的"); return; }
            var s = asmUndo[asmUndo.Count - 1]; asmUndo.RemoveAt(asmUndo.Count - 1);
            if (s.Kind == AsmAdded) NetSend(asmBuf, core.WriteAsmRemove(asmBuf, s.At));
            else if (s.Kind == AsmRemoved) NetSend(asmBuf, core.WriteAsmAdd(asmBuf, s.At, s.Part));
            else NetSend(asmBuf, core.WriteAsmSet(asmBuf, s.Text));
        }

        /// <summary>“清空”：整份拆掉（撤销能换回来）。</summary>
        void AsmClear()
        {
            if (asmEd.Parts.Count == 0) return;
            asmUndo.Add(new AsmStep { Kind = AsmReplaced, Text = core.AsmDraft.ToText() });
            NetSend(asmBuf, core.WriteAsmClear(asmBuf));
        }

        /// <summary>手柄（TPL-R171）：十字键左右偏航、上下俯仰，两个肩键滚转，按住左扳机是 5 度微调；× 拼上（空着手是拿下来）、□ 撤销、△ 换下一件；右摇杆推远拉近、举高放低。○ 是交互键（不拼了）。</summary>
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
            if (pad.buttonNorth.wasPressedThisFrame) AsmPick((asmPiece + 1) % VehicleEditor.Catalogue.Length);
            if (pad.selectButton.wasPressedThisFrame) { AssemblySpot here; if (AsmSpot(out here) && !here.Lab && asmSpec != null && asmSpec.Valid) AsmBoard(); else AssemblyToggle(); }   // 小键（View）：游历里合规了是上车开走，不然是不拼了
            var rs = pad.rightStick.ReadValue();
            AsmMoveHand(rs.x * Time.unscaledDeltaTime * 2f, rs.y * Time.unscaledDeltaTime * 2f);
        }

        void AsmMoveHand(float outward, float up) { asmOut = Mathf.Clamp(asmOut + outward, 0.5f, 8f); asmUp = Mathf.Clamp(asmUp + up, 0f, 4f); }

        // ---- 打开存过的、保存、试开 ----

        bool asmOpenList; readonly List<string[]> asmList = new List<string[]>(); string asmListMsg = "";

        /// <summary>“打开存过的”：列出自己存过的载具（和原来编辑器的 open 是同一个接口）。</summary>
        void AsmOpenList()
        {
            asmOpenList = !asmOpenList; if (!asmOpenList) return;
            asmList.Clear(); asmListMsg = T("loading...", "正在取……");
            StartCoroutine(Http("GET", "/vehicles?", text => { asmList.AddRange(Rows(text, 2)); asmListMsg = asmList.Count == 0 ? T("you have not saved a vehicle yet", "还没有存过载具") : ""; }, why => asmListMsg = why));
        }

        /// <summary>打开一份存过的：取它的蓝图，整份换到台子上接着拼（撤销能换回原来的）。</summary>
        void AsmOpen(string id, string name)
        {
            asmOpenList = false; asmMsg = T("opening...", "正在打开……");
            StartCoroutine(Http("GET", "/vehicles/" + id + "?", text =>
            {
                if (!Assembling) return;
                // 先照服务器的同一套规矩查一遍（AssemblyDraft.Set）：不是零件库里的零件（内置的样车、别处来的）打不开，名字也不换（Unity 查看 r569：打开 warbuggy 失败了名字却换了）
                string why = new AssemblyDraft(AssemblyKind.Vehicle).Set(text);
                if (why != null) { asmMsg = T("cannot open that one here: ", "这一份不能在拼装台上打开：") + AsmSaid(why); return; }
                asmUndo.Add(new AsmStep { Kind = AsmReplaced, Text = core.AsmDraft.ToText() });
                asmName = VehicleEditor.SafeName(name); asmMsg = "";
                NetSend(asmBuf, core.WriteAsmSet(asmBuf, text));
            }, why => asmMsg = why));
        }

        // ---- 保存、试开 ----

        /// <summary>“保存”：存成自己的蓝图（和原来的编辑器同一个接口；不合规的照样存，只是不能分享，TPL-R53）。then：存好以后拿编号做什么（试开）。拼和保存都不收素材（STN-R86.3）。</summary>
        void AsmSave(System.Action<string> then)
        {
            if (asmBusy) return;
            var bp = new AssemblyDraft(AssemblyKind.Vehicle); bp.Parts.AddRange(asmMine);
            if (bp.Parts.Count == 0) { asmMsg = T("nothing assembled yet", "还没有拼任何东西"); Feed(asmMsg); return; }
            string text = bp.Editor(asmName).ToBlueprint().ToText();
            asmBusy = true; asmMsg = T("saving...", "正在保存……");
            StartCoroutine(Http("POST", "/vehicles?",
                said =>
                {
                    asmBusy = false;
                    string first = said.Split('\n')[0];
                    asmSavedId = first.StartsWith("ok ", System.StringComparison.Ordinal) ? first.Substring(3).Trim() : null;
                    asmMsg = said.Contains("\nincomplete") ? T("saved, but not valid yet: only you can use it", "存了，但还不合规：只有你自己能用") : T("saved as your blueprint", "存成了你的蓝图");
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

        /// <summary>试验台（房间另一头，TPL-R141）试开拼好的车：要合规；存上去、本机登记同一份，进联网的载具试验场；离开试验场回到蓝图试验场。</summary>
        void AssemblyTestDrive()
        {
            var draft = new AssemblyDraft(AssemblyKind.Vehicle); draft.Parts.AddRange(asmMine);
            var spec = draft.Editor(asmName).Spec(new VehicleRules());
            if (!spec.Valid) { Feed(T("this vehicle cannot drive yet: ", "这辆车还开不了：") + AsmProblem(spec.Problems[0])); return; }
            AsmSave(id =>
            {
                // 本机登记同一份（服务器按编号取出存的那一份、照同一个函数登记，名字由内容算，两边一样）。原来拿这个名字去比编号：
                // 自从编号每次随机给（TPL-R60）就永远对不上，悄悄地不开（Unity 查看 r567：试验台按 G 没反应；旧编辑器的试开也是这样）
                Vehicles.Register(draft.Editor(asmName).ToBlueprint(), new VehicleRules());
                LeaveStationQuietly(); stationRoom = StationRoomKind.Blueprint.ToString(); driveBack = false; asmTesting = true;
                ConnectTo("?mode=vehicleyard&vehicle=" + id + "&bots=0", false);
            });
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

        /// <summary>这辆车还缺什么（VehicleSpec 的英文原因）：常见的翻成中文（Unity 查看 r567：顶上写的是英文）。</summary>
        string AsmProblem(string why)
        {
            if (why.Contains("needs parts")) return T(why, "还没有零件");
            if (why.Contains("driver seat")) return T(why, "要有一个驾驶座");
            if (why.Contains("wheel, leg, track or hover")) return T(why, "至少要有一个轮子、腿、履带或浮空器");
            if (why.StartsWith("too heavy", System.StringComparison.Ordinal))
            {
                // “too heavy: 1.7 t on 1.5 t of carrying”：两个数照抄（Unity 查看 r573：括号里是英文）
                var nums = System.Text.RegularExpressions.Regex.Matches(why, @"[0-9]+(\.[0-9]+)?");
                return T(why, "太重了：车重 " + (nums.Count > 0 ? nums[0].Value : "?") + " 吨，贴地的移动组件托得动 " + (nums.Count > 1 ? nums[1].Value : "?") + " 吨——多装几个贴地的轮子、腿或履带");
            }
            if (why.StartsWith("the parts are not all attached", System.StringComparison.Ordinal)) return T(why, "零件没有全粘在一起");
            if (why.StartsWith("one driver seat only", System.StringComparison.Ordinal)) return T(why, "只能有一个驾驶座");
            if (why.StartsWith("too big", System.StringComparison.Ordinal)) return T(why, "太大了");
            return why;
        }

        /// <summary>服务器说的那句话（英文）：常见的翻成中文。</summary>
        string AsmSaid(string note)
        {
            if (note.StartsWith("walk up to", System.StringComparison.Ordinal)) return T(note, "走到蓝图试验场大厅中央的拼装台跟前");
            if (note.StartsWith("you walked away", System.StringComparison.Ordinal)) return T(note, "走开了：不拼了（拼好的都存着）");
            if (note.Contains("parts library")) return T(note, "这不是零件库里的零件");
            if (note.Contains("too far")) return T(note, "离台子正中太远了");
            if (note.Contains("at most")) return T(note, "一份最多 " + AssemblyDraft.MaxParts + " 件");
            if (note.StartsWith("there is no open ground", System.StringComparison.Ordinal)) return T(note, "身边四周都没有空地：走到空一点的地方再拼");
            if (note.StartsWith("get out of the vehicle", System.StringComparison.Ordinal)) return T(note, "先下车再拼");
            if (note.StartsWith("you are driving", System.StringComparison.Ordinal)) return T(note, "开着你拼的车了（它存进了这个产区的停车场）");
            if (note.StartsWith("not enough materials", System.StringComparison.Ordinal)) return T(note, "仓库里的素材不够" + note.Substring(note.IndexOf(':') >= 0 ? note.IndexOf(':') : note.Length).Replace(":", "：").Replace(" more ", " 份 "));
            if (note.StartsWith("there is not enough open ground", System.StringComparison.Ordinal)) return T(note, "这里放不下这辆车");
            if (note.StartsWith("drive it at the test rig", System.StringComparison.Ordinal)) return T(note, "到房间另一头的试验台试开");
            return note;
        }
    }
}
