// 拼装台上给建筑摆家具（STN-R128“把家具也放在蓝图里作为完整零件，不允许拆分或者组装，但允许玩家使用ai识别的物体绑定家具模型”）：零件库的第四页。
// 翻到这一页，能摆家具的设施都打开顶、画成一块地板；挑一件举起来，手到哪间屋就放在哪间屋里（吸格子、不重叠，VehicleEditor.HeldFurniture），“摆上”；空着手点一件，“拿起来”重摆。
// 参考《魔兽世界》家宅的基础模式。每一步整份发家具（CAssembly AsmExtras）；手、镜头、撤销、“再来一件”和拼零件是同一套。绑外观的列表在 P0cApp.AssemblyTools.cs。
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        const int AsmFurniturePage = 3;
        static float FurnScale { get { return FortRules.Pve.Fort.Command.Scale; } }
        int asmFurnKind = -1, asmFurnTurns; string asmFurnLook;       // 手上那一件：哪一种（-1 空着手）、转了几个 90 度、绑着哪个物体
        Furnishing asmFurnPose; FurnitureFit asmFurnFit;              // 它此刻会放成什么样、放不放得下
        int asmFurnSel = -1, asmFurnJust = -1, asmFurnSeen;           // 空着手点中的那一件；刚摆上的是第几件（等服务器发回来就选中它）；上次收到时有几件
        bool asmFurnAgain; Furnishing asmFurnLast;                    // 刚摆上的那一件（“再来一件”）
        readonly List<BlueprintPart> asmOpenRooms = new List<BlueprintPart>();

        /// <summary>正在摆家具（建筑零件库翻到了第四页）。</summary>
        bool AsmFurnishing { get { return AsmFortress && asmPage == AsmFurniturePage; } }
        /// <summary>手上拿着东西：零件或者家具。</summary>
        bool AsmHolding { get { return AsmFurnishing ? asmFurnKind >= 0 : asmPiece >= 0; } }
        bool AsmHoldFits { get { return AsmFurnishing ? asmFurnFit == FurnitureFit.Ok : asmFits; } }
        bool AsmCanAgain { get { return AsmFurnishing ? asmFurnAgain : asmAgain; } }

        /// <summary>翻零件库：手上的放下（零件和家具不能一起拿）。</summary>
        void AsmSetPage(int page) { if (page == asmPage) return; bool was = AsmFurnishing; asmPage = page; if (was != AsmFurnishing) { AsmDrop(); asmFurnSel = asmTapped = -1; } }

        /// <summary>收到新的一份：家具件数变了，选中的下标不再对得上；刚摆上的那一件选中着。</summary>
        void AsmFurnitureReceived()
        {
            if (asmEd.Furniture.Count == asmFurnSeen) return;
            asmFurnSeen = asmEd.Furniture.Count; asmFurnSel = asmFurnJust < asmFurnSeen ? asmFurnJust : -1; asmFurnJust = -1;
        }

        /// <summary>摆家具时的一帧：手上那件会放在哪；画打开顶的屋子、家具、手上那件（放不下偏红）。</summary>
        void AsmFurnitureFrame(Vector3 origin, Vec3 hand)
        {
            asmFurnFit = FurnitureFit.NoRoom;
            if (asmFurnKind >= 0) asmFurnFit = asmEd.HeldFurniture(asmFurnKind, asmFurnLook, hand, asmFurnTurns, FortRules.Pve.Fort.Command, out asmFurnPose);
            AsmSendHeld(false, new BlueprintPart());   // 旁观的人看不到手上的家具（屋子在他们那里是关着的）
            asmOpenRooms.Clear();
            for (int i = 0; i < asmEd.Parts.Count; i++) asmOpenRooms.Add(asmEd.CanFurnish(i) ? asmEd.Floor(i) : asmEd.Parts[i]);
            view.DrawAssembly(origin, asmFit, asmOpenRooms, false, default(BlueprintPart), true, -1, hand);
            for (int k = 0; k < asmEd.Furniture.Count; k++) AsmDrawFurniture(origin, asmEd.Furniture[k], k == asmFurnSel ? new Color(1f, 0.95f, 0.5f) : Color.clear, 1f);
            if (asmFurnKind >= 0 && asmFurnFit != FurnitureFit.NoRoom) AsmDrawFurniture(origin, asmFurnPose, asmFurnFit == FurnitureFit.Ok ? Color.clear : new Color(1f, 0.3f, 0.25f), 0.6f);
        }

        void AsmDrawFurniture(Vector3 origin, Furnishing f, Color mark, float alpha)
        {
            var look = LookOf(f.Look); var q = Furnishings.Dressed(Furnishings.Prop(f), look);
            var c = new Color(q.R, q.G, q.B); if (mark.a > 0f) c = Color.Lerp(c, mark, 0.6f);
            view.DrawAssemblyBox(origin, asmFit, asmEd.FurnitureBox(f, FurnScale, look), c, alpha);
        }

        /// <summary>镜头凑近哪间屋：手上那件要放的、选中那件所在的；都没有就还是上一间，一间都没看过是第一间。返回它相对台面正中在哪（世界里的米）。</summary>
        bool AsmRoomLooked(out Vector3 at)
        {
            at = Vector3.zero;
            if (asmFurnKind >= 0 && asmFurnFit != FurnitureFit.NoRoom) asmFurnRoom = asmFurnPose.Part;
            else if (asmFurnSel >= 0 && asmFurnSel < asmEd.Furniture.Count) asmFurnRoom = asmEd.Furniture[asmFurnSel].Part;
            if (!asmEd.CanFurnish(asmFurnRoom)) { asmFurnRoom = -1; for (int i = 0; i < asmEd.Parts.Count && asmFurnRoom < 0; i++) if (asmEd.CanFurnish(i)) asmFurnRoom = i; }
            if (asmFurnRoom < 0) return false;
            var p = asmEd.Floor(asmFurnRoom).Pos;
            at = new Vector3(p.X - asmFit.Mid.X, p.Y, p.Z - asmFit.Mid.Z) * asmFit.Scale;
            return true;
        }
        int asmFurnRoom = -1;

        /// <summary>点在画面上（o、d 是拼的东西自己的坐标里的射线）：举着就是手过去，空着手选中点到的那一件。</summary>
        void AsmFurnitureTapped(Vec3 o, Vec3 d)
        {
            int part; Vec3 hit;
            int k = asmEd.FurnitureRay(o, d, FurnScale, out part, out hit);
            if (asmFurnKind < 0) asmFurnSel = k;
            else if (part >= 0) { AsmHandTo(hit); asmMsg = ""; }
            else asmMsg = AsmFurnitureWhy(FurnitureFit.NoRoom);   // 点在指挥室、墙、空地上：说为什么不过去（Unity 第二十九次查看：没有任何反应）
        }

        void AsmPickFurniture(int kind)
        {
            if (asmFurnKind == kind) { AsmDrop(); return; }
            asmTookOff = false; asmFurnKind = kind; asmFurnTurns = 0; asmFurnLook = null; asmFurnSel = -1;
        }

        /// <summary>“摆上”、“拿起来”（和零件的“拼上”“拿下来”是同一个按钮）。</summary>
        void AsmFurnitureConfirm()
        {
            if (asmFurnKind < 0)
            {
                if (asmFurnSel < 0 || asmFurnSel >= asmEd.Furniture.Count) { asmMsg = T("tap the piece you want on the screen first", "先在画面上点一下要拿的那一件"); return; }
                var f = asmEd.Furniture[asmFurnSel]; var at = asmEd.FurnitureBox(f, FurnScale, null).Pos;
                AsmExtras(e => e.RemoveFurniture(asmFurnSel));
                asmFurnKind = f.Kind; asmFurnTurns = f.Turns; asmFurnLook = f.Look; asmFurnSel = -1; asmTookOff = true; AsmHandTo(at);
                return;
            }
            if (asmFurnFit != FurnitureFit.Ok) { asmMsg = AsmFurnitureWhy(asmFurnFit); return; }
            asmFurnJust = asmEd.Furniture.Count; asmFurnLast = asmFurnPose; asmFurnAgain = true;
            AsmExtras(e => e.Furniture.Add(asmFurnPose));
            asmFurnKind = -1;
        }

        /// <summary>再举起一件和刚摆上的一样的（种类、方向、外观），手挪到它旁边。</summary>
        void AsmFurnitureAgain()
        {
            if (!asmFurnAgain) return;
            asmTookOff = false;
            asmFurnKind = asmFurnLast.Kind; asmFurnTurns = asmFurnLast.Turns; asmFurnLook = asmFurnLast.Look; asmFurnSel = -1; asmMsg = "";
            if (!asmEd.CanFurnish(asmFurnLast.Part)) return;   // 那座设施拆了
            var next = asmFurnLast; float hx, hz; Furnishings.Extent(next, FurnScale, out hx, out hz);
            next.Z += (next.Z > 0f ? -2f : 2f) * (hz + 0.5f * Furnishings.Snap);
            AsmHandTo(asmEd.FurnitureBox(next, FurnScale, null).Pos);
        }

        /// <summary>改关卡、改家具都走这里：先记下原来的（撤销用），改，整份发给服务器。</summary>
        void AsmExtras(Action<VehicleEditor> change)
        {
            string was = AssemblyDraft.ExtrasText(asmEd);
            change(asmEd);
            asmUndo.Add(new AsmStep { Kind = AsmExtraStep, Text = was }); asmMsg = "";
            NetSend(asmBuf, core.WriteAsmExtras(asmBuf, AssemblyDraft.ExtrasText(asmEd)));
        }

        string AsmFurnitureWhy(FurnitureFit fit)
        {
            return fit == FurnitureFit.Full ? T("this room is full (" + Furnishings.MaxPerFacility + " pieces)", "这间屋摆满了（最多 " + Furnishings.MaxPerFacility + " 件）")
                : fit == FurnitureFit.Doorway ? T("keep the doorway clear", "这里是门口，要空着：往里挪一点")
                : fit == FurnitureFit.Overlaps ? T("something is already there", "这里已经有一件了：换个地方") : T("tap the floor of a facility (not the command room)", "点一下设施的地板（指挥室里不能摆）");
        }

        string AsmFurnitureName(int kind) { return T(Furnishings.All[kind].Name, Furnishings.All[kind].NameZh); }

        /// <summary>顶上第一行：手上是什么、放不放得下、这间屋摆了几件。</summary>
        string AsmFurnitureLine()
        {
            bool any = false; for (int i = 0; i < asmEd.Parts.Count && !any; i++) any = asmEd.CanFurnish(i);
            if (!any) return T("build a facility first: furniture goes inside", "先拼一座设施：家具摆在设施屋里（指挥室不行）");
            if (asmFurnKind >= 0)
                return T("holding: ", "举着：") + AsmFurnitureName(asmFurnKind) + (asmFurnLook != null ? T(" as ", " 外观 ") + LookName(asmFurnLook) : "") + "   " + (asmFurnTurns * 90) + "°   "
                    + (asmFurnFit != FurnitureFit.Ok ? AsmFurnitureWhy(asmFurnFit) : T("it will stand where the ghost is", "会摆在半透明的那个位置") + "   " + asmEd.FurnitureIn(asmFurnPose.Part) + "/" + Furnishings.MaxPerFacility);
            if (asmFurnSel < 0 || asmFurnSel >= asmEd.Furniture.Count) return T("pick furniture below; to move a piece, tap it on the screen", "从下面挑一件家具；要挪哪一件，在画面上点它");
            var f = asmEd.Furniture[asmFurnSel];
            return T("picked: ", "选中了：") + AsmFurnitureName(f.Kind) + (f.Look != null ? T(" as ", " 外观 ") + LookName(f.Look) : "") + T("   PICK UP to move it", "   “拿起来”重新摆");
        }

        /// <summary>给手上的、选中的那一件绑外观；look 是 null：换回占位的样子。</summary>
        void AsmBindLook(string look)
        {
            if (asmFurnKind >= 0) { asmFurnLook = look; return; }
            if (asmFurnSel < 0 || asmFurnSel >= asmEd.Furniture.Count || asmEd.Furniture[asmFurnSel].Look == look) return;
            AsmExtras(e => { var f = e.Furniture[asmFurnSel]; f.Look = look; e.Furniture[asmFurnSel] = f; });
        }
    }
}
