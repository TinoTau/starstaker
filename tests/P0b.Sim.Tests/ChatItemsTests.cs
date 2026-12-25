// 聊天里发的物品（STN-R171.3；ChatItems）：输入框里的名字换成记号、收到以后换回名字；名字被改掉的不算；同名的两件各算各的。
using System.Collections.Generic;
using System.Linq;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class ChatItemsTests
    {
        const string M = "\uFFFC";
        static string Pack(string draft, out List<string> used, params string[] pairs)
        {
            used = new List<string>();
            return ChatItems.Pack(draft, pairs.Where((p, i) => i % 2 == 0).ToArray(), pairs.Where((p, i) => i % 2 == 1).ToArray(), used);
        }

        [Fact]
        public void NamesInTheDraftBecomeMarksInTheOrderTheyStand()
        {
            List<string> used;
            Assert.Equal("卖 " + M + " 换" + M, Pack("卖 [剑] 换[皮]", out used, "[皮]", "material:hide", "[剑]", "weapon:sword:1-1-0"));
            Assert.Equal(new[] { "weapon:sword:1-1-0", "material:hide" }, used);
        }

        [Fact]
        public void AnEditedNameIsJustWordsAndTwoOfTheSameNameAreTwoItems()
        {
            List<string> used;
            Assert.Equal("[剑", Pack("[剑", out used, "[剑]", "a")); Assert.Empty(used);
            Assert.Equal(M + M + "[剑]", Pack("[剑][剑][剑]", out used, "[剑]", "a", "[剑]", "b")); Assert.Equal(new[] { "a", "b" }, used);
            Assert.Equal("xy", Pack("x" + M + "y", out used)); Assert.Empty(used);   // 自己打进来的记号不算
        }

        [Fact]
        public void TheReaderSeesNamesAndWhereTheyAre()
        {
            var spans = new List<ChatSpan>();
            Assert.Equal("卖 <a> 换<bb>!", ChatItems.Show("卖 " + M + " 换" + M + M + "!", new[] { "a", "bb" }, i => "<" + i + ">", spans));   // 多出来的记号不写
            Assert.Equal(new[] { "2,3,0", "7,4,1" }, spans.Select(s => s.From + "," + s.Length + "," + s.Item));
        }

        [Fact]
        public void AMaterialIsToldFromAPieceOfGear()
        {
            Assert.Equal("native-hide", ChatItems.MaterialOf(ChatItems.OfMaterial("native-hide")));
            Assert.Null(ChatItems.MaterialOf("weapon:sword:1-1-0"));
            Assert.Equal(2, ChatItems.Marks("a" + M + M));
        }
    }
}
