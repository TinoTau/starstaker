// 每名玩家名下的 PvP 机器人（设计文档 V0.27.6 第一百一十四节；TPL-R98、R101；规矩和价目在模拟里的 RobotForge）：
// 永久机器人和强化机器人是在空间站里造的资产，一台一行。造、强化、加修理包、局外维修、拆解都从他的仓库收或者退素材，和改这一行在同一笔事务里。
// 和产区上留着的 PvE 机器人（zone_keeps）是两回事（GDD-06-R001.1：两类机器人不混用）。
using System;
using System.Collections.Generic;
using System.Globalization;
using StarStaker.Sim;

namespace StarStaker.Telemetry
{
    public sealed partial class EstateStore
    {
        void CreateRobots()
        {
            using (var c = db.CreateCommand())
            {
                c.CommandText = "CREATE TABLE IF NOT EXISTS robots (id INTEGER PRIMARY KEY AUTOINCREMENT, owner TEXT NOT NULL, kind TEXT NOT NULL, enhance TEXT NOT NULL DEFAULT '', rog INTEGER NOT NULL DEFAULT -1, "
                    + "weapon TEXT NOT NULL DEFAULT '', kits INTEGER NOT NULL DEFAULT 0, usable INTEGER NOT NULL DEFAULT 1, made TEXT NOT NULL)";
                c.ExecuteNonQuery();
            }
            // TPL-R102：拆解退的是强化时用掉的那种部位材料，要记下是哪一种。r460 建的表没有这一列：补上（那时强化过的不知道用的哪种，拆了不退）。
            // kits 这一列不用了（修理包改放仓库，一局一台带一个）：留在表里，不读不写
            var have = new HashSet<string>();
            using (var c = db.CreateCommand()) { c.CommandText = "PRAGMA table_info(robots)"; using (var r = c.ExecuteReader()) while (r.Read()) have.Add(r.GetString(1)); }
            // TPL-R105：造出来的都带主武器。r460 至 r465 造的没强化的没有武器：近战的给剑、远程的给步枪（都是测试数据）
            using (var c = db.CreateCommand()) { c.CommandText = "UPDATE robots SET weapon = 'sword' WHERE weapon = '' AND kind = 'robot-melee'; UPDATE robots SET weapon = 'rifle' WHERE weapon = '' AND kind = 'robot-ranged'"; c.ExecuteNonQuery(); }
            if (!have.Contains("part")) using (var c = db.CreateCommand()) { c.CommandText = "ALTER TABLE robots ADD COLUMN part INTEGER NOT NULL DEFAULT -1"; c.ExecuteNonQuery(); }
        }

        /// <summary>这个人名下的机器人，按造出来的先后。</summary>
        public List<ForgedRobot> RobotsOf(string player) { CheckKey(player); lock (gate) return ReadRobots("owner = $v", player); }

        List<ForgedRobot> ReadRobots(string where, object value)
        {
            var list = new List<ForgedRobot>();
            using (var c = db.CreateCommand())
            {
                c.CommandText = "SELECT id, owner, kind, enhance, rog, weapon, part, usable FROM robots WHERE " + where + " ORDER BY id";
                c.Parameters.AddWithValue("$v", value);
                using (var r = c.ExecuteReader())
                    while (r.Read()) list.Add(new ForgedRobot { Id = r.GetInt64(0), Owner = r.GetString(1), Kind = r.GetString(2), Enhance = r.GetString(3), Rog = r.GetInt32(4), Weapon = r.GetString(5), Part = r.GetInt32(6), Usable = r.GetInt32(7) != 0 });
            }
            return list;
        }

        /// <summary>这个人的这一台；不是他的、没有这一台：报错。调用的人在事务里。</summary>
        ForgedRobot OwnRobot(string player, long id)
        {
            var rows = ReadRobots("id = $v", id);
            if (rows.Count == 0 || rows[0].Owner != player) throw new ArgumentException("you have no robot " + id);
            return rows[0];
        }

