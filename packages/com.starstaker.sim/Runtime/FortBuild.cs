// 对局里当场建造（对局模版第五步 5b，TPL-R15、R16、R17、R24）：占领无主产区时，玩家兑换一栋建筑放在空地上。
//   “直接兑换的建筑在放置以后需要20秒来完成建造”“在等待建造过程中如果建筑受到伤害，就直接开始扣血，参考魔兽争霸的建筑过程”
//   “整座堡垒总血量固定，由建筑数量平摊，所以如果建筑少的时候，每座建筑的血量会更多”（就是 ARC-R44）
//   一栋一栋兑换（TPL-R16）；能拆，素材全退（TPL-R24；打坏了的按剩下的血退）。
// 做法：放一栋 = 用局外往产区里摆建筑的那一套（ZoneFort.Place：落地、抬到地面、不压水和落点、价钱）把它加进“产区立着的那一座”，
// 然后场地照新的一座重新定型（方块体、寻路、每座设施的屋子），建筑的实体跟着重排。老建筑的血按原来的百分比带过去。
// 服务器和客户端各自照同一份新蓝图、同一份血量做这件事（ApplyFortLayout），所以两边的场地逐位相同。
using System;
using System.Collections.Generic;
using System.Globalization;

namespace StarStaker.Sim
{
    /// <summary>对局里当场建造的规矩（数值都是占位，靠测试调，TPL-R15）。</summary>
    public sealed class BuildRules
    {
        /// <summary>这一局能不能当场建造（只有占领无主产区的那一局开，TPL-R16）。</summary>
        public bool Enabled;
        /// <summary>兑换的建筑放下以后多久建成（TPL-R15“20秒”）。</summary>
        public float Seconds = 20f;
        /// <summary>刚放下时的血是上限的几成；之后匀速涨到满（参考《魔兽争霸》）。</summary>
        public float StartFraction = 0.1f;
        /// <summary>放的时候人离落点最远多少米；拆的时候人离那一栋最远多少米（TPL-R31）。</summary>
        public float Reach = 20f;
        /// <summary>机器人（5e，TPL-R32、R33）：摆放以后多久落地（“固定5秒”）；一台收几份普通素材、机器人核心收几份高级素材（占位数字；核心用高级素材是 TPL-R34）。车间自动出的每一台也收这个价。</summary>
        public float RobotSeconds = 5f;
        public int RobotCostCommon = 2, RobotCostCore = 1;
        /// <summary>同一个人两次当场建造的请求（放、拆、摆机器人、选车）至少隔这么久（秒），快了回“太快了”（代码审查 12-17 第三节：每次都在对局线程上查库、解析蓝图，不限会被刷）。占位。</summary>
        public float RequestGapSec = 0.08f;
    }

    /// <summary>从一份存好的蓝图里取出一栋（TPL-R16 一栋一栋兑换；TPL-R24 自己存的所有蓝图都能兑换）。</summary>
    public static class BuildPiece
    {
        /// <summary>这份蓝图有几栋。</summary>
        public static int Count(Blueprint bp) { return Bake.Run(bp, new Vec3(0f, 0f, 0f)).Units.Length; }

        /// <summary>第 building 栋单独成一份蓝图：挪到原点（它的外包范围的中心），底贴着地面；挂的内部关卡、屋里的家具跟着走。</summary>
        public static Blueprint Of(Blueprint bp, int building)
        {
            var baked = Bake.Run(bp, new Vec3(0f, 0f, 0f));
            if ((uint)building >= (uint)baked.Units.Length) throw new ArgumentException("blueprint '" + bp.Name + "' has " + baked.Units.Length + " buildings; asked for number " + building);
            var u = baked.Units[building];
            var keep = new List<int>();
            for (int i = 0; i < bp.Parts.Length; i++) if (baked.UnitOfSolid[i] == building) keep.Add(i);
            var piece = Keep(bp, keep);
            for (int k = 0; k < piece.Parts.Length; k++) { var p = piece.Parts[k].Pos; piece.Parts[k].Pos = new Vec3(p.X - u.Centre.X, p.Y - u.Min.Y, p.Z - u.Centre.Z); }
            return piece;
        }

