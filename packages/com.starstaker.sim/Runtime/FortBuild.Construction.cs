// 在建的建筑（2026-12-21 从 FortBuild.cs 原样拆出再加：代码文件不超过 500 行）：
//   哪一栋还在建、每一步往前建、站定加速（STN-R72）、地主在局外换上来的一座（STN-R71）。
// 两种局共用这一段（STN-R72.2“都要 20 秒，可加速”——游历、PvE 对局里落下都一样，柜台远程落下也一样）：
//   当场建造的对局（Pve.Active）：建筑是实体，在建的血跟着进度涨、挨打直接扣（TPL-R15）；
//   游历（Build.Swap）：堡垒只是场地，没有建筑的实体——在建的只有“还要多少步”，建成之前不算数（入口进不去），血不在这里管。
// 进度变了快慢（开始建、有人站定或走开、建成）记在 BuildPaceSeq 上：对局宿主看它给客户端发 SBuildPace，服务器看它把“什么时候建成”存回产区。
using System;

namespace StarStaker.Sim
{
    /// <summary>在建的进度怎么往前推（服务器每一步推，客户端收到 SBuildPace 以后照同一条式子自己往前推着画读条）。</summary>
    public static class BuildPace
    {
        /// <summary>旁边站定 helpers 个人时，一步走几步（STN-R72.3“每人加一倍，可叠加”）。</summary>
        public static int StepsPerTick(BuildRules b, int helpers) { return 1 + (int)Math.Round(helpers * b.BoostPerPlayer); }
        /// <summary>收到“还剩 leftTicks 步、站定 helpers 个人”以后过了 seconds 秒：此刻建到几成（0 到 1）。</summary>
        public static float Done01(MatchRuleSet rules, int leftTicks, int helpers, float seconds)
        {
            var b = rules.Pve.Build; float total = Math.Max(1f, b.Seconds * rules.TickHz);
            float left = leftTicks - Math.Max(0f, seconds) * rules.TickHz * StepsPerTick(b, helpers);
            return Math.Max(0f, Math.Min(1f, 1f - left / total));
        }

        // ---- 存在产区上的在建进度（STN-R72.2，Claude 先定第 2 条“没人在场也照常往前建”）----
        // 库里记的是每块零件什么时候建成（从 1970 年起的秒数；0 是建好了），所以没人在场时间也照走；
        // 交给客户端和模拟的是“还要多少秒”（ZoneState.BuildLeft），不用两边对钟。

        /// <summary>库里的那一串字读成每块零件什么时候建成；空的是都建好了（null）。</summary>
        public static long[] ParseBuiltAt(string text, int parts)
        {
            if (string.IsNullOrEmpty(text)) return null;
            string[] words = text.Split(',');
            if (words.Length != parts) throw new FormatException("stored build times list " + words.Length + " parts; the fortress has " + parts);
            var at = new long[parts];
            for (int i = 0; i < parts; i++) if (!long.TryParse(words[i], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out at[i])) throw new FormatException("'" + words[i] + "' is not a stored build time");
            return at;
        }
        /// <summary>每块零件什么时候建成写成库里的那一串字；都建好了（过了 now 的也算）写成空的。</summary>
        public static string BuiltAtText(long[] at, long now)
        {
            if (at == null) return "";
            bool any = false; var words = new string[at.Length];
            for (int i = 0; i < at.Length; i++) { long v = at[i] > now ? at[i] : 0; if (v > 0) any = true; words[i] = v.ToString(System.Globalization.CultureInfo.InvariantCulture); }
            return any ? string.Join(",", words) : "";
        }
        /// <summary>此刻（now）每块零件还要多少秒建成；都建好了是 null。</summary>
        public static float[] LeftSeconds(long[] at, long now)
        {
            if (at == null) return null;
            float[] left = null;
            for (int i = 0; i < at.Length; i++) if (at[i] > now) { if (left == null) left = new float[at.Length]; left[i] = at[i] - now; }
            return left;
        }
        /// <summary>还要多少秒换成模拟里的步数（null 照旧是 null：都建好了）。</summary>
        public static int[] LeftTicks(float[] leftSeconds, int hz)
        {
            if (leftSeconds == null) return null;
            var t = new int[leftSeconds.Length];
            for (int i = 0; i < t.Length; i++) t[i] = leftSeconds[i] <= 0f ? 0 : PlayerMotor.Ticks(leftSeconds[i], hz);
            return t;
        }
        /// <summary>
        /// 落下一张蓝图以后每块零件什么时候建成（局外落下的也要建 Build.Seconds 秒，STN-R72.2）：留下的旧零件照原来的（oldLeft：落之前每块还要多少秒，null 是都建好了），新放的从 now 起算。
        /// oldIndex：新的每块零件原来是第几块（新放的是 -1；ZonePlacement.OldIndex）。
        /// </summary>
        public static long[] AfterPlacing(int[] oldIndex, float[] oldLeft, long now, BuildRules b)
        {
            var at = new long[oldIndex.Length];
            for (int i = 0; i < at.Length; i++)
            {
                int was = oldIndex[i];
                if (was < 0) at[i] = now + (long)Math.Ceiling(b.Seconds);
                else if (oldLeft != null && oldLeft[was] > 0f) at[i] = now + (long)Math.Ceiling(oldLeft[was]);
            }
            return at;
        }
    }

