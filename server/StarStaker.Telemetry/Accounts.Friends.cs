// 好友（STN-R62、R63：参考魔兽世界的好友系统；归档 V0.27.5 STN-R63）：
//   双向的——按昵称发请求，对方同意才成为好友（旧档里的好友都是“彼此是好友”：产区居民互相来访、跨产区消费、组队）；请求 7 天没回作废；
//   对方也正好向你发了请求时，你再发就等于同意。删好友一方删两边都没了。每人最多 100 个好友。
//   每个人给自己的每个好友写一条备注（别人看不到）。
//   屏蔽：被屏蔽的人发不了请求（他看到的是“发不了”，不说被屏蔽）；屏蔽时原来是好友就删掉、彼此的请求作废。
//   都按账号编号存（昵称会改）；接口按昵称找人。
using System;
using System.Collections.Generic;

namespace StarStaker.Telemetry
{
    /// <summary>一个人的好友名单（列名单时给）。</summary>
    public sealed class FriendList
    {
        public sealed class Friend { public long Id; public string Nickname, Identity, Note; }
        public readonly List<Friend> Friends = new List<Friend>();
        public readonly List<string> Incoming = new List<string>(), Outgoing = new List<string>(), Blocked = new List<string>();
    }

    public sealed partial class AccountStore
    {
        public const int FriendMax = 100, NoteMax = 40;
        public static readonly TimeSpan RequestLife = TimeSpan.FromDays(7);

        void CreateFriendTables()
        {
            Exec("CREATE TABLE IF NOT EXISTS friends (a INTEGER NOT NULL, b INTEGER NOT NULL, since_utc TEXT NOT NULL, note TEXT NOT NULL DEFAULT '', PRIMARY KEY (a, b))");   // 一对好友两行，a 看 b（备注是 a 写的）
            Exec("CREATE TABLE IF NOT EXISTS friend_requests (src INTEGER NOT NULL, dst INTEGER NOT NULL, at_utc TEXT NOT NULL, PRIMARY KEY (src, dst))");
            Exec("CREATE TABLE IF NOT EXISTS blocks (a INTEGER NOT NULL, b INTEGER NOT NULL, PRIMARY KEY (a, b))");   // a 屏蔽了 b
            Exec("CREATE TABLE IF NOT EXISTS best_zones (account INTEGER PRIMARY KEY, zone TEXT NOT NULL)");   // 自己标的最佳产区（好友看得到、能飞过去）
        }

        /// <summary>按昵称找人（调用方拿着锁）；没有是 0。</summary>
        long IdOfNickname(string nickname)
        {
            if (string.IsNullOrEmpty(nickname)) return 0;
            using (var c = Cmd("SELECT id FROM accounts WHERE nickname = $0", nickname)) { object v = c.ExecuteScalar(); return v == null ? 0 : (long)v; }
        }
        bool Has(string sql, params object[] args) { using (var c = Cmd(sql, args)) return (long)c.ExecuteScalar() > 0; }
        long Count(string sql, params object[] args) { using (var c = Cmd(sql, args)) return (long)c.ExecuteScalar(); }
        bool AreFriends(long a, long b) { return Has("SELECT COUNT(*) FROM friends WHERE a = $0 AND b = $1", a, b); }
        /// <summary>这两个身份（存家当用的键）是不是好友（产区里好友也能建，STN-R72.1）；有一个不是账号就不是。</summary>
        public bool AreFriends(string identityA, string identityB)
        {
            lock (gate)
            {
                var a = InfoLocked("identity = $0", identityA); var b = InfoLocked("identity = $0", identityB);
                return a != null && b != null && AreFriends(a.Id, b.Id);
            }
        }
        /// <summary>身份 a 是不是屏蔽了身份 b（被屏蔽的人发不了面对面交易，STN-R72 先定第 7 条）；有一个不是账号就没有。</summary>
        public bool Blocks(string identityA, string identityB)
        {
            lock (gate)
            {
                var a = InfoLocked("identity = $0", identityA); var b = InfoLocked("identity = $0", identityB);
                return a != null && b != null && Blocks(a.Id, b.Id);
            }
        }
        /// <summary>屏蔽了 identity 的人（他说的话不给他们看）；identity 屏蔽了的人。都是身份。</summary>
        public HashSet<string> BlockersOf(string identity) { return Blocked("SELECT x.identity FROM blocks k JOIN accounts x ON x.id = k.a JOIN accounts y ON y.id = k.b WHERE y.identity = $0", identity); }
        public HashSet<string> BlockedBy(string identity) { return Blocked("SELECT y.identity FROM blocks k JOIN accounts x ON x.id = k.a JOIN accounts y ON y.id = k.b WHERE x.identity = $0", identity); }
        HashSet<string> Blocked(string sql, string identity)
        {
            var got = new HashSet<string>();
            lock (gate) using (var c = Cmd(sql, identity)) using (var r = c.ExecuteReader()) while (r.Read()) got.Add(r.GetString(0));
            return got;
        }
        bool Blocks(long a, long b) { return Has("SELECT COUNT(*) FROM blocks WHERE a = $0 AND b = $1", a, b); }
        bool Requested(long src, long dst, DateTime nowUtc) { return Has("SELECT COUNT(*) FROM friend_requests WHERE src = $0 AND dst = $1 AND at_utc > $2", src, dst, When(nowUtc - RequestLife)); }
        void DropRequests(long a, long b) { using (var c = Cmd("DELETE FROM friend_requests WHERE (src = $0 AND dst = $1) OR (src = $1 AND dst = $0)", a, b)) c.ExecuteNonQuery(); }

