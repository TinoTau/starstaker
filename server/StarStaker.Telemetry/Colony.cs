// 殖民星球上哪个产区归谁（产区用“星球 + 1 到 60 的编号”来指，TPL-R06）（STN-R51：无主产区要向空间站登记、打赢占领的那一局才归你；一个玩家可以有多个产区）。
// 这一版只记“归谁”：占下来的产区里的堡垒、仓库还没有按号数存（每人仍只有 zones 表里的那一个产区的内容）。
using System;
using System.Collections.Generic;
using System.Globalization;

namespace StarStaker.Telemetry
{
    public sealed partial class EstateStore
    {
        void CreateColony()
        {
            using (var c = db.CreateCommand())
            {
                c.CommandText = "CREATE TABLE IF NOT EXISTS colony_zones (planet TEXT NOT NULL, number INTEGER NOT NULL, owner TEXT NOT NULL, since TEXT NOT NULL, PRIMARY KEY (planet, number))";
                c.ExecuteNonQuery();
            }
        }

        /// <summary>这一号产区归谁；没有主人返回 null。</summary>
        public string ColonyOwner(string planet, int number)
        {
            lock (gate)
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "SELECT owner FROM colony_zones WHERE planet = $p AND number = $s";
                    c.Parameters.AddWithValue("$p", planet); c.Parameters.AddWithValue("$s", number);
                    var o = c.ExecuteScalar();
                    return o == null || o is DBNull ? null : (string)o;
                }
        }

        /// <summary>这一号产区归 owner 了（占领成功）。已经有主人的会报错：先到先得，不在这里换主人。</summary>
        public void SetColonyOwner(string planet, int number, string owner)
        {
            CheckKey(owner);
            if (string.IsNullOrEmpty(planet) || number < 1) throw new ArgumentException("a zone is a planet and a number from 1");
            lock (gate)
            {
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "INSERT OR IGNORE INTO colony_zones (planet, number, owner, since) VALUES ($p, $s, $o, $t)";
                    c.Parameters.AddWithValue("$p", planet); c.Parameters.AddWithValue("$s", number); c.Parameters.AddWithValue("$o", owner);
                    c.Parameters.AddWithValue("$t", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                    if (c.ExecuteNonQuery() == 0) throw new InvalidOperationException("zone " + planet + ":" + number + " already has an owner");
                }
            }
        }

        /// <summary>全部有主人的产区：星球、编号、主人。</summary>
        public sealed class ColonyZone { public string Planet; public int Number; public string Owner; }
        public List<ColonyZone> ColonyOwners()
        {
            var list = new List<ColonyZone>();
            lock (gate)
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "SELECT planet, number, owner FROM colony_zones ORDER BY planet, number";
                    using (var r = c.ExecuteReader()) while (r.Read()) list.Add(new ColonyZone { Planet = r.GetString(0), Number = r.GetInt32(1), Owner = r.GetString(2) });
                }
            return list;
        }
    }
}
