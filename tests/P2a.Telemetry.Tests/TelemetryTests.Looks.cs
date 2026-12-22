// 玩家的 AI 识别的物体（STN-R128）：谁的归谁，编号谁都能取来画；存满了不收。
using System;
using StarStaker.Telemetry;
using Xunit;

namespace StarStaker.Telemetry.Tests
{
    public partial class TelemetryTests
    {
        [Fact]
        public void EveryPlayerHasTheirOwnRecognisedObjects()
        {
            string file = TempFile("looks.db"), sofa;
            using (var s = new LookStore(file))
            {
                sofa = s.Add("wang", "sofa", 1, 0.5, 0.45, T0); string lamp = s.Add("li", "lamp", 0.2, 0.9, 0.2, T0);
                Assert.True(LevelStore.IdOk(sofa)); Assert.NotEqual(sofa, lamp);
                Assert.True(s.Owns("wang", sofa)); Assert.False(s.Owns("li", sofa)); Assert.False(s.Owns("wang", "0123456789abcdef"));
                Assert.Single(s.ListOf("wang")); Assert.Empty(s.ListOf("zhao"));
                Assert.Equal("lamp", s.Get(lamp).Name); Assert.Null(s.Get("0123456789abcdef"));
                Assert.Throws<ArgumentException>(() => s.Add("wang", "flat", 1, 0, 1, T0));
                for (int k = 1; k < LookStore.MaxPerOwner; k++) Assert.NotNull(s.Add("wang", "x" + k, 1, 1, 1, T0));
                Assert.Null(s.Add("wang", "one too many", 1, 1, 1, T0)); Assert.NotNull(s.Add("li", "still fine", 1, 1, 1, T0));
            }
            using (var s = new LookStore(file)) Assert.Equal(0.45, s.Get(sofa).HalfZ);   // 重启还在
        }

        // 规矩改了，启动时把存着的蓝图和草稿改过来（STN-R131）：编号、名字不动，读不了的跳过，再来一遍什么都不变
        [Fact]
        public void StoredBlueprintsAndDraftsAreRewrittenOnce()
        {
            using (var s = new BlueprintStore(TempFile("rw.db"), "fortress"))
            {
                string a = s.NewId(), b = s.NewId(), c = s.NewId(); bool added;
                s.Add(a, "one", "wang", "old chair", T0, out added); s.Add(b, "two", "li", "table", T0, out added, false); s.Add(c, "three", "li", "broken", T0, out added);
                s.SetDraft("li", "old draft", T0);
                Func<string, string> change = t => { if (t == "broken") throw new FormatException(); return t.Replace("old ", ""); };
                Assert.Equal(2, s.Rewrite(change)); Assert.Equal(0, s.Rewrite(change));
                Assert.Equal("chair", s.BlueprintOf(a, "wang")); Assert.Equal("table", s.BlueprintOf(b, "li")); Assert.Null(s.Blueprint(b)); Assert.Equal("broken", s.BlueprintOf(c, "li")); Assert.Equal("draft", s.Draft("li"));
                Assert.Equal("one", s.ListOf("wang")[0].Name);
            }
        }
    }
}
