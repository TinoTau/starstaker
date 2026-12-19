// 殖民星球上的产区（产区用“星球 + 1 到 60 的编号”来指，TPL-R06）：归谁，和它的内容——地貌、地形种子、立着的那一座、每块零件的损伤、是不是自动维修（TPL-R37：产区的内容按星球 + 编号存）。
// 无主产区要向空间站登记、打赢占领的那一局才归你；一个玩家可以有多个产区（STN-R51、R53）。没有主人的产区这里没有行：地貌、种子按编号算（ColonyWorld）。
// r404 以前每人一份的“我的产区”是测试数据，不搬，打开存档时删掉（TPL-R40，见 Estates.cs 的 ClearTestSaves）。
using System;
using System.Collections.Generic;
using System.Globalization;
using StarStaker.Sim;

namespace StarStaker.Telemetry
{
    public sealed partial class EstateStore
    {
        /// <summary>一个有主人的产区存着的样子。Health：每块零件的耐久，逗号分隔（空的是全满）。</summary>
        public sealed class ColonyZone { public string Planet; public int Number; public string Owner, Landform, Layout, Health = ""; public int Seed; public bool AutoRepair; public ZoneId Slot { get { return ColonyWorld.Of(Planet, Number); } } }

        const string ZoneColumns = "planet, number, owner, landform, seed, layout, health, autorepair";
        static readonly string EmptyLayout = new Blueprint { Name = "zone" }.ToText();

        void CreateColony()
        {
            using (var c = db.CreateCommand())
            {
                c.CommandText = "CREATE TABLE IF NOT EXISTS colony_zones (planet TEXT NOT NULL, number INTEGER NOT NULL, owner TEXT NOT NULL, since TEXT NOT NULL, landform TEXT NOT NULL, seed INTEGER NOT NULL, layout TEXT NOT NULL, health TEXT NOT NULL DEFAULT '', autorepair INTEGER NOT NULL DEFAULT 0, PRIMARY KEY (planet, number));"
                    // 留在产区上的机器人和载具（对局模版 5f-3，TPL-R17、R37、R41）：一行一台，kind 是 robot（what：兵种的名字）或 vehicle（what：蓝图文字），seq 是先后；
                    // 停车场车位上该停的那一台（TPL-R44）的 kind 是 vehicle-shown-driven（地主最后开过的）或 vehicle-shown-built（最后造的）；
                    // 机器人车间展示位上的模特（TPL-R50）是一行 robot-shown（what：兵种的名字），它不是一台机器人
                    + "CREATE TABLE IF NOT EXISTS zone_keeps (planet TEXT NOT NULL, number INTEGER NOT NULL, seq INTEGER NOT NULL, kind TEXT NOT NULL, what TEXT NOT NULL, PRIMARY KEY (planet, number, seq))";
                c.ExecuteNonQuery();
            }
            // 封闭阶段（WLD-106、108）：产区在 PvP 里换了主人以后封闭到什么时候（空的是没在封闭）。老库没有这一列：补上
            var have = new HashSet<string>();
            using (var c = db.CreateCommand()) { c.CommandText = "PRAGMA table_info(colony_zones)"; using (var r = c.ExecuteReader()) while (r.Read()) have.Add(r.GetString(1)); }
            if (!have.Contains("closed_until")) using (var c = db.CreateCommand()) { c.CommandText = "ALTER TABLE colony_zones ADD COLUMN closed_until TEXT NOT NULL DEFAULT ''"; c.ExecuteNonQuery(); }
        }

        /// <summary>现在几点（测试里换掉它来量封闭阶段）。</summary>
        public Func<DateTime> Clock = () => DateTime.UtcNow;

        /// <summary>这一号产区封闭到什么时候（WLD-106：PvP 里换了主人，从匹配池里移除，给新地主经营的时间）；没在封闭是 DateTime.MinValue。</summary>
        public DateTime ClosedUntil(ZoneId slot)
        {
            lock (gate)
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "SELECT closed_until FROM colony_zones WHERE planet = $p AND number = $n";
                    c.Parameters.AddWithValue("$p", slot.PlanetName); c.Parameters.AddWithValue("$n", slot.Number);
                    string v = c.ExecuteScalar() as string;
                    return string.IsNullOrEmpty(v) ? DateTime.MinValue : DateTime.Parse(v, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
                }
        }

        /// <summary>这一号产区此刻是不是在封闭阶段：不能被打、也不能拿来应战。</summary>
        public bool PvpClosed(ZoneId slot) { return ClosedUntil(slot) > Clock(); }

