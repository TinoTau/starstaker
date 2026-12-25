// 账号的会话和名字（Accounts.cs 的另一半）。
//   会话令牌：随机 32 字节，库里只存它的 SHA-256；30 天有效，用着就往后顺延（一天最多顺延一次）。浏览器里放在 cookie，客户端存在本机。
//   名字：昵称和账号名共用一个空间；没设密码、30 天没来的账号占着的昵称可以放出来；同一来源每天最多起 NamesPerDay 个名字。
using System;
using System.Security.Cryptography;

namespace StarStaker.Telemetry
{
    public sealed partial class AccountStore
    {
        public static readonly TimeSpan SessionLife = TimeSpan.FromDays(30);
        /// <summary>没设密码的账号多久没来，它的昵称就放出来。</summary>
        public static readonly TimeSpan IdleNameRelease = TimeSpan.FromDays(30);
        public const int NamesPerDay = 5;

        static byte[] TokenHash(string token) { return SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)); }

        /// <summary>给这个账号开一个会话，返回令牌（调用方已经拿着锁）。</summary>
        string NewSession(long account, DateTime nowUtc)
        {
            string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            using (var c = Cmd("INSERT INTO sessions (hash, account, expires_utc) VALUES ($0, $1, $2)", TokenHash(token), account, When(nowUtc + SessionLife))) c.ExecuteNonQuery();
            return token;
        }

        /// <summary>令牌对应的账号；无效或过期是 null。用着就把会话往后顺延、记下来过。</summary>
        public AccountInfo Lookup(string token, DateTime nowUtc)
        {
            if (string.IsNullOrEmpty(token) || token.Length > 128) return null;
            byte[] h = TokenHash(token);
            lock (gate)
            {
                long id = 0; string expires = null;
                using (var c = Cmd("SELECT account, expires_utc FROM sessions WHERE hash = $0", h))
                using (var r = c.ExecuteReader()) if (r.Read()) { id = r.GetInt64(0); expires = r.GetString(1); }
                if (id == 0) return null;
                if (Parse(expires) <= nowUtc) { using (var c = Cmd("DELETE FROM sessions WHERE hash = $0", h)) c.ExecuteNonQuery(); return null; }
                if (Parse(expires) < nowUtc + SessionLife - TimeSpan.FromDays(1))
                {
                    using (var c = Cmd("UPDATE sessions SET expires_utc = $1 WHERE hash = $0", h, When(nowUtc + SessionLife))) c.ExecuteNonQuery();
                    using (var c = Cmd("UPDATE accounts SET seen_utc = $1 WHERE id = $0", id, When(nowUtc))) c.ExecuteNonQuery();
                }
                return InfoLocked("id = $0", id);
            }
        }

        /// <summary>退出：这一个会话作废；all 是这个账号的会话全作废（所有设备退出）。</summary>
        public void Logout(string token, bool all)
        {
            if (string.IsNullOrEmpty(token)) return;
            lock (gate)
                using (var c = Cmd(all ? "DELETE FROM sessions WHERE account = (SELECT account FROM sessions WHERE hash = $0)" : "DELETE FROM sessions WHERE hash = $0", TokenHash(token)))
                    c.ExecuteNonQuery();
        }

        public AccountInfo Info(long account) { lock (gate) return InfoLocked("id = $0", account); }
        /// <summary>按家当的键找账号（交易时看他有没有密码）；游客标识、没有这个账号是 null。</summary>
        public AccountInfo InfoOf(string identity) { lock (gate) return InfoLocked("identity = $0", identity); }
        /// <summary>按昵称找账号（组队邀请按昵称找人）；没有是 null。</summary>
        public AccountInfo ByNickname(string nickname) { if (string.IsNullOrEmpty(nickname)) return null; lock (gate) return InfoLocked("nickname = $0", nickname); }

        AccountInfo InfoLocked(string where, object arg)
        {
            using (var c = Cmd("SELECT id, identity, nickname, login, hash IS NOT NULL FROM accounts WHERE " + where, arg))
            using (var r = c.ExecuteReader())
                return r.Read() ? new AccountInfo { Id = r.GetInt64(0), Identity = r.GetString(1), Nickname = r.IsDBNull(2) ? null : r.GetString(2), Login = r.IsDBNull(3) ? null : r.GetString(3), HasPassword = r.GetInt64(4) != 0 } : null;
        }

        /// <summary>
        /// 这个名字别的账号（不是 self）能不能用：被谁的昵称或账号名占着就不能——除非占着它的是没设密码、IdleNameRelease 没来过的昵称，
        /// 那就放出来（那个账号的会话一并作废）。能用返回 null。调用方拿着锁。
        /// </summary>
        string NameFree(string name, long self, DateTime nowUtc)
        {
            long holder = 0; bool login = false, password = false; string seen = null;
            using (var c = Cmd("SELECT id, login = $0, hash IS NOT NULL, seen_utc FROM accounts WHERE (nickname = $0 OR login = $0) AND id <> $1", name, self))
            using (var r = c.ExecuteReader())
                if (r.Read()) { holder = r.GetInt64(0); login = !r.IsDBNull(1) && r.GetInt64(1) != 0; password = r.GetInt64(2) != 0; seen = r.GetString(3); }
            if (holder == 0) return null;
            if (login || password || Parse(seen) > nowUtc - IdleNameRelease) return "that name is taken";
            using (var c = Cmd("UPDATE accounts SET nickname = NULL WHERE id = $0", holder)) c.ExecuteNonQuery();
            using (var c = Cmd("DELETE FROM sessions WHERE account = $0", holder)) c.ExecuteNonQuery();
            return null;
        }

        /// <summary>这个来源今天还能不能再起一个名字（起昵称、改昵称都算）。调用方拿着锁。</summary>
        string NameAllowance(string source, DateTime nowUtc)
        {
            using (var c = Cmd("DELETE FROM name_events WHERE at_utc < $0", When(nowUtc - TimeSpan.FromDays(1)))) c.ExecuteNonQuery();
            using (var c = Cmd("SELECT COUNT(*) FROM name_events WHERE source = $0", source))
                return (long)c.ExecuteScalar() >= NamesPerDay ? "too many names from here today: try again tomorrow" : null;
        }
        void NoteName(string source, DateTime nowUtc) { using (var c = Cmd("INSERT INTO name_events (source, at_utc) VALUES ($0, $1)", source, When(nowUtc))) c.ExecuteNonQuery(); }
    }
}
