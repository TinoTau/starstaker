// 产区里现场拼、还没粘在地上的建筑，客户端这一半（STN-R126.2；拼的界面就是拼装台那一套，P0cApp.Assembly*.cs；消息在 ClientCore.Loose.cs）。
// 在场的每一座都画成半透明的，画在粘下去会在的高度（每栋贴着脚下的地，ZoneFort.Place 和服务器同一段）；自己在用的那一座粘不下去时偏红。
// 地主和好友走到一座旁边：下面一条写着几件、能不能粘，“接着拼”“抬起整体”“粘到地上”。抬着时它跟着人走，点一下地面它就过去；转 45 度、5 度，推远拉近左移右移，“放下”“粘到地上”。
// 手柄：十字键左右转（按住左扳机 5 度）、上下推远拉近，△ 粘到地上，□ 放下；拼着的时候按下左摇杆是抬起整体。
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        const float LooseAlpha = 0.6f, LooseOwnAlpha = 0.8f;   // 没粘地的多透；自己正在拼的实一些，和手上那一件分得开（占位）

        /// <summary>一座没粘地的此刻粘下去会是什么样：每件在产区里的位置；粘不下去的原因（英文；null 是粘得下）。它变了、产区里立着的变了才重算。</summary>
        sealed class LooseShape { public int Seq = -1, FortSeq = -1; public List<BlueprintPart> Parts = new List<BlueprintPart>(); public string Problem; }
        readonly Dictionary<LooseView, LooseShape> looseShapes = new Dictionary<LooseView, LooseShape>();   // 按那一座本身记（不按编号：换一个产区编号从头来）
        static readonly AssemblyFit LooseFit = new AssemblyFit { Scale = 1f };

        /// <summary>我能在脚下这个产区里现场拼：地主，或者地主的好友（和“帮好友建造”问的是同一句，P0cApp.FriendBuild.cs）。</summary>
        bool LooseMayBuild { get { return core.Rules != null && AssemblyPad.Field(core.Rules) && CameByShip && landedSlot.Valid && zone != null && zone.Slot == landedSlot && (zone.Mine || builderRole == "friend"); } }
        bool LooseCarrying { get { return core != null && core.Rules != null && core.LooseCarried != null; } }
        /// <summary>正在现场拼的是建筑（不是蓝图试验场的台子）。</summary>
        bool AsmOnSite { get { return Assembling && AsmFortress && !core.AsmAt.Lab; } }

        const string LooseKindKey = "assembly_kind_field";
        /// <summary>产区里按“拼装”拼哪一种：上次在产区里拼的那一种，头一回是建筑（能建的人）；不能建的人只有载具。</summary>
        AssemblyKind AsmFieldKind { get { return LooseMayBuild && PlayerPrefs.GetInt(LooseKindKey, (int)AssemblyKind.Fort) == (int)AssemblyKind.Fort ? AssemblyKind.Fort : AssemblyKind.Vehicle; } }

        LooseShape LooseShapeOf(LooseView l)
        {
            LooseShape s; if (!looseShapes.TryGetValue(l, out s)) looseShapes[l] = s = new LooseShape();
            if (s.Seq == l.Seq && s.FortSeq == core.FortLayoutSeq) return s;
            s.Seq = l.Seq; s.FortSeq = core.FortLayoutSeq; s.Parts.Clear(); s.Problem = null;
            if (l.Parts.Count == 0) return s;
            var bp = new Blueprint { Name = "zone", Parts = new BlueprintPart[l.Parts.Count] };
            for (int i = 0; i < bp.Parts.Length; i++) bp.Parts[i] = ZoneFort.Turned(l.Parts[i], l.Yaw);
            var standing = new Blueprint { Name = "zone", Parts = core.Terrain.HasFort ? core.Terrain.Fort.Parts : new BlueprintPart[0] };
            var p = ZoneFort.Place(standing, bp, l.Centre.X, l.Centre.Z, 0, false, core.Rules, core.Terrain);
            s.Problem = p.Removed > 0 ? ZoneFort.OverlapsStanding : p.Valid ? null : p.Problems[0];
            if (p.Result != null) for (int i = p.Result.Parts.Length - bp.Parts.Length; i < p.Result.Parts.Length; i++) s.Parts.Add(p.Result.Parts[i]);
            else foreach (var part in ZoneFort.Moved(bp, l.Centre.X, l.Centre.Z, 0, core.Rules).Parts) { var q = part; q.Pos.Y += l.Top; s.Parts.Add(q); }   // 定不了型：平着画
            return s;
        }

        /// <summary>每帧：画没粘地的那几座（正在看着拼的那一座由拼装台画）；抬着的时候读手柄、点地面。</summary>
        void LooseFrame()
        {
            if (core.Rules == null || core.Terrain == null || !AssemblyPad.Field(core.Rules)) { if (looseShapes.Count > 0) looseShapes.Clear(); return; }
            var mine = core.LooseCarried;
            if (mine == null) looseHeldId = -1;
            else
            {
                if (looseHeldId != mine.Id) { looseHeldId = mine.Id; looseOff = mine.Centre - core.Predicted.Pos; }   // 刚抬起来
                if (asmTapPending) LooseTapped(mine);
                asmTapPending = false;
                LoosePad(mine);
            }
            if (looseShapes.Count > core.Loose.Count) looseShapes.Clear();   // 有几座没了
            foreach (var l in core.Loose)
            {
                if (core.AsmMode != Proto.AsmNone && l.User >= 0 && !l.Carried && l.User == core.AsmOwner) continue;
                var s = LooseShapeOf(l);
                view.DrawLoose(s.Parts, LooseFit, LooseAlpha, l == mine && s.Problem != null);
            }
        }

        // ---- 抬着 ----

        int looseHeldId = -1; Vec2 looseOff;   // 抬着哪一座、想让它离人多远（连着点几下时不等服务器回来）

        void LooseMove(LooseView l, Vec2 off, float yaw)
        {
            looseOff = LooseFort.Within(off, LooseFort.SpotAt(l.Centre, l.Top, l.Parts).Half);
            NetSend(asmBuf, core.WriteAsmMove(asmBuf, looseOff, yaw));
        }

        /// <summary>往画面里头、往画面右边各挪多少米。</summary>
        void LooseNudge(LooseView l, float outward, float right)
        {
            var f = cam.transform.forward; f.y = 0f; f = f.sqrMagnitude < 1e-4f ? Vector3.forward : f.normalized;
            LooseMove(l, looseOff + new Vec2(f.x * outward + f.z * right, f.z * outward - f.x * right), l.Yaw);
        }
        void LooseTurn(LooseView l, float deg) { LooseMove(l, looseOff, l.Yaw + deg); }

        /// <summary>点在地面上：它的正中到那里去。</summary>
        void LooseTapped(LooseView l)
        {
            if (cam == null) return;
            var ray = cam.ScreenPointToRay(asmTapAt);
            if (ray.direction.y > -1e-3f) return;   // 点在天上
            var at = ray.origin + ray.direction * ((l.Top - ray.origin.y) / ray.direction.y);
            LooseMove(l, new Vec2(at.x, at.z) - core.Predicted.Pos, l.Yaw);
        }

        void LoosePad(LooseView l)
        {
            var pad = Pad; if (pad == null) return;
            float deg = pad.leftTrigger.isPressed ? VehicleEditor.FineStep : VehicleEditor.RotateStep;
            if (pad.dpad.left.wasPressedThisFrame) LooseTurn(l, -deg);
            if (pad.dpad.right.wasPressedThisFrame) LooseTurn(l, deg);
            if (pad.dpad.up.wasPressedThisFrame) LooseNudge(l, 1f, 0f);
            if (pad.dpad.down.wasPressedThisFrame) LooseNudge(l, -1f, 0f);
            if (pad.buttonNorth.wasPressedThisFrame) LooseGlue();
            if (pad.buttonWest.wasPressedThisFrame) NetSend(asmBuf, core.WriteAsmDown(asmBuf));
        }

        void LooseLift() { AsmDrop(); NetSend(asmBuf, core.WriteAsmLift(asmBuf)); }
        void LooseGlue() { AsmDrop(); NetSend(asmBuf, core.WriteAsmGlue(asmBuf)); }

        // ---- 界面 ----

        /// <summary>身边（和服务器同一个距离）最近的一座没粘地的；没有是 null。</summary>
        LooseView LooseBeside()
        {
            LooseView best = null; float d = float.MaxValue; var p = core.Predicted.Pos;
            foreach (var l in core.Loose)
                if (LooseFort.SpotAt(l.Centre, l.Top, l.Parts).Near(p, StationProps.Reach) && Vec2.DistSq(p, l.Centre) < d) { best = l; d = Vec2.DistSq(p, l.Centre); }
            return best;
        }

        /// <summary>此刻能不能粘，写成一句话。</summary>
        string LooseVerdict(LooseView l) { string why = LooseShapeOf(l).Problem; return why == null ? T("it can be glued here", "这里可以粘到地上") : T("cannot be glued here: ", "这里粘不了：") + AsmProblem(why); }

        /// <summary>底部中间那一条（没在拼的时候；和对着地面摆蓝图的那一条同一个位置）：抬着的，或者身边的那一座。</summary>
        void LooseHud(float w, float h)
        {
            if (core.Entity < 0 || !core.Alive || AsmDriving || AnyPanelOpen || groundPlacer != null || friendBuildOpen || !LooseMayBuild) return;
            var l = core.LooseCarried; bool held = l != null;
            if (!held) l = LooseBeside();
            if (l == null) return;
            ClayStyles();
            float right = KeysLeft(w) - 8f, bw = Mathf.Min(held ? 760f : 560f, right - 8f);   // 不伸到右边那一列功能键下面，下沿在提示条（h - 190）上面（Unity 第三十次查看：“好友”盖住“粘到地上”）
            var bar = new Rect(Mathf.Min((w - bw) * 0.5f, right - bw), h - 298f, bw, 104f); Panel(bar);
            if (Event.current.type == EventType.MouseDown && bar.Contains(Event.current.mousePosition)) asmTapOnUi = true;
            bool pad = Pad != null;
            string who = !held && l.User >= 0 ? (core.NameOf(l.User) ?? "#" + l.User) + (l.Carried ? T(" is carrying it", " 正抬着") : T(" is assembling it", " 正在拼")) : LooseVerdict(l);
            bool wrap = ink.wordWrap; ink.wordWrap = true;
            GUI.Label(new Rect(bar.x + 12f, bar.y + 6f, bar.width - 24f, 44f), (held ? T("carrying a building: it walks with you, or tap the ground   ", "抬着：跟着你走，或者点一下地面它就过去   ") : T("not glued to the ground yet (", "还没粘在地上（") + l.Parts.Count + T(" parts)   ", " 件）   ")) + who, ink);
            ink.wordWrap = wrap;
            float x = bar.x + 12f, y = bar.y + 56f, room = bar.width - 24f;
            var green = LooseShapeOf(l).Problem == null ? ClayGo : ClayOff;
            if (!held)
            {
                if (l.User >= 0) return;
                float b = room / 3f;
                if (ClayButton(new Rect(x, y, b - 6f, 38f), T("KEEP BUILDING", "接着拼"))) AsmBegin(AssemblyKind.Fort);
                if (ClayButton(new Rect(x + b, y, b - 6f, 38f), T("LIFT IT", "抬起整体"))) LooseLift();
                if (ClayButton(new Rect(x + b * 2f, y, b - 6f, 38f), T("GLUE DOWN", "粘到地上"), green)) LooseGlue();
                return;
            }
            float u = room / 13f;
            Func<float, string, Color, bool> key = (span, label, c) => { bool hit = ClayButton(new Rect(x, y, u * span - 4f, 38f), label, c); x += u * span; return hit; };
            if (key(1f, "-45", Color.white)) LooseTurn(l, -VehicleEditor.RotateStep);
            if (key(1f, "-5", Color.white)) LooseTurn(l, -VehicleEditor.FineStep);
            if (key(1f, "+5", Color.white)) LooseTurn(l, VehicleEditor.FineStep);
            if (key(1f, "+45", Color.white)) LooseTurn(l, VehicleEditor.RotateStep);
            if (key(1.2f, T("out", "推远"), Color.white)) LooseNudge(l, 1f, 0f);
            if (key(1.2f, T("in", "拉近"), Color.white)) LooseNudge(l, -1f, 0f);
            if (key(1.2f, T("left", "左移"), Color.white)) LooseNudge(l, 0f, -1f);
            if (key(1.2f, T("right", "右移"), Color.white)) LooseNudge(l, 0f, 1f);
            if (key(1.8f, T("PUT DOWN", "放下") + (pad ? " □" : ""), ClayCool)) NetSend(asmBuf, core.WriteAsmDown(asmBuf));
            if (key(2.4f, T("GLUE DOWN", "粘到地上") + (pad ? " △" : ""), green)) LooseGlue();
        }

        /// <summary>现场拼建筑时顶上第二行：没有别的话要说时写能不能粘。每一座单独合不合规不算数：粘下去是和产区里已有的一起查的（TPL-R53）。</summary>
        string LooseState()
        {
            var l = core.Loose.Find(v => v.User == core.Entity && !v.Carried);
            if (l == null || l.Parts.Count == 0) return T("each piece is paid from your warehouse as you put it on; taking it off gives it back", "拼上一件就从你的仓库扣一件，拿下来退回");
            return LooseVerdict(l);
        }

        /// <summary>手上这一件要多少素材、仓库还剩多少（现场拼的才写）。</summary>
        string LoosePrice()
        {
            if (!AsmOnSite || AsmFurnishing || asmPiece < 0) return "";
            int m, n; PartCost.Of(asmPose, core.Rules, out m, out n);
            string left = m < core.AsmStock.Length ? T("  (warehouse: ", "（仓库还有 ") + core.AsmStock[m] + T(")", " 份）") : "";   // STN-R135
            return T("   this piece: ", "   这一件 ") + n + T(" ", " 份 ") + ShortMaterial(m) + left;
        }
    }
}
