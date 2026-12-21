// 对局宿主：拼装台（STN-R61、R85、R86；规矩在 Assembly.cs）。空间站蓝图试验场的那一处谁都能拼；自己产区游历时载具车间门口那一处只有地主能拼（STN-R91）。
// 站到大厅中央的拼装台跟前开始拼（CAssembly AsmOpen）：第一次拼时从服务器取这个人存着的草稿（DraftLoad，STN-R86.2“草稿每种一份存服务器”）；
// 每一步——拼上一件、拆一件、整份换、清空——收下就存回服务器（DraftSave），手上拿着的那一件转了、挪了只发不存；每一步都把台子上此刻的样子发给他自己和看着他的人（SAssembly）。
// 旁观（STN-R61、R85.3）：在蓝图试验场里（车间门口：离那一块 20 米以内）、自己没在拼的人，每人只看一个正在拼的人——好友优先，都是好友随机一个好友；没有好友在拼，随机一个正在拼的人；没人拼就空着。
// 看着的那个人还在拼就一直看他；他不拼了、走了，换一个；看着的不是好友、而有好友开始拼了，换成好友。
// 拼和保存都不收素材（STN-R86.3）：这里不碰仓库。游历里随地拼的（STN-R93）合规了“上车开走”，这时才按价钱表一次扣（Board → Simulation.BuildVehicleHere）。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim.Net
{
    public static partial class Proto
    {
        /// <summary>一件零件在线上的写法：u8 类别、u8 设施种类、u8 载具零件种类、f32 位置三个、半边长三个、偏航俯仰滚转、行程。</summary>
        public static void WritePart(ref W w, BlueprintPart p)
        {
            w.U8((int)p.Class); w.U8((int)p.Kind); w.U8((int)p.Vehicle);
            foreach (float v in new[] { p.Pos.X, p.Pos.Y, p.Pos.Z, p.Half.X, p.Half.Y, p.Half.Z, p.Yaw, p.Pitch, p.Roll, p.Travel }) w.F32(v);
        }
        public static BlueprintPart ReadPart(ref R r)
        {
            int cls = r.U8(), kind = r.U8(), veh = r.U8();
            if (cls > (int)PartClass.Door || kind > (int)FacilityKind.BlackMarket || veh > (int)VehicleKind.Swing) throw new ProtocolException("a part names class " + cls + ", facility " + kind + ", vehicle part " + veh);
            var p = new BlueprintPart { Class = (PartClass)cls, Kind = (FacilityKind)kind, Vehicle = (VehicleKind)veh, Group = -1 };
            p.Pos = new Vec3(r.F32(), r.F32(), r.F32()); p.Half = new Vec3(r.F32(), r.F32(), r.F32());
            p.Yaw = r.F32(); p.Pitch = r.F32(); p.Roll = r.F32(); p.Travel = r.F32();
            return p;
        }
    }

    public sealed partial class ArenaHost
    {
        /// <summary>这条连接此刻的草稿（测试看；没拼过为 null）。</summary>
        public AssemblyDraft SessionDraft(int id) { var s = GetSession(id); return s != null ? s.Draft : null; }

        /// <summary>这个人存着的草稿（蓝图文本；没有为 null）。服务器给（按身份）；不给（测试、单机）就从空的拼起、也不存。</summary>
        public Func<string, AssemblyKind, string> DraftLoad;
        /// <summary>存这个人的草稿（每一步都存：关了游戏再来接着拼）。</summary>
        public Action<string, AssemblyKind, string> DraftSave;
        /// <summary>游历里随地拼的车变成车时，从这个人的仓库扣 cost（按身份；服务器给）：成了返回 null，不够返回原因（什么都不扣）。</summary>
        public Func<string, int[], string> FieldCarPay;
        /// <summary>游历里随地拼的车变成车以后，存进这个产区留着的车（蓝图文本；服务器给，按这个房间的产区）。</summary>
        public Action<string> FieldCarKept;
        /// <summary>两个人是不是好友（按身份；服务器给）。旁观时好友优先。</summary>
        public Func<string, string, bool> AreFriends;
        readonly Random asmRng = new Random(1);


        void ReceiveAssembly(Session s, ref R r, double nowMs)
        {
            int action = r.U8();
            if (action == Proto.AsmOpen)
            {
                int kind = r.U8(); r.Done();
                if (kind != (int)AssemblyKind.Vehicle) throw new ProtocolException("assembly of kind " + kind + " does not exist yet");
                AssemblySpot spot = AssemblyPad.Lab;
                string why = !AssemblyPad.Possible(Rules) ? "there is no assembly pad here"
                    : s.Entity < 0 || !Sim.E[s.Entity].Alive ? "you are not here"
                    : AssemblyPad.Field(Rules) ? (Sim.Driving != null && Sim.SlotOf[s.Entity] >= 0 && Sim.Driving[Sim.SlotOf[s.Entity]] >= 0 ? "get out of the vehicle first" : AssemblyPad.Here(Sim.Terrain, Sim.E[s.Entity].M.Pos, Sim.E[s.Entity].M.Facing, out spot))   // 游历里：脚前那一块（STN-R93）
                    : !spot.Near(Sim.E[s.Entity].M.Pos, StationProps.Reach) ? "walk up to the assembly pad in the middle of the blueprint proving ground" : null;
                if (why != null) { SendAssembly(s, nowMs, why); return; }
                if (s.Draft == null || s.Draft.Kind != (AssemblyKind)kind)
                {
                    s.Draft = new AssemblyDraft((AssemblyKind)kind);
                    string text = DraftLoad != null && s.Key != null ? DraftLoad(s.Key, s.Draft.Kind) : null;
                    if (text != null && s.Draft.Set(text) != null) s.Draft.Parts.Clear();   // 存着的读不了（规矩改过）：从空的拼起
                }
                s.Assembling = true; s.Watching = -1; s.Draft.Held = false; s.AsmAt = spot;
                AssemblyChanged(s, nowMs, "");
                return;
            }
            if (action == Proto.AsmClose) { r.Done(); StopAssembling(s, nowMs, ""); return; }
            if (action == Proto.AsmBoard) { r.Done(); if (s.Assembling) Board(s, nowMs); return; }
            string note;
            switch (action)
            {
                case Proto.AsmAdd: { int at = r.U16(); var p = Proto.ReadPart(ref r); r.Done(); if (!s.Assembling) return; note = s.Draft.Add(at, p); if (note == null) s.Draft.Held = false; break; }
                case Proto.AsmRemove: { int at = r.U16(); r.Done(); if (!s.Assembling) return; note = s.Draft.Remove(at); break; }
                case Proto.AsmClear: { r.Done(); if (!s.Assembling) return; s.Draft.Parts.Clear(); note = null; break; }
                case Proto.AsmSet: { string text = r.Text(); r.Done(); if (!s.Assembling) return; note = s.Draft.Set(text); break; }
                case Proto.AsmHold:
                {
                    bool has = r.U8() != 0; var p = has ? Proto.ReadPart(ref r) : new BlueprintPart(); r.Done();
                    if (!s.Assembling) return;
                    if (has && s.Draft.PartProblem(p) != null) has = false;   // 拿着的不是目录里的、或者离台子太远：旁观的人看不到它（不算错）
                    if (has == s.Draft.Held && (!has || Same(p, s.Draft.HeldPart))) return;
                    s.Draft.Held = has; s.Draft.HeldPart = p;
                    AssemblyChanged(s, nowMs, null, false);
                    return;
                }
                default: throw new ProtocolException("assembly message names action " + action);
            }
            if (note != null) { SendAssembly(s, nowMs, note); return; }   // 不收：什么都没变，只告诉他为什么
            AssemblyChanged(s, nowMs, "", true);
        }

        static bool Same(BlueprintPart a, BlueprintPart b)
        {
            return a.Class == b.Class && a.Kind == b.Kind && a.Vehicle == b.Vehicle && a.Pos.X == b.Pos.X && a.Pos.Y == b.Pos.Y && a.Pos.Z == b.Pos.Z
                && a.Yaw == b.Yaw && a.Pitch == b.Pitch && a.Roll == b.Roll && a.Travel == b.Travel;
        }

        /// <summary>s 的草稿变了：要存的存回服务器；发给他自己和看着他的人。</summary>
        void AssemblyChanged(Session s, double nowMs, string note, bool save = true)
        {
            if (save && DraftSave != null && s.Key != null) DraftSave(s.Key, s.Draft.Kind, s.Draft.ToText());
            SendAssembly(s, nowMs, note);
            for (int k = 0; k < sessionList.Count; k++) if (sessionList[k].Watching == s.Id) SendAssembly(sessionList[k], nowMs, "");
        }

        void StopAssembling(Session s, double nowMs, string note)
        {
            if (!s.Assembling) return;
            s.Assembling = false; if (s.Draft != null) s.Draft.Held = false;
            SendAssembly(s, nowMs, note);
            // 看着他的人：下一步重新挑（StepAssembly）
        }

        /// <summary>每一步：拼着的人走开了就不拼了；在蓝图试验场里没在拼的人挑一个看（好友优先、随机）。</summary>
        void StepAssembly(double nowMs)
        {
            if (!AssemblyPad.Possible(Rules)) return;
            for (int k = 0; k < sessionList.Count; k++)
            {
                var s = sessionList[k];
                if (s.Assembling && (s.Entity < 0 || !Sim.E[s.Entity].Alive || !s.AsmAt.Near(Sim.E[s.Entity].M.Pos, AssemblyPad.KeepReach))) StopAssembling(s, nowMs, "you walked away from the assembly pad");
            }
            for (int k = 0; k < sessionList.Count; k++)
            {
                var s = sessionList[k];
                if (s.Assembling) continue;
                int want = s.Entity >= 0 && Sim.E[s.Entity].Alive ? PickWatch(s, Sim.E[s.Entity].M.Pos) : -1;
                if (want == s.Watching) continue;
                s.Watching = want;
                SendAssembly(s, nowMs, "");
            }
        }

        /// <summary>s（站在 at）该看谁（连接编号；-1 没人可看）：只在看得到的那些人里挑（蓝图试验场同一间房，游历里 20 米以内）；现在看的还在拼、而且是好友（或者没有好友在拼）就接着看；否则好友里随机一个，没有好友在拼就随机一个正在拼的人。</summary>
        int PickWatch(Session s, Vec2 at)
        {
            var now = s.Watching >= 0 ? GetSession(s.Watching) : null;
            if (now != null && (!now.Assembling || !now.AsmAt.Watches(at))) now = null;
            var friends = new List<Session>(); var all = new List<Session>();
            for (int k = 0; k < sessionList.Count; k++)
            {
                var c = sessionList[k];
                if (c == s || !c.Assembling || !c.AsmAt.Watches(at)) continue;   // 在蓝图试验场里；游历里离他拼的那一块 20 米以内
                all.Add(c);
                if (Friends(s, c)) friends.Add(c);
            }
            if (now != null && (friends.Count == 0 || friends.Contains(now))) return now.Id;
            var pool = friends.Count > 0 ? friends : all;
            return pool.Count == 0 ? -1 : pool[asmRng.Next(pool.Count)].Id;
        }

        /// <summary>两个人是不是好友：问一次服务器就记在看的人那里（这一趟在站里不再问）。</summary>
        bool Friends(Session s, Session c)
        {
            if (AreFriends == null || s.Key == null || c.Key == null) return false;
            bool yes;
            if (!s.FriendOf.TryGetValue(c.Key, out yes)) { yes = AreFriends(s.Key, c.Key); s.FriendOf[c.Key] = yes; }
            return yes;
        }

        /// <summary>
        /// “上车开走”（STN-R93.3“拼上驾驶座就能开”）：游历里拼的、合规了的：就在拼的那一块变成一辆真车、人坐进去（Simulation.BuildVehicleHere，素材这时一次扣，STN-R93.2），
        /// 然后不拼了（草稿还在，接着改再拼一辆）。蓝图试验场不行（那里去试验台试开）。
        /// </summary>
        void Board(Session s, double nowMs)
        {
            if (s.AsmAt.Lab) { SendAssembly(s, nowMs, "drive it at the test rig at the far end of the room"); return; }
            var bp = s.Draft.Editor(AssemblyDraft.DraftName).ToBlueprint();
            var spec = VehicleSpec.Of(bp, Rules.Vehicles);
            if (!spec.Valid) { SendAssembly(s, nowMs, spec.Problems[0]); return; }
            int unit = VehicleUnitFor(bp, nowMs);
            string why = unit < 0 ? "this match has too many kinds of vehicles already" : Sim.FieldCarProblem(s.Entity, unit, s.AsmAt.Centre);
            // 素材：服务器从他自己的仓库一次扣（STN-R93.2；游历不带仓库进来）。不给（测试、单机）就造不了
            if (why == null) why = FieldCarPay == null || s.Key == null ? "this server keeps no warehouses" : FieldCarPay(s.Key, Rules.VehicleCost(bp, true));
            if (why != null) { SendAssembly(s, nowMs, why); return; }
            float facing = (float)Math.Atan2(s.AsmAt.Centre.Z - Sim.E[s.Entity].M.Pos.Z, s.AsmAt.Centre.X - Sim.E[s.Entity].M.Pos.X);   // 车头朝人对着它的方向（往前开就是离开人）
            Sim.BuildVehicleHere(s.Entity, unit, s.AsmAt.Centre, facing);
            if (FieldCarKept != null) FieldCarKept(Rules.Units[unit].Vehicle.ToText());   // 存进这个产区的停车场（STN-R94.1；在别人产区拼的归地主）
            StopAssembling(s, nowMs, "you are driving what you assembled");
        }

        /// <summary>
        /// 把一份载具蓝图加成这一局的一个单位（新的就把蓝图发给所有人），返回编号；这一局蓝图的种数到上限、加不了返回 -1（代码审查 2026-12-14 A3）。
        /// 车间造车（CBuildVehicle）和随地拼的（Board）同一段。
        /// </summary>
        int VehicleUnitFor(Blueprint bp, double nowMs)
        {
            string cid = bp.ContentId(); int designs = 0; bool known = false;
            foreach (var u in Rules.Units) if (u.Vehicle != null && u.Form == 0) { designs++; if (u.Vehicle.ContentId() == cid) known = true; }
            if (!known && designs >= Rules.Vehicles.MaxDesigns) return -1;
            int before = Rules.Units.Length;
            int unit = Rules.AddVehicleUnit(bp);
            if (unit >= before) for (int k = 0; k < sessionList.Count; k++) SendVehicleDef(sessionList[k], unit, nowMs);
            return unit;
        }

        /// <summary>把台子上给 s 看的发给他：自己在拼就是自己的草稿；在看别人就是那个人的；都不是就空着。note：一句话（为什么没收、为什么不拼了）。</summary>
        void SendAssembly(Session s, double nowMs, string note)
        {
            if (!s.Hello) return;
            var owner = s.Assembling ? s : s.Watching >= 0 ? GetSession(s.Watching) : null;
            if (owner != null && (owner.Draft == null || (owner != s && !owner.Assembling))) owner = null;
            int mode = owner == null ? Proto.AsmNone : owner == s ? Proto.AsmOwn : Proto.AsmWatch;
            var w = new W(buf);
            w.U8(Proto.SAssembly); w.U8(mode); w.U16(owner != null && owner.Entity >= 0 ? owner.Entity : Proto.NoEntity); w.Str(note ?? "");
            if (owner != null)
            {
                var d = owner.Draft;
                w.F32(owner.AsmAt.Centre.X); w.F32(owner.AsmAt.Centre.Z); w.F32(owner.AsmAt.Top); w.F32(owner.AsmAt.Half); w.U8(owner.AsmAt.Lab ? 1 : 0);   // 那一处在哪（游历里每个人各在各的地方）
                w.U8((int)d.Kind); w.U16(d.Parts.Count);
                foreach (var p in d.Parts) Proto.WritePart(ref w, p);
                w.U8(d.Held ? 1 : 0); if (d.Held) Proto.WritePart(ref w, d.HeldPart);
            }
            SendTo(s, w.N, nowMs);
        }
    }
}
