// 账号（TEL-06、TEL-12；登录方案 TPL-R173 起，归档 V0.27.6 第一百八十一节）：先存在服务器本机的 SQLite 文件里，进入不删档测试时再接云端的登录服务。
//   起了昵称就是一个账号（Start）；密码可选，没设密码的只认浏览器里的 cookie（会话令牌）。设了密码可以在客户端和别的浏览器登录。
//   想改昵称，先另设一个账号名（只用来登录、设了不能改，同时要有密码）；之后登录用账号名，昵称随便改，旧昵称马上放出来。
//   登录名的说法：设了账号名的用账号名，没设的用昵称。所以账号名和昵称共用一个“名字”的空间：一个名字只能被一个账号占着。
//   没设密码、30 天没来过的账号，名字给别人用（它的会话也早就过期了）。同一来源每天最多起 5 个名字（起昵称、改昵称都算）。
// 密码不存原文：每个账号一个随机盐，存 PBKDF2-HMAC-SHA256 的结果；比对用定长时间的比较。会话令牌也只存它的 SHA-256。
// 这个类不管传输加密：正式环境必须放在 HTTPS 后面。会话、名字的部分在 Accounts.Sessions.cs。
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;

namespace StarStaker.Telemetry
{
    /// <summary>一个账号此刻的样子（接口回给客户端的、服务器认人用的）。</summary>
    public sealed class AccountInfo
    {
        public long Id;
        public string Identity;   // 存家当用的键：一般是 account:编号；从游客标识建的账号沿用 guest:标识（家当不用搬）
        public string Nickname, Login;   // Login：另设的账号名，没设是 null
        public bool HasPassword;
    }

    public sealed partial class AccountStore : IDisposable
    {
        public const int Iterations = 600000, SaltBytes = 16, HashBytes = 32;
        public const int NameMin = 2, NameMax = 24, PasswordMin = 8, PasswordMax = 128;
        /// <summary>同一个来源（按 IP）在一分钟里最多试几次登录。</summary>
        public const int AttemptsPerMinute = 10;
        /// <summary>同一个账号连着输错几次密码就锁住、锁多久。</summary>
        public const int FailsToLock = 10;
        public static readonly TimeSpan LockFor = TimeSpan.FromMinutes(15);

        readonly SqliteConnection db;
        readonly object gate = new object();
        readonly Dictionary<string, List<DateTime>> attempts = new Dictionary<string, List<DateTime>>();