        /// <summary>只留下 keep 里的那几块零件（按 keep 的先后）；挂的内部关卡、屋里的家具跟着零件走（取一栋、拆一栋都用它）。</summary>
        public static Blueprint Keep(Blueprint bp, List<int> keep)
        {
            var to = new int[bp.Parts.Length];
            for (int i = 0; i < to.Length; i++) to[i] = -1;
            var parts = new BlueprintPart[keep.Count];
            for (int k = 0; k < keep.Count; k++) { parts[k] = bp.Parts[keep[k]]; to[keep[k]] = k; }
            var inner = new List<BuildingLevel>(); var furn = new List<Furnishing>();
            foreach (var x in bp.Inner) if (to[x.Part] >= 0) { var c = x; c.Part = to[x.Part]; inner.Add(c); }
            foreach (var x in bp.Furniture) if (to[x.Part] >= 0) { var c = x; c.Part = to[x.Part]; furn.Add(c); }
            return new Blueprint { Name = bp.Name, Version = bp.Version, Parts = parts, Inner = inner.ToArray(), Furniture = furn.ToArray() };
        }
    }

    /// <summary>对局里建出来的那一座交给规则集和场地。服务器的模拟（ApplyFortLayout）和客户端（收到 SFortLayout）用的是这同一个函数。</summary>
    public static class BuiltFort
    {
        /// <summary>layout 是 null：一栋都没有了。startHealth：每栋此刻的血（0 到 1，逗号分隔；空的是全满），是 0 的那几栋按废墟放。</summary>
        public static void Apply(MatchRuleSet rules, Terrain t, Blueprint layout, string startHealth)
        {
            var f = rules.Pve.Fort;
            if (layout == null) { f.Layout = Forts.None; f.StartHealth = ""; t.ReplaceZoneFortress(null, f); return; }
            f.Layout = Forts.RegisterBuilt(layout, rules, ZoneState.Rules(rules.Landform, rules.TerrainSeed));
            f.StartHealth = startHealth;
            rules.ApplyFortHealth();   // 总血量按新的栋数平摊（ARC-R44）
            t.ReplaceZoneFortress(layout, f);
        }

        /// <summary>
        /// 这一栋放在 (x, z) 行不行（不看场上有没有人挡着——那一条只有服务器的模拟知道）：这局能不能建、离得够不够近、落地的规矩（ZoneFort.Place）、
        /// 压没压着已有的建筑、栋数的技术顶、付不付得起。行返回 null，不行返回原因。服务器的模拟（Simulation.TryPlace）和客户端的虚影用的是这同一个函数。
        /// from：放的人站在哪；funds：他此刻能花的素材（null 当作什么都没有）。
        /// </summary>
        public static string Check(MatchRuleSet rules, Terrain t, Blueprint layout, float[] partHealth, Blueprint piece, float x, float z, int quarterTurns, Vec2 from, int[] funds, out ZonePlacement placed)
        {
            placed = null;
            var b = rules.Pve.Build;
            if (!b.Enabled) return "this match does not allow building";
            float dx = from.X - x, dz = from.Z - z;
            if (dx * dx + dz * dz > b.Reach * b.Reach) return "too far: stand within " + b.Reach.ToString("0", CultureInfo.InvariantCulture) + " m of where it goes";
            placed = ZoneFort.Place(layout, piece, x, z, quarterTurns, false, rules, t, layout == null ? null : partHealth);
            // 一栋一栋建：还没有能源设施、指挥室、电不够都不拦（建成了没电的就是不工作）；别的问题照旧拦
            foreach (var problem in placed.Problems) if (placed.Spec == null || !placed.Spec.Missing.Contains(problem)) return problem;
            if (placed.Removed > 0) return "it overlaps a building that is already there";
            // 不能接到废墟上（TPL-R60“贴上废墟不许”）：接上去就和废墟成了一栋，废墟会活回来。哪栋是废墟看场地（服务器、客户端的虚影都一样）
            var after = Bake.Run(placed.Result, new Vec3(0f, 0f, 0f));   // 放下以后的那一座：定型一次，下面三条都看它
            if (layout != null && t.HasFort)
            {
                for (int i = 0; i < placed.OldIndex.Length; i++)
                {
                    int was = placed.OldIndex[i];
                    if (was < 0 || t.FortBuildingAlive(t.Fort.UnitOfSolid[was])) continue;
                    for (int j = 0; j < placed.OldIndex.Length; j++) if (placed.OldIndex[j] < 0 && after.UnitOfSolid[j] == after.UnitOfSolid[i]) return "it touches a ruin: ruins cannot be built onto";
                }
            }
            // 土著堡垒（TPL-R55，TPL-R57 第 6 条）：玩家建的不能压、也不能粘到土著的建筑上（粘上就和它成了一栋）；土著的那几块要一直排在最前面
            int native = rules.Pve.Fort.NativeParts;
            if (native > 0)
            {
                for (int i = 0; i < native; i++) if (placed.OldIndex[i] != i) return "the natives' fortress cannot be changed";
                for (int i = native; i < after.UnitOfSolid.Length; i++) for (int j = 0; j < native; j++) if (after.UnitOfSolid[i] == after.UnitOfSolid[j]) return "it touches the natives' fortress";
            }
            if (after.Units.Length > Terrain.MaxFortBuildings) return "a fortress holds at most " + Terrain.MaxFortBuildings + " buildings";   // 技术上的顶，玩家实际碰不到（TPL-R25、R26）
            return Short(rules, placed.Pay, funds);   // 兑换从自己的仓库扣（TPL-R21）：不够就放不了
        }

