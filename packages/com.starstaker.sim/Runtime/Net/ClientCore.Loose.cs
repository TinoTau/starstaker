// 客户端：产区里现场拼、还没粘在地上的建筑（SLoose，STN-R126.2；服务器那一半在 ArenaHost.Loose.cs）。发：抬起整体、挪和转、放下、粘到地上。
using System.Collections.Generic;

namespace StarStaker.Sim.Net
{
    /// <summary>一座没粘地的建筑此刻的样子。User：谁在拼它、抬它（实体，-1 没人）；Yaw：抬着的转了多少度；Seq：每变一次加一（画面据此重算）。</summary>
    public sealed class LooseView
    {
        public int Id, User = -1, Seq; public bool Carried; public Vec2 Centre; public float Top, Yaw;
        public readonly List<BlueprintPart> Parts = new List<BlueprintPart>();
    }

    public sealed partial class ClientCore
    {
        public readonly List<LooseView> Loose = new List<LooseView>();
        /// <summary>我正抬着的那一座；没抬是 null。</summary>
        public LooseView LooseCarried { get { return Entity < 0 ? null : Loose.Find(l => l.Carried && l.User == Entity); } }

        public int WriteAsmLift(byte[] dst) { var w = new W(dst); w.U8(Proto.CAssembly); w.U8(Proto.AsmLift); return w.N; }
        public int WriteAsmDown(byte[] dst) { var w = new W(dst); w.U8(Proto.CAssembly); w.U8(Proto.AsmDown); return w.N; }
        public int WriteAsmGlue(byte[] dst) { var w = new W(dst); w.U8(Proto.CAssembly); w.U8(Proto.AsmGlue); return w.N; }
        /// <summary>抬着的：它的原点离我多远、转成多少度。</summary>
        public int WriteAsmMove(byte[] dst, Vec2 off, float yaw) { var w = new W(dst); w.U8(Proto.CAssembly); w.U8(Proto.AsmMove); w.F32(off.X); w.F32(off.Z); w.F32(yaw); return w.N; }

        void ReadLoose(ref R r)
        {
            if (!Welcomed) throw new ProtocolException("an unfinished building arrived before the welcome");
            int what = r.U8(), id = r.U16();
            var l = Loose.Find(x => x.Id == id);
            if (what == Proto.LooseGone) { r.Done(); if (l != null) Loose.Remove(l); return; }
            if (what != Proto.LoosePlace && what != Proto.LooseParts) throw new ProtocolException("an unfinished building message names kind " + what);
            int user = r.U16(); bool carried = r.U8() != 0;
            var at = new Vec2(r.F32(), r.F32()); float top = r.F32(), yaw = r.F32();
            if (float.IsNaN(at.X + at.Z + top + yaw) || float.IsInfinity(at.X + at.Z + top + yaw)) throw new ProtocolException("an unfinished building stands at a broken place");
            if (l == null && what == Proto.LoosePlace) throw new ProtocolException("unfinished building " + id + " moved before its parts arrived");
            List<BlueprintPart> parts = null;
            if (what == Proto.LooseParts)
            {
                int n = r.U16();
                if (n > FortSpec.MaxParts) throw new ProtocolException("an unfinished building carries " + n + " parts");
                parts = new List<BlueprintPart>(n);
                for (int k = 0; k < n; k++) parts.Add(Proto.ReadPart(ref r));
            }
            r.Done();
            if (l == null) Loose.Add(l = new LooseView { Id = id });
            l.User = user == Proto.NoEntity ? -1 : user; l.Carried = carried; l.Centre = at; l.Top = top; l.Yaw = yaw; l.Seq++;
            if (parts != null) { l.Parts.Clear(); l.Parts.AddRange(parts); }
        }
    }
}