        void InsertZone(ZoneId slot, string owner, string landform, int seed, string layout, string health, bool autoRepair)
        {
            using (var c = db.CreateCommand())
            {
                c.CommandText = "INSERT OR IGNORE INTO colony_zones (planet, number, owner, since, landform, seed, layout, health, autorepair) VALUES ($p, $n, $o, $t, $l, $s, $y, $h, $a)";
                c.Parameters.AddWithValue("$p", slot.PlanetName); c.Parameters.AddWithValue("$n", slot.Number); c.Parameters.AddWithValue("$o", owner);
                c.Parameters.AddWithValue("$t", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                c.Parameters.AddWithValue("$l", landform); c.Parameters.AddWithValue("$s", seed); c.Parameters.AddWithValue("$y", layout); c.Parameters.AddWithValue("$h", health ?? ""); c.Parameters.AddWithValue("$a", autoRepair ? 1 : 0);
                if (c.ExecuteNonQuery() == 0) throw new InvalidOperationException("zone " + slot + " already has an owner");
            }
        }

        /// <summary>有主人的产区里合条件的（where 里用 $v 代一个值；null 是全部），按得到的先后排。调用的人拿着 gate。</summary>
        List<ColonyZone> ReadZones(string where, object value)
        {
            var list = new List<ColonyZone>();
            using (var c = db.CreateCommand())
            {
                c.CommandText = "SELECT " + ZoneColumns + " FROM colony_zones" + (where == null ? "" : " WHERE " + where) + " ORDER BY since, rowid";
                if (value != null) c.Parameters.AddWithValue("$v", value);
                using (var r = c.ExecuteReader())
                    while (r.Read()) list.Add(new ColonyZone { Planet = r.GetString(0), Number = r.GetInt32(1), Owner = r.GetString(2), Landform = r.GetString(3), Seed = r.GetInt32(4), Layout = r.GetString(5), Health = r.GetString(6), AutoRepair = r.GetInt64(7) != 0 });
            }
            return list;
        }

        string OwnerOf(ZoneId slot)
        {
            using (var c = db.CreateCommand())
            {
                c.CommandText = "SELECT owner FROM colony_zones WHERE planet = $p AND number = $s";
                c.Parameters.AddWithValue("$p", slot.PlanetName); c.Parameters.AddWithValue("$s", slot.Number);
                var o = c.ExecuteScalar();
                return o == null || o is DBNull ? null : (string)o;
            }
        }

        /// <summary>这一号产区归谁；没有主人返回 null。</summary>
        public string ColonyOwner(ZoneId slot) { lock (gate) return OwnerOf(slot); }

        /// <summary>这一号产区存着的样子；没有主人返回 null。</summary>
        public ColonyZone Zone(ZoneId slot)
        {
            lock (gate) { var list = ReadZones("planet = $v AND number = " + slot.Number.ToString(CultureInfo.InvariantCulture), slot.PlanetName); return list.Count == 0 ? null : list[0]; }
        }

        /// <summary>
        /// 这一号产区归 owner 了（占领成功，STN-R51）。已经有主人的会报错：先到先得，不在这里换主人。
        /// layout：占下来时立着的那一座（null 是空地）；health：每块零件的耐久。地貌、种子是这一号本来的（ColonyWorld）。
        /// </summary>
        /// kept：占下来时还在的机器人、载具、车位上该停的、展示位上的模特，留在这一号上（5f-3、停车场；null 是没有）。
        public void Claim(ZoneId slot, string owner, string layout = null, string health = "", ZoneKeeps kept = null)
        {
            CheckKey(owner);
            if (!slot.Valid) throw new ArgumentException("a zone is a planet and a number from 1 to " + ColonyWorld.Zones);
            Atomic(() => { InsertZone(slot, owner, ColonyWorld.LandformOf(slot).ToString().ToLowerInvariant(), ColonyWorld.SeedOf(slot), layout ?? EmptyLayout, health, false); WriteKept(slot, kept ?? new ZoneKeeps()); return 0; });
        }

        /// <summary>
        /// 产区 PvP 打完的结算（对局模版 TPL-R12 确认第 3 条“先只记输赢和产权归谁”；V0.27.6 第一百零九节）：
        /// 实际损伤存回这一号（开局时立着的那一座没被换过才存；D-G10“战后保留实际损伤”）；newOwner 不是 null 就把这一号的产权交给他
        /// （进攻方赢了、队长接管：核心设施移交新主人、保留实际破坏）。换主人时留在产区上的机器人和载具**拆掉**，素材（dismantled，按素材的序号）
        /// 还进原主人的仓库（TPL-R96“机器人和载具直接拆了素材还给原主人”）；没换主人时不动它们。
        /// 返回原来的主人；这一号没有主人返回 null（什么都不做）。整个是一笔事务。
        /// </summary>
        public string SettlePvp(ZoneId slot, string layoutAtStart, float[] buildingHealth, string newOwner, int[] dismantled = null)
        {
            if (newOwner != null) CheckKey(newOwner);
            return Atomic(() =>
            {
                var rows = ReadZones("planet = $v AND number = " + slot.Number.ToString(CultureInfo.InvariantCulture), slot.PlanetName);
                if (rows.Count == 0) return null;
                var z = rows[0];
                string health = z.Health;
                if (layoutAtStart != null && z.Layout == layoutAtStart && buildingHealth != null && buildingHealth.Length > 0)
                    health = HealthText(ZoneRepair.PerPart(Blueprint.Parse(z.Layout), buildingHealth));
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "UPDATE colony_zones SET health = $h, owner = $o, since = $t WHERE planet = $p AND number = $n";
                    c.Parameters.AddWithValue("$h", health ?? ""); c.Parameters.AddWithValue("$o", newOwner ?? z.Owner);
                    // 换了主人：得到的时刻是现在（一个人的产区按得到的先后排，TPL-R37）；没换的照旧
                    c.Parameters.AddWithValue("$t", newOwner != null && newOwner != z.Owner ? DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) : SinceOf(slot));
                    c.Parameters.AddWithValue("$p", slot.PlanetName); c.Parameters.AddWithValue("$n", slot.Number);
                    c.ExecuteNonQuery();
                }
                if (newOwner != null && newOwner != z.Owner)
                {
                    // 换了主人：封闭一个狂潮周期（WLD-106、108）
                    using (var c = db.CreateCommand())
                    {
                        c.CommandText = "UPDATE colony_zones SET closed_until = $u WHERE planet = $p AND number = $n";
                        c.Parameters.AddWithValue("$u", Clock().AddHours(ColonyWorld.PvpClosedHours).ToString("o", CultureInfo.InvariantCulture));
                        c.Parameters.AddWithValue("$p", slot.PlanetName); c.Parameters.AddWithValue("$n", slot.Number);
                        c.ExecuteNonQuery();
                    }
                    WriteKept(slot, new ZoneKeeps());
                    if (dismantled != null)
                    {
                        if (dismantled.Length != materialCount) throw new ArgumentException("materials come as " + materialCount + " counts, got " + dismantled.Length);
                        var old = Read(z.Owner, ZoneId.None);
                        for (int k = 0; k < dismantled.Length; k++) { if (dismantled[k] < 0) throw new ArgumentException("cannot refund a negative amount"); old.Materials[k] += dismantled[k]; }
                        Write(old);
                    }
                }
                return z.Owner;
            });
        }

