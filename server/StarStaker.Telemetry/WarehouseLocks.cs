// 进 PvE 对局时冻结仓库（TPL-R59：用户 2026-12-17 选“进局时冻结仓库”）。
// 带进对局的仓库是一份快照，打完才扣；冻结期间交易所卖、局外修建、别的对局都用不了这个仓库，不会出现“局里照快照花、局外又花掉”。
// 只在服务器的内存里：服务器重启时对局也都没了，冻结跟着没了。
using System.Collections.Generic;

namespace StarStaker.Telemetry
{
    public static class WarehouseLocks
    {
        static readonly Dictionary<string, object> held = new Dictionary<string, object>();

        /// <summary>owner 这一局要带 who 的仓库：没被押着、或者就是这一局押着的，押下并返回 true；被别的对局押着返回 false。</summary>
        public static bool Hold(string who, object owner)
        {
            lock (held)
            {
                object by;
                if (held.TryGetValue(who, out by) && by != owner) return false;
                held[who] = owner; return true;
            }
        }

        /// <summary>owner 放开 who 的仓库（不是它押着的不动）。</summary>
        public static void Release(string who, object owner)
        {
            lock (held) { object by; if (held.TryGetValue(who, out by) && by == owner) held.Remove(who); }
        }

        /// <summary>who 的仓库此刻押在某一局里。</summary>
        public static bool Held(string who) { lock (held) return held.ContainsKey(who); }

        /// <summary>局外要动仓库的地方先问这一句：押着就报错（英文，客户端照着说）。</summary>
        public static void CheckFree(string who)
        {
            if (Held(who)) throw new System.InvalidOperationException("your warehouse is in a match right now: finish or leave that match first");
        }
    }
}
