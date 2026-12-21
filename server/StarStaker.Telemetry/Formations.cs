// 每名玩家存着的运兵舱编队（V0.27.6 第一百五十九节；TPL-R138“记在服务器，玩家的常用编队，允许记录10套编队，允许改编队名字”）。
// 一套编队：一个名字、排进运兵舱的名单（第 n 个就是第 n 个位置，每 10 个是一个运兵舱，0 是空位——对局里由临时机器人补）、其中装修理包的那几台。
// 只是名单：不动仓库、不动机器人本身。名单里的机器人后来拆掉了，读出来时那个位置就空了。规矩的数在模拟里的 RobotForge。
using System;
using System.Collections.Generic;
using System.Globalization;
using StarStaker.Sim;

namespace StarStaker.Telemetry
{
    /// <summary>一套编队。Robots 的长度到最后一个不空的位置为止；Kits 是 Robots 里装修理包的那几台。</summary>
    public sealed class RobotFormation { public int Slot; public string Name = ""; public long[] Robots = new long[0]; public long[] Kits = new long[0]; }

    public sealed partial class EstateStore
    {
        void CreateFormations()
        {
            using (var c = db.CreateCommand())
            {
                c.CommandText = "CREATE TABLE IF NOT EXISTS robot_formations (owner TEXT NOT NULL, slot INTEGER NOT NULL, name TEXT NOT NULL DEFAULT '', robots TEXT NOT NULL DEFAULT '', kits TEXT NOT NULL DEFAULT '', PRIMARY KEY (owner, slot))";
                c.ExecuteNonQuery();
            }
            // 上次用的是第几套（TPL-R139“记在服务器”）
            using (var c = db.CreateCommand()) { c.CommandText = "CREATE TABLE IF NOT EXISTS robot_formation_pick (owner TEXT PRIMARY KEY, slot INTEGER NOT NULL)"; c.ExecuteNonQuery(); }
        }

        /// <summary>这个人上次用的是第几套编队（没选过是第 0 套）。</summary>
        public int FormationPick(string player)
        {
            CheckKey(player);
            lock (gate)
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "SELECT slot FROM robot_formation_pick WHERE owner = $o";
                    c.Parameters.AddWithValue("$o", player);
                    object v = c.ExecuteScalar();
                    int slot = v == null ? 0 : Convert.ToInt32(v, CultureInfo.InvariantCulture);
                    return slot >= 0 && slot < RobotForge.FormationCount ? slot : 0;
                }
        }

