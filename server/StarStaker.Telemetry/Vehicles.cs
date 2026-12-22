// 玩家搭的载具与堡垒（V1c；ARC-R249，用户 2026-12-13 19:25：“玩家的车也存在蓝图里，保存后直接上传”；ARC-R299、R303 堡垒同一种存法）。
// 存在服务器本机的 SQLite 文件里，一份一行：编号（蓝图文本的指纹，Blueprint.ContentId）、名字、上传者、蓝图、上传的时刻。
// 载具与堡垒各一个文件、同一个类（只是叫法不同）。收不收由服务器先用模拟验证（VehicleSpec、FortSpec），这里只管存取和数量。
// 上传者是这条连接的身份（与存装备、传关卡同一个）；以后接上登录，换的只是身份从哪来。
using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;

namespace StarStaker.Telemetry
{
    public sealed class BlueprintStore : IDisposable
    {
        public const int MaxEntries = 5000, MaxPerOwner = 100;   // 占位：服务器上最多几份、一个人最多存几份（载具、堡垒各算各的）
        readonly SqliteConnection db;
        readonly object gate = new object();

        public sealed class Entry { public string Id, Name, Owner; public DateTime Uploaded; public bool Complete = true; }

        readonly string noun;   // 说给人听的叫法：vehicle、fortress

