// 对局宿主：每个人自己的装备（V0.27.6 第一百六十九节；TPL-R148、R150、R151）。
// 服务器在入场前把这名玩家有的装备交进来（SetOwnedGear）；对局里他扔了、捡了一件，这里当场告诉服务器（GearChanged），服务器记进他的装备库。
// 清单之外的装备（玩家自己造的）落到地上时，把它在这一局装备表里的序号和文本发给所有人（SGearDef）：别人的客户端才知道地上那件是什么、光柱画什么颜色。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim.Net
{
    public sealed partial class ArenaHost
    {
        /// <summary>某名玩家多了（+1）或少了（-1）一件装备：连接编号、装备的文本、多还是少。扔在地上是少，捡起来是多；进场时身上穿着而装备库里没有的那几件是多。</summary>
        public Action<int, string, int> GearChanged;

        readonly HashSet<int> gearAnnounced = new HashSet<int>();   // 已经发给大家的清单之外的装备（装备表里的序号）

        /// <summary>
        /// 这名玩家有的每一件装备（文本，有几件写几遍；身上穿的也在里面）。和 SetSavedLoadout 一样在入场前交进来；每一件都要合规。
        /// 没交的连接仓库里是整张测试清单（测试、自动对局）。
        /// </summary>
        public void SetOwnedGear(int id, IEnumerable<string> items)
        {
            var s = sessions[id];
            if (s.Entity >= 0) throw new InvalidOperationException("the owned equipment is set before the player enters, not while in the match");
            var owned = new List<string>();
            foreach (string text in items) { CheckItem(text); owned.Add(text); }
            s.Owned = owned;
        }

        /// <summary>一段文本是不是一件合规的装备；不是就报错。</summary>
        public void CheckItem(string text)
        {
            var lo = new Loadout(); var it = EquipRules.OneItem(text);
            lo.Items[(int)it.Slot] = it;
            string problem = Rules.Equip.Check(lo, Rules.Growth);
            if (problem != null) throw new ArgumentException("item '" + text + "' is not allowed: " + problem);
        }

        /// <summary>
        /// 这名玩家的装备库里多了一件，而他人就在这个房间里（在空间站里造出来的、测试入口发的；服务器已经记进了他的装备库）：记到他的名单上，
        /// 在场的话放进他的仓库（背包变了，新的背包随后发给他）。连接已经不在了就不理。
        /// </summary>
        public void GiveGear(int id, string text)
        {
            Session s;
            if (!sessions.TryGetValue(id, out s)) return;
            CheckItem(text);
            if (s.Owned != null) s.Owned.Add(text);
            if (s.Entity >= 0 && Sim.GrowthOn) Sim.GiveGear(s.Entity, text);
        }

        /// <summary>
        /// 这名玩家要少一件装备（在空间站里拆了、卖了），而他人就在这个房间里：从他的仓库里拿掉。拿不了（只有身上穿着的那一件、带在背包里、他没有）返回 false，
        /// 服务器就不该动他的装备库。连接已经不在了、还没入场：没有东西要拿，返回 true。
        /// </summary>
        public bool TakeGear(int id, string text)
        {
            Session s;
            if (!sessions.TryGetValue(id, out s)) return true;
            if (s.Entity >= 0 && Sim.GrowthOn && !Sim.TakeGear(s.Entity, text)) return false;
            if (s.Owned != null) s.Owned.Remove(text);
            return true;
        }

        // ---- 试验箱的临时装备（Simulation.TrialKit.cs；TPL-R149、R156）：服务器的接口（/trial）替在场的玩家调这几个 ----

        /// <summary>
        /// 这名玩家在试验箱跟前领临时装备：item 不是 null 是领一件（放进背包、试着换到那个部位，TPL-R165）；否则是领 kit 这一整身并穿上（收藏的那一身；他没有的那几件是临时装备）。
        /// 结果用 SGear 回给他的客户端。带着临时装备的这一身不存成他的（s.Saved 不动）：离开装备制造中心临时装备就没了，换回自己的那一身。
        /// </summary>
        public WearResult TakeTrialGear(int id, string item, Loadout kit, double nowMs, out string why)
        {
            Session s;
            if (!sessions.TryGetValue(id, out s) || s.Entity < 0 || !Sim.GrowthOn) { why = "you are not in the station"; return WearResult.NotInMatch; }
            var result = item != null ? Sim.TryTrialPiece(s.Entity, item, out why) : Sim.TryTrialKit(s.Entity, kit, out why);
            SendGear(s, result, why, false, nowMs);
            return result;
        }

        /// <summary>这名玩家在试验箱跟前手动点肉鸽等级：主武器、副武器三个方向各几级。不在场、不在试验箱跟前返回 false。</summary>
        public bool SetTrialRogue(int id, int[] main, int[] sec)
        {
            Session s;
            return sessions.TryGetValue(id, out s) && s.Entity >= 0 && Sim.GrowthOn && Sim.SetTrialRogue(s.Entity, main, sec);
        }

        /// <summary>这名玩家此刻身上穿的那一身（文本）；不在场、没穿过是 null。收藏用。</summary>
        public string WornText(int id)
        {
            Session s;
            if (!sessions.TryGetValue(id, out s) || s.Entity < 0 || !Sim.GrowthOn) return null;
            var worn = Sim.Worn[Sim.SlotOf[s.Entity]];
            return worn != null ? worn.ToString() : null;
        }

        /// <summary>每个 tick：穿着临时装备的人走出了装备制造中心（模拟已经给他换回了自己的那一身）——把现在这一身发给他的客户端。</summary>
        void TrackTrialKit(double nowMs)
        {
            for (int i = 0; i < sessionList.Count; i++)
            {
                var s = sessionList[i];
                bool wearing = s.Entity >= 0 && Sim.GrowthOn && Sim.WearsTrialGear(s.Entity);
                if (s.TrialWorn && !wearing) SendGear(s, WearResult.Ok, "", false, nowMs);
                s.TrialWorn = wearing;
            }
        }

        void GearMoved(Session s, string text, int delta)
        {
            if (s.Owned != null) { if (delta > 0) s.Owned.Add(text); else s.Owned.Remove(text); }
            if (GearChanged != null) GearChanged(s.Id, text, delta);
        }

        /// <summary>这一个 tick 里谁扔了、捡了装备：记到他名下；落到地上的清单之外的装备，第一次出现时把定义发给所有人。</summary>
        void TrackGear(double nowMs)
        {
            foreach (int item in Sim.GearReleased) gearAnnounced.Remove(item);   // 回收了的序号：下次落地的是另一件，定义要重新发
            Sim.GearReleased.Clear();
            for (int k = 0; k < tickEvents.Count; k++)
            {
                var e = tickEvents[k];
                bool dropped = e.Type == MatchEventType.LootDropped, taken = e.Type == MatchEventType.LootTaken;
                if ((!dropped && !taken) || e.B != Pickup.Gear) continue;
                int item = (int)e.C; string text = Rules.Equip.Catalogue[item];
                for (int i = 0; i < sessionList.Count; i++) if (sessionList[i].Entity == e.A && e.A >= 0) GearMoved(sessionList[i], text, dropped ? -1 : 1);
                if (!dropped || item < Rules.Equip.ListCount || !gearAnnounced.Add(item)) continue;
                for (int i = 0; i < sessionList.Count; i++) if (sessionList[i].Hello) SendGearDef(sessionList[i], item, nowMs);
            }
        }

        /// <summary>对局结束、守方胜时地上没捡的装备（Sim.LandlordGear）：每件一段文本，交给结算。</summary>
        string[] LandlordGearTexts()
        {
            var texts = new List<string>();
            for (int k = 0; k < Sim.LandlordGear.Length; k++) for (int c = 0; c < Sim.LandlordGear[k]; c++) texts.Add(Rules.Equip.Catalogue[k]);
            return texts.ToArray();
        }

        void SendGearDef(Session s, int item, double nowMs)
        {
            var w = new W(buf);
            w.U8(Proto.SGearDef); w.U16(item); w.Str(Rules.Equip.Catalogue[item]);
            SendTo(s, w.N, nowMs);
        }

        /// <summary>中途进来的人：这一局里落过地的清单之外的装备，定义都补给他。</summary>
        void SendGearDefs(Session s, double nowMs)
        {
            foreach (int item in gearAnnounced) if (item < Rules.Equip.Catalogue.Length) SendGearDef(s, item, nowMs);
        }
    }
}