        string SinceOf(ZoneId slot)
        {
            using (var c = db.CreateCommand())
            {
                c.CommandText = "SELECT since FROM colony_zones WHERE planet = $p AND number = $s";
                c.Parameters.AddWithValue("$p", slot.PlanetName); c.Parameters.AddWithValue("$s", slot.Number);
                return (string)c.ExecuteScalar();
            }
        }

        /// <summary>
        /// 放弃这一号产区（进攻方打赢以后放弃接管，旧档 D-W10：产区变成无主产区）：只有它现在的主人能放弃。立着的那一座、留在上面的机器人和载具都没有了，
        /// 这一号回到星球上本来的样子（ColonyWorld）。仓库和钱包跟人走，不动。返回放弃了没有。
        /// </summary>
        public bool Abandon(ZoneId slot, string owner)
        {
            CheckKey(owner);
            return Atomic(() =>
            {
                if (OwnerOf(slot) != owner) return false;
                foreach (string table in new[] { "colony_zones", "zone_keeps" })
                    using (var c = db.CreateCommand())
                    {
                        c.CommandText = "DELETE FROM " + table + " WHERE planet = $p AND number = $n";
                        c.Parameters.AddWithValue("$p", slot.PlanetName); c.Parameters.AddWithValue("$n", slot.Number);
                        c.ExecuteNonQuery();
                    }
                return true;
            });
        }

