// 玩家自己的“AI 识别的物体”（STN-R128；TPL-R146 的“玩家自己上传的 AI 识别模型外观”）：编号、谁的、叫什么、它自己的半边长（用来定比例）。存在服务器本机的 looks.db。
// 现在只有接口和测试数据：上传照片、识别、生成模型还没做，做好以后往这里加一条、模型文件另存。只影响外观（ECO-05）。
using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;

namespace StarStaker.Telemetry
{
    public sealed class LookStore : IDisposable
    {
        public const int MaxPerOwner = 200;   // 占位：一个人最多几个
        readonly SqliteConnection db;
        readonly object gate = new object();

        public sealed class Entry { public string Id, Name, Owner; public double HalfX, HalfY, HalfZ; }

        public LookStore(string path)
        {
            db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path }.ToString());
            db.Open();
            using (var c = db.CreateCommand())
            {
                c.CommandText = "CREATE TABLE IF NOT EXISTS looks (id TEXT PRIMARY KEY, owner TEXT NOT NULL, name TEXT NOT NULL, hx REAL NOT NULL, hy REAL NOT NULL, hz REAL NOT NULL, made TEXT NOT NULL);";
                c.ExecuteNonQuery();
            }
        }

        /// <summary>这个人多一个物体，返回它的编号。半边长要是正数。存满了返回 null。</summary>
        public string Add(string owner, string name, double hx, double hy, double hz, DateTime now)
        {
            if (string.IsNullOrEmpty(owner)) throw new ArgumentException("a look needs an owner");
            if (!(hx > 0 && hy > 0 && hz > 0) || double.IsInfinity(hx + hy + hz)) throw new ArgumentException("a look needs a size");
            lock (gate)
            {
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "SELECT COUNT(*) FROM looks WHERE owner = $o"; c.Parameters.AddWithValue("$o", owner);
                    if ((long)c.ExecuteScalar() >= MaxPerOwner) return null;
                }
                string id = Guid.NewGuid().ToString("N").Substring(0, 16);
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "INSERT INTO looks (id, owner, name, hx, hy, hz, made) VALUES ($i, $o, $n, $x, $y, $z, $t)";   // 编号撞上（几乎不会）：主键报错，不会换掉别人的
                    c.Parameters.AddWithValue("$i", id); c.Parameters.AddWithValue("$o", owner); c.Parameters.AddWithValue("$n", name ?? "");
                    c.Parameters.AddWithValue("$x", hx); c.Parameters.AddWithValue("$y", hy); c.Parameters.AddWithValue("$z", hz); c.Parameters.AddWithValue("$t", now.ToString("o"));
                    c.ExecuteNonQuery();
                }
                return id;
            }
        }

        /// <summary>这个人有的，先有的在前。</summary>
        public List<Entry> ListOf(string owner) { return Read("owner = $k ORDER BY made, id", owner); }

        /// <summary>按编号取一个（谁都能看：在别人的产区里画他摆的家具要用）；没有返回 null。</summary>
        public Entry Get(string id) { var l = Read("id = $k", id); return l.Count > 0 ? l[0] : null; }

        public bool Owns(string owner, string id) { var e = Get(id); return e != null && e.Owner == owner; }

        List<Entry> Read(string where, string key)
        {
            var list = new List<Entry>();
            lock (gate)
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "SELECT id, owner, name, hx, hy, hz FROM looks WHERE " + where; c.Parameters.AddWithValue("$k", key ?? "");
                    using (var r = c.ExecuteReader())
                        while (r.Read()) list.Add(new Entry { Id = r.GetString(0), Owner = r.GetString(1), Name = r.GetString(2), HalfX = r.GetDouble(3), HalfY = r.GetDouble(4), HalfZ = r.GetDouble(5) });
                }
            return list;
        }

        public void Dispose() { db.Dispose(); }
    }
}
