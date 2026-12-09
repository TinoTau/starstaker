// 存到哪里（TEL-11）：服务器本机的一个 SQLite 文件。写入走后台线程，不占对局的 tick；定期清理旧数据。
// 要换成别的存储时，实现 IRecordStore 即可，记录与汇总的代码不动（TEL-08）。
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Threading;
using Microsoft.Data.Sqlite;

namespace StarStaker.Telemetry
{
    public interface IRecordStore
    {
        void Write(RecordContext ctx, Record r, DateTime utc);
        /// <summary>删掉早于这个时刻的记录，返回删了多少条。</summary>
        int Purge(DateTime olderThanUtc);
    }

    public sealed class SqliteRecordStore : IRecordStore, IDisposable
    {
        readonly SqliteConnection db;
        readonly object gate = new object();

        public SqliteRecordStore(string path)
        {
            db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path }.ToString());
            db.Open();
            Exec("PRAGMA journal_mode=WAL");
            Exec("CREATE TABLE IF NOT EXISTS records (id INTEGER PRIMARY KEY, utc TEXT NOT NULL, schema INTEGER NOT NULL, kind TEXT NOT NULL, account INTEGER NOT NULL, " +
                 "game_version TEXT NOT NULL, protocol INTEGER NOT NULL, rule_set TEXT NOT NULL, tuning_id TEXT NOT NULL, tuning TEXT NOT NULL, grp TEXT NOT NULL, match_id TEXT NOT NULL, data TEXT NOT NULL)");
            Exec("CREATE INDEX IF NOT EXISTS records_kind_utc ON records (kind, utc)");
            Exec("CREATE INDEX IF NOT EXISTS records_match ON records (match_id)");
        }

        void Exec(string sql) { using (var c = db.CreateCommand()) { c.CommandText = sql; c.ExecuteNonQuery(); } }

        public static string Json(Dictionary<string, object> fields)
        {
            using (var ms = new System.IO.MemoryStream())
            {
                using (var w = new Utf8JsonWriter(ms))
                {
                    w.WriteStartObject();
                    foreach (var kv in fields)
                    {
                        object v = kv.Value;
                        if (v is string) w.WriteString(kv.Key, (string)v);
                        else if (v is bool) w.WriteBoolean(kv.Key, (bool)v);
                        else if (v is int) w.WriteNumber(kv.Key, (int)v);
                        else if (v is long) w.WriteNumber(kv.Key, (long)v);
                        else if (v is float) w.WriteNumber(kv.Key, Math.Round((double)(float)v, 4));
                        else if (v is double) w.WriteNumber(kv.Key, (double)v);
                        else throw new ArgumentException("field '" + kv.Key + "' has a value of type " + (v == null ? "null" : v.GetType().Name) + "; run Schema.Check before writing");
                    }
                    w.WriteEndObject();
                }
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        public void Write(RecordContext ctx, Record r, DateTime utc)
        {
            lock (gate)
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "INSERT INTO records (utc, schema, kind, account, game_version, protocol, rule_set, tuning_id, tuning, grp, match_id, data) VALUES ($utc,$schema,$kind,$account,$gv,$proto,$rs,$tid,$tuning,$grp,$mid,$data)";
                    c.Parameters.AddWithValue("$utc", utc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture));
                    c.Parameters.AddWithValue("$schema", Schema.Version);
                    c.Parameters.AddWithValue("$kind", r.Kind);
                    c.Parameters.AddWithValue("$account", r.Account);
                    c.Parameters.AddWithValue("$gv", ctx.GameVersion);
                    c.Parameters.AddWithValue("$proto", ctx.Protocol);
                    c.Parameters.AddWithValue("$rs", ctx.RuleSet);
                    c.Parameters.AddWithValue("$tid", ctx.TuningId);
                    c.Parameters.AddWithValue("$tuning", ctx.Tuning);
                    c.Parameters.AddWithValue("$grp", ctx.Group);
                    c.Parameters.AddWithValue("$mid", ctx.MatchId);
                    c.Parameters.AddWithValue("$data", Json(r.Fields));
                    c.ExecuteNonQuery();
                }
        }

        public int Purge(DateTime olderThanUtc)
        {
            lock (gate)
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "DELETE FROM records WHERE utc < $utc";
                    c.Parameters.AddWithValue("$utc", olderThanUtc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture));
                    return c.ExecuteNonQuery();
                }
        }

        /// <summary>查询一个数（测试与简单统计用）。</summary>
        public object Scalar(string sql)
        {
            lock (gate) using (var c = db.CreateCommand()) { c.CommandText = sql; return c.ExecuteScalar(); }
        }

        public void Dispose() { db.Dispose(); }
    }

    /// <summary>
    /// 记录的入口：检查、排队，由后台线程写进存储。对局线程只做入队，不等磁盘。
    /// 写不进去（磁盘满、文件被锁）时把错误留在 LastError 并计数，由服务器打印出来；不悄悄丢，也不让对局停下。
    /// </summary>
    public sealed class Recorder : IDisposable
    {
        struct Item { public RecordContext Ctx; public Record R; public DateTime Utc; }
        readonly IRecordStore store;
        readonly ConcurrentQueue<Item> queue = new ConcurrentQueue<Item>();
        readonly Thread writer;
        volatile bool stop;
        public volatile int Written, Failed;
        int pending;                         // 已入队、还没写完的条数
        public volatile string LastError = "";
        public bool Enabled = true;          // “同意后才收集”的总开关（TEL-07）：关掉时 Add 什么也不做

        public Recorder(IRecordStore store)
        {
            this.store = store;
            writer = new Thread(Loop) { IsBackground = true, Name = "telemetry" };
            writer.Start();
        }

        /// <summary>加一条记录。种类、字段不符合定义时抛异常：那是代码写错了，应当在测试里就暴露。</summary>
        public void Add(RecordContext ctx, Record r, Schema.Source from)
        {
            if (!Enabled) return;
            string bad = Schema.Check(r, from);
            if (bad != null) throw new ArgumentException(bad);
            Interlocked.Increment(ref pending);
            queue.Enqueue(new Item { Ctx = ctx, R = r, Utc = DateTime.UtcNow });
        }

        void Loop()
        {
            while (!stop || !queue.IsEmpty)
            {
                Item it;
                if (!queue.TryDequeue(out it)) { Thread.Sleep(50); continue; }
                try { store.Write(it.Ctx, it.R, it.Utc); Written++; }
                catch (SqliteException ex) { Failed++; LastError = ex.Message; }
                catch (System.IO.IOException ex) { Failed++; LastError = ex.Message; }
                Interlocked.Decrement(ref pending);
            }
        }

        /// <summary>等队列写完（测试、关服时用）。</summary>
        public void Flush() { while (Volatile.Read(ref pending) > 0) Thread.Sleep(5); }

        public void Dispose() { stop = true; writer.Join(2000); }
    }
}
