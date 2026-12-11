// 每名玩家存着的那一身装备（EQP-69）：用户原话“每次用户对局结束以后，包括PVE和PVP，都应该记录用户装备的信息，下次对局就直接使用，直到用户手动切换”。
// 存在服务器本机的 SQLite 文件里。键是玩家的身份：登录了的是账号（account:编号），没登录的是客户端自己生成并记住的一串标识（guest:…，占位：登录接进对局握手之后只剩账号）。
// 值是整身装备的文本写法（Loadout.cs）。合不合规由对局宿主在交进去时检查（ArenaHost.SetSavedLoadout），这里只管存取。
using System;
using Microsoft.Data.Sqlite;

namespace StarStaker.Telemetry
{
    public sealed class LoadoutStore : IDisposable
    {
        public const int KeyMax = 80, TextMax = 1024;
        readonly SqliteConnection db;
        readonly object gate = new object();

        public LoadoutStore(string path)
        {
            db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path }.ToString());
            db.Open();
            using (var c = db.CreateCommand())
            {
                c.CommandText = "CREATE TABLE IF NOT EXISTS loadouts (player TEXT PRIMARY KEY, loadout TEXT NOT NULL, updated TEXT NOT NULL)";
                c.ExecuteNonQuery();
            }
        }

        /// <summary>访客标识合不合用：8 到 64 个字符，只有字母、数字、连字符。</summary>
        public static bool GuestKeyOk(string key)
        {
            if (key == null || key.Length < 8 || key.Length > 64) return false;
            foreach (char ch in key) if (!(ch >= '0' && ch <= '9') && !(ch >= 'a' && ch <= 'z') && !(ch >= 'A' && ch <= 'Z') && ch != '-') return false;
            return true;
        }

        /// <summary>这名玩家存着的那一身；从没存过返回 null（第一次来）。</summary>
        public string Load(string player)
        {
            if (string.IsNullOrEmpty(player) || player.Length > KeyMax) throw new ArgumentException("player key is empty or longer than " + KeyMax);
            lock (gate)
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "SELECT loadout FROM loadouts WHERE player = $p";
                    c.Parameters.AddWithValue("$p", player);
                    return c.ExecuteScalar() as string;
                }
        }

        public void Save(string player, string loadout)
        {
            if (string.IsNullOrEmpty(player) || player.Length > KeyMax) throw new ArgumentException("player key is empty or longer than " + KeyMax);
            if (string.IsNullOrEmpty(loadout) || loadout.Length > TextMax) throw new ArgumentException("loadout text is empty or longer than " + TextMax);
            lock (gate)
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "INSERT INTO loadouts (player, loadout, updated) VALUES ($p, $l, $t) ON CONFLICT(player) DO UPDATE SET loadout = $l, updated = $t";
                    c.Parameters.AddWithValue("$p", player); c.Parameters.AddWithValue("$l", loadout); c.Parameters.AddWithValue("$t", DateTime.UtcNow.ToString("o"));
                    c.ExecuteNonQuery();
                }
        }

        public void Dispose() { db.Dispose(); }
    }
}