        /// <summary>从这个人的仓库收 pay（按素材的序号）；不够报错，说清每种差多少，什么都不扣。调用的人在事务里。</summary>
        void PayFromWarehouse(string player, int[] pay)
        {
            if (pay.Length != materialCount) throw new ArgumentException("materials come as " + materialCount + " counts, got " + pay.Length);
            var z = Read(player, ZoneId.None);
            var need = new List<string>();
            for (int m = 0; m < pay.Length; m++) if (z.Materials[m] < pay[m]) need.Add((pay[m] - z.Materials[m]) + " more " + materialNames[m]);
            if (need.Count > 0) throw new InvalidOperationException("not enough materials in your warehouse: " + string.Join(", ", need.ToArray()));
            for (int m = 0; m < pay.Length; m++) z.Materials[m] -= pay[m];
            Write(z);
        }

        void SaveRobot(ForgedRobot r)
        {
            using (var c = db.CreateCommand())
            {
                c.CommandText = "UPDATE robots SET enhance = $e, rog = $r, weapon = $w, part = $k, usable = $u WHERE id = $i";
                c.Parameters.AddWithValue("$e", r.Enhance); c.Parameters.AddWithValue("$r", r.Rog); c.Parameters.AddWithValue("$w", r.Weapon);
                c.Parameters.AddWithValue("$k", r.Part); c.Parameters.AddWithValue("$u", r.Usable ? 1 : 0); c.Parameters.AddWithValue("$i", r.Id);
                c.ExecuteNonQuery();
            }
        }

        /// <summary>造一台（TPL-R104、R105：不让挑，随机一种主武器；seed 是这一次随机的种子）。</summary>
        public ForgedRobot MakeRobot(string player, int seed) { return MakeRobot(player, RobotForge.RollWeapon(new Rng(seed))); }

        /// <summary>造一台拿 weapon 的（上面那个随机到武器以后走这里；测试里好对）。RobotForge.MakeCost：高级素材。身板跟着武器走。</summary>
        public ForgedRobot MakeRobot(string player, string weapon)
        {
            CheckKey(player);
            if (Array.IndexOf(RobotForge.Weapons, weapon) < 0) throw new ArgumentException("a robot's main weapon is one of " + string.Join(", ", RobotForge.Weapons) + ", got '" + weapon + "'");
            return Atomic(() =>
            {
                WarehouseLocks.CheckFree(player);   // 仓库押在对局里的时候不能动（TPL-R59）：和动仓库在同一把锁里查
                PayFromWarehouse(player, RobotForge.MakeCost(materialCount));
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "INSERT INTO robots (owner, kind, weapon, made) VALUES ($o, $k, $w, $t); SELECT last_insert_rowid()";
                    c.Parameters.AddWithValue("$o", player); c.Parameters.AddWithValue("$k", RobotForge.KindFor(weapon)); c.Parameters.AddWithValue("$w", weapon); c.Parameters.AddWithValue("$t", NowText());
                    return OwnRobot(player, (long)c.ExecuteScalar());
                }
            });
        }

        /// <summary>
        /// 强化一台（花一份首领部位材料；词条、肉鸽维度、主武器当场随机，RobotForge.RollEnhance）。一台只能强化一次，强化不可拆回（GDD-06-R003.3）。
        /// seed：这一次随机用的种子（调用的人给，测试里好对）。
        /// </summary>
        public ForgedRobot EnhanceRobot(string player, long id, int partMaterial, int seed)
        {
            CheckKey(player);
            return Atomic(() =>
            {
                WarehouseLocks.CheckFree(player);   // 仓库押在对局里的时候不能动（TPL-R59）：和动仓库在同一把锁里查
                var r = OwnRobot(player, id);
                if (r.Enhanced) throw new InvalidOperationException("robot " + id + " is already enhanced: an enhancement cannot be redone");
                PayFromWarehouse(player, RobotForge.EnhanceCost(materialCount, partMaterial));
                RobotForge.RollEnhance(r, new Rng(seed)); r.Part = partMaterial;
                SaveRobot(r);
                return r;
            });
        }

