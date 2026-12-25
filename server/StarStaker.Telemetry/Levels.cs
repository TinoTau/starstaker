// 玩家传上服务器的关卡（IW-029、ARC-R72、ARC-R186：“留好换成账号的接口就行，开始做4吧”）。
// 存在服务器本机的 SQLite 文件里，一关一行：编号（蓝图的指纹）、名字、横版还是箱庭、上传者、蓝图、通关录像、上传的时刻。
// 收不收由服务器先用模拟核对（StarStaker.Sim.LevelUpload.Check），这里只管存取和数量。
// 安保测试的数据（ARC-R192、R16a；ARC-R195）：每关的游玩次数、通关次数、点赞（通关过的人才能点，一人一次）、单人最快通关用时与是谁。
// 删关（ARC-R194）：只有上传者能删，连同这一关的数据一起删。
// 上传者是这条连接的身份（与存装备同一个：登录了的是 account:编号，没登录的是 guest:客户端记住的标识）；以后接上登录，换的只是身份从哪来，这里不变。
using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;

namespace StarStaker.Telemetry
{
    public sealed class LevelStore : IDisposable
    {
        public const int MaxLevels = 1000, MaxPerOwner = 50;   // 占位：服务器上最多几关、一个人最多传几关
        readonly SqliteConnection db;
        readonly object gate = new object();

        public sealed class Entry
        {
            public string Id, Name, Kind, Owner; public DateTime Uploaded;
            public long Plays, Clears, Likes; public double BestSec = -1; public string BestWho; public bool Native;   // BestSec < 0：还没有人单人通关过
        }

