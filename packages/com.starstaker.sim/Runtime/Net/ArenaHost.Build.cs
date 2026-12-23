// 对局宿主：当场建造（对局模版 5b-2，TPL-R15、R21、R24）。
// 客户端发 CBuild；这里从服务器取这个人自己存的蓝图（FortSource）、取出那一栋，交给模拟（放不放得下、付不付得起都由模拟判），
// 成了就把新的一座发给所有人（SFortLayout），结果回给他（SBuild）。能花多少素材变了就发给他（SFunds）。
using System;
using System.Collections.Generic;
using System.Text;

namespace StarStaker.Sim.Net
{
    public sealed partial class ArenaHost
    {
        /// <summary>(玩家的身份, 堡垒的编号) → 蓝图文本；不是他存的、没有这一份返回 null（TPL-R24“自己存的所有蓝图”）。</summary>
        public Func<string, string, string> FortSource;
        /// <summary>玩家的身份 → 他仓库里的素材（按素材序号）。入场时取一次，带进对局（TPL-R21）。</summary>
        public Func<string, int[]> WarehouseSource;
        /// <summary>
        /// 这个人的仓库不再押在这一局里（TPL-R59“进局时冻结仓库”）：服务器解冻，交易所、局外修建、别的对局又能用。
        /// 时机：没打完就走、这一局也没有等着打完再扣的账；打完结算以后；房间关掉时（ReleaseWarehouses）。
        /// </summary>
        public Action<string> WarehouseRelease;
        /// <summary>只押住这个人的仓库、不带进对局（坐船来打的 PvP 带了自己机器人的队长，TPL-R59）：押上了返回 true，押在别的对局里返回 false。</summary>
        public Func<string, bool> WarehouseHold;

        /// <summary>押住 who 的仓库到这一局打完（ReleaseWarehouses 放开）。没接服务器的（测试、自动对局）总是成。</summary>
        public bool HoldWarehouse(string who)
        {
            if (WarehouseHold != null && !WarehouseHold(who)) return false;
            holding.Add(who); return true;
        }
        readonly HashSet<string> holding = new HashSet<string>();
        /// <summary>没打完就走的人这一局建造净花掉的、修堡垒花掉的（按身份，一人一份 PveCarry 的 Spent、Repair）：打完时一起结；都走了没打完就不结（ARC-R332）。</summary>
        readonly Dictionary<string, PveCarry> leftEarly = new Dictionary<string, PveCarry>();

        /// <summary>入场：把他的仓库带进对局。没有身份的人没有仓库（只能花这一局投进船里的）。</summary>
        void BringWarehouse(Session s, int entity)
        {
            if (entity >= 0 && s.Key != null && s.Key == LandlordKey) Sim.LandlordSlot = Sim.SlotOf[entity];   // 地主进场了（对局、游历都算：停车场记他最后开的那一台，TPL-R44）
            if (entity < 0 || !Rules.Pve.Warehouse) return;   // 所有 PvE 对局都带仓库；PvP 没有（TPL-R34）
            int[] have = s.Key != null && WarehouseSource != null ? WarehouseSource(s.Key) : null;
            if (s.Key != null && WarehouseSource != null) holding.Add(s.Key);
            have = have == null ? new int[Rules.Materials.Length] : (int[])have.Clone();
            // 这一局早先进来过：那时花的打完才从服务器仓库扣（leftEarly），现在带进来的要先减掉，不然退出再进就又是满的（审查 S2）
            PveCarry was;
            if (s.Key != null && leftEarly.TryGetValue(s.Key, out was)) for (int m = 0; m < have.Length; m++) have[m] -= was.Spent[m] + (int)Math.Ceiling(was.Repair[m] - 1e-4f);
            for (int m = 0; m < have.Length; m++) if (have[m] < 0) have[m] = 0;
            Sim.SetWarehouse(entity, have);
        }

        /// <summary>没打完就走：记下他花的，等打完时结。</summary>
        void RememberSpent(string key, int entity)
        {
            if (key == null || !Rules.Pve.Warehouse || Sim.Ended) return;
            int q = Sim.SlotOf[entity], mats = Rules.Materials.Length;
            PveCarry sum;
            if (!leftEarly.TryGetValue(key, out sum)) leftEarly[key] = sum = new PveCarry { Player = key, Materials = new int[mats], Spent = new int[mats], Repair = new float[mats] };
            for (int m = 0; m < mats; m++) { sum.Spent[m] += Sim.BuildSpentOf[q][m]; sum.Repair[m] += Sim.RepairSpentOf[q][m]; }
        }

        /// <summary>走了的人：这一局没有等着打完再扣的账，就把他的仓库放开（TPL-R59）。</summary>
        void ReleaseIfSettled(string key)
        {
            if (key == null || !holding.Contains(key)) return;
            PveCarry was;
            if (leftEarly.TryGetValue(key, out was)) { foreach (int x in was.Spent) if (x != 0) return; foreach (float x in was.Repair) if (x != 0f) return; }
            holding.Remove(key);
            if (WarehouseRelease != null) WarehouseRelease(key);
        }

