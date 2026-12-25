// 聊天（STN-R170，参考魔兽世界）：频道、谁在自建的频道里、说过的话。规矩都在这里，接口和推送在 StarStaker.Server/ChatApi.cs。
//   频道的键：world 世界；galaxy:星系 此刻在那个星系的人；party:队伍编号 小队；own:编号 自建的（名字全服唯一，不分大小写）。
//   自建的：说出名字就进，没有这个名字就建一个；一个人同时最多在 OwnMax 个里；最后一个人退了，频道和话一起没了。
//   世界、星系、小队谁能进由调用方说（它才知道谁在哪、哪支队伍）；自建的这里自己查。
//   都存在数据库里，不在内存里留只有这台服务器知道的东西（STN-R167.2）：限速也是数库里刚说过几条。只有小队的话随队伍走，服务器重启队伍就散，一起清掉。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;
using StarStaker.Sim;

namespace StarStaker.Telemetry
{
    /// <summary>一个标签：Key 频道的键，Name 自建频道的名字（世界、星系、小队的名字由客户端写，是空的）。</summary>
    public sealed class ChatChannel { public string Key, Name = ""; }
    /// <summary>一句话。Id 越大越晚；From 是谁（身份），Nickname 是他说的时候的昵称；Items 话里夹着的物品（ChatItems.cs）。</summary>
    public sealed class ChatLine { public long Id; public string Channel, From, Nickname, Text; public string[] Items = new string[0]; public DateTime AtUtc; }

    public sealed class ChatStore : IDisposable
    {
        // 两边都要用的（键怎么写、几个字、几个频道、留几句）写在 StarStaker.Sim/ChatLog.cs，只有一份
        public const string World = ChatLog.World, GalaxyPrefix = ChatLog.GalaxyPrefix, PartyPrefix = ChatLog.PartyPrefix, OwnPrefix = ChatLog.OwnPrefix;
        public const int OwnMax = ChatLog.OwnMax, TextMax = ChatLog.TextMax, NameMin = ChatLog.NameMin, NameMax = ChatLog.NameMax, Keep = ChatLog.Keep;
        // 下面都是占位
        public const int MembersMax = 200;                                             // 一个自建频道最多几个人
        public const int Burst = 5, WorldBurst = 3;                                    // BurstTime 里最多说几句（所有频道一起算）、其中世界频道几句
        public static readonly TimeSpan BurstTime = TimeSpan.FromSeconds(10);

        readonly SqliteConnection db;
        readonly object gate = new object();

