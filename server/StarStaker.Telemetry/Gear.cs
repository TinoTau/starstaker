// 每名玩家的装备库（设计文档 V0.27.6 第一百六十九、一百七十节；TPL-R148、R150）：他有哪些装备，一件一行，值是装备的文本（Loadout.cs 的写法）。
// 身上穿的也在里面（穿哪几件在 LoadoutStore）。和仓库、机器人同一个库（EstateStore）：以后造装备扣素材和入库在同一笔事务里。
// 合不合规由对局宿主查（ArenaHost.CheckItem、SetOwnedGear），这里只管存取。
using System;
using System.Collections.Generic;
using StarStaker.Sim;

namespace StarStaker.Telemetry
{
    public sealed partial class EstateStore
    {
        public const int GearTextMax = 120;

        void CreateGear()
        {
            using (var c = db.CreateCommand())
            {
                c.CommandText = "CREATE TABLE IF NOT EXISTS gear (id INTEGER PRIMARY KEY AUTOINCREMENT, owner TEXT NOT NULL, item TEXT NOT NULL); CREATE INDEX IF NOT EXISTS gear_owner ON gear (owner)";
                c.ExecuteNonQuery();
            }
        }

        /// <summary>这个人的每一件装备，按到手的先后（同样的两件是两行）。</summary>
        public List<string> GearOf(string player)
        {
            CheckKey(player);
            var items = new List<string>();
            lock (gate)
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "SELECT item FROM gear WHERE owner = $o ORDER BY id";
                    c.Parameters.AddWithValue("$o", player);
                    using (var r = c.ExecuteReader()) while (r.Read()) items.Add(r.GetString(0));
                }
            return items;
        }

        /// <summary>多了一件（造出来的、捡到的、别人打完留在产区里的、第一次来的那把剑）。</summary>
        public void AddGear(string player, string item)
        {
            CheckKey(player);
            if (string.IsNullOrEmpty(item) || item.Length > GearTextMax) throw new ArgumentException("gear text is empty or longer than " + GearTextMax);
            Atomic(() =>
            {
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "INSERT INTO gear (owner, item) VALUES ($o, $i)";
                    c.Parameters.AddWithValue("$o", player); c.Parameters.AddWithValue("$i", item);
                    c.ExecuteNonQuery();
                }
                return true;
            });
        }

        /// <summary>他自己要来的（造的、买的）再多一件之前查：装备库到了上限（EquipRules.OwnedMax）就不行。调用的人在事务里。撤单、到期退回、对局里捡到和留下的不查——那是他本来就有的、已经到手的。</summary>
        void CheckGearRoom(string player)
        {
            using (var c = db.CreateCommand())
            {
                c.CommandText = "SELECT COUNT(*) FROM gear WHERE owner = $o";
                c.Parameters.AddWithValue("$o", player);
                if ((long)c.ExecuteScalar() >= EquipRules.OwnedMax) throw new InvalidOperationException("your equipment storage is full (" + EquipRules.OwnedMax + " pieces): dismantle or sell some first");
            }
        }

        /// <summary>items 里他还没有的那几件各补一件（已经有的不再给）；返回补了哪几件。测试入口发那一小份装备用：点几次都只有一份。</summary>
        public List<string> AddMissingGear(string player, IEnumerable<string> items)
        {
            return Atomic(() =>
            {
                var have = new HashSet<string>(GearOf(player)); var added = new List<string>();
                foreach (string item in items) if (have.Add(item)) { AddGear(player, item); added.Add(item); }
                return added;
            });
        }

        /// <summary>远征材料、远征团本材料各有几个（GearForge.ExpeditionItem、RaidItem）。</summary>
        public int GearItemStock(string player, string item) { CheckKey(player); lock (gate) return ItemStock(player, item); }

        /// <summary>测试用：这种物品不到 atLeast 个就补到 atLeast 个（够了的不动）。</summary>
        public void TopUpGearItem(string player, string item, int atLeast)
        {
            CheckKey(player);
            Atomic(() => { if (ItemStock(player, item) < atLeast) SetItemStock(player, item, atLeast); return true; });
        }

        /// <summary>
        /// 照订单造一件（规矩、价目、随机都在 GearForge）：从仓库扣素材（套装还要远征或团本材料），造出来的放进装备库，同一笔事务。返回造出来的那一件的文本。
        /// seed：这一次随机用的种子（调用的人给，测试里好对）。素材不够报 InvalidOperationException，什么都不变。
        /// </summary>
        public string MakeGear(string player, string order, int seed)
        {
            CheckKey(player);
            string extra; int[] cost = GearForge.Cost(order, materialCount, out extra);
            return Atomic(() =>
            {
                WarehouseLocks.CheckFree(player);   // 仓库押在对局里的时候不能造（TPL-R59）：和扣素材在同一把锁里查
                CheckGearRoom(player);
                PayFromWarehouse(player, cost);
                if (extra != null)
                {
                    int have = ItemStock(player, extra);
                    if (have < 1) throw new InvalidOperationException("not enough materials in your warehouse: 1 more " + extra);
                    SetItemStock(player, extra, have - 1);
                }
                string item = GearForge.Roll(order, new Rng(seed));
                AddGear(player, item);
                return item;
            });
        }

        /// <summary>拆一件（TPL-R149）：从装备库里拿掉，退 GearForge.DismantleValue 那些素材进仓库。他没有这一件报错。返回退了什么。</summary>
        public int[] DismantleGear(string player, string item)
        {
            CheckKey(player);
            int[] back = GearForge.DismantleValue(item, materialCount);
            return Atomic(() =>
            {
                WarehouseLocks.CheckFree(player);
                if (!RemoveGear(player, item)) throw new InvalidOperationException("you do not own " + item);
                AddMaterials(player, back);
                return back;
            });
        }

        /// <summary>少了一件（扔在地上了、拆了、卖了）：拿掉最早到手的那一件同样的。他没有这一件返回 false。</summary>
        public bool RemoveGear(string player, string item)
        {
            CheckKey(player);
            return Atomic(() =>
            {
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "DELETE FROM gear WHERE id = (SELECT MIN(id) FROM gear WHERE owner = $o AND item = $i)";
                    c.Parameters.AddWithValue("$o", player); c.Parameters.AddWithValue("$i", item);
                    return c.ExecuteNonQuery() > 0;
                }
            });
        }
    }
}
