// 对局宿主：在对局循环里调服务器给的回调（交易成交、随地拼车扣素材、存拼装草稿、问是不是好友、问屏蔽）。
// 这些回调会读写数据库；数据库慢、出错是服务器那边的事，不能把整个房间连累关掉（审查 12-22 B1、STN-R118.1：原来异常一路抛到 Serving，空间站里所有人一起掉线）。
// 出错时：问“行不行”的当作“没成，请再试”还给当事人，问“是不是”的当作“不是”，存的那一下不存；都记一行日志（OnCallFailed）。
using System;

namespace StarStaker.Sim.Net
{
    public sealed partial class ArenaHost
    {
        /// <summary>回调出错时记一笔（服务器接到控制台）：哪一件事、异常的说法。不给就只吞掉。</summary>
        public Action<string, Exception> OnCallFailed;
        /// <summary>出错的回调一共几次（测试、日志看）。</summary>
        public int CallsFailed;

        /// <summary>调一个“行不行”的回调：行返回 null、不行返回原因；出错返回“没成，请再试”。</summary>
        string Ask(string what, Func<string> call)
        {
            try { return call(); }
            catch (Exception e) { Failed(what, e); return what + " could not be done just now: try again"; }
        }

        /// <summary>调一个“是不是”的回调；出错当作不是。</summary>
        bool AskYes(string what, Func<bool> call)
        {
            try { return call(); }
            catch (Exception e) { Failed(what, e); return false; }
        }

        /// <summary>调一个只管存、不回话的回调；出错就不存。</summary>
        void Tell(string what, Action call)
        {
            try { call(); }
            catch (Exception e) { Failed(what, e); }
        }

        /// <summary>调一个取东西的回调；出错当作没有（null）。</summary>
        string Fetch(string what, Func<string> call)
        {
            try { return call(); }
            catch (Exception e) { Failed(what, e); return null; }
        }

        void Failed(string what, Exception e) { CallsFailed++; if (OnCallFailed != null) OnCallFailed(what, e); }
    }
}