        /// <summary>这一局押着的仓库全部放开：打完结算以后、房间关掉时（服务器调）。</summary>
        public void ReleaseWarehouses()
        {
            var keys = new List<string>(holding); holding.Clear();
            if (WarehouseRelease != null) foreach (string k in keys) WarehouseRelease(k);
        }

        /// <summary>打完时：还在场的人各自花的，加上早走的人花的。</summary>
        void AddSpent(List<PveCarry> carried)
        {
            if (!Rules.Pve.Warehouse) return;
            carried.AddRange(leftEarly.Values);
            leftEarly.Clear();
        }

        void ReceiveBuild(Session s, ref R r, double nowMs)
        {
            int action = r.U8(), building, turns = 0; string id = null; float x = 0f, z = 0f;
            if (action == Proto.BuildPlace) { id = r.Text(); building = r.U8(); x = r.F32(); z = r.F32(); turns = r.U8(); }
            else if (action == Proto.BuildRobot) { building = r.U8(); x = r.F32(); z = r.F32(); }   // building：第几种机器人
            else if (action == Proto.BuildRemove || action == Proto.BuildPickVehicle || action == Proto.BuildSortieVehicle) building = r.U8();   // 拆第几栋；停车场里收着的第几台
            else throw new ProtocolException("build action " + action + " does not exist");
            r.Done();
            if (float.IsNaN(x) || float.IsNaN(z) || float.IsInfinity(x) || float.IsInfinity(z)) throw new ProtocolException("a building was placed at a position that is not a number");
            if (s.Entity < 0) return;
            string why = null; int[] moved;
            bool soon = nowMs - s.LastBuildMs < Rules.Pve.Build.RequestGapSec * 1000.0;   // 限频（RequestGapSec）
            if (!soon) s.LastBuildMs = nowMs;
            if (soon) why = "too many build requests: wait a moment";
            else if (action == Proto.BuildPickVehicle) why = Sim.PickVehicle(s.Entity, building);
            else if (action == Proto.BuildSortieVehicle) why = Sim.SortieVehicle(s.Entity, building);
            else if (action == Proto.BuildRobot) why = !Rules.Pve.Warehouse ? "robots are placed only in PvE matches" : building >= Rules.Pods.PodUnitDefs.Length ? "there is no robot number " + building + " in this match" : Sim.PlaceRobot(s.Entity, Rules.Pods.PodUnitDefs[building], x, z);
            else if (!Rules.Pve.Build.Enabled) why = "this match does not allow building";
            else if (action == Proto.BuildRemove) why = Sim.RemoveBuilding(s.Entity, building, out moved);
            else
            {
                string text = s.Key != null && FortSource != null ? FortSource(s.Key, id) : null;
                if (text == null) why = "that is not one of your saved fortresses";
                else
                {
                    // 读不了的蓝图（存的时候的格式后来改了等）：回他一句放不了，不让异常关掉整个房间（审查第三节；局外摆放 PlaceKept 那边是跳过）
                    Blueprint piece = null;
                    try
                    {
                        var bp = Blueprint.Parse(text); int count = BuildPiece.Count(bp);
                        if (building >= count) why = "that fortress has " + count + " buildings; there is no number " + building; else piece = BuildPiece.Of(bp, building);
                    }
                    catch (Exception e) when (Unreadable(e)) { why = "that fortress cannot be read: " + e.Message; }
                    if (piece != null) why = Sim.PlaceBuilding(s.Entity, piece, x, z, turns & 3, out moved);
                }
            }
            if (why == null && action != Proto.BuildRobot && action != Proto.BuildPickVehicle) SendFortLayout(nowMs);
            var w = new W(buf);
            w.U8(Proto.SBuild); w.U8(action); w.U8(why == null ? 1 : 0); w.Text(why ?? "");
            SendTo(s, w.N, nowMs);
        }

        /// <summary>
        /// 地主在局外把这个产区的那一座换了（STN-R71）：这一局的场地当场换（压着的人挤开，Simulation.SwapFortLayout），新的一座发给在场的每个人。
        /// 这一局不让换（不是游历）返回 false，什么都不做。
        /// </summary>
        public bool SwapZoneFort(Blueprint layout, float[] partHealth, double nowMs, int[] partLeft = null)
        {
            if (!Rules.Pve.Build.Swap || Sim.Ended) return false;
            Sim.SwapFortLayout(layout, partHealth, partLeft);
            fortSwapped = true;
            SendFortLayout(nowMs);
            return true;
        }
        bool fortSwapped;   // 这一局里地主换过那一座：之后进来的人也要收到新的（没换过的游历不发，场地就是开局的那一座）

        /// <summary>产区里此刻的那一座（每栋的血、蓝图文字）发给在场的每个人（only：只发给刚进来的这一个）：当场建造的对局、游历才发，走可靠通道；大的分几片。</summary>
        void SendFortLayout(double nowMs, Session only = null)
        {
            if (!Rules.Pve.Build.Live) return;
            byte[] all = Encoding.UTF8.GetBytes(Sim.FortHealthText() + "\n" + (Sim.FortLayout == null ? "" : Sim.FortLayout.ToText()));   // 整座的文字只算一次（审查第三节）
            SendPieces(Proto.SFortLayout, all, nowMs, only);
        }