        /// <summary>noun：报错里的叫法（vehicle、fortress）。表名都叫 vehicles（载具那个文件原来就是这个表名；堡垒另存一个文件）。</summary>
        public BlueprintStore(string path, string noun)
        {
            this.noun = noun;
            db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path }.ToString());
            db.Open();
            using (var c = db.CreateCommand())
            {
                c.CommandText = "CREATE TABLE IF NOT EXISTS vehicles (id TEXT PRIMARY KEY, name TEXT NOT NULL, owner TEXT NOT NULL, blueprint TEXT NOT NULL, uploaded TEXT NOT NULL);";
                c.ExecuteNonQuery();
            }
            // TPL-R53：“编辑器里存的蓝图必须合规，不合规的可以保存但不能分享”——complete 是 0 的只有存的人自己拿得到。老库没有这一列：补上，原来存的都算合规的（原来不合规的存不进来）
            var have = new System.Collections.Generic.HashSet<string>();
            using (var c = db.CreateCommand()) { c.CommandText = "PRAGMA table_info(vehicles)"; using (var r = c.ExecuteReader()) while (r.Read()) have.Add(r.GetString(1)); }
            if (!have.Contains("complete")) using (var c = db.CreateCommand()) { c.CommandText = "ALTER TABLE vehicles ADD COLUMN complete INTEGER NOT NULL DEFAULT 1"; c.ExecuteNonQuery(); }
            // 蓝图试验场的拼装台（STN-R86.2“草稿每种一份存服务器”）：每人一份正在拼的（载具一个文件、堡垒一个文件，各一份）
            using (var c = db.CreateCommand()) { c.CommandText = "CREATE TABLE IF NOT EXISTS drafts (owner TEXT PRIMARY KEY, blueprint TEXT NOT NULL, updated TEXT NOT NULL);"; c.ExecuteNonQuery(); }
        }

        /// <summary>
        /// 新存一份用的编号（TPL-R60：“一模一样的也是两份蓝图，根本不需要去重”）：不按内容算，每存一次一个新的、库里没有的 16 位十六进制编号。
        /// 原来按内容算（Blueprint.ContentId），别人先存过一模一样的，自己存的那份就进不了自己的列表。
        /// </summary>
        public string NewId()
        {
            lock (gate)
                for (;;)
                {
                    string id = Guid.NewGuid().ToString("N").Substring(0, 16);
                    using (var c = db.CreateCommand())
                    {
                        c.CommandText = "SELECT COUNT(*) FROM vehicles WHERE id = $i";
                        c.Parameters.AddWithValue("$i", id);
                        if ((long)c.ExecuteScalar() == 0) return id;
                    }
                }
        }

        /// <summary>存一辆（零件已经验证过的）。complete：合不合堡垒或载具的规矩（不合的只有存的人自己拿得到，TPL-R53）。同一份蓝图已经在了：不重复存，返回 null（算成功），added 是 false。超了数量返回原因。</summary>
        public string Add(string id, string name, string owner, string blueprint, DateTime now, out bool added, bool complete = true)
        {
            added = false;
            if (!LevelStore.IdOk(id)) throw new ArgumentException(noun + " id must be 16 lowercase hex digits");
            if (string.IsNullOrEmpty(owner)) throw new ArgumentException("an uploaded " + noun + " needs an owner");
            lock (gate)
            {
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "SELECT COUNT(*) FROM vehicles WHERE id = $i";
                    c.Parameters.AddWithValue("$i", id);
                    if ((long)c.ExecuteScalar() > 0) return null;
                }
                // 同一个人、同一个名字再存：新的一份换掉旧的（ARC-R337，用户 2026-12-14；原来每存一次多一份，存满 MaxPerOwner 份就再也存不了）
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "DELETE FROM vehicles WHERE owner = $o AND name = $n";
                    c.Parameters.AddWithValue("$o", owner); c.Parameters.AddWithValue("$n", name ?? "");
                    c.ExecuteNonQuery();
                }
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "SELECT COUNT(*), SUM(owner = $o) FROM vehicles";
                    c.Parameters.AddWithValue("$o", owner);
                    using (var r = c.ExecuteReader())
                    {
                        r.Read();
                        long all = r.GetInt64(0), mine = r.IsDBNull(1) ? 0 : r.GetInt64(1);
                        if (all >= MaxEntries) return "the server already holds " + MaxEntries + " " + noun + " blueprints";
                        if (mine >= MaxPerOwner) return "you already saved " + MaxPerOwner + " " + noun + " blueprints";
                    }
                }
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "INSERT INTO vehicles (id, name, owner, blueprint, uploaded, complete) VALUES ($i, $n, $o, $b, $t, $c)";
                    c.Parameters.AddWithValue("$c", complete ? 1 : 0);
                    c.Parameters.AddWithValue("$i", id); c.Parameters.AddWithValue("$n", name ?? ""); c.Parameters.AddWithValue("$o", owner);
                    c.Parameters.AddWithValue("$b", blueprint); c.Parameters.AddWithValue("$t", now.ToString("o"));
                    c.ExecuteNonQuery();
                }
                added = true;
                return null;
            }
        }

        /// <summary>这个人存过的载具，新的在前。</summary>
        public List<Entry> ListOf(string owner)
        {
            var list = new List<Entry>();
            lock (gate)
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "SELECT id, name, owner, uploaded, complete FROM vehicles WHERE owner = $o ORDER BY uploaded DESC";
                    c.Parameters.AddWithValue("$o", owner);
                    using (var r = c.ExecuteReader())
                        while (r.Read()) list.Add(new Entry { Id = r.GetString(0), Name = r.GetString(1), Owner = r.GetString(2), Uploaded = DateTime.Parse(r.GetString(3), null, System.Globalization.DateTimeStyles.RoundtripKind), Complete = r.GetInt64(4) != 0 });
                }
            return list;
        }

        /// <summary>owner 正在拼的那一份草稿（蓝图文本）；没有返回 null。</summary>
        public string Draft(string owner)
        {
            if (string.IsNullOrEmpty(owner)) return null;
            lock (gate)
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "SELECT blueprint FROM drafts WHERE owner = $o";
                    c.Parameters.AddWithValue("$o", owner);
                    return c.ExecuteScalar() as string;
                }
        }

        /// <summary>存 owner 正在拼的那一份（换掉原来的）。拼装台每一步都存（对局宿主已经查过零件和长度）。</summary>
        public void SetDraft(string owner, string text, DateTime now)
        {
            if (string.IsNullOrEmpty(owner)) throw new ArgumentException("a draft needs an owner");
            lock (gate)
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "INSERT INTO drafts (owner, blueprint, updated) VALUES ($o, $b, $t) ON CONFLICT(owner) DO UPDATE SET blueprint = $b, updated = $t";
                    c.Parameters.AddWithValue("$o", owner); c.Parameters.AddWithValue("$b", text ?? ""); c.Parameters.AddWithValue("$t", now.ToString("o"));
                    c.ExecuteNonQuery();
                }
        }

        /// <summary>这一辆的蓝图文本（分享出去的：谁都拿得到）；没有、或者是不合规的（只有存的人自己拿得到，TPL-R53）返回 null。</summary>
        public string Blueprint(string id)
        {
            if (!LevelStore.IdOk(id)) return null;
            lock (gate)
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "SELECT blueprint FROM vehicles WHERE id = $i AND complete <> 0";
                    c.Parameters.AddWithValue("$i", id);
                    return c.ExecuteScalar() as string;
                }
        }

        /// <summary>owner 自己存的这一份的蓝图文本；没有这一份、不是他存的返回 null（对局里当场建造只能用自己存的，TPL-R24）。</summary>
        public string BlueprintOf(string id, string owner)
        {
            if (!LevelStore.IdOk(id) || owner == null) return null;
            lock (gate)
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "SELECT blueprint FROM vehicles WHERE id = $i AND owner = $o";
                    c.Parameters.AddWithValue("$i", id); c.Parameters.AddWithValue("$o", owner);
                    return c.ExecuteScalar() as string;
                }
        }

        /// <summary>who 能用的这一份：他自己存的（合不合规都行），或者别人分享出来的（合规的）；都不是返回 null。</summary>
        public string Usable(string id, string who) { return BlueprintOf(id, who) ?? Blueprint(id); }

        /// <summary>删掉自己存的一份（ARC-R337）。返回 null 是删了；否则是原因（没有这一份、不是你的）。</summary>
        public string Delete(string id, string owner)
        {
            if (!LevelStore.IdOk(id)) return "no such " + noun;
            lock (gate)
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "DELETE FROM vehicles WHERE id = $i AND owner = $o";
                    c.Parameters.AddWithValue("$i", id); c.Parameters.AddWithValue("$o", owner);
                    return c.ExecuteNonQuery() > 0 ? null : "no " + noun + " of yours has that id";
                }
        }

        /// <summary>规矩改了，把存着的蓝图和草稿改过来（启动时）：change 给原来的文本、回新的；不变就不写，读不了的（FormatException）跳过、原样留着。返回改了几份。编号、名字、时间不动。</summary>
        public int Rewrite(Func<string, string> change)
        {
            int n = 0;
            lock (gate)
                foreach (var t in new[] { new[] { "vehicles", "id" }, new[] { "drafts", "owner" } })
                {
                    var rows = new List<string[]>();
                    using (var c = db.CreateCommand()) { c.CommandText = "SELECT " + t[1] + ", blueprint FROM " + t[0]; using (var r = c.ExecuteReader()) while (r.Read()) rows.Add(new[] { r.GetString(0), r.GetString(1) }); }
                    foreach (var row in rows)
                    {
                        string now;
                        try { now = change(row[1]); } catch (FormatException) { continue; }
                        if (now == row[1]) continue;
                        using (var c = db.CreateCommand())
                        {
                            c.CommandText = "UPDATE " + t[0] + " SET blueprint = $b WHERE " + t[1] + " = $k";
                            c.Parameters.AddWithValue("$b", now); c.Parameters.AddWithValue("$k", row[0]); c.ExecuteNonQuery(); n++;
                        }
                    }
                }
            return n;
        }

        public void Dispose() { db.Dispose(); }
    }
}