        public LevelStore(string path)
        {
            db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path }.ToString());
            db.Open();
            using (var c = db.CreateCommand())
            {
                c.CommandText = "CREATE TABLE IF NOT EXISTS levels (id TEXT PRIMARY KEY, name TEXT NOT NULL, kind TEXT NOT NULL, owner TEXT NOT NULL, blueprint TEXT NOT NULL, proof TEXT NOT NULL, uploaded TEXT NOT NULL);"
                    + "CREATE TABLE IF NOT EXISTS level_stats (level TEXT PRIMARY KEY, plays INTEGER NOT NULL DEFAULT 0, clears INTEGER NOT NULL DEFAULT 0, best_sec REAL, best_who TEXT);"
                    + "CREATE TABLE IF NOT EXISTS level_cleared (level TEXT NOT NULL, who TEXT NOT NULL, PRIMARY KEY (level, who));"
                    + "CREATE TABLE IF NOT EXISTS level_runs (level TEXT NOT NULL, run TEXT NOT NULL, PRIMARY KEY (level, run));"   // 本机挑战交上来的录像（指纹）：同一份只记一次（STN-R157）
                    + "CREATE TABLE IF NOT EXISTS level_likes (level TEXT NOT NULL, who TEXT NOT NULL, PRIMARY KEY (level, who));";
                c.ExecuteNonQuery();
            }
            // 给土著堡垒用（STN-R149）：以前的库没有这一列
            bool have = false;
            using (var c = db.CreateCommand()) { c.CommandText = "PRAGMA table_info(levels)"; using (var r = c.ExecuteReader()) while (r.Read()) have |= r.GetString(1) == "native"; }
            if (!have) Exec("ALTER TABLE levels ADD COLUMN native INTEGER NOT NULL DEFAULT 0");
        }

        /// <summary>标成“给土著堡垒用”，或者收回（STN-R149.1）：只有上传者能标。成功返回 null，否则返回原因。守卫合不合适由服务器先查（NativeLevels.Problem）。</summary>
        public string SetNative(string id, string who, bool on)
        {
            if (string.IsNullOrEmpty(who)) throw new ArgumentException("marking a level needs who you are");
            lock (gate)
            {
                if (!IdOk(id) || !Exists(id)) return "there is no such level";
                if (OwnerOf(id) != who) return "only the player who uploaded a level can give it to the natives";
                Exec("UPDATE levels SET native = $n WHERE id = $i", ("$n", on ? 1 : 0), ("$i", id));
            }
            return null;
        }

        /// <summary>给土著堡垒用的那些关卡的编号（kind：side 横版、box 箱庭）。</summary>
        public List<string> NativePool(string kind) { return List().FindAll(e => e.Native && e.Kind == kind).ConvertAll(e => e.Id); }

        string OwnerOf(string id)
        {
            using (var c = db.CreateCommand()) { c.CommandText = "SELECT owner FROM levels WHERE id = $i"; c.Parameters.AddWithValue("$i", id); return c.ExecuteScalar() as string; }
        }

        /// <summary>编号的写法：16 位十六进制小写（蓝图指纹）。</summary>
        public static bool IdOk(string id)
        {
            if (id == null || id.Length != 16) return false;
            foreach (char ch in id) if (!(ch >= '0' && ch <= '9') && !(ch >= 'a' && ch <= 'f')) return false;
            return true;
        }

        /// <summary>
        /// 存一关（已经核对过的）。同一份蓝图（编号相同）已经在了：不重复存，返回 null（算成功），added 是 false。超了数量返回原因。
        /// </summary>
        public string Add(string id, string name, string kind, string owner, string blueprint, string proof, DateTime now, out bool added)
        {
            added = false;
            if (!IdOk(id)) throw new ArgumentException("level id must be 16 lowercase hex digits");
            if (string.IsNullOrEmpty(owner)) throw new ArgumentException("an uploaded level needs an owner");
            lock (gate)
            {
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "SELECT COUNT(*) FROM levels WHERE id = $i";
                    c.Parameters.AddWithValue("$i", id);
                    if ((long)c.ExecuteScalar() > 0) return null;   // 同一份蓝图已经有人传过
                }
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "SELECT COUNT(*), SUM(owner = $o) FROM levels";
                    c.Parameters.AddWithValue("$o", owner);
                    using (var r = c.ExecuteReader())
                    {
                        r.Read();
                        long all = r.GetInt64(0), mine = r.IsDBNull(1) ? 0 : r.GetInt64(1);
                        if (all >= MaxLevels) return "the server already holds " + MaxLevels + " levels";
                        if (mine >= MaxPerOwner) return "you already uploaded " + MaxPerOwner + " levels";
                    }
                }
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "INSERT INTO levels (id, name, kind, owner, blueprint, proof, uploaded) VALUES ($i, $n, $k, $o, $b, $p, $t)";
                    c.Parameters.AddWithValue("$i", id); c.Parameters.AddWithValue("$n", name ?? ""); c.Parameters.AddWithValue("$k", kind ?? "");
                    c.Parameters.AddWithValue("$o", owner); c.Parameters.AddWithValue("$b", blueprint); c.Parameters.AddWithValue("$p", proof);
                    c.Parameters.AddWithValue("$t", now.ToString("o"));
                    c.ExecuteNonQuery();
                }
            }
            added = true;
            return null;
        }

        /// <summary>全部关卡，新传的在前。</summary>
        public List<Entry> List()
        {
            var list = new List<Entry>();
            lock (gate)
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "SELECT l.id, l.name, l.kind, l.owner, l.uploaded, IFNULL(s.plays, 0), IFNULL(s.clears, 0), (SELECT COUNT(*) FROM level_likes k WHERE k.level = l.id), s.best_sec, s.best_who, l.native "
                        + "FROM levels l LEFT JOIN level_stats s ON s.level = l.id ORDER BY l.uploaded DESC, l.id";
                    using (var r = c.ExecuteReader())
                        while (r.Read())
                            list.Add(new Entry
                            {
                                Id = r.GetString(0), Name = r.GetString(1), Kind = r.GetString(2), Owner = r.GetString(3), Uploaded = DateTime.Parse(r.GetString(4), null, System.Globalization.DateTimeStyles.RoundtripKind),
                                Plays = r.GetInt64(5), Clears = r.GetInt64(6), Likes = r.GetInt64(7), BestSec = r.IsDBNull(8) ? -1 : r.GetDouble(8), BestWho = r.IsDBNull(9) ? null : r.GetString(9), Native = r.GetInt64(10) != 0,
                            });
                }
            return list;
        }

        /// <summary>这一关的蓝图文本；没有这一关返回 null。</summary>
        public string Blueprint(string id)
        {
            if (!IdOk(id)) return null;
            lock (gate)
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "SELECT blueprint FROM levels WHERE id = $i";
                    c.Parameters.AddWithValue("$i", id);
                    return c.ExecuteScalar() as string;
                }
        }

        bool Exists(string id)
        {
            using (var c = db.CreateCommand())
            {
                c.CommandText = "SELECT COUNT(*) FROM levels WHERE id = $i";
                c.Parameters.AddWithValue("$i", id);
                return (long)c.ExecuteScalar() > 0;
            }
        }

        void Exec(string sql, params (string, object)[] args)
        {
            using (var c = db.CreateCommand())
            {
                c.CommandText = sql;
                foreach (var a in args) c.Parameters.AddWithValue(a.Item1, a.Item2);
                c.ExecuteNonQuery();
            }
        }

        /// <summary>有人进了这一关的房间：游玩次数 +1（每进一次算一次）。没有这一关时什么也不做（房间开着时关卡被删了）。</summary>
        public void AddPlay(string id)
        {
            lock (gate)
            {
                if (!Exists(id)) return;
                Exec("INSERT INTO level_stats (level, plays) VALUES ($i, 1) ON CONFLICT(level) DO UPDATE SET plays = plays + 1", ("$i", id));
            }
        }

        /// <summary>
        /// 有人到了终点：通关次数 +1；记下他通关过（之后能点赞）；单人通关（一路上房间里只有他）且比记录快，就是新的速通记录（ARC-R195）。
        /// who 为 null（没带身份）时只记次数。返回 true：刷新了速通记录。
        /// </summary>
        public bool AddClear(string id, string who, double sec, bool solo)
        {
            lock (gate)
            {
                if (!Exists(id)) return false;
                Exec("INSERT INTO level_stats (level, clears) VALUES ($i, 1) ON CONFLICT(level) DO UPDATE SET clears = clears + 1", ("$i", id));
                if (who == null) return false;
                Exec("INSERT OR IGNORE INTO level_cleared (level, who) VALUES ($i, $w)", ("$i", id), ("$w", who));
                if (!solo) return false;
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "UPDATE level_stats SET best_sec = $s, best_who = $w WHERE level = $i AND (best_sec IS NULL OR best_sec > $s)";
                    c.Parameters.AddWithValue("$i", id); c.Parameters.AddWithValue("$s", sec); c.Parameters.AddWithValue("$w", who);
                    return c.ExecuteNonQuery() > 0;
                }
            }
        }

        /// <summary>
        /// 在本机单人通关、录像已经重放核对过的（STN-R157）：和 AddClear 单人的一样记。run 是录像的指纹：同一份录像（网络断了重发、拿来刷次数）只记第一次。
        /// 返回 true：刷新了速通记录。
        /// </summary>
        public bool AddRun(string id, string who, string run, double sec)
        {
            if (string.IsNullOrEmpty(who) || string.IsNullOrEmpty(run)) throw new ArgumentException("a run needs who played it and its fingerprint");
            lock (gate)
            {
                if (!Exists(id)) return false;
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "INSERT OR IGNORE INTO level_runs (level, run) VALUES ($i, $r)";
                    c.Parameters.AddWithValue("$i", id); c.Parameters.AddWithValue("$r", run);
                    if (c.ExecuteNonQuery() == 0) return false;
                }
                return AddClear(id, who, sec, true);
            }
        }

        /// <summary>点赞：通关过这一关的人才能点，一人一次（ARC-R16a）。成功返回 null，否则返回原因。</summary>
        public string Like(string id, string who)
        {
            if (string.IsNullOrEmpty(who)) throw new ArgumentException("liking needs who you are");
            lock (gate)
            {
                if (!IdOk(id) || !Exists(id)) return "there is no such level";
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "SELECT COUNT(*) FROM level_cleared WHERE level = $i AND who = $w";
                    c.Parameters.AddWithValue("$i", id); c.Parameters.AddWithValue("$w", who);
                    if ((long)c.ExecuteScalar() == 0) return "reach the goal of this level first";
                }
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "INSERT OR IGNORE INTO level_likes (level, who) VALUES ($i, $w)";
                    c.Parameters.AddWithValue("$i", id); c.Parameters.AddWithValue("$w", who);
                    if (c.ExecuteNonQuery() == 0) return "you already liked this level";
                }
            }
            return null;
        }

        /// <summary>删关：只有上传者能删，这一关的数据（次数、通关过的人、点赞）一起删（ARC-R194）。成功返回 null，否则返回原因。</summary>
        public string Delete(string id, string who)
        {
            if (string.IsNullOrEmpty(who)) throw new ArgumentException("deleting needs who you are");
            lock (gate)
            {
                if (!IdOk(id) || !Exists(id)) return "there is no such level";
                if (OwnerOf(id) != who) return "only the player who uploaded a level can delete it";
                foreach (string t in new[] { "level_stats", "level_cleared", "level_likes", "level_runs" }) Exec("DELETE FROM " + t + " WHERE level = $i", ("$i", id));
                Exec("DELETE FROM levels WHERE id = $i", ("$i", id));
            }
            return null;
        }

        public void Dispose() { db.Dispose(); }
    }
}
