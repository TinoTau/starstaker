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
        /// <summary>没打完就走的人这一局建造净花掉的（按身份）：打完时一起结；都走了没打完就不结（ARC-R332）。</summary>
        readonly Dictionary<string, int[]> leftSpent = new Dictionary<string, int[]>();
        readonly Dictionary<string, float[]> leftRepair = new Dictionary<string, float[]>();

        /// <summary>入场：把他的仓库带进对局。没有身份的人没有仓库（只能花这一局投进船里的）。</summary>
        void BringWarehouse(Session s, int entity)
        {
            if (entity >= 0 && s.Key != null && s.Key == LandlordKey) Sim.LandlordSlot = Sim.SlotOf[entity];   // 地主进场了（对局、游历都算：停车场记他最后开的那一台，TPL-R44）
            if (entity < 0 || !Rules.Pve.Active) return;   // 所有 PvE 对局都带仓库；PvP 没有（TPL-R34）
            int[] have = s.Key != null && WarehouseSource != null ? WarehouseSource(s.Key) : null;
            Sim.SetWarehouse(entity, have ?? new int[Rules.Materials.Length]);
        }

        /// <summary>没打完就走：记下他花的，等打完时结。</summary>
        void RememberSpent(string key, int entity)
        {
            if (key == null || !Rules.Pve.Active || Sim.Ended) return;
            int[] spent = Sim.BuildSpentOf[Sim.SlotOf[entity]], sum;
            if (!leftSpent.TryGetValue(key, out sum)) leftSpent[key] = sum = new int[spent.Length];
            for (int m = 0; m < spent.Length; m++) sum[m] += spent[m];
            float[] repair = Sim.RepairSpentOf[Sim.SlotOf[entity]], total;
            if (!leftRepair.TryGetValue(key, out total)) leftRepair[key] = total = new float[repair.Length];
            for (int m = 0; m < repair.Length; m++) total[m] += repair[m];
        }

        /// <summary>打完时：还在场的人各自花的，加上早走的人花的。</summary>
        void AddSpent(List<PveCarry> carried)
        {
            if (!Rules.Pve.Active) return;
            foreach (var kv in leftSpent) carried.Add(new PveCarry { Player = kv.Key, Materials = new int[Rules.Materials.Length], Coins = 0, Spent = kv.Value, Repair = leftRepair[kv.Key] });
            leftSpent.Clear(); leftRepair.Clear();
        }

        void ReceiveBuild(Session s, ref R r, double nowMs)
        {
            int action = r.U8(), building, turns = 0; string id = null; float x = 0f, z = 0f;
            if (action == Proto.BuildPlace) { id = r.Text(); building = r.U8(); x = r.F32(); z = r.F32(); turns = r.U8(); }
            else if (action == Proto.BuildRobot) { building = r.U8(); x = r.F32(); z = r.F32(); }   // building：第几种机器人
            else if (action == Proto.BuildRemove || action == Proto.BuildPickVehicle) building = r.U8();   // 拆第几栋；停车场里收着的第几台
            else throw new ProtocolException("build action " + action + " does not exist");
            r.Done();
            if (float.IsNaN(x) || float.IsNaN(z) || float.IsInfinity(x) || float.IsInfinity(z)) throw new ProtocolException("a building was placed at a position that is not a number");
            if (s.Entity < 0) return;
            string why; int[] moved;
            if (action == Proto.BuildPickVehicle) why = Sim.PickVehicle(s.Entity, building);
            else if (action == Proto.BuildRobot) why = !Rules.Pve.Active ? "robots are placed only in PvE matches" : building >= Rules.Pods.PodUnitDefs.Length ? "there is no robot number " + building + " in this match" : Sim.PlaceRobot(s.Entity, Rules.Pods.PodUnitDefs[building], x, z);
            else if (!Rules.Pve.Build.Enabled) why = "this match does not allow building";
            else if (action == Proto.BuildRemove) why = Sim.RemoveBuilding(s.Entity, building, out moved);
            else
            {
                string text = s.Key != null && FortSource != null ? FortSource(s.Key, id) : null;
                if (text == null) why = "that is not one of your saved fortresses";
                else
                {
                    var bp = Blueprint.Parse(text);
                    int count = BuildPiece.Count(bp);
                    why = building >= count ? "that fortress has " + count + " buildings; there is no number " + building : Sim.PlaceBuilding(s.Entity, BuildPiece.Of(bp, building), x, z, turns & 3, out moved);
                }
            }
            if (why == null && action != Proto.BuildRobot && action != Proto.BuildPickVehicle) for (int k = 0; k < sessionList.Count; k++) if (sessionList[k].Hello) SendFortLayout(sessionList[k], nowMs);
            var w = new W(buf);
            w.U8(Proto.SBuild); w.U8(action); w.U8(why == null ? 1 : 0); w.Text(why ?? "");
            SendTo(s, w.N, nowMs);
        }

        /// <summary>产区里此刻的那一座（当场建造的对局才发），走可靠通道；大的分几片。</summary>
        void SendFortLayout(Session s, double nowMs)
        {
            if (!Rules.Pve.Build.Enabled) return;
            byte[] all = Encoding.UTF8.GetBytes(Sim.FortHealthText() + "\n" + (Sim.FortLayout == null ? "" : Sim.FortLayout.ToText()));
            for (int at = 0; ; )
            {
                int n = Math.Min(Proto.LayoutChunk, all.Length - at);
                var w = new W(buf);
                w.U8(Proto.SFortLayout); w.U8((at == 0 ? 1 : 0) | (at + n >= all.Length ? 2 : 0)); w.U16(n); w.Bytes(all, at, n);
                SendTo(s, w.N, nowMs);
                at += n;
                if (at >= all.Length) break;
            }
        }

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
            if (s.Entity < 0 || !Rules.Pve.Active) return;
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
