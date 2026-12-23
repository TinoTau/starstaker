// 客户端：蓝图试验场的拼装台（STN-R61、R85、R86）。发：开始拼、不拼了、拼上一件、拆一件、手上拿着的那一件、清空、整份换（CAssembly）；
// 收：台子上此刻摆着的——自己的草稿，或者正在看的那个人的（SAssembly）。规矩在 Assembly.cs、ArenaHost.Assembly.cs。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim.Net
{
    public sealed partial class ClientCore
    {
        /// <summary>台子上给我看的是什么（Proto.AsmNone、AsmOwn、AsmWatch）、是谁的（实体，-1 没有）、服务器说的一句话；每收到一次 AsmSeq 加一。</summary>
        public int AsmMode = Proto.AsmNone, AsmOwner = -1, AsmSeq; public string AsmNote = "";
        /// <summary>台子上的那一份：零件和手上拿着的那一件（编辑器坐标：原点在台面正中）。</summary>
        public AssemblyDraft AsmDraft = new AssemblyDraft(AssemblyKind.Vehicle);
        /// <summary>台子在哪：蓝图试验场那一处，或者游历里那个人拼的那一块。</summary>
        public AssemblySpot AsmAt;
        /// <summary>在产区里拼：自己仓库里此刻每种素材有几份（每一步服务器都重发，STN-R135）；不在产区里拼、服务器没有仓库是空的。</summary>
        public int[] AsmStock = new int[0];

        public int WriteAsmOpen(byte[] dst, AssemblyKind kind) { var w = new W(dst); w.U8(Proto.CAssembly); w.U8(Proto.AsmOpen); w.U8((int)kind); return w.N; }
        public int WriteAsmClose(byte[] dst) { var w = new W(dst); w.U8(Proto.CAssembly); w.U8(Proto.AsmClose); return w.N; }
        public int WriteAsmAdd(byte[] dst, int at, BlueprintPart p) { var w = new W(dst); w.U8(Proto.CAssembly); w.U8(Proto.AsmAdd); w.U16(at); Proto.WritePart(ref w, p); return w.N; }
        public int WriteAsmRemove(byte[] dst, int at) { var w = new W(dst); w.U8(Proto.CAssembly); w.U8(Proto.AsmRemove); w.U16(at); return w.N; }
        public int WriteAsmHold(byte[] dst, bool has, BlueprintPart p) { var w = new W(dst); w.U8(Proto.CAssembly); w.U8(Proto.AsmHold); w.U8(has ? 1 : 0); if (has) Proto.WritePart(ref w, p); return w.N; }
        public int WriteAsmHoldLevel(byte[] dst, bool has, LevelHold h) { var w = new W(dst); w.U8(Proto.CAssembly); w.U8(Proto.AsmHoldLevel); w.U8(has ? 1 : 0); if (has) Proto.WriteLevelHold(ref w, h); return w.N; }
        public int WriteAsmBoard(byte[] dst) { var w = new W(dst); w.U8(Proto.CAssembly); w.U8(Proto.AsmBoard); return w.N; }
        public int WriteAsmClear(byte[] dst) { var w = new W(dst); w.U8(Proto.CAssembly); w.U8(Proto.AsmClear); return w.N; }
        public int WriteAsmSet(byte[] dst, string text) { var w = new W(dst); w.U8(Proto.CAssembly); w.U8(Proto.AsmSet); w.Text(text); return w.N; }

        public int WriteAsmExtras(byte[] dst, string text) { var w = new W(dst); w.U8(Proto.CAssembly); w.U8(Proto.AsmExtras); w.Text(text); return w.N; }

        /// <summary>看着的那个人手上那一件变了：只换它，台子上的不动（AsmSeq 不变，界面不用重建）。</summary>
        void ReadAssemblyHeld(ref R r)
        {
            var got = new AssemblyDraft(AsmDraft.Kind); Proto.ReadHeld(ref r, got);
            r.Done();
            if (AsmMode != Proto.AsmWatch) return;   // 没在看别人拼：不理
            AsmDraft.Held = got.Held; AsmDraft.HeldPart = got.HeldPart; AsmDraft.HeldLevel = got.HeldLevel;
        }

        void ReadAssembly(ref R r)
        {
            int mode = r.U8(), owner = r.U16(); string note = r.Str();
            if (mode > Proto.AsmWatch) throw new ProtocolException("an assembly message names state " + mode);
            if (!Welcomed) throw new ProtocolException("an assembly message arrived before the welcome");
            var draft = new AssemblyDraft(AssemblyKind.Vehicle); var at = new AssemblySpot(); var stock = new int[0];
            if (mode != Proto.AsmNone)
            {
                at.Centre = new Vec2(r.F32(), r.F32()); at.Top = r.F32(); at.Half = r.F32(); at.Lab = r.U8() != 0;
                if (float.IsNaN(at.Centre.X) || float.IsNaN(at.Centre.Z) || float.IsNaN(at.Top) || !(at.Half > 0f && at.Half < 2f * FortSpec.MaxHalf)) throw new ProtocolException("an assembly message carries a broken spot");
                int kind = r.U8();
                if (kind >= AssemblyDraft.Kinds) throw new ProtocolException("an assembly message names kind " + kind);
                draft = new AssemblyDraft((AssemblyKind)kind);
                int n = r.U16();
                if (n > draft.Limit) throw new ProtocolException("an assembly message carries " + n + " parts");
                for (int k = 0; k < n; k++) draft.Parts.Add(Proto.ReadPart(ref r));
                Proto.ReadHeld(ref r, draft);
                if (draft.Kind == AssemblyKind.Fort) { string why = draft.SetExtras(r.Text()); if (why != null) throw new ProtocolException("an assembly message carries broken extras: " + why); }
                else if (AssemblyDraft.IsLevel(draft.Kind)) { string why = draft.Set(r.Text()); if (why != null) throw new ProtocolException("an assembly message carries a broken level: " + why); }
                stock = new int[r.U8()]; for (int m = 0; m < stock.Length; m++) stock[m] = (int)Math.Min(r.U32(), int.MaxValue);
            }
            r.Done();
            AsmMode = mode; AsmOwner = owner == Proto.NoEntity ? -1 : owner; AsmNote = note; AsmDraft = draft; AsmAt = at; AsmStock = stock; AsmSeq++;
        }
    }
}