        public AccountStore(string path)
        {
            db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path }.ToString());
            db.Open();
            Exec("CREATE TABLE IF NOT EXISTS accounts (id INTEGER PRIMARY KEY, nickname TEXT UNIQUE COLLATE NOCASE, login TEXT UNIQUE COLLATE NOCASE, salt BLOB, hash BLOB, iterations INTEGER,"
                + " identity TEXT NOT NULL UNIQUE, created_utc TEXT NOT NULL, seen_utc TEXT NOT NULL, fails INTEGER NOT NULL DEFAULT 0, locked_until TEXT)");
            MigrateOldAccounts();
            Exec("CREATE TABLE IF NOT EXISTS sessions (hash BLOB PRIMARY KEY, account INTEGER NOT NULL, expires_utc TEXT NOT NULL)");
            Exec("CREATE TABLE IF NOT EXISTS name_events (source TEXT NOT NULL, at_utc TEXT NOT NULL)");
            CreateFriendTables();   // Accounts.Friends.cs
        }

        /// <summary>老的账号表（只有 name、必有密码）换成新的：name 当昵称，登录照旧用它；家当的键 account:编号 不变。</summary>
        void MigrateOldAccounts()
        {
            bool old = false;
            using (var c = db.CreateCommand())
            {
                c.CommandText = "PRAGMA table_info(accounts)";
                using (var r = c.ExecuteReader()) while (r.Read()) if (r.GetString(1) == "name") old = true;
            }
            if (!old) return;
            Exec("ALTER TABLE accounts RENAME TO accounts_old");
            Exec("CREATE TABLE accounts (id INTEGER PRIMARY KEY, nickname TEXT UNIQUE COLLATE NOCASE, login TEXT UNIQUE COLLATE NOCASE, salt BLOB, hash BLOB, iterations INTEGER,"
                + " identity TEXT NOT NULL UNIQUE, created_utc TEXT NOT NULL, seen_utc TEXT NOT NULL, fails INTEGER NOT NULL DEFAULT 0, locked_until TEXT)");
            Exec("INSERT INTO accounts (id, nickname, salt, hash, iterations, identity, created_utc, seen_utc) SELECT id, name, salt, hash, iterations, 'account:' || id, created_utc, created_utc FROM accounts_old");
            Exec("DROP TABLE accounts_old");
        }

        void Exec(string sql) { using (var c = db.CreateCommand()) { c.CommandText = sql; c.ExecuteNonQuery(); } }

        SqliteCommand Cmd(string sql, params object[] args)
        {
            var c = db.CreateCommand(); c.CommandText = sql;
            for (int k = 0; k < args.Length; k++) c.Parameters.AddWithValue("$" + k, args[k] ?? DBNull.Value);
            return c;
        }

        static string When(DateTime t) { return t.ToString("o"); }
        static DateTime Parse(string t) { return DateTime.Parse(t, null, System.Globalization.DateTimeStyles.RoundtripKind); }
        static byte[] Derive(string password, byte[] salt, int iterations) { return Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, HashBytes); }

        /// <summary>名字（昵称、账号名）不合规则时返回原因，否则 null。</summary>
        public static string CheckName(string name)
        {
            if (name == null || name.Length < NameMin || name.Length > NameMax) return "a name must be " + NameMin + " to " + NameMax + " characters";
            foreach (char ch in name) if (!(char.IsLetterOrDigit(ch) || ch == '_')) return "a name may only contain letters, digits and _";
            return null;
        }
        public static string CheckPassword(string password)
        {
            return password == null || password.Length < PasswordMin || password.Length > PasswordMax ? "the password must be " + PasswordMin + " to " + PasswordMax + " characters" : null;
        }

        /// <summary>这个来源还能不能再试一次登录；能的话记下这一次。</summary>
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

        /// <summary>
        /// 起一个昵称、建一个账号（没有密码），发一个会话令牌（浏览器放进 cookie，客户端存在本机）。
        /// guestKey：这台设备原来的游客标识（有的话），新账号沿用它当家当的键——原来的装备、仓库、产区都还在；一个游客标识只能这样用一次。
        /// 成功返回 null；失败返回原因。
        /// </summary>
        public string Start(string nickname, string guestKey, string source, DateTime nowUtc, out string token)
        {
            token = null;
            string bad = CheckName(nickname);
            if (bad != null) return bad;
            if (guestKey != null && !LoadoutStore.GuestKeyOk(guestKey)) return "the old player key is not valid";
            lock (gate)
            {
                bad = NameFree(nickname, 0, nowUtc) ?? NameAllowance(source, nowUtc);
                if (bad != null) return bad;
                if (guestKey != null)
                    using (var c = Cmd("SELECT COUNT(*) FROM accounts WHERE identity = $0", "guest:" + guestKey))
                        if ((long)c.ExecuteScalar() > 0) return "this device's old player data already belongs to an account: log in to it";
                long id;
                using (var c = Cmd("INSERT INTO accounts (nickname, identity, created_utc, seen_utc) VALUES ($0, $1, $2, $2); SELECT last_insert_rowid()", nickname, guestKey != null ? "guest:" + guestKey : "pending", When(nowUtc)))
                    id = (long)c.ExecuteScalar();
                if (guestKey == null) using (var c = Cmd("UPDATE accounts SET identity = 'account:' || id WHERE id = $0", id)) c.ExecuteNonQuery();
                NoteName(source, nowUtc);
                token = NewSession(id, nowUtc);
            }
            return null;
        }

        /// <summary>
        /// 用名字和密码登录（名字：设了账号名的用账号名，没设的用昵称）。成功返回 null 并给出令牌；
        /// 名字不存在、没设密码、密码不对都回同一句（不透露账号在不在）；连错 FailsToLock 次锁 LockFor。
        /// </summary>
        public string Login(string name, string password, DateTime nowUtc, out string token)
        {
            token = null;
            const string wrong = "wrong name or password";
            if (name == null || password == null || password.Length > PasswordMax) return wrong;
            long id = 0; byte[] salt = null, hash = null; int iterations = Iterations, fails = 0; string lockedUntil = null;
            lock (gate)
                using (var c = Cmd("SELECT id, salt, hash, iterations, locked_until, fails FROM accounts WHERE login = $0 OR (login IS NULL AND nickname = $0)", name))
                using (var r = c.ExecuteReader())
                    if (r.Read())
                    {
                        id = r.GetInt64(0); salt = r.IsDBNull(1) ? null : (byte[])r[1]; hash = r.IsDBNull(2) ? null : (byte[])r[2];
                        iterations = r.IsDBNull(3) ? Iterations : r.GetInt32(3); lockedUntil = r.IsDBNull(4) ? null : r.GetString(4); fails = r.GetInt32(5);
                    }
            if (lockedUntil != null && Parse(lockedUntil) > nowUtc) return "too many wrong passwords: this account is locked for a while";
            // 账号不存在、没设密码时也算一遍，让几种情况花的时间差不多
            byte[] got = Derive(password, salt ?? new byte[SaltBytes], iterations);
            lock (gate)
            {
                if (hash == null || !CryptographicOperations.FixedTimeEquals(got, hash))
                {
                    bool locks = fails + 1 >= FailsToLock;   // 连错满了：锁住，计数从头来
                    if (id > 0) using (var c = Cmd("UPDATE accounts SET fails = $1, locked_until = $2 WHERE id = $0", id, locks ? 0 : fails + 1, locks ? When(nowUtc + LockFor) : lockedUntil)) c.ExecuteNonQuery();
                    return wrong;
                }
                using (var c = Cmd("UPDATE accounts SET fails = 0, locked_until = NULL, seen_utc = $1 WHERE id = $0", id, When(nowUtc))) c.ExecuteNonQuery();
                token = NewSession(id, nowUtc);
            }
            return null;
        }

        /// <summary>设密码或改密码：已有密码要输对旧的；改完除了这一个会话（keepToken）别的都退出。</summary>
        public string SetPassword(long account, string oldPassword, string password, string keepToken)
        {
            string bad = CheckPassword(password);
            if (bad != null) return bad;
            byte[] oldSalt = null, oldHash = null; int oldIter = Iterations;
            lock (gate)
                using (var c = Cmd("SELECT salt, hash, iterations FROM accounts WHERE id = $0", account))
                using (var r = c.ExecuteReader())
                    if (r.Read() && !r.IsDBNull(1)) { oldSalt = (byte[])r[0]; oldHash = (byte[])r[1]; oldIter = r.GetInt32(2); }
            if (oldHash != null && (oldPassword == null || oldPassword.Length > PasswordMax || !CryptographicOperations.FixedTimeEquals(Derive(oldPassword, oldSalt, oldIter), oldHash))) return "the old password is wrong";
            byte[] salt = RandomNumberGenerator.GetBytes(SaltBytes), hash = Derive(password, salt, Iterations);
            lock (gate)
            {
                using (var c = Cmd("UPDATE accounts SET salt = $1, hash = $2, iterations = $3 WHERE id = $0", account, salt, hash, Iterations)) c.ExecuteNonQuery();
                using (var c = Cmd("DELETE FROM sessions WHERE account = $0 AND hash <> $1", account, TokenHash(keepToken ?? ""))) c.ExecuteNonQuery();
            }
            return null;
        }

        /// <summary>另设账号名（改昵称之前要有它）：只能设一次；要有密码——没有的话 password 一起设上。</summary>
        public string SetLogin(long account, string login, string password, string keepToken, DateTime nowUtc)
        {
            string bad = CheckName(login);
            if (bad != null) return bad;
            AccountInfo me = Info(account);
            if (me == null) return "no such account";
            if (me.Login != null) return "the account name is already set and cannot be changed";
            if (!me.HasPassword)
            {
                if (password == null) return "set a password together with the account name";
                bad = SetPassword(account, null, password, keepToken);
                if (bad != null) return bad;
            }
            lock (gate)
            {
                bad = NameFree(login, account, nowUtc);
                if (bad != null) return bad;
                using (var c = Cmd("UPDATE accounts SET login = $1 WHERE id = $0", account, login)) c.ExecuteNonQuery();
            }
            return null;
        }

        /// <summary>改昵称：先要有账号名（SetLogin）；新名字没人占着；算进这个来源每天能起的名字里。旧昵称马上放出来。</summary>
        public string Rename(long account, string nickname, string source, DateTime nowUtc)
        {
            string bad = CheckName(nickname);
            if (bad != null) return bad;
            AccountInfo me = Info(account);
            if (me == null) return "no such account";
            if (me.Login == null) return "set an account name (and a password) before changing the nickname";
            lock (gate)
            {
                bad = NameFree(nickname, account, nowUtc) ?? NameAllowance(source, nowUtc);
                if (bad != null) return bad;
                using (var c = Cmd("UPDATE accounts SET nickname = $1 WHERE id = $0", account, nickname)) c.ExecuteNonQuery();
                NoteName(source, nowUtc);
            }
            return null;
        }

        public void Dispose() { db.Dispose(); }
    }
}
