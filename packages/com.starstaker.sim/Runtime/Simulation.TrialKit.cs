// 空间站装备制造中心的试验箱（V0.27.6 第一百七十五、一百七十六节；TPL-R147“玩家可以自己拿取临时装备和肉鸽元素，在一个立体空间里随意试验各种毕业装战术”、R149、R156、R158、R165）。
//   临时装备：在试验箱跟前一件一件领（哪个部位、散件还是哪一套由玩家自己挑，TPL-R165），领到的放进背包——同一个部位可以领好几件来比属性搭配。
//             它能穿，但不是他的：不进装备库（宿主不存带着它的那一身）、不能放回仓库、扔的时候直接没了（不落到地上给别人捡）。
//   肉鸽等级：在试验箱跟前手动点主武器、副武器三个方向各几级（TPL-R149“肉鸽等级由玩家手动点选”）。换装不冲掉；换了一把主武器，主武器那三级不继承、回到新武器自带的（STN-R60）。
//   离开装备制造中心这间房（TPL-R156“临时装备在离开这个房间时就自动消失”）：背包里的临时装备都没了；身上穿着临时装备的换回自己的那一身；手动点的肉鸽等级回到装备自带的。
// 领的那一件长什么样（档次、词条随机）在 GearForge.RollTrial；这里只管“临时”这件事。
using System;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        GearCount[] trialTemp;   // 按席位：背包里哪几件是临时的（装备表的序号 → 几件）
        Loadout[] trialOwn;      // 按席位：最近一次身上没有临时装备时穿的那一身（离开房间时换回它）
        bool[] trialRogue;       // 按席位：手动点过肉鸽等级
        byte[][] trialMainLv, trialSecLv;   // 按席位：手动点的那几级（换装会照装备重算肉鸽等级，Wear 的最后再按它点回去）
        string[] trialWeapon;    // 按席位：点等级时手里那把主武器（换了一把，主武器那三级回到新武器自带的，STN-R60）

        void InitTrialKit()
        {
            int n = SlotEntity.Length; trialTemp = new GearCount[n]; trialOwn = new Loadout[n]; trialRogue = new bool[n]; trialMainLv = new byte[n][]; trialSecLv = new byte[n][]; trialWeapon = new string[n];
            for (int q = 0; q < n; q++) { trialTemp[q] = new GearCount(); trialMainLv[q] = new byte[Rog.Dims]; trialSecLv[q] = new byte[Rog.Dims]; }
        }

        /// <summary>这名玩家站在试验箱跟前（笼子外面的访客）：领临时装备、点肉鸽等级、换装都在这里。</summary>
        public bool AtTrialBox(int player) { return TrialFirst >= 0 && SlotOf[player] >= 0 && E[player].Alive && E[player].Deployed && CageBystander(player) && StationProps.Near(E[player].M.Pos, StationUse.TrialBox); }

        /// <summary>第 q 个席位背包里的这一件有几件是临时的（宿主发背包时据此给每一件标上“临时”）。</summary>
        public int TrialTemp(int q, int item) { return trialTemp != null ? trialTemp[q][item] : 0; }

        /// <summary>这一身里有没有他的临时装备。</summary>
        bool HoldsTrialGear(int q, Loadout lo)
        {
            if (trialTemp == null || trialTemp[q].Total == 0) return false;
            foreach (string text in lo.ItemTexts()) { int item = Rules.Equip.CatalogueIndex(text); if (item >= 0 && trialTemp[q][item] > 0) return true; }   // 不在这一局装备表里的（-1）不会是临时的
            return false;
        }

        /// <summary>他想穿成 lo 这一身合不合规（Wear、TryWear 都问这里）：带着临时装备的一身，单项属性合计可以超过上限（TPL-R166“超过上限就超过上限”；超出的不起作用）；别的规矩照旧。</summary>
        string CheckWorn(int player, Loadout lo) { int q = SlotOf[player]; return Rules.Equip.Check(lo, Rules.Growth, q >= 0 && HoldsTrialGear(q, lo)); }
        /// <summary>他此刻身上穿着临时装备（宿主据此不把这一身存成他的）。</summary>
        public bool WearsTrialGear(int player)
        {
            int q = SlotOf[player];
            return q >= 0 && Worn[q] != null && HoldsTrialGear(q, Worn[q]);
        }
        /// <summary>他背包里临时的装备一共几件。</summary>
        public int TrialGearCount(int player) { int q = SlotOf[player]; return trialTemp != null && q >= 0 ? trialTemp[q].Total : 0; }

        /// <summary>这一件在不在他为了试临时装备换下来的那一身里（此刻身上有临时装备，离开房间时要穿回去的）。</summary>
        bool SetAsideForTrial(int q, string text)
        {
            if (trialOwn == null || trialOwn[q] == null || !HoldsTrialGear(q, Worn[q])) return false;
            foreach (string own in trialOwn[q].ItemTexts()) if (own == text) return true;
            return false;
        }

        /// <summary>换装以后（Wear 的最后）：身上没有临时装备，这一身就是“自己的那一身”。</summary>
        void NoteOwnWorn(int player)
        {
            if (trialTemp == null) return;
            int q = SlotOf[player];
            if (!WearsTrialGear(player)) trialOwn[q] = Worn[q];
            if (!trialRogue[q]) return;
            // 在试验箱跟前点过等级：换装不冲掉（Unity 查看 r528）。但换了一把主武器，主武器那三级不继承，回到新武器自带的、玩家再手动点（STN-R60）；副武器的照旧
            string weapon = WeaponText(q);
            if (weapon != trialWeapon[q]) { for (int d = 0; d < Rog.Dims; d++) trialMainLv[q][d] = RogMain[q][d]; trialWeapon[q] = weapon; }
            ApplyTrialRogue(player);
        }

        /// <summary>他身上那把主武器的文本；没拿主武器是 null。</summary>
        string WeaponText(int q) { var it = Worn[q] != null ? Worn[q].Items[(int)Slot.Weapon] : null; return it != null ? EquipRules.TextOf(it) : null; }

        /// <summary>把手动点的等级放到他身上（点的时候、换装以后）。</summary>
        void ApplyTrialRogue(int player)
        {
            int q = SlotOf[player];
            for (int d = 0; d < Rog.Dims; d++) { RogMain[q][d] = trialMainLv[q][d]; RogSec[q][d] = trialSecLv[q][d]; }
            E[player].M.RogSpeed = (byte)MainLevel(player, Rog.Speed);
        }

        /// <summary>能不能在这里领临时装备、领几件：不行时 why 说明原因。</summary>
        bool TrialRoom(int player, int pieces, out string why)
        {
            int q = player >= 0 && player < SlotOf.Length ? SlotOf[player] : -1;
            why = "";
            if (trialTemp == null || q < 0 || RogMain == null) { why = "there is no trial box here"; return false; }
            if (!AtTrialBox(player)) { why = "temporary gear is handed out at the trial box in the gear forge"; return false; }
            if (PackUsed(q) + pieces > Rules.Equip.PackSlots) { why = "your pack is full: drop some temporary gear first"; return false; }
            return true;
        }

        /// <summary>一件临时装备放进背包。</summary>
        void AddTrialPiece(int q, string text) { int item = Rules.Equip.AddItem(text); Pack[q][item]++; trialTemp[q][item]++; BagSerial[q]++; }

        /// <summary>
        /// 在试验箱跟前领一件临时装备（TPL-R165：每个部位独立选；同一个部位可以领好几件）：放进背包，再试着换到身上那个部位。
        /// 不在试验箱跟前、背包满了、不是一件合规的装备：什么都不变，返回的不是 Ok，why 说明原因。
        /// 换上以后某项属性合计超了上限也照换（TPL-R166：超出的不起作用，界面上写 11/10）。
        /// </summary>
        public WearResult TryTrialPiece(int player, string itemText, out string why)
        {
            if (!TrialRoom(player, 1, out why)) return WearResult.NotInFort;
            int q = SlotOf[player]; Item it;
            var one = new Loadout();
            try { it = EquipRules.OneItem(itemText); }
            catch (ArgumentException ex) { why = ex.Message; return WearResult.Invalid; }
            one.Items[(int)it.Slot] = it;
            why = Rules.Equip.Check(one, Rules.Growth);
            if (why != null) return WearResult.Invalid;
            AddTrialPiece(q, itemText);
            var lo = Worn[q] != null ? Loadout.Parse(Worn[q].ToString()) : new Loadout { Secondary = SecKind[q] };
            lo.Items[(int)it.Slot] = it;
            why = "";
            Wear(player, lo);
            return WearResult.Ok;
        }

        /// <summary>
        /// 在试验箱跟前领一整身并穿上（收藏的那一身，TPL-R156）：lo 里他自己没有的那几件作为临时装备放进背包，然后换上。
        /// 不在试验箱跟前、背包放不下、这一身不合规：什么都不变，why 说明原因。
        /// </summary>
        public WearResult TryTrialKit(int player, Loadout lo, out string why)
        {
            int q = player >= 0 && player < SlotOf.Length ? SlotOf[player] : -1;
            var missing = new System.Collections.Generic.List<string>();
            if (q >= 0 && Bag != null) foreach (string text in lo.ItemTexts()) { int item = Rules.Equip.CatalogueIndex(text); if (item < 0 || Bag[q][item] + Pack[q][item] == 0) missing.Add(text); }
            if (!TrialRoom(player, missing.Count, out why)) return WearResult.NotInFort;
            if (lo.Items[(int)Slot.Weapon] == null) { why = "a kit needs a main weapon"; return WearResult.Invalid; }
            why = Rules.Equip.Check(lo, Rules.Growth, missing.Count > 0 || HoldsTrialGear(q, lo));   // 里面有临时装备的一身可以超上限
            if (why != null) return WearResult.Invalid;
            why = "";
            foreach (string text in missing) AddTrialPiece(q, text);
            Wear(player, lo);
            return WearResult.Ok;
        }

        /// <summary>在试验箱跟前手动点肉鸽等级（TPL-R149）：主武器、副武器三个方向各几级，超过上限的按上限。不在试验箱跟前返回 false。</summary>
        public bool SetTrialRogue(int player, int[] main, int[] sec)
        {
            int q = player >= 0 && player < SlotOf.Length ? SlotOf[player] : -1;
            if (trialTemp == null || q < 0 || RogMain == null || !AtTrialBox(player) || main == null || sec == null || main.Length != Rog.Dims || sec.Length != Rog.Dims) return false;
            var g = Rules.Growth;
            for (int d = 0; d < Rog.Dims; d++)
            {
                trialMainLv[q][d] = (byte)Math.Max(0, Math.Min(g.MainMax, main[d]));
                trialSecLv[q][d] = (byte)Math.Max(0, Math.Min(g.SecMax, sec[d]));
            }
            trialRogue[q] = true; trialWeapon[q] = WeaponText(q);
            ApplyTrialRogue(player);
            return true;
        }

        /// <summary>
        /// 背包里的这一件要扔（DiscardGear 问）：是临时装备就直接没了——不落到地上（落了地别人捡走就成了真的）。返回是不是这样处理掉了。
        /// 身上正穿着、背包里又只有这一件的不扔（和扔自己的装备同一条：Spare）。
        /// </summary>
        bool DiscardTrialPiece(int q, int item)
        {
            if (TrialTemp(q, item) == 0) return false;
            Pack[q][item]--; trialTemp[q][item]--; BagSerial[q]++;
            return true;
        }

        /// <summary>
        /// 每个 tick：人不在装备制造中心这间房里了（走出去了、离开空间站了）——背包里的临时装备消失，穿着临时装备的换回自己那一身，手动点的肉鸽等级回到装备自带的（TPL-R156）。
        /// </summary>
        void StepTrialKit()
        {
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                if (trialTemp[q].Total == 0 && !trialRogue[q]) continue;
                int e = SlotEntity[q], ring, room;
                if (E[e].Deployed && StationLayout.RoomAt(E[e].M.Pos, out ring, out room) && StationLayout.KindOf(ring, room) == StationRoomKind.Forge) continue;
                bool wearing = WearsTrialGear(e), rogue = trialRogue[q];
                trialRogue[q] = false;   // 先放下：下面重新穿的那一遍不再点回手动的等级
                if (E[e].Deployed && Worn[q] != null && (wearing || rogue)) Wear(e, wearing && trialOwn[q] != null ? trialOwn[q] : Worn[q]);   // 重新穿一遍：肉鸽等级回到装备自带的，场上自己放的东西也收走
                if (rogue) for (int d = 0; d < Rog.Dims; d++) RogSec[q][d] = (byte)Rules.Growth.StartSecLevel;   // 副武器的等级不跟着装备走：回到站里平常的（和出笼子同一个数，CageRogue）
                for (int item = 0; item < trialTemp[q].Length; item++) if (trialTemp[q][item] > 0) Pack[q][item] -= trialTemp[q][item];   // 扫一遍背包：临时的都拿掉
                if (trialTemp[q].Total > 0) BagSerial[q]++;
                trialTemp[q].Clear();
            }
        }
    }
}
