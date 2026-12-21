// 从堡垒外面闯进内部世界（ARC-R203 第 2 步的模拟那一半）。
//
// 依据（用户原话见设计文档 V0.27.4 第七十九节）：
//   ARC-R210：外墙上有一个入口（裂缝、炸弹按钮或暗门），玩家走到附近时头上出现一个饼图倒计时，等 5 秒进入内部世界。
//   ARC-R212：只有 PvE 剧情模式和游历有这个玩法（PvP 不开放，载具的也不开放）；进去以后身体留在原地、不能攻击，只是给别人看自己在干嘛；出来回到入口处。
//   ARC-R214：留在外面的身体变成半透明，无法被攻击。
//   ARC-R03：建筑被打成废墟以后不能再进。ARC-R12：PvE 里渗透是一次性的，被渗透过的不能再进。ARC-R13：游历（安保测试）不造成停摆。
//
// 外面这一局只管四件事：入口在哪、谁站在入口旁边倒计时到了几成、谁此刻在里面（身体留在外面）、里面的人出来时外面怎么办。
// 两个房间之间怎么连、里面那一局怎么开，是服务器的事（第 2 步的另一半）：它看 InnerEnter 事件开里面的房间，人出来时调 ReturnFromInner。
using System;

namespace StarStaker.Sim
{
    /// <summary>
    /// 这一局能不能从外面闯进建筑的内部世界（ARC-R212）。None：不能（PvP、现有的守堡垒 PvE、其余一切）。
    /// Infiltrate：PvE 剧情模式——通关就渗透那一栋（停摆，ARC-R07、R11、R12）。SecurityTest：游历——通关只记数据和点赞，不停摆（ARC-R13）。
    /// </summary>
    public enum InfiltrationMode : byte { None = 0, Infiltrate = 1, SecurityTest = 2 }

    /// <summary>从外面闯进内部世界的规则（ARC-R210、R212）。</summary>
    public sealed class InfiltrationRules
    {
        public InfiltrationMode Mode;
        /// <summary>站在入口旁边等这么久进去（ARC-R210：“等待5秒以后进入内部世界”）。</summary>
        public float EnterSec = 5f;
        /// <summary>离入口不超过这么远（水平）算“走到附近”。占位。</summary>
        public float EntranceRadius = 2.5f;
        /// <summary>入口离建筑的外包范围这么远（米），在建筑朝外的那一面外面。占位：建筑编辑器做好以后由建造者摆。</summary>
        public float EntranceGap = 1f;
        /// <summary>
        /// 测试开关“直接渗透成功”（用户 2026-12-17 23:31“做一个直接渗透建筑成功的开关用于测试”）：入口不要求挂了内部关卡，
        /// 站满 EnterSec 秒那一栋直接算被渗透（PvE 剧情模式），不进内部世界。正式对局不开。
        /// </summary>
        public bool InstantForTest;
    }

    public sealed partial class Simulation
    {
        /// <summary>每栋建筑的入口（地面上的一点）；这栋没挂内部关卡时没有意义（看 Terrain.Fort.Units[b].InnerLevel）。</summary>
        public Vec2[] FortEntrance = new Vec2[0];
        /// <summary>按席位：正在哪一栋的入口旁边倒计时（-1 没有）、已经站了几个 tick。</summary>
        public int[] InfiltrateAt = new int[0], InfiltrateTicks = new int[0];
        /// <summary>按席位：此刻在哪一栋的内部世界里（-1 不在）。在里面的人身体留在外面原地：半透明、打不到、不能攻击、不动（ARC-R212、R214）。</summary>
        public int[] InnerAway = new int[0];
        /// <summary>
        /// 按席位：刚从第几栋出来、还站在它的入口旁边（-1 没有）。出来就回到入口处（ARC-R212），要先走出那一圈，这一栋的倒计时才重新开始——
        /// 不然人一出来又被送回去（2026-12-13 Unity 里遇到）。
        /// </summary>
        public int[] InnerLeftAt = new int[0];

        /// <summary>
        /// 这一局有没有从外面闯进内部世界这件事：规则集开着就有（堡垒由地形放，LoadZone）。不需要开 PvE 对局：在产区里闲逛就能做安保测试（ARC-R216）。
        /// </summary>
        public bool InfiltrationOn { get { return Rules.Infiltration.Mode != InfiltrationMode.None; } }

