// 对局宿主：拼装台（STN-R61、R85、R86；规矩在 Assembly.cs）。空间站蓝图试验场的那一处谁都能拼；自己产区游历时载具车间门口那一处只有地主能拼（STN-R91）。
// 站到大厅中央的拼装台跟前开始拼（CAssembly AsmOpen）：第一次拼时从服务器取这个人存着的草稿（DraftLoad，STN-R86.2“草稿每种一份存服务器”）；
// 每一步——拼上一件、拆一件、整份换、清空——收下就存回服务器（DraftSave），手上拿着的那一件转了、挪了只发不存；每一步都把台子上此刻的样子发给他自己和看着他的人（SAssembly）。
// 旁观（STN-R61、R85.3）：在蓝图试验场里（车间门口：离那一块 20 米以内）、自己没在拼的人，每人只看一个正在拼的人——好友优先，都是好友随机一个好友；没有好友在拼，随机一个正在拼的人；没人拼就空着。
// 看着的那个人还在拼就一直看他；他不拼了、走了，换一个；看着的不是好友、而有好友开始拼了，换成好友。
// 拼和保存都不收素材（STN-R86.3）：这里不碰仓库；例外是产区里现场拼的建筑，拼一件收一件（STN-R126.3 第 10 条，ArenaHost.Loose.cs）。游历里随地拼的（STN-R93）合规了“上车开走”，这时才按价钱表一次扣（Board → Simulation.BuildVehicleHere）。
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
            if (cls > (int)PartClass.Door || kind > (int)FacilityKind.BlackMarket || veh > (int)VehicleKind.Core) throw new ProtocolException("a part names class " + cls + ", facility " + kind + ", vehicle part " + veh);
            var p = new BlueprintPart { Class = (PartClass)cls, Kind = (FacilityKind)kind, Vehicle = (VehicleKind)veh, Group = -1 };
            p.Pos = new Vec3(r.F32(), r.F32(), r.F32()); p.Half = new Vec3(r.F32(), r.F32(), r.F32());
            p.Yaw = r.F32(); p.Pitch = r.F32(); p.Roll = r.F32(); p.Travel = r.F32();
            return p;
        }

        /// <summary>关卡里的一件：u8 目录里第几种、u8 只是选中的（1）还是举着的（0）、f32 位置（横、高）、另一头（横、高）、半宽、半高、转了多少度；箱庭用的：前后位置、另一头的前后位置、前后半宽、水平朝向。</summary>
        public static void WriteLevelHold(ref W w, LevelHold h) { w.U8(h.Piece); w.U8(h.Picked ? 1 : 0); foreach (float v in new[] { h.At.X, h.At.Z, h.End.X, h.End.Z, h.Half.X, h.Half.Z, h.Roll, h.Depth, h.EndDepth, h.HalfDepth, h.Yaw }) w.F32(v); }
        public static LevelHold ReadLevelHold(ref R r) { return new LevelHold { Piece = r.U8(), Picked = r.U8() != 0, At = new Vec2(r.F32(), r.F32()), End = new Vec2(r.F32(), r.F32()), Half = new Vec2(r.F32(), r.F32()), Roll = r.F32(), Depth = r.F32(), EndDepth = r.F32(), HalfDepth = r.F32(), Yaw = r.F32() }; }

        /// <summary>草稿手上那一件：u8 0 空着手、1 一件零件、2 关卡里的一件，后面是它。</summary>
        public static void WriteHeld(ref W w, AssemblyDraft d)
        {
            if (!d.Held) { w.U8(0); return; }
            if (AssemblyDraft.IsLevel(d.Kind)) { w.U8(2); WriteLevelHold(ref w, d.HeldLevel); } else { w.U8(1); WritePart(ref w, d.HeldPart); }
        }
        public static void ReadHeld(ref R r, AssemblyDraft d)
        {
            int what = r.U8();
            if (what > 2) throw new ProtocolException("the piece in the hand is of kind " + what);
            d.Held = what != 0;
            if (what == 1) d.HeldPart = ReadPart(ref r);
            else if (what == 2) { d.HeldLevel = ReadLevelHold(ref r); if (!d.HeldLevel.Ok) throw new ProtocolException("the piece in the hand is not in the level catalogue"); }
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
        /// <summary>这个人仓库里此刻每种素材有几份（按身份；服务器给）：产区里拼的时候写给他看（STN-R135）。</summary>
        public Func<string, int[]> WarehouseStock;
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
                if (kind >= AssemblyDraft.Kinds) throw new ProtocolException("assembly of kind " + kind + " does not exist yet");
                AssemblySpot spot = AssemblyPad.For((AssemblyKind)kind); LooseFort site = null; bool field = AssemblyPad.Field(Rules);
                string why = !AssemblyPad.Possible(Rules) ? "there is no assembly pad here"
                    : s.Entity < 0 || !Sim.E[s.Entity].Alive ? "you are not here"
                    : field && AssemblyDraft.IsLevel((AssemblyKind)kind) ? "levels are assembled only in the inner-world security test room"
                    : field && kind == (int)AssemblyKind.Fort ? OpenLoose(s, out site)   // 产区里现场拼建筑（STN-R126.2，ArenaHost.Loose.cs）
                    : field ? (Sim.IsDriving(s.Entity) ? "get out of the vehicle first" : AssemblyPad.Here(Sim.Terrain, Sim.E[s.Entity].M.Pos, Sim.E[s.Entity].M.Facing, out spot))   // 游历里：脚前那一块（STN-R93）
                    : !spot.Near(Sim.E[s.Entity].M.Pos, s.Assembling ? AssemblyPad.KeepReach : StationProps.Reach) ? "walk up to the assembly pad in the middle of the " + (AssemblyDraft.IsLevel((AssemblyKind)kind) ? "inner-world security test room" : "blueprint proving ground") : null;
                if (why != null) { SendAssembly(s, nowMs, why); return; }
                if (s.Loose != site) LetGo(s, nowMs);
                if (site != null) { s.Loose = site; site.User = s.Id; s.Draft = site.Draft; spot = site.Spot; }   // 现场拼的那一座就是草稿：不从自己存的那一份开始，也不存进去
                else if ((s.Draft = s.Drafts[kind]) == null)
                {
                    s.Draft = s.Drafts[kind] = new AssemblyDraft((AssemblyKind)kind);
                    string text = DraftLoad != null && s.Key != null ? Fetch("loading the draft", () => DraftLoad(s.Key, s.Draft.Kind)) : null;
                    if (text != null) s.Draft.Set(text);   // 存着的读不了（规矩改过）：什么都不变，从空的拼起
                }
                s.Assembling = true; s.Watching = -1; s.Draft.Held = false; s.AsmAt = spot;
                AssemblyChanged(s, nowMs);
                return;
            }
            if (action == Proto.AsmClose) { r.Done(); StopAssembling(s, nowMs, ""); return; }
            if (action == Proto.AsmBoard) { r.Done(); if (s.Assembling) Board(s, nowMs); return; }
            if (action >= Proto.AsmLift && action <= Proto.AsmGlue) { ReceiveLoose(s, action, ref r, nowMs); return; }   // 抬起整体、挪、放下、粘到地上（ArenaHost.Loose.cs）
            Func<string> step;   // 这一步怎么改草稿：不收返回原因
            switch (action)
            {
                case Proto.AsmAdd: { int at = r.U16(); var p = Proto.ReadPart(ref r); step = () => s.Draft.Add(at, p); break; }
                case Proto.AsmRemove: { int at = r.U16(); step = () => s.Draft.Remove(at); break; }
                case Proto.AsmClear: step = () => { s.Draft.Clear(); return null; }; break;
                case Proto.AsmSet: { string text = r.Text(); step = () => s.Draft.Set(text); break; }
                case Proto.AsmExtras: { string text = r.Text(); step = () => s.Draft.SetExtras(text); break; }
                case Proto.AsmHold: { bool has = r.U8() != 0; var p = has ? Proto.ReadPart(ref r) : new BlueprintPart(); r.Done(); if (s.Assembling) Hold(s, has, p, nowMs); return; }
                case Proto.AsmHoldLevel: { bool has = r.U8() != 0; var h = has ? Proto.ReadLevelHold(ref r) : new LevelHold(); r.Done(); if (s.Assembling) HoldLevel(s, has, h, nowMs); return; }
                default: throw new ProtocolException("assembly message names action " + action);
            }
            r.Done();
            if (!s.Assembling) return;
            string note = AssemblyStep(s, step);
            if (note != null) { SendAssembly(s, nowMs, note); return; }   // 不收：什么都没变，只告诉他为什么
            if (action == Proto.AsmAdd) s.Draft.Held = false;
            AssemblyChanged(s, nowMs);
        }

        /// <summary>s 手上拿着的换了、挪了、放下了（has 是假）。拿着的不是目录里的、或者离台子太远：旁观的人看不到它（不算错）。</summary>
        void Hold(Session s, bool has, BlueprintPart p, double nowMs)
        {
            if (has && s.Draft.PartProblem(p) != null) has = false;
            if (has == s.Draft.Held && (!has || Same(p, s.Draft.HeldPart))) return;
            s.Draft.Held = has; s.Draft.HeldPart = p;
            HeldChanged(s, nowMs);
        }

        /// <summary>同上，拼关卡时。</summary>
        void HoldLevel(Session s, bool has, LevelHold h, double nowMs)
        {
            if (!AssemblyDraft.IsLevel(s.Draft.Kind) || !h.Ok) has = false;
            if (has == s.Draft.Held && (!has || h.Same(s.Draft.HeldLevel))) return;
            s.Draft.Held = has; s.Draft.HeldLevel = h;
            HeldChanged(s, nowMs);
        }

        static bool Same(BlueprintPart a, BlueprintPart b)
        {
            return a.Class == b.Class && a.Kind == b.Kind && a.Vehicle == b.Vehicle && a.Pos.X == b.Pos.X && a.Pos.Y == b.Pos.Y && a.Pos.Z == b.Pos.Z
                && a.Yaw == b.Yaw && a.Pitch == b.Pitch && a.Roll == b.Roll && a.Travel == b.Travel;
        }

        /// <summary>s 手上那一件挪了、转了、放下了：只把它发给看着他的人（建筑一份几百件，每挪一下重发整份太重），不存。他自己手上的他自己知道。</summary>
        void HeldChanged(Session s, double nowMs)
        {
            for (int k = 0; k < sessionList.Count; k++)
            {
                if (sessionList[k].Watching != s.Id) continue;
                var w = new W(buf);
                w.U8(Proto.SAssemblyHeld); Proto.WriteHeld(ref w, s.Draft);
                SendTo(sessionList[k], w.N, nowMs);
            }
        }

        /// <summary>s 的草稿变了（零件、关卡、家具，或者换了一种来拼）：要存的存回服务器；发给他自己和看着他的人。</summary>
        void AssemblyChanged(Session s, double nowMs)
        {
            if (s.Loose != null) SendLoose(s.Loose, nowMs, true);   // 产区里现场拼的：在场的人都看得到；不是自己存着的那份草稿，不存
            else if (DraftSave != null && s.Key != null) { string text = s.Draft.ToText(); Tell("saving the draft", () => DraftSave(s.Key, s.Draft.Kind, text)); }
            SendAssembly(s, nowMs, "");
            for (int k = 0; k < sessionList.Count; k++) if (sessionList[k].Watching == s.Id) SendAssembly(sessionList[k], nowMs, "");
        }

        void StopAssembling(Session s, double nowMs, string note)
        {
            if (!s.Assembling) return;
            s.Assembling = false; if (s.Draft != null) s.Draft.Held = false;
            LetGo(s, nowMs);
            SendAssembly(s, nowMs, note);
            // 看着他的人：下一步重新挑（StepAssembly）
        }

        /// <summary>每一步：拼着的人走开了就不拼了；在台子那一间房里没在拼的人挑一个看（好友优先、随机）。</summary>
        void StepAssembly(double nowMs)
        {
            if (!AssemblyPad.Possible(Rules)) return;
            StepLoose(nowMs);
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

        /// <summary>s（站在 at）该看谁（连接编号；-1 没人可看）：只在看得到的那些人里挑（空间站里是台子那一间房，游历里 20 米以内）；现在看的还在拼、而且是好友（或者没有好友在拼）就接着看；否则好友里随机一个，没有好友在拼就随机一个正在拼的人。</summary>
        int PickWatch(Session s, Vec2 at)
        {
            var now = s.Watching >= 0 ? GetSession(s.Watching) : null;
            if (now != null && (!now.Assembling || !now.AsmAt.Watches(at))) now = null;
            var friends = new List<Session>(); var all = new List<Session>();
            for (int k = 0; k < sessionList.Count; k++)
            {
                var c = sessionList[k];
                if (c == s || !c.Assembling || !c.AsmAt.Watches(at)) continue;   // 在台子那一间房里；游历里离他拼的那一块 20 米以内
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
            if (!s.FriendOf.TryGetValue(c.Key, out yes)) { yes = AskYes("asking about friends", () => AreFriends(s.Key, c.Key)); s.FriendOf[c.Key] = yes; }
            return yes;
        }

        /// <summary>
        /// “上车开走”（STN-R93.3“拼上驾驶座就能开”）：游历里拼的、合规了的：就在拼的那一块变成一辆真车、人坐进去（Simulation.BuildVehicleHere，素材这时一次扣，STN-R93.2），
        /// 然后不拼了（草稿还在，接着改再拼一辆）。蓝图试验场不行（那里去试验台试开）。只装核心的无人车（STN-R111）：“造出来”就停在那里，人不上车。
        /// </summary>
        void Board(Session s, double nowMs)
        {
            if (s.AsmAt.Lab) { SendAssembly(s, nowMs, "drive it at the test rig at the far end of the room"); return; }
            if (s.Loose != null) { SendAssembly(s, nowMs, "glue a building to the ground instead"); return; }
            var bp = s.Draft.Editor(AssemblyDraft.DraftName).ToBlueprint();
            var spec = VehicleSpec.Of(bp, Rules.Vehicles);
            if (!spec.Valid) { SendAssembly(s, nowMs, spec.Problems[0]); return; }
            // 先查、再扣素材、扣成了才登记成这一局的一种车（审查 12-22 B2：原来先登记，素材不够的人反复点能把这一局的车种名额占满）
            string why = !VehicleDesignFits(bp) ? TooManyDesigns : Sim.FieldCarProblem(s.Entity, spec.Radius, s.AsmAt.Centre);
            // 素材：服务器从他自己的仓库一次扣（STN-R93.2；游历不带仓库进来）。不给（测试、单机）就造不了
            if (why == null) why = FieldCarPay == null || s.Key == null ? "this server keeps no warehouses" : Ask("taking the materials", () => FieldCarPay(s.Key, Rules.VehicleCost(bp, true)));
            if (why != null) { SendAssembly(s, nowMs, why); return; }
            int unit = VehicleUnitFor(bp, nowMs);   // 上面查过放得下：一定成
            float facing = (float)Math.Atan2(s.AsmAt.Centre.Z - Sim.E[s.Entity].M.Pos.Z, s.AsmAt.Centre.X - Sim.E[s.Entity].M.Pos.X);   // 车头朝人对着它的方向（往前开就是离开人）
            Sim.BuildVehicleHere(s.Entity, unit, s.AsmAt.Centre, facing);
            if (FieldCarKept != null) { string kept = Rules.Units[unit].Vehicle.ToText(); Tell("keeping the car in the parking", () => FieldCarKept(kept)); }   // 存进这个产区的停车场（STN-R94.1；在别人产区拼的归地主）
            StopAssembling(s, nowMs, spec.Unmanned ? "it is made: nobody drives it, it waits here for your orders" : "you are driving what you assembled");   // 无人车（STN-R111）：停在这里，人不上车
        }

        const string TooManyDesigns = "this match has too many kinds of vehicles already";
        /// <summary>这一份蓝图这一局放得下：已经登记过，或者种数还没到上限（VehicleRules.MaxDesigns）。</summary>
        bool VehicleDesignFits(Blueprint bp)
        {
            string cid = bp.ContentId(); int designs = 0;
            foreach (var u in Rules.Units) if (u.Vehicle != null && u.Form == 0) { if (u.Vehicle.ContentId() == cid) return true; designs++; }
            return designs < Rules.Vehicles.MaxDesigns;
        }

        /// <summary>
        /// 把一份载具蓝图加成这一局的一个单位（新的就把蓝图发给所有人），返回编号；这一局蓝图的种数到上限、加不了返回 -1（代码审查 2026-12-14 A3）。
        /// 车间造车（CBuildVehicle）和随地拼的（Board）同一段。
        /// </summary>
        int VehicleUnitFor(Blueprint bp, double nowMs)
        {
            if (!VehicleDesignFits(bp)) return -1;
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
                Proto.WriteHeld(ref w, d);
                if (d.Kind == AssemblyKind.Fort) w.Text(d.ExtrasText()); else if (AssemblyDraft.IsLevel(d.Kind)) w.Text(d.ToText());
                // 自己在产区里拼的：仓库还剩多少（别人的不发；取不到就是空的，不写）
                int[] stock = null;
                if (owner == s && !s.AsmAt.Lab && WarehouseStock != null && s.Key != null) Tell("reading the warehouse", () => stock = WarehouseStock(s.Key));
                w.U8(stock != null ? stock.Length : 0); if (stock != null) foreach (int n in stock) w.U32((uint)Math.Max(0, n));
            }
            SendTo(s, w.N, nowMs);
        }
    }
}
