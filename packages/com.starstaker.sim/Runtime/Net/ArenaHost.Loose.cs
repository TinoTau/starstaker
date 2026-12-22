// 对局宿主：产区里现场拼、还没粘在地上的建筑（STN-R126.2；一座的数据和算法在 LooseFort.cs）。只有游历里有。
// 房间记着一张表：每一座的零件、在哪、每一件谁付的。进场的人先收到整张表，之后哪一座变了发哪一座（SLoose）——走开了也还在，在场的人都看得到。
// 拼：和拼装台同一套消息（ArenaHost.Assembly.cs），只是草稿就是这一座；每一步先算该收谁、退给谁（LooseFort.Settle），一次结清了才算数（LoosePay）。
// 抬起整体、放下、粘到地上：AsmLift、AsmMove、AsmDown、AsmGlue。粘到地上交给服务器（LooseGlue）：和摆存好的蓝图同一段规矩、同样 20 秒建成。
// 一座同时只有一个人在拼或在抬。人都离开产区、产区开打了：没粘地的都消失，素材退给地主（ReturnLoose）。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim.Net
{
    public sealed partial class ArenaHost
    {
        /// <summary>这个人此刻能不能在这个产区里现场拼建筑、抬、粘（按身份；服务器给）：能是 null，不能是原因。不给（测试、单机）就谁也不能。</summary>
        public Func<string, string> LooseBuilder;
        /// <summary>现场拼的一步的账：谁动的手、他要付多少、退给谁多少（按身份）。一次结清返回 null；不够返回原因，什么都不变。服务器同时记下没粘地的一共押着多少。</summary>
        public Func<string, int[], Dictionary<string, int[]>, string> LoosePay;
        /// <summary>没粘地的都收走了：这么多素材退给地主。</summary>
        public Action<int[]> LooseReturned;
        /// <summary>粘到地上：谁粘的、这一座的蓝图（素材早付过了）、原点在哪。成了返回 null（这一局的场地这时已经换好了）；和别的建筑冲突、不合规返回原因。</summary>
        public Func<string, Blueprint, Vec2, string> LooseGlue;

        readonly List<LooseFort> loose = new List<LooseFort>(); int nextLoose = 1;
        /// <summary>此刻没粘地的那几座（测试、服务器看）。</summary>
        public IReadOnlyList<LooseFort> Loose { get { return loose; } }

        string LooseProblem(Session s)
        {
            if (!AssemblyPad.Field(Rules)) return "buildings are assembled on the ground only while visiting a zone";
            if (s.Entity < 0 || !Sim.E[s.Entity].Alive || Sim.IsAway(s.Entity)) return "you are not here";
            if (Sim.IsDriving(s.Entity)) return "get out of the vehicle first";
            return LooseBuilder == null || s.Key == null ? "only the landlord and the landlord's friends can build in this zone" : Ask("checking who may build here", () => LooseBuilder(s.Key));
        }

        /// <summary>s 正在用的那一座；没有就是身边（和走到拼装台跟前同一个距离）最近的一座。都没有是 null。</summary>
        LooseFort LooseNear(Session s)
        {
            if (s.Loose != null) return s.Loose;
            LooseFort best = null; float d = float.MaxValue; var p = Sim.E[s.Entity].M.Pos;
            foreach (var l in loose) if (l.Spot.Near(p, StationProps.Reach) && Vec2.DistSq(p, l.Centre) < d) { best = l; d = Vec2.DistSq(p, l.Centre); }
            return best;
        }
        const string LooseBusy = "someone else is working on this one";

        /// <summary>开始拼建筑：身边有一座没粘地的就接着拼它，没有就在脚前开始新的一座。不行返回原因。</summary>
        string OpenLoose(Session s, out LooseFort l)
        {
            l = null;
            string why = LooseProblem(s);
            if (why != null) return why;
            l = LooseNear(s);
            if (l != null) return l.User >= 0 && l.User != s.Id ? LooseBusy : l.Carried ? "put it down first" : null;
            if (loose.Count >= LooseFort.MaxInZone) return "too many unfinished buildings in this zone: glue one to the ground first";
            AssemblySpot spot;
            why = AssemblyPad.Here(Sim.Terrain, Sim.E[s.Entity].M.Pos, Sim.E[s.Entity].M.Facing, out spot);
            if (why != null) return why;
            l = new LooseFort(nextLoose); nextLoose = nextLoose % 65535 + 1;   // 线上是 u16
            l.Centre = new Vec2(-1f, -1f); l.MoveTo(spot.Centre.X, spot.Centre.Z, Rules, Sim.Terrain);
            loose.Add(l);
            return null;
        }

        /// <summary>s 不用手上那一座了（不拼了、走开了、换了一种、断开了）：抬着的放回原处；一件都没有的就没了。</summary>
        void LetGo(Session s, double nowMs)
        {
            var l = s.Loose; if (l == null) return;
            s.Loose = null; l.User = -1; l.Room = 0f;
            bool carried = l.Carried; l.Down(true, Rules, Sim.Terrain);
            if (!loose.Contains(l)) return;
            if (l.Draft.Parts.Count == 0) DropLoose(l, nowMs); else SendLoose(l, nowMs, carried);
        }

        /// <summary>拼装的一步（change 改的是 s 的草稿）：蓝图试验场的不收素材，直接改；产区里现场拼的改完要结账，结不了就改回去。</summary>
        string AssemblyStep(Session s, Func<string> change)
        {
            var l = s.Loose;
            if (l == null) return change();
            string why = LooseProblem(s);   // 每一步都问：好友关系可能刚断、产区可能刚开打
            if (why != null) return why;
            string before = l.Draft.ToText(); var was = new List<BlueprintPart>(l.Draft.Parts);
            why = change();
            if (why != null) return why;
            int[] cost; Dictionary<string, int[]> back;
            var by = LooseFort.Settle(was, l.Payers, l.Draft.Parts, s.Key, Rules, out cost, out back);
            if (Array.Exists(cost, c => c > 0) || back.Count > 0)
            {
                why = LoosePay == null ? "this server keeps no warehouses" : Ask("taking the materials", () => LoosePay(s.Key, cost, back));
                if (why != null) { l.Draft.Set(before); return why; }
            }
            l.Payers.Clear(); l.Payers.AddRange(by);
            l.Room = s.AsmAt.Half;
            s.AsmAt = l.Spot;   // 拼大了，那一块地跟着大
            return null;
        }

        /// <summary>要抬、要粘的那一座：正在拼、抬着的，或者身边最近的。不行返回原因。</summary>
        string LooseToMove(Session s, out LooseFort l)
        {
            l = null;
            string why = LooseProblem(s);
            if (why != null) return why;
            l = LooseNear(s);
            return l == null ? "there is no unfinished building beside you" : l.User >= 0 && l.User != s.Id ? LooseBusy : l.Draft.Parts.Count == 0 ? "nothing is assembled yet" : null;
        }

        /// <summary>“抬起整体”。</summary>
        void LiftLoose(Session s, double nowMs)
        {
            LooseFort l; string why = LooseToMove(s, out l);
            if (why != null) { SendAssembly(s, nowMs, why); return; }
            if (l.Carried) return;
            StopAssembling(s, nowMs, "");
            s.Loose = l; l.User = s.Id;
            l.Lift(Sim.E[s.Entity].M.Pos, Rules, Sim.Terrain);
            SendLoose(l, nowMs, true);
        }

        /// <summary>“粘到地上”。没成就还是原来那样，告诉他为什么。</summary>
        void GlueLoose(Session s, double nowMs)
        {
            LooseFort l; string why = LooseToMove(s, out l);
            if (why == null) { var bp = l.ToBlueprint(); why = LooseGlue == null ? "this server keeps no zones" : Ask("gluing it to the ground", () => LooseGlue(s.Key, bp, l.Centre)); }
            if (why != null) { SendAssembly(s, nowMs, why); return; }
            DropLoose(l, nowMs);
            EndLoose(s, nowMs, LooseGlued);
        }
        /// <summary>s 不拼、不抬手上那一座了，告诉他一句为什么。</summary>
        void EndLoose(Session s, double nowMs, string note) { if (s.Assembling) StopAssembling(s, nowMs, note); else { LetGo(s, nowMs); SendAssembly(s, nowMs, note); } }
        const string LooseGlued = "glued to the ground: it takes 20 s to build";

        void ReceiveLoose(Session s, int action, ref R r, double nowMs)
        {
            float x = 0f, z = 0f, yaw = 0f;
            if (action == Proto.AsmMove)
            {
                x = r.F32(); z = r.F32(); yaw = r.F32();
                if (float.IsNaN(x + z + yaw) || float.IsInfinity(x + z + yaw)) throw new ProtocolException("a carried building was moved to a place that is not a number");
            }
            r.Done();
            if (action == Proto.AsmLift) { LiftLoose(s, nowMs); return; }
            if (action == Proto.AsmGlue) { GlueLoose(s, nowMs); return; }
            var l = s.Loose;
            if (l == null || !l.Carried) return;   // 没抬着（刚被收走了）：不理
            if (action == Proto.AsmMove) { l.Aim(new Vec2(x, z), yaw % 360f); l.Follow(Sim.E[s.Entity].M.Pos, Rules, Sim.Terrain); SendLoose(l, nowMs, false); return; }
            l.Down(false, Rules, Sim.Terrain); s.Loose = null; l.User = -1;
            SendLoose(l, nowMs, true);
        }

        /// <summary>每一步：抬着的跟着人走；抬的人倒下了、上了车、进了内部关卡，就放回抬起来以前的地方。</summary>
        void StepLoose(double nowMs)
        {
            for (int k = 0; k < sessionList.Count; k++)
            {
                var s = sessionList[k]; var l = s.Loose;
                if (l == null || !l.Carried) continue;
                int e = s.Entity;
                if (e < 0 || !Sim.E[e].Alive || Sim.IsAway(e) || Sim.IsDriving(e)) EndLoose(s, nowMs, "you let go: it is back where you lifted it");
                else if (l.Follow(Sim.E[e].M.Pos, Rules, Sim.Terrain)) SendLoose(l, nowMs, false);
            }
        }

        /// <summary>
        /// 没粘地的都收走，素材退给地主（STN-R126.2“所有玩家离开产区时消失，材料返还归地主”）：人都走了时宿主自己调；产区开打、房间算坏了时由服务器调。
        /// </summary>
        public void ReturnLoose()
        {
            if (loose.Count == 0) return;
            var sum = new int[Rules.Materials.Length];
            foreach (var l in loose) { int[] paid = l.Paid(Rules); for (int m = 0; m < sum.Length; m++) sum[m] += paid[m]; }
            while (loose.Count > 0) DropLoose(loose[loose.Count - 1], lastNowMs);
            for (int k = 0; k < sessionList.Count; k++) if (sessionList[k].Loose != null) EndLoose(sessionList[k], lastNowMs, LooseTaken);
            if (LooseReturned != null) Tell("returning the materials of unfinished buildings", () => LooseReturned(sum));
        }
        const string LooseTaken = "a match starts here: unfinished buildings are gone, their materials went to the landlord";

        /// <summary>人都离开这个产区了（没有连接，也没有人在内部关卡里）：没粘地的收走。</summary>
        void ReturnLooseIfEmpty() { if (sessionList.Count == 0 && parked.Count == 0) ReturnLoose(); }

        // ---- 发给在场的人 ----

        void DropLoose(LooseFort l, double nowMs)
        {
            loose.Remove(l);
            var w = new W(buf); w.U8(Proto.SLoose); w.U8(Proto.LooseGone); w.U16(l.Id);
            SendAll(w.N, nowMs);
        }

        /// <summary>这一座变了，发给在场的每个人（only：只发给刚进来的这一个）。parts：零件也变了，整座发；不然只发在哪、谁在用。</summary>
        void SendLoose(LooseFort l, double nowMs, bool parts, Session only = null)
        {
            var user = l.User >= 0 ? GetSession(l.User) : null;
            var w = new W(buf);
            w.U8(Proto.SLoose); w.U8(parts ? Proto.LooseParts : Proto.LoosePlace); w.U16(l.Id);
            w.U16(user != null && user.Entity >= 0 ? user.Entity : Proto.NoEntity); w.U8(l.Carried ? 1 : 0);
            w.F32(l.Centre.X); w.F32(l.Centre.Z); w.F32(l.Top); w.F32(l.Yaw);
            if (parts) { w.U16(l.Draft.Parts.Count); foreach (var p in l.Draft.Parts) Proto.WritePart(ref w, p); }
            SendAll(w.N, nowMs, only);
        }

        /// <summary>刚进场的人：整张表。</summary>
        void SendAllLoose(Session s, double nowMs) { foreach (var l in loose) SendLoose(l, nowMs, true, s); }
    }
}
