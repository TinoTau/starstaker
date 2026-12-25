// 谁在线（好友名单的在线、上下线提示、组队能不能邀请，都问这一处；STN-R63、R160）：
//   在线 = 连着一局对局（空间站也是一局），或者没连着但隔几秒来问一次（Ping：在宇宙里、休闲街、本机玩关卡的人不连对局，客户端问 GET /party?at=…）。
//   换房间时连接会断一下：不在线以后 OfflineGrace 内又在线的不算下线、也不算上线；过了才告诉好友下线。
//   没连着对局的人推不了提示：先替他收着（Hold），他下一次来问时取走（TakeHeld）。
// 只记在内存里。不加锁：调用方自己串行（服务器拿着 gate）。时间都由调用方给。
using System;
using System.Collections.Generic;

namespace StarStaker.Telemetry
{
    public sealed class Presence
    {
        public static readonly TimeSpan OfflineGrace = TimeSpan.FromSeconds(20);   // 不在线多久才算下线（原来 FriendsApi.cs 的 OfflineGraceSec）
        public static readonly TimeSpan AwayGrace = TimeSpan.FromSeconds(15);      // 占位：没连着对局的人多久没来问就不算在线（客户端 5 秒问一次）
        public static readonly TimeSpan HeldLife = TimeSpan.FromSeconds(60);       // 占位：替他收着的提示留多久
        public const int HeldMax = 16;                                              // 占位：最多替一个人收几条（多了丢最早的）
        /// <summary>没连着对局时人在哪（好友名单上写的）：别的词都当 away。</summary>
        public static readonly string[] AwayPlaces = { "space", "leisure", "level" };

        sealed class Away { public DateTime At; public string Where; }
        sealed class Held { public DateTime At; public byte Kind; public string About; }
        readonly HashSet<string> connected = new HashSet<string>();
        readonly Dictionary<string, Away> away = new Dictionary<string, Away>();
        readonly Dictionary<string, DateTime> left = new Dictionary<string, DateTime>();   // 刚不在线、还没算下线的人：什么时候开始的
        readonly Dictionary<string, List<Held>> held = new Dictionary<string, List<Held>>();
        readonly List<KeyValuePair<string, bool>> changes = new List<KeyValuePair<string, bool>>();

        public bool Online(string who) { return who != null && (connected.Contains(who) || away.ContainsKey(who)); }
        /// <summary>收不收得到提示、能不能被邀请：在线，或者刚不在线还没算下线（换房间的那一下）。</summary>
        public bool Reachable(string who) { return Online(who) || (who != null && left.ContainsKey(who)); }
        /// <summary>没连着对局、来问着的人在哪（AwayPlaces 里的词，或 away）；不是这样的人返回 null。</summary>
        public string AwayWhere(string who) { Away a; return who != null && away.TryGetValue(who, out a) ? a.Where : null; }

        /// <summary>取走攒下的上线（true）、下线（false）：调用方告诉他的好友。</summary>
        public List<KeyValuePair<string, bool>> TakeChanges() { var got = new List<KeyValuePair<string, bool>>(changes); changes.Clear(); return got; }

        void CameBack(string who) { if (!left.Remove(who)) changes.Add(new KeyValuePair<string, bool>(who, true)); }

        /// <summary>连上了一局对局。</summary>
        public void Connected(string who)
        {
            bool was = Online(who);
            connected.Add(who); away.Remove(who);
            if (!was) CameBack(who);
        }
        /// <summary>对局连接断了。</summary>
        public void Disconnected(string who, DateTime nowUtc)
        {
            if (connected.Remove(who) && !away.ContainsKey(who)) left[who] = nowUtc;
        }
        /// <summary>没连着对局的人来问了一次；where 是他在哪。</summary>
        public void Ping(string who, string where, DateTime nowUtc)
        {
            bool was = Online(who);
            away[who] = new Away { At = nowUtc, Where = Array.IndexOf(AwayPlaces, where) >= 0 ? where : "away" };
            if (!was) CameBack(who);
        }

        /// <summary>隔一会儿叫一次：很久没来问的不算在线了；不在线满 OfflineGrace 的算下线；收着的提示过期的、主人已经下线的丢掉。</summary>
        public void Sweep(DateTime nowUtc)
        {
            List<string> gone = null;
            foreach (var kv in away) if (nowUtc - kv.Value.At > AwayGrace) (gone ?? (gone = new List<string>())).Add(kv.Key);
            if (gone != null) foreach (string who in gone) { away.Remove(who); if (!connected.Contains(who)) left[who] = nowUtc; }
            gone = null;
            foreach (var kv in left) if (nowUtc - kv.Value >= OfflineGrace) (gone ?? (gone = new List<string>())).Add(kv.Key);
            if (gone != null) foreach (string who in gone) { left.Remove(who); changes.Add(new KeyValuePair<string, bool>(who, false)); }
            gone = null;
            foreach (var kv in held)
            {
                kv.Value.RemoveAll(h => nowUtc - h.At >= HeldLife);
                if (kv.Value.Count == 0 || !Reachable(kv.Key)) (gone ?? (gone = new List<string>())).Add(kv.Key);
            }
            if (gone != null) foreach (string who in gone) held.Remove(who);
        }

        /// <summary>替一个没连着对局的人收一条提示。他收不到（已经下线）就不收，返回 false。</summary>
        public bool Hold(string who, byte kind, string about, DateTime nowUtc)
        {
            if (!Reachable(who)) return false;
            List<Held> list;
            if (!held.TryGetValue(who, out list)) held[who] = list = new List<Held>();
            if (list.Count >= HeldMax) list.RemoveAt(0);
            list.Add(new Held { At = nowUtc, Kind = kind, About = about ?? "" });
            return true;
        }
        /// <summary>他来问了：把替他收着的提示交给他（种类、说的谁），按先后。</summary>
        public List<KeyValuePair<byte, string>> TakeHeld(string who, DateTime nowUtc)
        {
            var got = new List<KeyValuePair<byte, string>>();
            List<Held> list;
            if (!held.TryGetValue(who, out list)) return got;
            foreach (var h in list) if (nowUtc - h.At < HeldLife) got.Add(new KeyValuePair<byte, string>(h.Kind, h.About));
            held.Remove(who);
            return got;
        }
    }
}
