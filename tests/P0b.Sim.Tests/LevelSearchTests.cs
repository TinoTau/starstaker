// 搜关卡（STN-R147，LevelSearch）。
using System.Linq;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class LevelSearchTests
    {
        [Fact]
        public void EveryWordHasToBeSomewhereAndCaseAndOrderDoNotMatter()
        {
            var levels = new[] { ("a1f0", "Sky Bridge"), ("b2c3", "sky jump 2"), ("c9d8", "火山 跳跳乐"), ("d7e6", "火山守卫") };
            string[] Hits(string q) { return levels.Where(l => LevelSearch.Found(q, l.Item2, l.Item1)).Select(l => l.Item1).ToArray(); }
            foreach (string nothing in new[] { null, "", "  ", "\u3000" }) Assert.Equal(4, Hits(nothing).Length);
            Assert.Equal(new[] { "a1f0", "b2c3" }, Hits("SKY")); Assert.Equal(new[] { "b2c3" }, Hits("jump  sky")); Assert.Empty(Hits("sky 火山"));
            Assert.Equal(new[] { "c9d8", "d7e6" }, Hits("火山")); Assert.Equal(new[] { "c9d8" }, Hits("跳\u3000火山"));
            Assert.Equal(new[] { "c9d8" }, Hits("C9d")); Assert.Empty(Hits("nothing")); Assert.False(LevelSearch.Found("x", (string)null));
        }
    }
}
