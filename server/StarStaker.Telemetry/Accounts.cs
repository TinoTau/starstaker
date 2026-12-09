// 账号与密码（TEL-06、TEL-12）：先存在服务器本机的 SQLite 文件里，进入不删档测试时换成云端的登录服务。
// 密码不存原文：每个账号一个随机盐，存 PBKDF2-HMAC-SHA256 的结果；比对用定长时间的比较。
// 登录成功发一个随机令牌，令牌只在内存里、有期限。这个类不管传输加密：正式环境必须放在 HTTPS 后面。
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;

namespace StarStaker.Telemetry
{
    public sealed class AccountStore : IDisposable
    {
        public const int Iterations = 600000, SaltBytes = 16, HashBytes = 32;
        public const int NameMin = 3, NameMax = 24, PasswordMin = 8, PasswordMax = 128;
        public static readonly TimeSpan TokenLife = TimeSpan.FromHours(24);
        /// <summary>同一个来源（按 IP）在一分钟里最多试几次登录或注册。</summary>
        public const int AttemptsPerMinute = 10;

        readonly SqliteConnection db;
        readonly object gate = new object();
        struct Token { public long Account; public DateTime Expires; }
        readonly Dictionary<string, Token> tokens = new Dictionary<string, Token>();
        readonly Dictionary<string, List<DateTime>> attempts = new Dictionary<string, List<DateTime>>();

        public AccountStore(string path)
        {
            db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path }.ToString());
            db.Open();
            using (var c = db.CreateCommand())
            {
                c.CommandText = "CREATE TABLE IF NOT EXISTS accounts (id INTEGER PRIMARY KEY, name TEXT NOT NULL UNIQUE COLLATE NOCASE, salt BLOB NOT NULL, hash BLOB NOT NULL, iterations INTEGER NOT NULL, created_utc TEXT NOT NULL)";
                c.ExecuteNonQuery();
            }
        }

        static byte[] Derive(string password, byte[] salt, int iterations) { return Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, HashBytes); }

        /// <summary>名字或密码不合规则时返回原因，否则 null。</summary>
        public static string CheckCredentials(string name, string password)
        {
            if (name == null || name.Length < NameMin || name.Length > NameMax) return "the account name must be " + NameMin + " to " + NameMax + " characters";
            foreach (char ch in name) if (!(char.IsLetterOrDigit(ch) || ch == '_')) return "the account name may only contain letters, digits and _";
            if (password == null || password.Length < PasswordMin || password.Length > PasswordMax) return "the password must be " + PasswordMin + " to " + PasswordMax + " characters";
            return null;
        }

        /// <summary>这个来源还能不能再试一次；能的话记下这一次。</summary>
        public bool Allow(string source, DateTime nowUtc)
        {
            lock (gate)
            {
                List<DateTime> list;
                if (!attempts.TryGetValue(source, out list)) attempts[source] = list = new List<DateTime>();
                list.RemoveAll(t => nowUtc - t > TimeSpan.FromMinutes(1));
                if (list.Count >= AttemptsPerMinute) return false;
                list.Add(nowUtc);
                return true;
            }
        }

        /// <summary>注册。成功返回 null 并给出账号编号；失败返回原因（名字不合规则、已被占用）。</summary>
        public string Register(string name, string password, out long account)
        {
            account = 0;
            string bad = CheckCredentials(name, password);
            if (bad != null) return bad;
            byte[] salt = RandomNumberGenerator.GetBytes(SaltBytes), hash = Derive(password, salt, Iterations);
            lock (gate)
            {
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "SELECT COUNT(*) FROM accounts WHERE name = $n";
                    c.Parameters.AddWithValue("$n", name);
                    if ((long)c.ExecuteScalar() > 0) return "that account name is taken";
                }
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "INSERT INTO accounts (name, salt, hash, iterations, created_utc) VALUES ($n,$s,$h,$i,$t); SELECT last_insert_rowid()";
                    c.Parameters.AddWithValue("$n", name); c.Parameters.AddWithValue("$s", salt); c.Parameters.AddWithValue("$h", hash);
                    c.Parameters.AddWithValue("$i", Iterations); c.Parameters.AddWithValue("$t", DateTime.UtcNow.ToString("o"));
                    account = (long)c.ExecuteScalar();
                }
            }
            return null;
        }

        /// <summary>登录。成功返回令牌；名字不存在或密码不对返回 null（两种情况不区分，不向外透露账号是否存在）。</summary>
        public string Login(string name, string password, DateTime nowUtc)
        {
            if (name == null || password == null || password.Length > PasswordMax) return null;
            long id = 0; byte[] salt = null, hash = null; int iterations = Iterations;
            lock (gate)
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "SELECT id, salt, hash, iterations FROM accounts WHERE name = $n";
                    c.Parameters.AddWithValue("$n", name);
                    using (var r = c.ExecuteReader())
                        if (r.Read()) { id = r.GetInt64(0); salt = (byte[])r[1]; hash = (byte[])r[2]; iterations = r.GetInt32(3); }
                }
            // 账号不存在时也算一遍，让两种情况花的时间差不多
            byte[] got = Derive(password, salt ?? new byte[SaltBytes], iterations);
            if (hash == null || !CryptographicOperations.FixedTimeEquals(got, hash)) return null;
            string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            lock (gate) tokens[token] = new Token { Account = id, Expires = nowUtc + TokenLife };
            return token;
        }

        /// <summary>令牌对应的账号编号；无效或过期返回 0。</summary>
        public long AccountOf(string token, DateTime nowUtc)
        {
            if (string.IsNullOrEmpty(token)) return 0;
            lock (gate)
            {
                Token t;
                if (!tokens.TryGetValue(token, out t)) return 0;
                if (t.Expires <= nowUtc) { tokens.Remove(token); return 0; }
                return t.Account;
            }
        }

        public void Dispose() { db.Dispose(); }
    }
}