        /// <summary>一条消息装不下的文字，分片发（SFortLayout、SLevel 同一种写法）：u8 标志（1 第一片、2 最后一片）、u16 长度、这一片的字节。客户端用 ClientCore.TakePiece 拼。</summary>
        void SendPieces(byte kind, byte[] all, double nowMs, Session only)
        {
            for (int at = 0; ; )
            {
                int n = Math.Min(Proto.LayoutChunk, all.Length - at);
                var w = new W(buf);
                w.U8(kind); w.U8((at == 0 ? 1 : 0) | (at + n >= all.Length ? 2 : 0)); w.U16(n); w.Bytes(all, at, n);
                SendAll(w.N, nowMs, only);
                at += n;
                if (at >= all.Length) break;
            }
        }

        /// <summary>
        /// 在建的进度变了快慢（开始建、有人站定或走开、建成、换了一座；Simulation.BuildPaceSeq）：把每栋在建的还要多少步、旁边站定几个人发给在场的每个人（only：只发给刚进来的这一个）。
        /// 平时不发——客户端照同一条式子（BuildPace.Done01）自己往前推。
        /// </summary>
        void SendBuildPace(double nowMs, Session only = null)
        {
            if (!Rules.Pve.Build.Live) return;
            if (only == null) { if (Sim.BuildPaceSeq == paceSent) return; paceSent = Sim.BuildPaceSeq; }
            var w = new W(buf);
            w.U8(Proto.SBuildPace); int countAt = w.N; w.U8(0); int n = 0;
            for (int b = 0; b < Sim.Terrain.FortBuildings && n < 255; b++)
            {
                int left = Sim.BuildingBuildLeft(b);
                if (left <= 0) continue;
                w.U8(b); w.U16(Math.Min(65535, left)); w.U8(Math.Min(255, Sim.BuildHelpers(b))); n++;
            }
            w.PatchU8(countAt, n);
            SendAll(w.N, nowMs, only);
        }
        int paceSent;

        /// <summary>游历里的供电变了（STN-R119.2；Simulation.FortPowerSeq）：每栋停摆的原因、发电、用电发给在场的人（only：只发给刚进来的这一个）。对局里不发（快照里有）。</summary>
        void SendFortPower(double nowMs, Session only = null)
        {
            if (Rules.Pve.Active || !Rules.Pve.Build.Swap || !Sim.Terrain.HasFort) return;
            if (only == null) { if (Sim.FortPowerSeq == powerSent) return; powerSent = Sim.FortPowerSeq; }
            var w = new W(buf);
            int n = Math.Min(255, Sim.FortDown.Length);
            w.U8(Proto.SFortPower); w.U8(n);
            for (int b = 0; b < n; b++) w.U8((int)Sim.FortDown[b]);
            w.U16((int)Math.Min(65535f, Sim.PowerSupply)); w.U16((int)Math.Min(65535f, Sim.PowerDemand));
            SendAll(w.N, nowMs, only);
        }
        int powerSent = -1;

        /// <summary>停车场里收着的车、展示位上的模特变了：发给他（菜单里列的就是这些，TPL-R44；模特 TPL-R50）。</summary>
        void SendGarageIfChanged(Session s, double nowMs)
        {
            if (Simulation.VehicleSlotCount(Rules) == 0) return;
            int[] units = Sim.GarageUnits();
            bool same = s.GarageSent != null && s.GarageSent.Length == units.Length && s.ShowcaseSent == Sim.ShowcaseUnit;
            for (int k = 0; same && k < units.Length; k++) same = units[k] == s.GarageSent[k];
            if (same) return;
            s.GarageSent = units; s.ShowcaseSent = Sim.ShowcaseUnit;
            var w = new W(buf);
            w.U8(Proto.SGarage); w.U8(Math.Min(255, units.Length));
            for (int k = 0; k < units.Length && k < 255; k++) w.U16(units[k]);
            w.U16(Sim.ShowcaseUnit >= 0 ? Sim.ShowcaseUnit : 0xFFFF);
            SendTo(s, w.N, nowMs);
        }

        /// <summary>他能拿来建造的素材变了（进场、投进船里、放了、拆了）：发给他。</summary>
        void SendFundsIfChanged(Session s, double nowMs)
        {
            if (s.Entity < 0 || !Rules.Pve.Warehouse) return;
            int[] have = Sim.BuildFundsOf(Sim.SlotOf[s.Entity]);
            bool same = s.FundsSent != null;
            for (int m = 0; same && m < have.Length; m++) same = have[m] == s.FundsSent[m];
            if (same) return;
            s.FundsSent = have;
            var w = new W(buf);
            w.U8(Proto.SFunds); w.U8(have.Length);
            for (int m = 0; m < have.Length; m++) w.U32((uint)Math.Max(0, have[m]));
            SendTo(s, w.N, nowMs);
        }
    }
}