        /// <summary>
        /// 付不付得起（建造的账：放建筑、摆机器人、车间出机器人、造车都问这一句，TPL-R21、R34）：funds 里每种素材都够 cost 是 null，
        /// 不够返回第一种不够的那一句。funds 是 null 当作什么都没有。
        /// </summary>
        public static string Short(MatchRuleSet rules, int[] cost, int[] funds)
        {
            for (int m = 0; m < cost.Length; m++)
            {
                int have = funds != null && m < funds.Length ? funds[m] : 0;
                if (cost[m] > have) return "not enough " + rules.Materials[m] + ": it costs " + cost[m] + ", you have " + have;
            }
            return null;
        }

        /// <summary>每栋的血写成 Pve.Fort.StartHealth 的样子；都是满的写成空的。</summary>
        public static string HealthText(float[] perBuilding)
        {
            if (perBuilding == null) return "";
            bool damaged = false;
            foreach (float h in perBuilding) if (h < 1f) damaged = true;
            if (!damaged) return "";
            var text = new string[perBuilding.Length];
            for (int k = 0; k < text.Length; k++) text[k] = perBuilding[k].ToString("R", CultureInfo.InvariantCulture);
            return string.Join(",", text);
        }
    }

    public sealed partial class Simulation
    {
        /// <summary>产区里此刻立着的那一座（当场建造的规则集才记；没有建筑是 null）。</summary>
        public Blueprint FortLayout;
        /// <summary>每块零件还要多少步才建成（0：建好了）。和 FortLayout 的零件一一对应。</summary>
        int[] partBuildLeft = new int[0];

        void InitFortBuild()
        {
            var layout = Rules.Pve.Fort.Layout;
            FortLayout = Forts.IsZone(layout) ? Forts.Blueprint(layout) : null;
            partBuildLeft = new int[FortLayout == null ? 0 : FortLayout.Parts.Length];
        }

        /// <summary>每栋此刻的血，写成发给客户端的样子（BuiltFort.HealthText）。</summary>
        public string FortHealthText() { return FortLayout == null ? "" : BuiltFort.HealthText(BuildingFractions()); }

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
        /// 每栋的血（放下、拆掉以后重新定型时用）：有建好的零件的，按建好的零件算——新接上去还在建的零件不拉低它（TPL-R60）；
        /// 全都还在建的按全部零件算。血都是满的返回 null。
        /// </summary>
        static float[] BuildingHealthOf(Blueprint layout, float[] partHealth, int[] partLeft)
        {
            var baked = Bake.Run(layout, new Vec3(0f, 0f, 0f)); int n = baked.Units.Length;
            var sum = new float[n]; var count = new int[n]; var doneSum = new float[n]; var done = new int[n]; bool damaged = false;
            for (int i = 0; i < partHealth.Length; i++)
            {
                int u = baked.UnitOfSolid[i];
                sum[u] += partHealth[i]; count[u]++;
                if (partLeft[i] <= 0) { doneSum[u] += partHealth[i]; done[u]++; }
                if (partHealth[i] < 1f) damaged = true;
            }
            if (!damaged) return null;
            for (int u = 0; u < n; u++) sum[u] = done[u] > 0 ? doneSum[u] / done[u] : sum[u] / count[u];
            return sum;
        }

