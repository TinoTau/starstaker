// 要点两下才做的按钮（ARC-R338“删除加一步确认”）：第一下不做，同一个再点一下才做；点了别的、重开列表都从头来。
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class TwoTapTests
    {
        [Fact]
        public void OnlyTheSecondTapOnTheSameOneCounts()
        {
            var t = new TwoTap();
            Assert.False(t.Armed("a")); Assert.False(t.Armed(null));   // 没点过：哪一个都不算
            Assert.False(t.Tap("a")); Assert.True(t.Armed("a")); Assert.False(t.Armed("b"));
            Assert.True(t.Tap("a")); Assert.False(t.Armed("a"));       // 做了
            Assert.False(t.Tap("a"));                                  // 再来又是两下
        }

        [Fact]
        public void TappingAnotherOneOrReopeningTheListStartsOver()
        {
            var t = new TwoTap();
            t.Tap("a");
            Assert.False(t.Tap("b")); Assert.False(t.Armed("a")); Assert.True(t.Armed("b"));   // 点了别的：等的是新的那一个
            Assert.False(t.Tap("a")); Assert.True(t.Tap("a"));
            t.Tap("a"); t.Reset();
            Assert.False(t.Armed("a")); Assert.False(t.Tap("a"));
        }
    }
}
