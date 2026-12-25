// 聊天里发的物品（STN-R171.3“聊天频道里需要能够发布物品信息，比如武器装备素材”，照魔兽世界的物品链接）：一句话里夹着几件东西，别人点一下看得到是什么。
//   存和发的时候：话里每件物品的位置是一个记号（Mark），第几个记号就是 Items 里的第几件；名字由看的人那边写，中文、英文各写各的。
//   Items 里一件装备就是它的文本（Loadout 的写法，如 weapon:sword:1-1-0），一种素材是 material:素材名。
//   打字的时候：输入框里是“[名字]”，发出去的那一下 Pack 换成记号；玩家把名字删掉、改掉了，就不算那一件。
using System;
using System.Collections.Generic;
using System.Text;

namespace StarStaker.Sim
{
    public static class ChatItems
    {
        public const int Max = 10;          // 一句话最多几件（STN-R176）
        public const char Mark = '\uFFFC';
        const string MaterialPrefix = "material:";

        public static string OfMaterial(string name) { return MaterialPrefix + name; }
        /// <summary>这一件是素材就返回素材名；是装备返回 null。</summary>
        public static string MaterialOf(string item) { return item.StartsWith(MaterialPrefix, StringComparison.Ordinal) ? item.Substring(MaterialPrefix.Length) : null; }
        /// <summary>有没有这种素材（仓库里的，加上远征、团本材料）。</summary>
        public static bool IsMaterial(string name) { return Array.IndexOf(MatchRuleSet.AllMaterials, name) >= 0 || name == GearForge.ExpeditionItem || name == GearForge.RaidItem; }
        public static int Marks(string text) { int n = 0; foreach (char ch in text) if (ch == Mark) n++; return n; }

        /// <summary>输入框里的字换成要发的：names[k]（带方括号）是 items[k] 在输入框里的写法。放进 used 的是真用上了的那几件，次序和记号一样。</summary>
        public static string Pack(string draft, IReadOnlyList<string> names, IReadOnlyList<string> items, List<string> used)
        {
            var left = new List<int>(); for (int k = 0; k < names.Count; k++) left.Add(k);
            var sb = new StringBuilder();
            for (int i = 0; i < draft.Length; )
            {
                int hit = left.FindIndex(k => string.CompareOrdinal(draft, i, names[k], 0, names[k].Length) == 0);
                if (hit >= 0) { sb.Append(Mark); used.Add(items[left[hit]]); i += names[left[hit]].Length; left.RemoveAt(hit); continue; }
                if (draft[i] != Mark) sb.Append(draft[i]);
                i++;
            }
            return sb.ToString();
        }

        /// <summary>输入框里还能打几个字：一件物品不论名字多长只算一个字（发出去就是一个记号），所以放满了物品也有地方说话。负的是超了。</summary>
        public static int Room(string draft, IReadOnlyList<string> names, IReadOnlyList<string> items) { return ChatLog.TextMax - Pack(draft, names, items, new List<string>()).Length; }

        /// <summary>收到的话写成给人看的：记号换成 nameOf 写的名字；spans 里是每件的名字占了哪一段（从第几个字起、几个字、第几件）。</summary>
        public static string Show(string text, IReadOnlyList<string> items, Func<string, string> nameOf, List<ChatSpan> spans)
        {
            var sb = new StringBuilder(); int n = 0;
            foreach (char ch in text)
            {
                if (ch != Mark) { sb.Append(ch); continue; }
                if (n >= items.Count) continue;
                string name = nameOf(items[n]);
                spans.Add(new ChatSpan { From = sb.Length, Length = name.Length, Item = n++ });
                sb.Append(name);
            }
            return sb.ToString();
        }
    }

    public struct ChatSpan { public int From, Length, Item; }
}