        /// <summary>每栋建筑此刻的血（0 到 1；废墟是 0）。</summary>
        float[] BuildingFractions()
        {
            int n = Terrain.FortBuildings;
            var h = new float[n];
            for (int k = 0; k < n; k++) h[k] = E[octFirst + k].Alive && Terrain.FortBuildingAlive(k) ? Math.Min(1f, E[octFirst + k].Shield / FortBuildingFull(k)) : 0f;
            return h;
        }
        /// <summary>每块零件此刻的血、还要多少步建成（服务器把这两样连同 FortLayout 发给客户端，客户端照着 ApplyFortLayout）。</summary>
        public float[] FortPartHealth() { return PartFractions(); }
        public int[] FortPartBuildLeft() { return (int[])partBuildLeft.Clone(); }

        /// <summary>每块零件此刻的血：它那一栋的血。</summary>
        float[] PartFractions()
        {
            if (FortLayout == null) return new float[0];
            var h = BuildingFractions(); var per = new float[FortLayout.Parts.Length];
            for (int i = 0; i < per.Length; i++) per[i] = h[Terrain.Fort.UnitOfSolid[i]];
            return per;
        }

        /// <summary>
        /// 玩家 by 在 (x, z) 放下一栋（piece：只有这一栋的蓝图；quarterTurns：转几个直角）。放不了返回原因（英文，客户端照着说）；放下了返回 null，
        /// pay 是要从他仓库里扣的素材（按素材的序号）。扣不扣得起由调用的人（服务器）先查——这里只管能不能放。
        /// </summary>
        public string PlaceBuilding(int by, Blueprint piece, float x, float z, int quarterTurns, out int[] pay)
        {
            pay = null;
            var why = TryPlace(by, piece, x, z, quarterTurns, out pay, out ZonePlacement placed);
            if (why != null) return why;
            var old = PartFractions(); var left = new int[placed.Result.Parts.Length]; var health = new float[left.Length];
            int total = Ticks(Rules.Pve.Build.Seconds);
            for (int i = 0; i < left.Length; i++)
            {
                int was = placed.OldIndex[i];
                if (was >= 0) { health[i] = old[was]; left[i] = partBuildLeft[was]; }
                else { health[i] = Rules.Pve.Build.StartFraction; left[i] = total; }
            }
            ApplyFortLayout(placed.Result, health, left, placed.OldIndex);
            ChargeBuild(SlotOf[by], pay, 1);
            return null;
        }

        /// <summary>对局还在、by 是活着的玩家（放、拆一栋，摆机器人都先问这一句）：是就 null，不是返回原因（doing：他想做的事）。</summary>
        string LivingBuilder(int by, string doing)
        {
            if (Ended) return "the match is over";
            if ((uint)by >= (uint)Count || !E[by].Alive || E[by].Kind != EntityKind.Player) return "only a living player can " + doing;
            return null;
        }

        /// <summary>只问放不放得下、要多少素材，不真的放（客户端的虚影、服务器扣素材之前都用它）。</summary>
        public string CanPlaceBuilding(int by, Blueprint piece, float x, float z, int quarterTurns, out int[] pay)
        {
            return TryPlace(by, piece, x, z, quarterTurns, out pay, out ZonePlacement placed);
        }

