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

        // 能发的素材：仓库里的每一种，加上远征、团本材料；别的词不算（服务器照它查）
        [Fact]
        public void OnlyRealMaterialsCount()
        {
            foreach (string m in MatchRuleSet.AllMaterials) Assert.True(ChatItems.IsMaterial(m), m);
            Assert.True(ChatItems.IsMaterial(GearForge.ExpeditionItem)); Assert.True(ChatItems.IsMaterial(GearForge.RaidItem));
            foreach (string no in new[] { "", "gold", "material:native-crest", "NATIVE-CREST" }) Assert.False(ChatItems.IsMaterial(no), no);
        }

        [Fact]
        public void TheReaderSeesNamesAndWhereTheyAre()
        {
            var spans = new List<ChatSpan>();
            Assert.Equal("卖 <a> 换<bb>!", ChatItems.Show("卖 " + M + " 换" + M + M + "!", new[] { "a", "bb" }, i => "<" + i + ">", spans));   // 多出来的记号不写
            Assert.Equal(new[] { "2,3,0", "7,4,1" }, spans.Select(s => s.From + "," + s.Length + "," + s.Item));
        }

        // 一句话 10 件（STN-R176）：一件只算一个字，10 个长名字放得下、还剩 110 个字；改坏了的名字按字算
        [Fact]
        public void TenItemsFitInAMessageAndEachTakesTheRoomOfOneCharacter()
        {
            Assert.Equal(10, ChatItems.Max);
            const string name = "[项链 套装 三角雷-A 一个很长的名字]";
            var names = Enumerable.Repeat(name, 10).ToArray(); var items = Enumerable.Repeat("a", 10).ToArray();
            string draft = string.Concat(names); Assert.True(draft.Length > ChatLog.TextMax);
            Assert.Equal(ChatLog.TextMax - 10, ChatItems.Room(draft, names, items));
            Assert.Equal(ChatLog.TextMax - 10 - 2, ChatItems.Room("卖 " + draft, names, items));
            Assert.Equal(ChatLog.TextMax - 9 - (name.Length - 1), ChatItems.Room(draft.Substring(0, draft.Length - 1), names, items));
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
