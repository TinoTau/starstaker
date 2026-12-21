// 局内成长：元素、装备与素材的丢与掉、地上没捡的怎么结算、被打死时掉什么（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：UseElement、DiscardElement、DiscardGear、DiscardMaterial、Wearing、Owns、DropMaterialAt、RefusePickup、SettleLoot、DropFlaskCharge……
using System;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        // ------------------------------------------------------------------ 元素：用掉升一级（GDD-04-R010.2）
        void UseElement(int entity, int dim, bool onSecondary)
        {
            if (RogMain == null || (uint)entity >= (uint)Count || (uint)dim >= Rog.Dims) return;
            int q = SlotOf[entity];
            if (q < 0 || !E[entity].Deployed) return;
            bool carried = Carry[q][dim];
            if (!carried && (UpgradeItems == null || UpgradeItems[q] <= 0)) return;
            byte[] lv = onSecondary ? RogSec[q] : RogMain[q];
            if (lv[dim] >= (onSecondary ? Rules.Growth.SecMax : Rules.Growth.MainMax)) return; // 已经满级：元素、道具都留着
            // 手上有这一种元素就用它；没有就用一个升级道具（战术小队开局发的，不分种类，SQD-02）
            if (carried) { Carry[q][dim] = false; BagSerial[q]++; } else SpendUpgradeItem(q);
            lv[dim]++;
            if (Events != null) { var e = new MatchEvent { Tick = Tick, Type = MatchEventType.RogueLevel, A = entity, B = dim, C = lv[dim], D = onSecondary ? 1 : 0, X = E[entity].M.Pos.X, Z = E[entity].M.Pos.Z }; Events.OnEvent(in e); }
        }

        /// <summary>把带着的一个元素扔在脚下给别人（PVE-88）。不算进这一局的掉落上限：它本来就是已经掉出来的。</summary>
        void DiscardElement(int entity, int dim)
        {
            if (RogMain == null || (uint)entity >= (uint)Count || (uint)dim >= Rog.Dims) return;
            int q = SlotOf[entity];
            if (q < 0 || !E[entity].Deployed || !E[entity].Alive || !Carry[q][dim] || PickupCount == Pickups.Length) return;
            Carry[q][dim] = false; BagSerial[q]++;
            Pickups[PickupCount++] = new Pickup { Room = E[entity].M.Room, Pos = E[entity].M.Pos, Dim = (byte)dim, DieTick = Tick + Ticks(Rules.Growth.ElementLifeSec), HolderPlus1 = (byte)(q + 1), Count = 1 };
            Emit(MatchEventType.ElementDropped, dim, entity, E[entity].M.Pos);
        }

        /// <summary>
        /// 把背包里的一件装备扔在脚下（EQP-60：“道具和装备都允许直接扔在地上，和暗黑系列一样”）。item 是装备表里的序号。
        /// 能扔的只有背包里带着的（TPL-R150、R151：仓库里的不在身边，要先在储物箱跟前拿进背包）。背包里没有、正穿在身上的那一件是唯一的一件、地上放满了：不扔。
        /// </summary>
        void DiscardGear(int entity, int item)
        {
            if (Bag == null || (uint)entity >= (uint)Count || (uint)item >= (uint)Rules.Equip.Catalogue.Length) return;
            int q = SlotOf[entity];
            if (q < 0 || !E[entity].Deployed || !E[entity].Alive) return;
            if (Pack[q][item] <= 0 || Spare(q, item) <= 0) return;
            if (DiscardTrialPiece(q, item)) return;   // 试验箱领的临时装备：扔就是没了，不落到地上（TPL-R165）
            if (PickupCount == Pickups.Length) { Emit(MatchEventType.LootRefused, entity, Pickup.Gear, E[entity].M.Pos, (int)LootRefusal.GroundFull); return; } // 地上放满了：不扔，告诉他
            Pack[q][item]--;
            BagSerial[q]++;
            Pickups[PickupCount++] = new Pickup { Room = E[entity].M.Room, Pos = E[entity].M.Pos, Dim = Pickup.Gear, Item = (ushort)item, Count = 1, DieTick = int.MaxValue, HolderPlus1 = (byte)(q + 1) };
            Emit(MatchEventType.LootDropped, entity, Pickup.Gear, E[entity].M.Pos, item);
        }

        /// <summary>把背包里的一种素材整堆扔在脚下（EQP-60：“道具和装备都允许直接扔在地上”；背包满了要腾格子也靠它）。</summary>
        void DiscardMaterial(int entity, int material)
        {
            if (Bag == null || (uint)entity >= (uint)Count || (uint)material >= (uint)Rules.Materials.Length) return;
            int q = SlotOf[entity];
            if (q < 0 || !E[entity].Deployed || !E[entity].Alive || MaterialsOf[q][material] <= 0) return;
            if (PickupCount == Pickups.Length) { Emit(MatchEventType.LootRefused, entity, Pickup.MaterialBase + material, E[entity].M.Pos, (int)LootRefusal.GroundFull); return; }
            int left = MaterialsOf[q][material];
            MaterialsOf[q][material] = 0; BagSerial[q]++;
            // 一堆最多 255 份；多出来的另起一堆（放不下的留在背包里）
            while (left > 0 && PickupCount < Pickups.Length)
            {
                int n = Math.Min(left, byte.MaxValue);
                Pickups[PickupCount++] = new Pickup { Room = E[entity].M.Room, Pos = E[entity].M.Pos, Dim = (byte)(Pickup.MaterialBase + material), Count = (byte)n, DieTick = int.MaxValue, HolderPlus1 = (byte)(q + 1) };
                left -= n;
            }
            MaterialsOf[q][material] = left;
            Emit(MatchEventType.LootDropped, entity, Pickup.MaterialBase + material, E[entity].M.Pos, material);
        }

        /// <summary>仓库里这一件没穿在身上的有几件（身上穿着的那一件算在仓库这边）。拿进背包、拆、卖都看这个数。试验箱领的临时装备不在仓库里（在背包里，Simulation.TrialKit.cs）。</summary>
        int BagSpare(int q, int item) { return Bag[q][item] - (Wearing(q, item) ? 1 : 0); }

        /// <summary>这件装备除了身上穿着的那一件还剩几件（仓库加背包）。</summary>
        int Spare(int q, int item) { return Bag[q][item] + Pack[q][item] - (Wearing(q, item) ? 1 : 0); }

        /// <summary>
        /// 在储物箱跟前把一件装备从仓库拿进背包（toPack），或者从背包放回仓库（TPL-R150、R151）。只有能存取仓库的地方（CanStoreHere：能换装的地方，空间站里只认储物箱）才行；
        /// 拿进背包占一格，背包满了拿不了；身上穿着的那一件不能拿（先换下来）。
        /// </summary>
        void MoveGear(int entity, int item, bool toPack)
        {
            if (Bag == null || (uint)entity >= (uint)Count || (uint)item >= (uint)Rules.Equip.Catalogue.Length) return;
            int q = SlotOf[entity];
            if (q < 0 || !E[entity].Deployed || !E[entity].Alive || !CanStoreHere(entity)) return;
            if (toPack)
            {
                if (BagSpare(q, item) <= 0) return;   // 身上穿着的那一件算在仓库这边
                if (PackUsed(q) >= Rules.Equip.PackSlots) { RefusePickup(q, entity, Pickup.Gear); return; }
                Bag[q][item]--; Pack[q][item]++;
            }
            else
            {
                if (Pack[q][item] - TrialTemp(q, item) <= 0) return;   // 试验箱领的临时装备不许放进仓库（TPL-R165）
                Pack[q][item]--; Bag[q][item]++;
            }
            BagSerial[q]++;
        }

        /// <summary>没有交自己那份装备的席位：仓库里是清单上的每件各 StartBagCount 件（测试、代打、自动对局）。</summary>
        void StockDefault(int q)
        {
            Bag[q].Clear(); Pack[q].Clear();
            for (int k = 0; k < Rules.Equip.ListCount; k++) Bag[q][k] = Rules.Equip.StartBagCount;   // 只是清单上的：别人带进这一局的不算
        }

        /// <summary>
        /// 这名玩家进场时的仓库：owned 是他有的每一件装备的文本（有几件写几遍；清单之外的随手加进这一局的装备表）；null 是没交——清单上的每件各一件。
        /// 背包清空（上一个用这个席位的人带着的不留给他）。身上穿的要另外穿（Wear），穿着的而仓库里没有的由 GrantWorn 补上。
        /// </summary>
        public void SetOwned(int player, System.Collections.Generic.IEnumerable<string> owned)
        {
            int q = SlotOf[player];
            if (Bag == null || q < 0) throw new InvalidOperationException("SetOwned needs a player in a match with the growth line on");
            StockDefault(q);
            if (owned != null) { Bag[q].Clear(); foreach (string text in owned) Bag[q][Rules.Equip.AddItem(text)]++; }
            BagSerial[q]++;
        }

        /// <summary>这一局里刚回收的装备表序号（SweepGearTable）：宿主读走、清空——这些序号的定义它要重新发（ArenaHost.TrackGear）。</summary>
        public readonly System.Collections.Generic.List<int> GearReleased = new System.Collections.Generic.List<int>();

        /// <summary>
        /// 空间站：装备表里清单之外、已经没有人在用的条目回收掉（EquipRules.ReleaseItem）。在用的：在场的人仓库或背包里有，或者地上躺着。
        /// 离了站的人席位上剩下的不算（下一个用这个席位的人进场时整份换掉，SetOwned），顺手清掉。只在空间站做：对局打完房间就关，用不着。
        /// </summary>
        void SweepGearTable()
        {
            var e = Rules.Equip; int list = e.ListCount;
            if (Bag == null || e.Catalogue.Length == list) return;
            var used = new bool[e.Catalogue.Length];
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                if (!E[SlotEntity[q]].Deployed) { Bag[q].Clear(); Pack[q].Clear(); continue; }
                for (int k = list; k < used.Length; k++) if (Bag[q][k] + Pack[q][k] > 0) used[k] = true;
            }
            for (int k = 0; k < PickupCount; k++) if (Pickups[k].Dim == Pickup.Gear) used[Pickups[k].Item] = true;
            for (int k = list; k < used.Length; k++) if (!used[k] && e.Catalogue[k] != null) { e.ReleaseItem(k); GearReleased.Add(k); }
        }

        /// <summary>他人在场的时候装备库里多了一件（在空间站里造出来的、测试入口发的）：放进他的仓库。</summary>
        public void GiveGear(int player, string itemText)
        {
            int q = SlotOf[player];
            if (Bag == null || q < 0) return;
            Bag[q][Rules.Equip.AddItem(itemText)]++; BagSerial[q]++;
        }

        /// <summary>他人在场的时候装备库里要少一件（拆了、卖了）：从他的仓库里拿掉。仓库里没有多余的（只有身上穿着的那一件、或者带在背包里）就不拿，返回 false。</summary>
        public bool TakeGear(int player, string itemText)
        {
            int q = SlotOf[player], item = Rules.Equip.CatalogueIndex(itemText);
            if (Bag == null || q < 0 || item < 0 || BagSpare(q, item) <= 0) return false;
            Bag[q][item]--; BagSerial[q]++;
            return true;
        }

        /// <summary>
        /// 进场穿上存着的那一身以后，让身上的和他有的对上（审查 2026-12-20 X1：原来是“身上穿着、库里没有的补一件”，存档和装备库一对不上就多出一件）。
        /// 身上穿着而他没有的：脱掉。主武器脱不得——换成他有的一把；一把都没有（第一次来）才发第一次来的那一把，返回发了的文本（服务器据此记进他的装备库）。
        /// </summary>
        public System.Collections.Generic.List<string> FitWornToOwned(int player)
        {
            var granted = new System.Collections.Generic.List<string>();
            int q = SlotOf[player];
            if (Bag == null || q < 0 || Worn[q] == null) return granted;
            var lo = Loadout.Parse(Worn[q].ToString()); bool changed = false;
            for (int s = 0; s < lo.Items.Length; s++)
            {
                if (lo.Items[s] == null || Owns(player, EquipRules.TextOf(lo.Items[s]))) continue;
                lo.Items[s] = null; changed = true;
            }
            if (lo.Items[(int)Slot.Weapon] == null)
            {
                string weapon = null; changed = true;
                for (int k = 0; k < Bag[q].Length && weapon == null; k++) if (Bag[q][k] > 0 && EquipRules.OneItem(Rules.Equip.Catalogue[k]).Slot == Slot.Weapon) weapon = Rules.Equip.Catalogue[k];
                if (weapon == null)
                {
                    weapon = EquipRules.TextOf(Loadout.Parse(Rules.Equip.FirstLoadout).Items[(int)Slot.Weapon]);
                    Bag[q][Rules.Equip.AddItem(weapon)]++; BagSerial[q]++; granted.Add(weapon);
                }
                lo.Items[(int)Slot.Weapon] = EquipRules.OneItem(weapon);
            }
            if (changed) Wear(player, lo);
            return granted;
        }

        /// <summary>
        /// 这名玩家现在身上穿着装备表里的第 item 件吗。穿着试验箱的临时装备时，被换下来、走出房间要穿回去的那一身（Simulation.TrialKit.cs）也算穿着：
        /// 不然换下来的那一件能拆、能卖、能扔，走出房间它又回到身上（审查 2026-12-20 X1）。
        /// </summary>
        bool Wearing(int q, int item)
        {
            if (Worn[q] == null) return false;
            string text = Rules.Equip.Catalogue[item];
            foreach (string worn in Worn[q].ItemTexts()) if (worn == text) return true;
            return SetAsideForTrial(q, text);
        }

        /// <summary>这名玩家的背包里有没有这件装备（按装备的文本写法）。</summary>
        public bool Owns(int player, string itemText)
        {
            int q = player >= 0 && player < SlotOf.Length ? SlotOf[player] : -1;
            int item = Rules.Equip.CatalogueIndex(itemText);
            return Bag != null && q >= 0 && item >= 0 && Bag[q][item] + Pack[q][item] > 0;
        }

        /// <summary>
        /// 一份素材掉在地上（PVE-128）。近处已经有一堆同一种的就叠上去（地上不会铺满一片），否则另起一堆；地上放满了就叠到最近的同种那一堆上，
        /// 连同种的都没有才算丢了（记在 MaterialsLost 里，不悄悄吞掉）。
        /// </summary>
        void DropMaterialAt(int room, Vec2 at, int material)
        {
            var g = Rules.Growth;
            int near = -1, any = -1; float best = g.MaterialStackRadius * g.MaterialStackRadius, bestAny = float.MaxValue;
            for (int k = 0; k < PickupCount; k++)
            {
                if (Pickups[k].Room != room || Pickups[k].Dim != Pickup.MaterialBase + material || Pickups[k].Count == byte.MaxValue || Pickups[k].HolderPlus1 != 0) continue; // 玩家刚扔下的那一堆不往上叠
                float d = Vec2.DistSq(Pickups[k].Pos, at);
                if (d <= best) { best = d; near = k; }
                if (d < bestAny) { bestAny = d; any = k; }
            }
            if (near < 0 && PickupCount == Pickups.Length) near = any;
            if (near >= 0) { Pickups[near].Count++; return; }
            if (PickupCount == Pickups.Length) { MaterialsLost++; return; }
            Pickups[PickupCount++] = new Pickup { Room = (byte)room, Pos = at, Dim = (byte)(Pickup.MaterialBase + material), Count = 1, DieTick = int.MaxValue };
            Emit(MatchEventType.LootDropped, -1, Pickup.MaterialBase + material, at, material);
        }

        /// <summary>背包满了、站在一堆捡不起来的东西上：告诉他一次（每秒最多一次，不刷屏）。</summary>
        void RefusePickup(int q, int player, int dim)
        {
            if (Tick < packFullTick[q]) return;
            packFullTick[q] = Tick + Rules.TickHz;
            Emit(MatchEventType.LootRefused, player, dim, E[player].M.Pos, (int)LootRefusal.PackFull);
        }
        int[] packFullTick;

        /// <summary>
        /// 对局结束时地上没捡的素材与装备（EQP-65）：守方胜（打死首领，或守到时间到——PVE-58 也算守方胜）就直接送进地主的仓库，多人时也一样；
        /// 守方没赢（“没有打下产区”）就都消失。元素与血瓶充能不在此列。
        /// </summary>
        void SettleLoot(bool defendersWon)
        {
            if (Pickups == null) return;
            int materials = 0, gear = 0;
            bool toLandlord = defendersWon && Rules.Pve.HasLandlord;   // 产区没有主人：守方胜也消失（ARC-R319）
            for (int k = PickupCount - 1; k >= 0; k--)
            {
                bool material = Pickups[k].IsMaterial;
                if (Pickups[k].Dim == Pickup.Coins) { if (toLandlord) LandlordCoins += Pickups[k].Item; else CoinsVanished += Pickups[k].Item; Pickups[k] = Pickups[--PickupCount]; continue; }   // 一堆钱：同一条规矩
                if (!material && Pickups[k].Dim != Pickup.Gear) continue;
                if (material) { materials += Pickups[k].Count; if (toLandlord) LandlordMaterials[Pickups[k].Material] += Pickups[k].Count; }
                else { gear++; if (toLandlord) LandlordGear[Pickups[k].Item]++; }
                Pickups[k] = Pickups[--PickupCount];
            }
            if (!toLandlord) LootVanished += materials + gear;
            Emit(MatchEventType.LootSettled, toLandlord ? 1 : 0, gear, new Vec2(0f, 0f), materials);
        }

        /// <summary>地上掉一个血瓶的充能（小怪有概率掉，EQP-33）。不占肉鸽元素的掉落上限。</summary>
        void DropFlaskCharge(int room, Vec2 at)
        {
            if (PickupCount == Pickups.Length) return;
            Pickups[PickupCount++] = new Pickup { Room = (byte)room, Pos = at, Dim = Pickup.FlaskCharge, Count = 1, DieTick = Tick + Ticks(Rules.Growth.ElementLifeSec) };
        }

        /// <summary>
        /// 血瓶回上血的那一刻：回最大护盾的一部分。身上有“禁止恢复”的状态（烟雾弹套装的毒素）时这一口没有效果，次数照样已经用掉
        /// （EQP-53，用户 2026-12-10：“烟雾弹的毒烟套装应该把血瓶的恢复效果也禁止，也就是使用了没效果，且消耗充能次数”）。
        /// </summary>
        void FlaskHeal(int player)
        {
            float max = MaxShieldOf(player), before = E[player].Shield;
            if (!HasEffect(player, StatusEffect.NoRegen)) E[player].Shield = Math.Min(max, before + max * Rules.Growth.Flask.HealFraction);
            int q = SlotOf[player];
            if (q >= 0) { FlaskUses[q]++; FlaskHealed[q] += E[player].Shield - before; }
        }

        /// <summary>地上的第 k 样东西，席位 q 的人此刻捡不捡得了（不看距离、背包）：只归一方的元素（Pickup.SidePlus1）别的一方捡不了、捡过的人不能再捡。客户端画哪些、代打去不去捡也问它。</summary>
        public bool PickupOpenTo(int k, int q)
        {
            int side = Pickups[k].SidePlus1 - 1;
            return side < 0 || (q >= 0 && E[SlotEntity[q]].Faction == side && (Pickups[k].Taken & (1u << q)) == 0);
        }

        void DropElement(int room, Vec2 at, bool paced, int side = -1)
        {
            var g = Rules.Growth;
            int cap = g.MaxElements(Rules.Pve.Party);
            if (ElementsDropped >= cap) return;
            if (paced && g.PaceElements)
            {
                // 小怪掉的按进度放：到这一刻为止最多放出“上限 × 已过的时间 ÷ 首领登场前的时间”个（向上取整）
                float until = Rules.Pve.MatchSec - Rules.Pve.BossLastSec;
                float frac = until > 0f ? Math.Min(1f, MatchTick * Dt / until) : 1f;
                if (ElementsDropped >= (int)Math.Ceiling(cap * frac)) return;
            }
            if (PickupCount == Pickups.Length) return;
            ElementsDropped++;
            byte dim = (byte)growthRng.Range(0, Rog.Dims);
            Pickups[PickupCount++] = new Pickup { Room = (byte)room, Pos = at, Dim = dim, Count = 1, DieTick = Tick + Ticks(Rules.Growth.ElementLifeSec), SidePlus1 = (byte)(side + 1) };
            Emit(MatchEventType.ElementDropped, dim, 0, at);
        }

        /// <summary>
        /// 地上掉一堆钱（ARC-R345）：落在倒下的地方，不会消失，谁走过去谁捡。地上放满了就并进最近的一堆钱里，连一堆钱都没有才算丢了（记在 MaterialsLost 里，不悄悄吞掉）。
        /// </summary>
        void DropCoins(int room, Vec2 at, int coins)
        {
            if (coins <= 0) return;
            if (PickupCount == Pickups.Length)
            {
                int any = -1; float best = float.MaxValue;
                for (int k = 0; k < PickupCount; k++)
                {
                    if (Pickups[k].Dim != Pickup.Coins || Pickups[k].Room != room) continue;
                    float d = Vec2.DistSq(Pickups[k].Pos, at);
                    if (d < best) { best = d; any = k; }
                }
                if (any < 0) { MaterialsLost++; return; }
                Pickups[any].Item = (ushort)Math.Min(ushort.MaxValue, Pickups[any].Item + coins);
                return;
            }
            Pickups[PickupCount++] = new Pickup { Room = (byte)room, Pos = at, Dim = Pickup.Coins, Count = 1, Item = (ushort)Math.Min(ushort.MaxValue, coins), DieTick = int.MaxValue };
            Emit(MatchEventType.LootDropped, -1, Pickup.Coins, at, coins);
        }

        /// <summary>被打死的单位掉一份素材：落在它倒下的地方，谁走过去谁捡，谁捡归谁（PVE-128、EQP-65）。</summary>
        void DropMaterial(int source, int target, int material)
        {
            DropMaterialAt(E[target].M.Room, E[target].M.Pos, material);
            if (Events == null) return;
            var e = new MatchEvent { Tick = Tick, Type = MatchEventType.MaterialDrop, A = source >= 0 && E[source].Kind == EntityKind.Player ? source : -1, B = target, C = material, D = 255, X = E[target].M.Pos.X, Z = E[target].M.Pos.Z };
            Events.OnEvent(in e);
        }

        /// <summary>
        /// 有实体被摧毁时（Die 调它）。玩家死亡：重新获得各座能量站的领取资格（GDD-03-R019.3）。
        /// 守方打死的土著：小怪按概率、精英必定掉肉鸽元素（PVE-74）；按概率掉普通、稀有素材（占位）。环境打死的（沙虫）不掉。首领的掉落在部位上（HitPart）。
        /// </summary>
        void GrowthDeath(int source, int sourceFaction, int target)
        {
            StatusDeath(target);
            if (NpcSecKind[target] >= 0) { NpcSecKind[target] = -1; NpcSecTraits[target] = Trait.None; npcSecCount--; }
            if (E[target].Kind == EntityKind.Player)
            {
                uint bit = 1u << SlotOf[target];
                for (int k = 0; k < ObjectCount; k++) if (Objects[k].Kind == SecondaryKind.Station) Objects[k].Touched &= ~bit;
                BuffDeath(target);
                return;
            }
            if (E[target].Kind == EntityKind.Structure) return;   // 土著的建筑（TPL-R58）不是怪物：打毁了不掉怪物的东西
            if (Rules.Pve.Pvp)
            {
                // 产区 PvP：肉鸽是机器人掉的（TPL-R78、R79“对方的机器人被打掉时把肉鸽元素掉在地上、走过去捡，和 PvE 小怪掉元素同一套”）；掉得多快靠测试调（RobotElementChance）。
                // 只有打掉它的那一方能捡，那一方每个人各捡一次（TPL-R85）
                if (E[target].Kind == EntityKind.Robot && sourceFaction >= 0 && sourceFaction < Rules.Factions.Length && Rules.IsHostile(sourceFaction, E[target].Faction) && growthRng.Next01() < Rules.Growth.RobotElementChance)
                    DropElement(E[target].M.Room, E[target].M.Pos, false, sourceFaction);
                return;
            }
            if (E[target].Faction != Rules.WildFaction || sourceFaction < 0 || Rules.IsHostile(sourceFaction, Rules.Pve.Defenders)) return;
            var g = Rules.Growth;
            Vec2 at = E[target].M.Pos; int room = E[target].M.Room;
            if (IsBoss(target))
            {
                // 首领：部位材料在部位上（HitPart）；倒下时掉一堆钱（ARC-R345）和稀有素材（TPL-R19）
                DropCoins(room, at, g.BossCoins);
                for (int k = 0; k < g.BossRareDrops; k++) DropMaterial(source, target, MatchRuleSet.MatHeart);
                return;
            }
            if (E[target].Unit == Rules.Pve.NativeElite)
            {
                DropCoins(room, at, g.EliteCoins);
                for (int k = 0; k < g.EliteElements; k++) DropElement(room, k == 0 ? at : new Vec2(at.X + growthRng.Range(-g.DropSpread, g.DropSpread), at.Z + growthRng.Range(-g.DropSpread, g.DropSpread)), false);
                for (int k = 0; k < g.EliteRareDrops; k++) DropMaterial(source, target, MatchRuleSet.MatCore);
                for (int k = 0; k < g.Flask.EliteDrops; k++) DropFlaskCharge(room, new Vec2(at.X + growthRng.Range(-g.DropSpread, g.DropSpread), at.Z + growthRng.Range(-g.DropSpread, g.DropSpread)));
                return;
            }
            if (growthRng.Next01() < g.ElementDropChance) DropElement(room, at, true);
            if (g.Flask.DropChance > 0f && growthRng.Next01() < g.Flask.DropChance) DropFlaskCharge(room, at);
            if (growthRng.Next01() < g.CommonDropChance) DropMaterial(source, target, MatchRuleSet.MatHide);
            if (growthRng.Next01() < g.RareDropChance) DropMaterial(source, target, MatchRuleSet.MatCore);
        }

        /// <summary>吸能（近战的追踪维度，GDD-04-R002.1）：造成的伤害按比例回到自己的护盾。</summary>
        /// <summary>土著此刻的肉鸽等级（三个维度相同；不是土著、或 1、2 级文明为 0）。玩家的见 MainLevel。</summary>
        int NativeRog(int i) { return RogMain != null && E[i].Kind == EntityKind.Monster && E[i].Faction == Rules.WildFaction && E[i].Unit != Rules.Pve.NativeBossGiant ? Rules.Pve.NativeRog : 0; }   // 巨大化以后的首领不再用肉鸽（ARC-R461）

        /// <summary>
        /// 非玩家单位的武器在某个肉鸽维度上的等级：土著三个维度相同（NativeRog）；机器人随机一个维度 3 级，其余 0
        /// （GDD-06-R002.3“机器人随机获得3级肉鸽”；用户 2026-12-11：“是随机一个维度3级”）。
        /// </summary>
        /// <summary>这台机器人带 3 级肉鸽的是哪个维度（Rog.Range、Speed、Track）；还没投放过、或不是机器人返回 -1。</summary>
        public int RobotRogDim(int e) { return robotRog != null && E[e].Kind == EntityKind.Robot ? robotRog[e] - 1 : -1; }

        int NpcRog(int i, int dim)
        {
            if (E[i].Kind == EntityKind.Robot) return robotRog != null && robotRog[i] == dim + 1 ? Rules.RobotRogLevel : 0;
            return NativeRog(i);
        }

        void Lifesteal(int source, float dealt)
        {
            int lv = E[source].Kind == EntityKind.Player ? MainLevel(source, Rog.Track) : NpcRog(source, Rog.Track);
            if (lv <= 0 || !E[source].Alive) return;
            float max = MaxShieldOf(source);
            E[source].Shield = Math.Min(max, E[source].Shield + dealt * Rules.Growth.LifestealPerLevel * lv);
        }
    }
}