        string TryPlace(int by, Blueprint piece, float x, float z, int quarterTurns, out int[] pay, out ZonePlacement placed)
        {
            pay = null; placed = null;
            if (!Rules.Pve.Build.Enabled) return "this match does not allow building";
            string why = LivingBuilder(by, "build");
            if (why != null) return why;
            why = BuiltFort.Check(Rules, Terrain, FortLayout, FortLayout == null ? null : PartFractions(), piece, x, z, quarterTurns, E[by].M.Pos, BuildFundsOf(SlotOf[by]), out placed);
            if (why != null) return why;
            var baked = Bake.Run(placed.Result, new Vec3(0f, 0f, 0f));
            // 不能压着人、土著、机器人、运输船（TPL-R17 第 7 条）
            for (int i = 0; i < placed.OldIndex.Length; i++)
            {
                if (placed.OldIndex[i] >= 0) continue;
                var s = baked.Solids.Items[i];
                for (int e = 0; e < Count; e++)
                {
                    if (!E[e].Alive || E[e].Kind == EntityKind.Structure || !E[e].Deployed) continue;
                    float r = Rules.Units[E[e].Unit].Radius;
                    if (E[e].M.Pos.X > s.Min.X - r && E[e].M.Pos.X < s.Max.X + r && E[e].M.Pos.Z > s.Min.Z - r && E[e].M.Pos.Z < s.Max.Z + r) return "someone or something is in the way";
                }
            }
            pay = placed.Pay;
            return null;
        }

        /// <summary>
        /// 玩家 by 拆掉第 building 栋（要在 Build.Reach 米以内，TPL-R31。TPL-R24“能拆，素材全退”；打坏了的按剩下的血退，还在建的按建到的进度该有的血算）。
        /// 拆不了返回原因；拆了返回 null，refund 是退回他仓库的素材。
        /// </summary>
        public string RemoveBuilding(int by, int building, out int[] refund)
        {
            refund = null;
            if (!Rules.Pve.Build.Enabled) return "this match does not allow building";
            string who = LivingBuilder(by, "take a building down");
            if (who != null) return who;
            if (FortLayout == null || (uint)building >= (uint)Terrain.FortBuildings) return "there is no such building";
            if (Terrain.FortBuildingIsNative(building)) return "that building is the natives': it can only be destroyed or infiltrated";   // TPL-R55
            var unit = Terrain.Fort.Units[building];
            // 拆的距离和放的一样（TPL-R31“还是恢复成20米吧”；TPL-R25 的“看攻击距离”作废）：人离这一栋的边不超过 Build.Reach
            float reach = Rules.Pve.Build.Reach;
            if (FootprintDistSq(unit.Min, unit.Max, E[by].M.Pos) > reach * reach) return "too far: stand within " + reach.ToString("0", CultureInfo.InvariantCulture) + " m of that building";
            // 退多少：每块零件的价钱 × 这一栋的血 ÷ 此刻该有的血（建好了是满血；还在建的是建到的进度）
            var h = BuildingFractions(); float start = Rules.Pve.Build.StartFraction; int total = Math.Max(1, Ticks(Rules.Pve.Build.Seconds));
            var back = new float[Rules.Materials.Length]; var keep = new List<int>();
            float expected = 0f; int mine = 0;
            for (int i = 0; i < FortLayout.Parts.Length; i++)
            {
                if (Terrain.Fort.UnitOfSolid[i] != building) { keep.Add(i); continue; }
                expected += start + (1f - start) * (1f - partBuildLeft[i] / (float)total); mine++;
            }
            float worth = mine == 0 || expected <= 0f ? 0f : Math.Min(1f, h[building] / (expected / mine));
            for (int i = 0; i < FortLayout.Parts.Length; i++)
            {
                if (Terrain.Fort.UnitOfSolid[i] != building) continue;
                int m, c; PartCost.Of(FortLayout.Parts[i], Rules, out m, out c);
                back[m] += c * worth;
            }
            refund = new int[back.Length];
            for (int m = 0; m < back.Length; m++) refund[m] = (int)Math.Floor(back[m] + 1e-4f);
            var old = PartFractions(); var parts = keep; var health = new float[keep.Count]; var left = new int[keep.Count];
            for (int k = 0; k < keep.Count; k++) { health[k] = old[keep[k]]; left[k] = partBuildLeft[keep[k]]; }
            ApplyFortLayout(parts.Count == 0 ? null : BuildPiece.Keep(FortLayout, keep), health, left, keep.ToArray());
            ChargeBuild(SlotOf[by], refund, -1);   // 退回拆的这个人的仓库
            return null;
        }