        /// <summary>这一号产区上留着的（机器人、载具按留下的先后，车位上该停的、展示位上的模特）。没有主人、什么都没留：都是空的。</summary>
        public ZoneKeeps Kept(ZoneId slot)
        {
            var k = new ZoneKeeps(); var r = new List<string>(); var v = new List<string>();
            lock (gate)
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "SELECT kind, what FROM zone_keeps WHERE planet = $p AND number = $n ORDER BY seq";
                    c.Parameters.AddWithValue("$p", slot.PlanetName); c.Parameters.AddWithValue("$n", slot.Number);
                    using (var rd = c.ExecuteReader())
                        while (rd.Read())
                        {
                            string kind = rd.GetString(0), what = rd.GetString(1);
                            if (kind == KeptRobot) { r.Add(what); continue; }
                            if (kind == KeptRobotShown) { k.RobotShown = what; continue; }
                            if (kind == KeptShownDriven || kind == KeptShownBuilt) { k.Shown = v.Count; k.ShownByLandlord = kind == KeptShownDriven; }
                            v.Add(what);
                        }
                }
            k.Robots = r.ToArray(); k.Vehicles = v.ToArray();
            return k;
        }

        /// <summary>车位上该停的换成留着的第 index 台载具，记成“地主最后开过的”（游历里地主开了车，TPL-R44）。留着的车不动；没有这一台就不改。</summary>
        public void SetShown(ZoneId slot, int index)
        {
            Atomic(() =>
            {
                var seqs = new List<long>();
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "SELECT seq FROM zone_keeps WHERE planet = $p AND number = $n AND kind <> $r AND kind <> $m ORDER BY seq";
                    c.Parameters.AddWithValue("$p", slot.PlanetName); c.Parameters.AddWithValue("$n", slot.Number); c.Parameters.AddWithValue("$r", KeptRobot); c.Parameters.AddWithValue("$m", KeptRobotShown);
                    using (var rd = c.ExecuteReader()) while (rd.Read()) seqs.Add(rd.GetInt64(0));
                }
                if (index < 0 || index >= seqs.Count) return 0;
                for (int k = 0; k < seqs.Count; k++)
                    using (var c = db.CreateCommand())
                    {
                        c.CommandText = "UPDATE zone_keeps SET kind = $k WHERE planet = $p AND number = $n AND seq = $s";
                        c.Parameters.AddWithValue("$k", k == index ? KeptShownDriven : KeptVehicle); c.Parameters.AddWithValue("$p", slot.PlanetName); c.Parameters.AddWithValue("$n", slot.Number); c.Parameters.AddWithValue("$s", seqs[k]);
                        c.ExecuteNonQuery();
                    }
                return 0;
            });
        }

        const string KeptRobot = "robot", KeptVehicle = "vehicle", KeptShownDriven = "vehicle-shown-driven", KeptShownBuilt = "vehicle-shown-built", KeptRobotShown = "robot-shown";

        /// <summary>这一号产区上留着的换成这一份（一局打完时留下来的就是全部：上一局留的要么还在、要么已经被打掉）。调用的人在 Atomic 里。</summary>
        void WriteKept(ZoneId slot, ZoneKeeps kept)
        {
            using (var c = db.CreateCommand())
            {
                c.CommandText = "DELETE FROM zone_keeps WHERE planet = $p AND number = $n";
                c.Parameters.AddWithValue("$p", slot.PlanetName); c.Parameters.AddWithValue("$n", slot.Number);
                c.ExecuteNonQuery();
            }
            int seq = 0;
            Action<string, string> row = (kind, what) =>
            {
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "INSERT INTO zone_keeps (planet, number, seq, kind, what) VALUES ($p, $n, $s, $k, $w)";
                    c.Parameters.AddWithValue("$p", slot.PlanetName); c.Parameters.AddWithValue("$n", slot.Number); c.Parameters.AddWithValue("$s", seq++);
                    c.Parameters.AddWithValue("$k", kind); c.Parameters.AddWithValue("$w", what);
                    c.ExecuteNonQuery();
                }
            };
            foreach (string what in kept.Robots ?? new string[0]) row(KeptRobot, what);
            var vehicles = kept.Vehicles ?? new string[0];
            for (int k = 0; k < vehicles.Length; k++) row(k == kept.Shown ? (kept.ShownByLandlord ? KeptShownDriven : KeptShownBuilt) : KeptVehicle, vehicles[k]);
            if (kept.RobotShown != null) row(KeptRobotShown, kept.RobotShown);
        }

        /// <summary>全部有主人的产区，按得到的先后排。</summary>
        public List<ColonyZone> ColonyOwners() { lock (gate) return ReadZones(null, null); }

        /// <summary>这个人的产区，按得到的先后排（第一个是“默认的那一个”）。</summary>
        public List<ColonyZone> ZonesOf(string player) { CheckKey(player); lock (gate) return ReadZones("owner = $v", player); }
    }
}