        /// <summary>
        /// 动一动好友关系：先按昵称找到对方、排除找不到和自己，再在锁里做 act（返回 null 是成了，否则是原因）。
        /// done：成了以后对方的编号（服务器据此推提示）。
        /// </summary>
        string OnFriend(long me, string nickname, Func<long, string> act, out long other)
        {
            lock (gate)
            {
                other = IdOfNickname(nickname);
                if (other == 0) return "there is no player with that nickname";
                if (other == me) return "that is you";
                string bad = act(other);
                if (bad != null) other = 0;
                return bad;
            }
        }

        /// <summary>发好友请求。对方正好也向你发了请求：直接成为好友（返回 null，accepted 为 true）。</summary>
        public string RequestFriend(long me, string nickname, DateTime nowUtc, out long other, out bool accepted)
        {
            bool acc = false;
            string bad = OnFriend(me, nickname, o =>
            {
                if (AreFriends(me, o)) return "you are already friends";
                if (Blocks(me, o)) return "you blocked that player: unblock first";
                if (Blocks(o, me)) return "you cannot send a request to that player";
                if (Requested(o, me, nowUtc)) { acc = true; return MakeFriends(me, o, nowUtc); }
                if (Count("SELECT COUNT(*) FROM friends WHERE a = $0", me) >= FriendMax) return "your friend list is full";
                using (var c = Cmd("INSERT OR REPLACE INTO friend_requests (src, dst, at_utc) VALUES ($0, $1, $2)", me, o, When(nowUtc))) c.ExecuteNonQuery();
                return null;
            }, out other);
            accepted = acc && bad == null;
            return bad;
        }

        /// <summary>同意对方发来的请求。</summary>
        public string AcceptFriend(long me, string nickname, DateTime nowUtc, out long other)
        {
            return OnFriend(me, nickname, o => Requested(o, me, nowUtc) ? MakeFriends(me, o, nowUtc) : "that player has not sent you a request (or it expired)", out other);
        }

        /// <summary>两边都还有位置就成为好友，彼此的请求作废（调用方拿着锁）。</summary>
        string MakeFriends(long a, long b, DateTime nowUtc)
        {
            if (Count("SELECT COUNT(*) FROM friends WHERE a = $0", a) >= FriendMax) return "your friend list is full";
            if (Count("SELECT COUNT(*) FROM friends WHERE a = $0", b) >= FriendMax) return "that player's friend list is full";
            foreach (var pair in new[] { new[] { a, b }, new[] { b, a } })
                using (var c = Cmd("INSERT OR IGNORE INTO friends (a, b, since_utc) VALUES ($0, $1, $2)", pair[0], pair[1], When(nowUtc))) c.ExecuteNonQuery();
            DropRequests(a, b);
            return null;
        }

        /// <summary>拒绝对方的请求、撤回自己发出的请求（两种都是把这一对之间的请求删掉）。</summary>
        public string DropFriendRequest(long me, string nickname)
        {
            long other;
            return OnFriend(me, nickname, o => { DropRequests(me, o); return null; }, out other);
        }

        /// <summary>删好友：两边都不再是好友。</summary>
        public string RemoveFriend(long me, string nickname)
        {
            long other;
            return OnFriend(me, nickname, o =>
            {
                if (!AreFriends(me, o)) return "that player is not your friend";
                using (var c = Cmd("DELETE FROM friends WHERE (a = $0 AND b = $1) OR (a = $1 AND b = $0)", me, o)) c.ExecuteNonQuery();
                return null;
            }, out other);
        }

