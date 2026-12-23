// 要点两下才做的按钮（ARC-R338“删除加一步确认”；好友的删除、屏蔽也是）：第一下只记住是哪一个，按钮换成“再点一次”，同一个再点一下才做。
// 点了别的、列表关掉重开，都从头来。画面怎么画归各个界面，这里只管“算不算确认了”。
namespace StarStaker.Sim
{
    public struct TwoTap
    {
        string waiting;   // 点过一下、等着再点一下的那一个；没有是 null

        /// <summary>这一个点过一下了（按钮上该写“再点一次”）。</summary>
        public bool Armed(string which) { return which != null && waiting == which; }

        /// <summary>点了一下：是第二下返回 true（这时才做，做完要再来就又是两下）。</summary>
        public bool Tap(string which)
        {
            bool sure = Armed(which);
            waiting = sure ? null : which;
            return sure;
        }

        public void Reset() { waiting = null; }
    }
}
