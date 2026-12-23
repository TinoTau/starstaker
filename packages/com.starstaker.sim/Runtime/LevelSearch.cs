// 搜关卡（STN-R147“搜索出来进行挑战”）：安保测试房间的操作台上，自己的、别人的两张列表用同一条规矩。
using System;

namespace StarStaker.Sim
{
    public static class LevelSearch
    {
        /// <summary>搜索框最多打几个字（占位）。</summary>
        public const int MaxChars = 40;
        static readonly char[] Gaps = { ' ', '\t', '\u3000' };   // 中文输入法打出来的全角空格也算隔开

        /// <summary>这一关搜不搜得到：打的每个词都要在 fields 的某一项里（不分大小写、不分先后）；空的词（多打的空格）哪一关都有，什么都没打就都算。</summary>
        public static bool Found(string query, params string[] fields)
        {
            foreach (string word in (query ?? "").Split(Gaps))
                if (!Array.Exists(fields, f => f != null && f.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0)) return false;
            return true;
        }
    }
}