    public sealed partial class Simulation
    {
        /// <summary>
        /// 这一栋还在建（建成前挡路，但设施不起作用）：它的零件全都还在建。新零件接到一栋建好的上面（TPL-R60“贴上好的可以合成一栋”），
        /// 原来那部分照常工作，只有新加的零件在建（选项说明“合成一栋后原来那部分不停工”）。
        /// </summary>
        public bool UnderConstruction(int building)
        {
            if (partBuildLeft.Length == 0 || (uint)building >= (uint)Terrain.FortBuildings) return false;
            bool any = false;
            for (int i = 0; i < partBuildLeft.Length; i++)
            {
                if (Terrain.Fort.UnitOfSolid[i] != building) continue;
                if (partBuildLeft[i] <= 0) return false;   // 有建好的零件：这一栋在工作
                any = true;
            }
            return any;
        }

        /// <summary>
        /// 地主在局外把产区里的那一座换了（落了一张蓝图，STN-R71）：场地当场换成新的，每块零件的血照存着的（null 是全满），都是建好的；
        /// 正好被新建筑压住的人、机器人、载具挤到旁边最近的空地上，不受伤（“就算重叠了把人从建筑的位置挤开”）。layout 是 null：一栋都没有了。
        /// partLeft：每块零件还要多少步建成（STN-R72.2：局外落下的也要 20 秒建造；null 是都建好了）。服务器开游历的房间时也用它把存着的在建进度交进来。
        /// </summary>
        public void SwapFortLayout(Blueprint layout, float[] partHealth, int[] partLeft = null)
        {
            if (!Rules.Pve.Build.Swap) throw new InvalidOperationException("rule set '" + Rules.Name + "' does not let the landlord swap the fortress during the match");
            // 游历里堡垒只是场地（没有建筑的实体、供电、维修——那些是 PvE 对局的），所以换的只有场地：和客户端收到新的一座时做的是同一件事（BuiltFort.Apply）
            if (Rules.Pve.Active) throw new InvalidOperationException("the fortress is only swapped in a visit, not in a PvE match");
            int n = layout == null ? 0 : layout.Parts.Length;
            if (partHealth == null) { partHealth = new float[n]; for (int i = 0; i < n; i++) partHealth[i] = 1f; }
            if (partHealth.Length != n) throw new ArgumentException("the fortress has " + n + " parts; got " + partHealth.Length + " health values");
            if (partLeft != null && partLeft.Length != n) throw new ArgumentException("the fortress has " + n + " parts; got " + partLeft.Length + " build timers");
            FortLayout = layout;
            partBuildLeft = partLeft == null ? new int[n] : (int[])partLeft.Clone();
            swappedHealth = layout == null ? "" : BuiltFort.HealthText(ZoneRepair.PerBuilding(layout, partHealth));
            BuiltFort.Apply(Rules, Terrain, layout, swappedHealth);
            if (InfiltrationOn)
            {
                // 安保测试的入口按新的一座重算（栋数变了）；正站在入口旁边读条的从头来
                FortDown = new BuildingDown[Terrain.FortBuildings];
                PlaceFortEntrances();
                // 正在某栋建筑的内部关卡里的人：建筑变了，关卡直接结束、人传送出来（STN-R73）——外面这边当他已经出来了，身体留在进去的地方（被新建筑压着就和别人一样挤开）；
                // 里面那一局由服务器通知他离开（Api.SwapLive）
                for (int q = 0; q < InfiltrateAt.Length; q++) { InfiltrateAt[q] = -1; InfiltrateTicks[q] = 0; InnerLeftAt[q] = -1; InnerAway[q] = -1; }
            }
            MarkConstruction();   // 还在建的进不去（EntranceOpenFor）
            PushOutFromFort(null);
            ResetBuildHelpers(); BuildPaceSeq++;
        }
        string swappedHealth;   // 地主换上来的那一座每栋的血（游历里没有建筑的实体可问）