        public ChatStore(string path)
        {
            db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path }.ToString());
            db.Open();
            Run("CREATE TABLE IF NOT EXISTS channels (id INTEGER PRIMARY KEY AUTOINCREMENT, name TEXT NOT NULL, folded TEXT NOT NULL UNIQUE)");
            Run("CREATE TABLE IF NOT EXISTS members (channel INTEGER NOT NULL, who TEXT NOT NULL, n INTEGER PRIMARY KEY AUTOINCREMENT, UNIQUE (channel, who))");
            Run("CREATE TABLE IF NOT EXISTS lines (id INTEGER PRIMARY KEY AUTOINCREMENT, channel TEXT NOT NULL, who TEXT NOT NULL, nickname TEXT NOT NULL, text TEXT NOT NULL, at INTEGER NOT NULL, items TEXT NOT NULL DEFAULT '')");
            if (One("SELECT COUNT(*) FROM pragma_table_info('lines') WHERE name = 'items'") == 0) Run("ALTER TABLE lines ADD COLUMN items TEXT NOT NULL DEFAULT ''");   // r654 建的库没有这一列
            Run("CREATE INDEX IF NOT EXISTS lines_channel ON lines (channel, id)");
            Run("CREATE INDEX IF NOT EXISTS lines_who ON lines (who, at)");
            Run("DELETE FROM lines WHERE channel LIKE '" + PartyPrefix + "%'");   // 队伍只记在内存里、编号从头数：上次开服务器时的小队的话不能落到这次的队伍里
        }
        public void Dispose() { db.Dispose(); }

        SqliteCommand Cmd(string sql, params object[] args)
        {
            var c = db.CreateCommand(); c.CommandText = sql;
            for (int k = 0; k < args.Length; k++) c.Parameters.AddWithValue("$" + k.ToString(CultureInfo.InvariantCulture), args[k]);
            return c;
        }
        int Run(string sql, params object[] args) { using (var c = Cmd(sql, args)) return c.ExecuteNonQuery(); }
        long One(string sql, params object[] args) { using (var c = Cmd(sql, args)) { object got = c.ExecuteScalar(); return got == null || got is DBNull ? 0 : (long)got; } }
        static string Fold(string name) { return name.ToUpperInvariant(); }
        /// <summary>own:编号 里的编号；不是自建频道的键是 0。</summary>
        static long OwnId(string key)
        {
            long id;
            return key != null && key.StartsWith(OwnPrefix, StringComparison.Ordinal) && long.TryParse(key.Substring(OwnPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out id) ? id : 0;
        }
        bool Inside(long channel, string who) { return One("SELECT COUNT(*) FROM members WHERE channel = $0 AND who = $1", channel, who) > 0; }

        // ---- 自建的频道 ----

        /// <summary>频道名不合规则时返回原因，否则 null。</summary>
        public static string CheckName(string name)
        {
            if (name == null || name.Length < NameMin || name.Length > NameMax) return "a channel name must be " + NameMin + " to " + NameMax + " characters";
            foreach (char ch in name) if (!(char.IsLetterOrDigit(ch) || ch == '_')) return "a channel name may only contain letters, digits and _";
            return null;
        }

        /// <summary>who 进叫 name 的频道，没有就建一个。成了返回 null，key 是它的键；已经在里面也算成。</summary>
        public string Join(string who, string name, out string key)
        {
            key = null;
            string bad = CheckName(name);
            if (bad != null) return bad;
            lock (gate)
            {
                long id = One("SELECT id FROM channels WHERE folded = $0", Fold(name));
                if (id == 0 || !Inside(id, who))
                {
                    if (One("SELECT COUNT(*) FROM members WHERE who = $0", who) >= OwnMax) return "you are already in " + OwnMax + " channels of your own: leave one first";
                    if (id != 0 && One("SELECT COUNT(*) FROM members WHERE channel = $0", id) >= MembersMax) return "that channel is full";
                    if (id == 0) { Run("INSERT INTO channels (name, folded) VALUES ($0, $1)", name, Fold(name)); id = One("SELECT last_insert_rowid()"); }
                    Run("INSERT INTO members (channel, who) VALUES ($0, $1)", id, who);
                }
                key = OwnPrefix + id.ToString(CultureInfo.InvariantCulture);
                return null;
            }
        }

        /// <summary>who 退出一个自建的频道；里面没人了，频道和话都没了。</summary>
        public string Leave(string who, string key)
        {
            lock (gate)
            {
                long id = OwnId(key);
                if (id == 0 || Run("DELETE FROM members WHERE channel = $0 AND who = $1", id, who) == 0) return "you are not in that channel";
                if (One("SELECT COUNT(*) FROM members WHERE channel = $0", id) == 0) { Run("DELETE FROM channels WHERE id = $0", id); Run("DELETE FROM lines WHERE channel = $0", key); }
                return null;
            }
        }

        /// <summary>who 在哪几个自建的频道里，先进的在前。</summary>
        public List<ChatChannel> OwnOf(string who)
        {
            var list = new List<ChatChannel>();
            lock (gate)
                using (var c = Cmd("SELECT c.id, c.name FROM members m JOIN channels c ON c.id = m.channel WHERE m.who = $0 ORDER BY m.n", who))
                using (var r = c.ExecuteReader()) while (r.Read()) list.Add(new ChatChannel { Key = OwnPrefix + r.GetInt64(0).ToString(CultureInfo.InvariantCulture), Name = r.GetString(1) });
            return list;
        }

        /// <summary>自建频道里的人；不是自建的、没有这个频道是空的。</summary>
        public HashSet<string> MembersOf(string key)
        {
            var got = new HashSet<string>();
            lock (gate) using (var c = Cmd("SELECT who FROM members WHERE channel = $0", OwnId(key))) using (var r = c.ExecuteReader()) while (r.Read()) got.Add(r.GetString(0));
            return got;
        }

        // ---- 说话 ----

        /// <summary>收拾一句话：换行、控制符变成空格，连着的空格并成一个，去掉两头的。</summary>
        public static string Clean(string text)
        {
            var sb = new StringBuilder();
            foreach (char ch in text ?? "")
            {
                bool gap = char.IsWhiteSpace(ch) || char.IsControl(ch);
                if (!gap) sb.Append(ch); else if (sb.Length > 0 && sb[sb.Length - 1] != ' ') sb.Append(' ');
            }
            return sb.ToString().TrimEnd();
        }

        /// <summary>who 在 key 里说一句。世界、星系、小队能不能进，items 里的物品是不是真的，由调用方先查过。成了返回 null。</summary>
        public string Say(string who, string nickname, string key, string text, DateTime nowUtc, params string[] items)
        {
            text = Clean(text);
            if (text.Length == 0) return "there is nothing to say";
            if (text.Length > TextMax) return "a message is at most " + TextMax + " characters";
            if (items.Length > ChatItems.Max) return "at most " + ChatItems.Max + " items in one message";
            if (ChatItems.Marks(text) != items.Length) return "the items do not match the message";
            lock (gate)
            {
                if (key.StartsWith(OwnPrefix, StringComparison.Ordinal) && !Inside(OwnId(key), who)) return "you are not in that channel";
                long since = (nowUtc - BurstTime).Ticks;
                if (One("SELECT COUNT(*) FROM lines WHERE who = $0 AND at > $1", who, since) >= Burst
                    || (key == World && One("SELECT COUNT(*) FROM lines WHERE who = $0 AND at > $1 AND channel = $2", who, since, World) >= WorldBurst)) return "you are talking too fast: wait a few seconds";
                Run("INSERT INTO lines (channel, who, nickname, text, at, items) VALUES ($0, $1, $2, $3, $4, $5)", key, who, nickname, text, nowUtc.Ticks, string.Join("\n", items));
                // 只留最近 Keep 句；刚说的先不删，限速要数它
                Run("DELETE FROM lines WHERE channel = $0 AND at <= $1 AND id <= (SELECT id FROM lines WHERE channel = $0 ORDER BY id DESC LIMIT 1 OFFSET $2)", key, since, Keep);
                return null;
            }
        }

        const string Columns = "SELECT id, channel, who, nickname, text, at, items FROM lines ";
        static List<ChatLine> Read(SqliteCommand c)
        {
            var list = new List<ChatLine>();
            using (c) using (var r = c.ExecuteReader())
                while (r.Read()) list.Add(new ChatLine { Id = r.GetInt64(0), Channel = r.GetString(1), From = r.GetString(2), Nickname = r.GetString(3), Text = r.GetString(4), AtUtc = new DateTime(r.GetInt64(5), DateTimeKind.Utc), Items = r.GetString(6).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries) });
            return list;
        }

        /// <summary>这几个频道里 after 以后的话，早的在前；每个频道最多最近 Keep 句；hide 里的人（屏蔽了的）说的不给。</summary>
        public List<ChatLine> Lines(IEnumerable<ChatChannel> channels, long after, ICollection<string> hide)
        {
            var all = new List<ChatLine>();
            lock (gate) foreach (var ch in channels) all.AddRange(Read(Cmd(Columns + "WHERE channel = $0 AND id > $1 ORDER BY id DESC LIMIT $2", ch.Key, after, Keep)));
            all.RemoveAll(l => hide.Contains(l.From));
            all.Sort((a, b) => a.Id.CompareTo(b.Id));
            return all;
        }

        /// <summary>所有频道里 after 以后的话，早的在前（服务器隔一会儿取一次，推给连着的人；别的服务器上说的也从这里来）。</summary>
        public List<ChatLine> After(long after, int most) { lock (gate) return Read(Cmd(Columns + "WHERE id > $0 ORDER BY id LIMIT $1", after, most)); }
        /// <summary>最新一句的编号；一句都没有是 0。</summary>
        public long LastId { get { lock (gate) return One("SELECT MAX(id) FROM lines"); } }
    }
}