        /// <summary>
        /// 场地照这一座重新定型（layout 是 null：一栋都没有了）。partHealth：每块零件的血（0 到 1）；partLeft：每块零件还要多少步建成。
        /// 服务器放下、拆掉以后调它；客户端收到新的一座时也调它（同样的三样东西），所以两边的场地、每栋的血逐位相同。
        /// </summary>
        public void ApplyFortLayout(Blueprint layout, float[] partHealth, int[] partLeft, int[] oldIndex = null)
        {
            // 浮空组件的状态（打掉了没有、剩多少血、整组浮在多高）按零件跟着走：放一栋、拆一栋不让打掉的浮空组件活回来、掉下来的组浮回去（ARC-R410；审查 D6）。
            // oldIndex：新的每块零件原来是第几块（新放的是 -1）；客户端收到新的一座时不给（浮空组件的状态在快照里）
            var carry = oldIndex != null ? TakeFortCarry() : null;   // 浮空组件、渗透、门、攻击组件、谁在拆哪一栋：按零件对回新的编号（FortCarry.cs）
            if (!Rules.Pve.Build.Enabled) throw new InvalidOperationException("rule set '" + Rules.Name + "' does not allow building during the match");
            int slots = Terrain.MaxFortBuildings;
            for (int k = 0; k < slots; k++) E[octFirst + k].Alive = false;
            FortLayout = layout;
            if (layout == null)
            {
                BuiltFort.Apply(Rules, Terrain, null, "");
                partBuildLeft = new int[0];
            }
            else
            {
                if (partHealth.Length != layout.Parts.Length || partLeft.Length != layout.Parts.Length) throw new ArgumentException("the fortress has " + layout.Parts.Length + " parts; got " + partHealth.Length + " health values and " + partLeft.Length + " build timers");
                BuiltFort.Apply(Rules, Terrain, layout, BuiltFort.HealthText(BuildingHealthOf(layout, partHealth, partLeft)));
                partBuildLeft = (int[])partLeft.Clone();
                for (int k = 0; k < Terrain.FortBuildings; k++) SpawnFortBuilding(k);
            }
            InitFortPower();
            if (oldIndex != null) RestoreFloats(carry, oldIndex);
            InitFortArms();
            InitFortRepair();   // 每栋的血按 StartHealth 放好；废墟的就是废墟
            if (oldIndex != null) PutFortCarry(carry, oldIndex);
            if (InfiltrationOn) PlaceFortEntrances();
            MarkConstruction(); StepFortPower();   // 还在建的不工作、不供电也不用电
        }

        void MarkConstruction()
        {
            for (int b = 0; b < FortDown.Length; b++)
            {
                if (UnderConstruction(b)) FortDown[b] |= BuildingDown.Constructing; else FortDown[b] &= ~BuildingDown.Constructing;
            }
        }

        /// <summary>每一步：还在建的零件往前走一步，它那一栋涨一点血（挨打扣的是当时的血；扣到 0 这一栋就没了）。</summary>
        void StepConstruction()
        {
            if (partBuildLeft.Length == 0) return;
            float full = Rules.Units[MatchRuleSet.UnitFortBuilding].MaxShield; int total = Math.Max(1, Ticks(Rules.Pve.Build.Seconds));
            float gainPerPart = full * (1f - Rules.Pve.Build.StartFraction) / total;
            bool any = false, finished = false;
            for (int i = 0; i < partBuildLeft.Length; i++)
            {
                if (partBuildLeft[i] <= 0) continue;
                any = true;
                int b = Terrain.Fort.UnitOfSolid[i];
                bool fresh = UnderConstruction(b);   // 先看（这一步减完以后，最后一块建好的那一下也要涨）
                partBuildLeft[i]--;
                if (partBuildLeft[i] == 0) finished = true;
                int e = octFirst + b;
                if (!E[e].Alive || !fresh) continue;   // 接到建好的那栋上的新零件：那一栋的血不跟着涨（不能靠接零件回血，TPL-R60）
                int parts = 0;
                for (int j = 0; j < partBuildLeft.Length; j++) if (Terrain.Fort.UnitOfSolid[j] == b) parts++;
                E[e].Shield = Math.Min(full, E[e].Shield + gainPerPart / parts);
            }
            if (any && finished) { MarkConstruction(); StepFortPower(); }
        }
    }
}