        void MarkConstruction()
        {
            for (int b = 0; b < FortDown.Length; b++)
            {
                if (UnderConstruction(b)) FortDown[b] |= BuildingDown.Constructing; else FortDown[b] &= ~BuildingDown.Constructing;
            }
        }

        /// <summary>
        /// 对局开打时产区里还在建的照存着的进度接着建（STN-R72.2“都要 20 秒”——游历、柜台远程落下的还没建成就开了对局）：partLeft 是每块零件还要多少步。
        /// 整栋都还在建的，血按建到的进度算（一成血起步，匀速涨到存着的那么多）；开打前由服务器调一次。
        /// </summary>
        public void ResumeConstruction(int[] partLeft)
        {
            if (!Rules.Pve.Build.Enabled || FortLayout == null) throw new InvalidOperationException("rule set '" + Rules.Name + "' has no fortress that can be under construction");
            if (partLeft.Length != FortLayout.Parts.Length) throw new ArgumentException("the fortress has " + FortLayout.Parts.Length + " parts; got " + partLeft.Length + " build timers");
            partBuildLeft = (int[])partLeft.Clone();
            float start = Rules.Pve.Build.StartFraction; int total = Math.Max(1, Ticks(Rules.Pve.Build.Seconds));
            for (int b = 0; b < Terrain.FortBuildings; b++)
            {
                int left = BuildingBuildLeft(b);
                if (left > 0 && E[octFirst + b].Alive) E[octFirst + b].Shield *= start + (1f - start) * (1f - Math.Min(1f, left / (float)total));
            }
            MarkConstruction(); StepFortPower();
            BuildPaceSeq++;
        }

        /// <summary>在建的进度变了快慢的次数（开始建、有人站定或走开、建成、换了一座）。对局宿主看它发 SBuildPace；服务器看它把“什么时候建成”存回产区。</summary>
        public int BuildPaceSeq;
        /// <summary>这一栋离建成还要多少步（照现在没人帮的速度；0：不在建——建好了，或者有建好的零件、已经在工作）。</summary>
        public int BuildingBuildLeft(int building)
        {
            if (!UnderConstruction(building)) return 0;
            int left = int.MaxValue;
            for (int i = 0; i < partBuildLeft.Length; i++) if (Terrain.Fort.UnitOfSolid[i] == building) left = Math.Min(left, partBuildLeft[i]);
            return left;
        }

        int[] boostStand = new int[0], boostAt = new int[0]; Vec2[] boostPos = new Vec2[0];
        bool constructing;   // 上一步有没有零件在建（没有的时候不用数站定的人）
        void ResetBuildHelpers()
        {
            Array.Clear(buildHelpers, 0, buildHelpers.Length); Array.Clear(boostStand, 0, boostStand.Length);
            for (int q = 0; q < boostAt.Length; q++) boostAt[q] = -1;
        }
        /// <summary>这一栋此刻有几个人站定了在帮着建（界面上画读条旁边的人数用）。</summary>
        public int BuildHelpers(int building) { return building >= 0 && building < buildHelpers.Length ? buildHelpers[building] : 0; }
        int[] buildHelpers = new int[0];