        /// <summary>给一个好友写备注（只有自己看得到）。</summary>
        public string NoteFriend(long me, string nickname, string note)
        {
            note = (note ?? "").Trim();
            if (note.Length > NoteMax || note.IndexOf('\t') >= 0 || note.IndexOf('\n') >= 0) return "a note is at most " + NoteMax + " characters on one line";
            long other;
            return OnFriend(me, nickname, o =>
            {
                if (!AreFriends(me, o)) return "that player is not your friend";
                using (var c = Cmd("UPDATE friends SET note = $2 WHERE a = $0 AND b = $1", me, o, note)) c.ExecuteNonQuery();
                return null;
            }, out other);
        }

        /// <summary>屏蔽：原来是好友就删掉，彼此的请求作废；取消屏蔽只是把这一条删掉。</summary>
        public string BlockPlayer(long me, string nickname, bool block)
        {
            long other;
            return OnFriend(me, nickname, o =>
            {
                if (!block) { using (var c = Cmd("DELETE FROM blocks WHERE a = $0 AND b = $1", me, o)) c.ExecuteNonQuery(); return null; }
                using (var c = Cmd("INSERT OR IGNORE INTO blocks (a, b) VALUES ($0, $1)", me, o)) c.ExecuteNonQuery();
                using (var c = Cmd("DELETE FROM friends WHERE (a = $0 AND b = $1) OR (a = $1 AND b = $0)", me, o)) c.ExecuteNonQuery();
                DropRequests(me, o);
                return null;
            }, out other);
        }

        /// <summary>这个人的好友名单：好友（昵称、家当的键、备注）、收到的请求、发出去的请求、屏蔽的人。过期的请求顺手删掉。</summary>
        public FriendList Friends(long me, DateTime nowUtc)
        {
            var list = new FriendList();
            lock (gate)
            {
                using (var c = Cmd("DELETE FROM friend_requests WHERE at_utc <= $0", When(nowUtc - RequestLife))) c.ExecuteNonQuery();
                using (var c = Cmd("SELECT x.id, x.nickname, x.identity, f.note FROM friends f JOIN accounts x ON x.id = f.b WHERE f.a = $0 ORDER BY x.nickname", me))
                using (var r = c.ExecuteReader())
                    while (r.Read()) list.Friends.Add(new FriendList.Friend { Id = r.GetInt64(0), Nickname = r.IsDBNull(1) ? null : r.GetString(1), Identity = r.GetString(2), Note = r.GetString(3) });
                Names("SELECT x.nickname FROM friend_requests q JOIN accounts x ON x.id = q.src WHERE q.dst = $0", me, list.Incoming);
                Names("SELECT x.nickname FROM friend_requests q JOIN accounts x ON x.id = q.dst WHERE q.src = $0", me, list.Outgoing);
                Names("SELECT x.nickname FROM blocks k JOIN accounts x ON x.id = k.b WHERE k.a = $0", me, list.Blocked);
            }
            list.Friends.RemoveAll(f => f.Nickname == null);   // 昵称被放出去的号（没设密码、很久没来）不列
            return list;
        }
        void Names(string sql, long me, List<string> into)
        {
            using (var c = Cmd(sql, me)) using (var r = c.ExecuteReader()) while (r.Read()) if (!r.IsDBNull(0)) into.Add(r.GetString(0));
        }

        /// <summary>
        /// 标自己的最佳产区（STN-R64：好友能看到、能飞过去）。zone 是 "星球:号"，空的是不标了。
        /// 是不是他的产区由调用方先查（产区记在别的库里）；这里只存。
        /// </summary>
        public void SetBestZone(long me, string zone)
        {
            lock (gate)
                using (var c = string.IsNullOrEmpty(zone) ? Cmd("DELETE FROM best_zones WHERE account = $0", me) : Cmd("INSERT OR REPLACE INTO best_zones (account, zone) VALUES ($0, $1)", me, zone)) c.ExecuteNonQuery();
        }
        /// <summary>这个账号标的最佳产区（"星球:号"）；没标是 null。</summary>
        public string BestZone(long id)
        {
            lock (gate) using (var c = Cmd("SELECT zone FROM best_zones WHERE account = $0", id)) { object v = c.ExecuteScalar(); return v as string; }
        }

        /// <summary>这个账号的好友的家当键（上下线推提示用：服务器按它找好友此刻的连接）。</summary>
        public List<string> FriendIdentities(long me)
        {
            var ids = new List<string>();
            lock (gate) using (var c = Cmd("SELECT x.identity FROM friends f JOIN accounts x ON x.id = f.b WHERE f.a = $0", me)) using (var r = c.ExecuteReader()) while (r.Read()) ids.Add(r.GetString(0));
            return ids;
        }
    }
}