        /// <summary>每栋的入口在哪（开局、当场建造后场地重新定型时都算一遍）。</summary>
        void PlaceFortEntrances()
        {
            int n = Terrain.FortBuildings;
            FortEntrance = new Vec2[n];
            for (int b = 0; b < n; b++) FortEntrance[b] = Terrain.FortEntrance(b, Rules.Infiltration.EntranceGap);
        }

        void InitInfiltration()
        {
            if (!Terrain.HasFort) throw new InvalidOperationException("rule set '" + Rules.Name + "' lets players into the inner worlds of a fortress, but it has no fortress");
            int n = Terrain.FortBuildings, slots = SlotEntity.Length;
            if (FortDown.Length != n) FortDown = new BuildingDown[n];   // 没开 PvE 对局（闲逛）：建筑都好好的，没有供电这些状态
            PlaceFortEntrances();
            InfiltrateAt = new int[slots]; InfiltrateTicks = new int[slots]; InnerAway = new int[slots]; InnerLeftAt = new int[slots];
            for (int q = 0; q < slots; q++) { InfiltrateAt[q] = -1; InnerAway[q] = -1; InnerLeftAt[q] = -1; }
        }

        /// <summary>第 b 栋此刻能不能进：挂了内部关卡、没被打成废墟（ARC-R03）；PvE 里还没被渗透过（ARC-R12）；浮着的建筑里只有粘着浮空组件的外墙能进（ARC-R419）。</summary>
        public bool EntranceOpen(int b)
        {
            if ((uint)b >= (uint)FortEntrance.Length) return false;
            return Terrain.FortEntranceReachable(b) && EntranceOpenFor(Rules, Terrain, b, Terrain.FortBuildingAlive(b), FortDown[b]);
        }

        /// <summary>同上，给只有快照里的建筑状态的客户端用（画不画入口）：服务器与客户端是同一条规则。</summary>
        public static bool EntranceOpenFor(MatchRuleSet rules, Terrain t, int b, bool alive, BuildingDown down)
        {
            var mode = rules.Infiltration.Mode; var u = t.Fort.Units[b];
            if (mode == InfiltrationMode.None || !alive || (down & (BuildingDown.Destroyed | BuildingDown.Constructing)) != 0) return false;   // 还在建的进不去：没建成不算数（STN-R72）
            if (u.InnerLevel == null && !rules.Infiltration.InstantForTest) return false;   // 没挂内部关卡进不去；测试开关“直接渗透成功”不用关卡
            if (mode == InfiltrationMode.Infiltrate && (down & BuildingDown.Infiltrated) != 0) return false;
            if (rules.Pve.HasNativeFort && !t.FortBuildingIsNative(b)) return false;   // 有土著堡垒的占领局：只有土著的建筑能渗透（第六十五节第四步）
            if (mode == InfiltrationMode.Infiltrate && u.IsCommand) return false;   // 指挥室不能渗透，只能打毁（ARC-R354）
            return true;
        }

        /// <summary>这个实体是不是一名此刻在内部世界里的玩家（身体留在外面）。</summary>
        public bool IsAway(int e) { int q = (uint)e < (uint)Count ? SlotOf[e] : -1; return q >= 0 && q < InnerAway.Length && InnerAway[q] >= 0; }

        /// <summary>席位 q 头上的饼图走了几成（0 到 1；没在倒计时是 0）。</summary>
        public float InfiltrateProgress01(int q)
        {
            if ((uint)q >= (uint)InfiltrateTicks.Length || InfiltrateAt[q] < 0) return 0f;
            return Math.Min(1f, InfiltrateTicks[q] / (float)Math.Max(1, Ticks(Rules.Infiltration.EnterSec)));
        }