        /// <summary>记下这个人现在用第几套。</summary>
        public void PickFormation(string player, int slot)
        {
            CheckKey(player); CheckFormationSlot(slot);
            Atomic(() =>
            {
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "INSERT INTO robot_formation_pick (owner, slot) VALUES ($o, $s) ON CONFLICT (owner) DO UPDATE SET slot = $s";
                    c.Parameters.AddWithValue("$o", player); c.Parameters.AddWithValue("$s", slot);
                    c.ExecuteNonQuery();
                }
                return 0;
            });
        }

        /// <summary>名单写成文本：编号用逗号隔开，空着的位置什么都不写（接口回给客户端也是这个写法）。</summary>
        public static string JoinIds(long[] ids) { var parts = new string[ids.Length]; for (int k = 0; k < ids.Length; k++) parts[k] = ids[k] == 0 ? "" : ids[k].ToString(CultureInfo.InvariantCulture); return string.Join(",", parts); }
        static long[] SplitIds(string text)
        {
            if (text.Length == 0) return new long[0];
            string[] parts = text.Split(','); var ids = new long[parts.Length];
            for (int k = 0; k < parts.Length; k++) ids[k] = parts[k].Length == 0 ? 0 : long.Parse(parts[k], CultureInfo.InvariantCulture);
            return ids;
        }
        static void CheckFormationSlot(int slot) { if (slot < 0 || slot >= RobotForge.FormationCount) throw new ArgumentException("formations are numbered 0 to " + (RobotForge.FormationCount - 1)); }

        /// <summary>这个人的 FormationCount 套编队（没存过的是空的）。名单里已经不是他的机器人（拆掉了）的位置读成空位，它的修理包也不算。</summary>
        public RobotFormation[] FormationsOf(string player)
        {
            CheckKey(player);
            lock (gate)
            {
                var own = new HashSet<long>(); foreach (var r in ReadRobots("owner = $v", player)) own.Add(r.Id);
                var all = new RobotFormation[RobotForge.FormationCount];
                for (int k = 0; k < all.Length; k++) all[k] = new RobotFormation { Slot = k };
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "SELECT slot, name, robots, kits FROM robot_formations WHERE owner = $o";
                    c.Parameters.AddWithValue("$o", player);
                    using (var r = c.ExecuteReader())
                        while (r.Read())
                        {
                            int slot = r.GetInt32(0); if (slot < 0 || slot >= all.Length) continue;
                            long[] robots = SplitIds(r.GetString(2));
                            int last = -1; for (int k = 0; k < robots.Length; k++) { if (!own.Contains(robots[k])) robots[k] = 0; if (robots[k] != 0) last = k; }
                            Array.Resize(ref robots, last + 1);
                            var kits = new List<long>(); foreach (long id in SplitIds(r.GetString(3))) if (id != 0 && Array.IndexOf(robots, id) >= 0) kits.Add(id);
                            all[slot] = new RobotFormation { Slot = slot, Name = r.GetString(1), Robots = robots, Kits = kits.ToArray() };
                        }
                }
                return all;
            }
        }

        /// <summary>
        /// 存一套编队（整套换掉）。名单最多 FormationRobots 个位置，里面的机器人必须是他的、不能重复；装修理包的必须在名单里、一台一个（TPL-R102）。
        /// 这里不看机器人能不能用、修理包够不够：那是开局时的事（PvpRosters）。
        /// </summary>
        public void SaveFormation(string player, int slot, string name, long[] robots, long[] kits)
        {
            CheckKey(player); CheckFormationSlot(slot); RobotForge.CheckFormationName(name);
            if (robots.Length > RobotForge.FormationRobots) throw new ArgumentException("a formation holds at most " + RobotForge.FormationRobots + " robots");
            Atomic(() =>
            {
                PickRobots(player, robots, kits);
                int last = -1; for (int k = 0; k < robots.Length; k++) if (robots[k] != 0) last = k;
                var trimmed = new long[last + 1]; Array.Copy(robots, trimmed, last + 1);
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "INSERT INTO robot_formations (owner, slot, name, robots, kits) VALUES ($o, $s, $n, $r, $k) ON CONFLICT (owner, slot) DO UPDATE SET name = $n, robots = $r, kits = $k";
                    c.Parameters.AddWithValue("$o", player); c.Parameters.AddWithValue("$s", slot); c.Parameters.AddWithValue("$n", name);
                    c.Parameters.AddWithValue("$r", JoinIds(trimmed)); c.Parameters.AddWithValue("$k", JoinIds(kits));
                    c.ExecuteNonQuery();
                }
                return 0;
            });
        }

        /// <summary>
        /// 一份名单（第 n 个是第 n 个位置，0 是空位）和其中装修理包的那几台，换成机器人：必须是他的、不重复；装修理包的必须在名单里、一台一个（TPL-R102）。
        /// 不合规报错。存编队（SaveFormation）、开房间带进对局（RosterFor）都查这一份。调用的人在事务里。
        /// </summary>
        ForgedRobot[] PickRobots(string player, long[] robots, long[] kits)
        {
            var own = new Dictionary<long, ForgedRobot>(); foreach (var r in ReadRobots("owner = $v", player)) own[r.Id] = r;
            var picked = new ForgedRobot[robots.Length]; var seen = new HashSet<long>();
            for (int k = 0; k < robots.Length; k++)
            {
                long id = robots[k];
                if (id == 0) continue;   // 空位：对局里由临时机器人补
                if (!own.TryGetValue(id, out picked[k])) throw new ArgumentException("you have no robot " + id);
                if (!seen.Add(id)) throw new ArgumentException("robot " + id + " is listed twice");
            }
            var kitted = new HashSet<long>();
            foreach (long id in kits)
            {
                if (!seen.Contains(id)) throw new ArgumentException("robot " + id + " gets a repair kit but is not in the list");
                if (!kitted.Add(id)) throw new ArgumentException("robot " + id + " takes one repair kit a match");
                own[id].Kits = 1;
            }
            return picked;
        }

        /// <summary>
        /// 开房间时队长带进对局的名单（产区 PvP、双船；V0.27.6 第一百一十六、一百一十九节）：照 PickRobots 查，再看仓库里的修理包够不够数。
        /// 有没有使用资格、超没超额度由对局查（Simulation.SetRoster）。
        /// </summary>
        public ForgedRobot[] RosterFor(string player, long[] robots, long[] kits)
        {
            CheckKey(player);
            if (robots.Length > RobotForge.FormationRobots) throw new ArgumentException("a side brings at most " + RobotForge.FormationRobots + " robots");
            return Atomic(() =>
            {
                var picked = PickRobots(player, robots, kits);
                int stock = ItemStock(player, RobotForge.KitItem);
                if (kits.Length > stock) throw new ArgumentException("you put " + kits.Length + " repair kits on your robots but your warehouse holds " + stock);
                return picked;
            });
        }

        /// <summary>只改一套编队的名字（没存过的那一套也可以先起名）。</summary>
        public void RenameFormation(string player, int slot, string name)
        {
            CheckKey(player); CheckFormationSlot(slot); RobotForge.CheckFormationName(name);
            Atomic(() =>
            {
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "INSERT INTO robot_formations (owner, slot, name) VALUES ($o, $s, $n) ON CONFLICT (owner, slot) DO UPDATE SET name = $n";
                    c.Parameters.AddWithValue("$o", player); c.Parameters.AddWithValue("$s", slot); c.Parameters.AddWithValue("$n", name);
                    c.ExecuteNonQuery();
                }
                return 0;
            });
        }
    }
}