        /// <summary>
        /// 每一步：数每栋在建的建筑旁边站定了几个人（STN-R72）。站定：活着的守方玩家（游历里来的人都在守方这一边：访客站定了也算帮着建，STN-R75“访客是不能在地主产区里建造，但是可以帮建”），离这一栋占地 BoostReach 米以内，位置没动、没按攻击和副武器；
        /// 连续满 BoostAfterSec 秒起算一个帮手。挪了位置、出了手、换了一栋，都从头算。躲在屋里的不算（和局内维修同一条）。
        /// </summary>
        void CountBuildHelpers()
        {
            int slots = SlotEntity.Length, n = Terrain.FortBuildings; bool match = Rules.Pve.Active;   // 对局里建筑是实体、有攻守；游历里堡垒只是场地
            if (boostStand.Length != slots) { boostStand = new int[slots]; boostAt = new int[slots]; boostPos = new Vec2[slots]; for (int q = 0; q < slots; q++) boostAt[q] = -1; }
            bool paceChanged = false;
            if (buildHelpers.Length != n) { buildHelpers = new int[n]; helpersWas = new int[n]; } else { Array.Copy(buildHelpers, helpersWas, n); Array.Clear(buildHelpers, 0, n); }
            var br = Rules.Pve.Build; int need = Math.Max(1, Ticks(br.BoostAfterSec)); float reach2 = br.BoostReach * br.BoostReach;
            for (int q = 0; q < slots; q++)
            {
                int p = SlotEntity[q], at = -1;
                if (p >= 0 && E[p].Alive && E[p].Deployed && E[p].Kind == EntityKind.Player && E[p].Faction == Rules.Pve.Defenders && !Sheltered(p) && !IsAway(p)
                    && (LastInput[q].Buttons & (InputCmd.Light | InputCmd.Heavy | InputCmd.Secondary)) == 0)
                {
                    float best = reach2;
                    for (int b = 0; b < n; b++)
                    {
                        if (!UnderConstruction(b) || (match && !E[octFirst + b].Alive)) continue;
                        float d = FootprintDistSq(Terrain.Fort.Units[b].Min, Terrain.Fort.Units[b].Max, E[p].M.Pos);
                        if (d <= best) { best = d; at = b; }
                    }
                }
                bool still = at >= 0 && at == boostAt[q] && E[p].M.Pos.X == boostPos[q].X && E[p].M.Pos.Z == boostPos[q].Z;
                boostStand[q] = still ? boostStand[q] + 1 : 0;
                boostAt[q] = at; if (at >= 0) boostPos[q] = E[p].M.Pos;
                if (at >= 0 && boostStand[q] >= need) buildHelpers[at]++;
            }
            for (int b = 0; b < n; b++) if (buildHelpers[b] != helpersWas[b]) paceChanged = true;
            if (paceChanged) BuildPaceSeq++;
        }
        int[] helpersWas = new int[0];

        /// <summary>每一步：还在建的零件往前走（旁边每站定一个人多走 BoostPerPlayer 步，STN-R72），它那一栋涨一点血（挨打扣的是当时的血；扣到 0 这一栋就没了）。</summary>
        void StepConstruction()
        {
            bool building = false;
            for (int i = 0; i < partBuildLeft.Length; i++) if (partBuildLeft[i] > 0) { building = true; break; }
            if (!building)
            {
                if (constructing) { constructing = false; ResetBuildHelpers(); }   // 都建成了：站定从头算（下一栋不接着上一栋数）
                return;
            }
            constructing = true;
            CountBuildHelpers();
            bool match = Rules.Pve.Active;   // 游历里堡垒只是场地：没有建筑的实体，只有进度往前走
            float full = Rules.Units[MatchRuleSet.UnitFortBuilding].MaxShield; int total = Math.Max(1, Ticks(Rules.Pve.Build.Seconds));
            float gainPerPart = full * (1f - Rules.Pve.Build.StartFraction) / total;
            bool any = false, finished = false;
            for (int i = 0; i < partBuildLeft.Length; i++)
            {
                if (partBuildLeft[i] <= 0) continue;
                any = true;
                int b = Terrain.Fort.UnitOfSolid[i];
                bool fresh = UnderConstruction(b);   // 先看（这一步减完以后，最后一块建好的那一下也要涨）
                int steps = Math.Min(partBuildLeft[i], BuildPace.StepsPerTick(Rules.Pve.Build, buildHelpers[b]));   // 站定的人让它一步走几步
                partBuildLeft[i] -= steps;
                if (partBuildLeft[i] == 0) finished = true;
                if (!match) continue;
                int e = octFirst + b;
                if (!E[e].Alive || !fresh) continue;   // 接到建好的那栋上的新零件：那一栋的血不跟着涨（不能靠接零件回血，TPL-R60）
                int parts = 0;
                for (int j = 0; j < partBuildLeft.Length; j++) if (Terrain.Fort.UnitOfSolid[j] == b) parts++;
                E[e].Shield = Math.Min(full, E[e].Shield + gainPerPart * steps / parts);
            }
            if (any && finished) { MarkConstruction(); if (match) StepFortPower(); BuildPaceSeq++; }
        }
    }
}