        /// <summary>仓库里某一种只在仓库里的物品有几个（修理包、远征材料……：不是对局里的素材，按名字记在仓库那张表里，Read 不认它）。调用的人拿着锁或在事务里。</summary>
        int ItemStock(string player, string item)
        {
            using (var c = db.CreateCommand())
            {
                c.CommandText = "SELECT amount FROM warehouse WHERE player = $p AND material = $m";
                c.Parameters.AddWithValue("$p", player); c.Parameters.AddWithValue("$m", item);
                object v = c.ExecuteScalar(); return v == null ? 0 : (int)(long)v;
            }
        }
        void SetItemStock(string player, string item, int count)
        {
            using (var c = db.CreateCommand())
            {
                c.CommandText = "INSERT INTO warehouse (player, material, amount, owed) VALUES ($p, $m, $a, 0) ON CONFLICT(player, material) DO UPDATE SET amount = $a";
                c.Parameters.AddWithValue("$p", player); c.Parameters.AddWithValue("$m", item); c.Parameters.AddWithValue("$a", count);
                c.ExecuteNonQuery();
            }
        }

        /// <summary>这个人的仓库里有几个修理包。</summary>
        public int RepairKits(string player) { CheckKey(player); lock (gate) return ItemStock(player, RobotForge.KitItem); }

        /// <summary>买一个修理包放进仓库（RobotForge.KitCost；TPL-R102“玩家可以提前买好放在仓库里”）。返回买完有几个。</summary>
        public int BuyRepairKit(string player)
        {
            CheckKey(player);
            return Atomic(() =>
            {
                WarehouseLocks.CheckFree(player);   // 仓库押在对局里的时候不能动（TPL-R59）：和动仓库在同一把锁里查
                PayFromWarehouse(player, RobotForge.KitCost(materialCount));
                int n = ItemStock(player, RobotForge.KitItem) + 1; SetItemStock(player, RobotForge.KitItem, n);
                return n;
            });
        }

        /// <summary>局外维修：失去使用资格的那一台恢复资格（RobotForge.RepairCost：普通素材；GDD-06-R008.2、R022）。</summary>
        public ForgedRobot RepairRobot(string player, long id)
        {
            CheckKey(player);
            return Atomic(() =>
            {
                WarehouseLocks.CheckFree(player);   // 仓库押在对局里的时候不能动（TPL-R59）：和动仓库在同一把锁里查
                var r = OwnRobot(player, id);
                if (r.Usable) throw new InvalidOperationException("robot " + id + " needs no repair");
                PayFromWarehouse(player, RobotForge.RepairCost(materialCount));
                r.Usable = true; SaveRobot(r);
                return r;
            });
        }

        /// <summary>拆解一台（TPL-R101）：这一台没有了，退回一部分素材（RobotForge.DismantleValue）到他的仓库。返回退了什么。</summary>
        public int[] DismantleRobot(string player, long id)
        {
            CheckKey(player);
            return Atomic(() =>
            {
                WarehouseLocks.CheckFree(player);   // 仓库押在对局里的时候不能动（TPL-R59）：和动仓库在同一把锁里查
                var r = OwnRobot(player, id);
                int[] back = RobotForge.DismantleValue(r, materialCount);
                AddMaterials(player, back);
                using (var c = db.CreateCommand()) { c.CommandText = "DELETE FROM robots WHERE id = $i"; c.Parameters.AddWithValue("$i", id); c.ExecuteNonQuery(); }
                return back;
            });
        }

        /// <summary>
        /// 一局产区 PvP 打完（V0.27.6 第一百一十六、一百一十七节）：player 带进去的机器人里用掉了几个修理包，就从他的仓库扣几个（没用上的还在仓库里）；
        /// 退出本局的（没带修理包、或者修过一次又被打掉）失去使用资格，局外维修以后才能再带。打的过程中被拆掉、不再是他的那几台跳过。
        /// </summary>
        public void SettleRobots(string player, long[] ids, int[] kitsUsed, bool[] outOfMatch)
        {
            CheckKey(player);
            Atomic(() =>
            {
                int used = 0;
                for (int k = 0; k < ids.Length; k++)
                {
                    used += kitsUsed[k];
                    if (!outOfMatch[k]) continue;
                    var mine = ReadRobots("id = $v", ids[k]);
                    if (mine.Count == 0 || mine[0].Owner != player) continue;
                    mine[0].Usable = false; SaveRobot(mine[0]);
                }
                if (used > 0) SetItemStock(player, RobotForge.KitItem, Math.Max(0, ItemStock(player, RobotForge.KitItem) - used));
                return 0;
            });
        }
    }
}