        /// <summary>每个 tick：站在开着的入口旁边的人倒计时；走开就清零；到了就进去（身体留在原地，发 InnerEnter 给服务器开里面的房间）。</summary>
        void StepInfiltration()
        {
            float r2 = Rules.Infiltration.EntranceRadius * Rules.Infiltration.EntranceRadius;
            int need = Math.Max(1, Ticks(Rules.Infiltration.EnterSec));
            // 空中堡垒：浮着的、粘着浮空组件的外墙入口在光柱地面那一头，落地以后回到原处（ARC-R411、R419）——入口跟着此刻的高度重算
            if (Terrain.FortLift.Length > 0) for (int b = 0; b < FortEntrance.Length; b++) FortEntrance[b] = Terrain.FortEntrance(b, Rules.Infiltration.EntranceGap);
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int i = SlotEntity[q];
                if (InnerAway[q] >= 0) continue;
                int at = -1;
                if (E[i].Deployed && E[i].Alive && !Ended && E[i].M.Room == Terrain.MainRoom)
                {
                    float best = r2;
                    bool hold = ColumnHoldsInfiltration(q);
                    if (InnerLeftAt[q] >= 0 && Terrain.FortEntranceDistSq(InnerLeftAt[q], E[i].M.Pos, E[i].M.Y, FortEntrance[InnerLeftAt[q]]) > r2) InnerLeftAt[q] = -1;   // 走出了那一圈
                    for (int b = 0; b < FortEntrance.Length; b++)
                    {
                        if (!EntranceOpen(b) || b == InnerLeftAt[q]) continue;
                        int lg; if (hold && Terrain.FortBuildingAloft(b, out lg)) continue;   // 游历：站在光柱图案里还没选“渗透”（ARC-R425）
                        float d2 = Terrain.FortEntranceDistSq(b, E[i].M.Pos, E[i].M.Y, FortEntrance[b]);   // 浮空的外墙：它的每处光柱都是入口（ARC-R420）
                        if (d2 <= best) { best = d2; at = b; }
                    }
                }
                if (at < 0) { InfiltrateAt[q] = -1; InfiltrateTicks[q] = 0; continue; }
                if (at != InfiltrateAt[q]) { InfiltrateAt[q] = at; InfiltrateTicks[q] = 0; }
                if (++InfiltrateTicks[q] < need) continue;
                InfiltrateAt[q] = -1; InfiltrateTicks[q] = 0;
                if (Rules.Infiltration.InstantForTest)
                {
                    // 测试开关：不进内部世界，当他进去按了停止按钮马上出来（同 ReturnFromInner 的结果）
                    bool done = Rules.Infiltration.Mode == InfiltrationMode.Infiltrate;
                    if (done) InfiltrateFortBuilding(at);
                    InnerLeftAt[q] = at;
                    Emit(MatchEventType.InnerReturn, i, at, FortEntrance[at], done ? 1 : 0);
                    continue;
                }
                InnerAway[q] = at;
                if (q < columnChoice.Length) { columnChoice[q] = 0; columnAsk[q] = false; }
                E[i].M.Vel = new Vec2(0f, 0f);
                Emit(MatchEventType.InnerEnter, i, at, FortEntrance[at]);
            }
        }

        /// <summary>
        /// 里面的人出来了（服务器调）：回到入口处（ARC-R212）。cleared：他在里面按下了停止按钮（或同一栋里有人先按了）——
        /// PvE 剧情模式里那一栋就此被渗透（ARC-R07、R11、R12）；游历的安保测试不停摆（ARC-R13）。建筑在他里面的时候被打成了废墟就不再渗透（ARC-R03）。
        /// </summary>
        public void ReturnFromInner(int e, bool cleared)
        {
            int q = (uint)e < (uint)Count ? SlotOf[e] : -1;
            if (q < 0 || q >= InnerAway.Length || InnerAway[q] < 0) throw new InvalidOperationException("entity " + e + " is not inside an inner world");
            int b = InnerAway[q];
            InnerAway[q] = -1; InnerLeftAt[q] = b;
            E[e].M.Pos = FortEntrance[b]; E[e].M.Vel = new Vec2(0f, 0f);
            bool infiltrated = cleared && Rules.Infiltration.Mode == InfiltrationMode.Infiltrate && Terrain.FortBuildingAlive(b) && (FortDown[b] & BuildingDown.Infiltrated) == 0;
            if (infiltrated) InfiltrateFortBuilding(b);
            Emit(MatchEventType.InnerReturn, e, b, FortEntrance[b], infiltrated ? 1 : 0);
        }

        /// <summary>离开对局的人如果在里面：外面这边当他出来了，不算通关。</summary>
        void ForgetAway(int q)
        {
            if ((uint)q >= (uint)InnerAway.Length) return;
            InnerAway[q] = -1; InfiltrateAt[q] = -1; InfiltrateTicks[q] = 0; InnerLeftAt[q] = -1;
        }
    }
}
