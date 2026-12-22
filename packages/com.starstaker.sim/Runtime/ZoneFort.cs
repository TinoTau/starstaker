// 把堡垒落到产区（ARC-R314 至 R318，用户 2026-12-14“好的，先做1-3”之后的四个选择）：
//   R314 素材从地主仓库扣（仓库是服务器按玩家存的；这里只算价钱）；R315 价钱照载具的做法：每种零件一种素材、一个数量；
//   R316 建造范围是整个产区（WLD-45），零件贴着地面高度放：每栋建筑按它脚下的地面放，不整平地形；
//   R317 再落一次只算消耗的素材量，多退少补；R318 可以在堡垒里按蓝图再建一座小堡垒，重合的零件直接拆掉，也是多退少补。
// 产区里立着的那一座也是一份蓝图（坐标就是产区里的位置、高度是绝对的），对局用 zone:编号 登记它（Forts.RegisterZone），按原样放（Terrain.PlaceZoneFortress）。
// 服务器落地、客户端预览走的是这同一段代码。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    /// <summary>
    /// 一块零件的价钱，堡垒的和载具的都是这一处（ARC-R315 照载具的做法；数字都是占位）：外墙段、门、功能设施在 FortRules.Cost*，
    /// 载具类的零件（车上的、堡垒上的攻击组件与机关）在 VehicleRules.CostMaterial/CostCount。造车另乘 BuildCostScale（MatchRuleSet.VehicleCost）。
    /// </summary>
    public static class PartCost
    {
        /// <summary>onVehicle：这块零件装在载具上（造车）——收普通素材（TPL-R32）；装在堡垒上的攻击组件、活动机关另有规矩（TPL-R28）。</summary>
        public static void Of(BlueprintPart p, MatchRuleSet rules, out int material, out int count, bool onVehicle = false)
        {
            var f = rules.Pve.Fort;
            switch (p.Class)
            {
                case PartClass.Wall: material = f.CostWallMaterial; count = f.CostWallCount; break;
                case PartClass.Door: material = f.CostDoorMaterial; count = f.CostDoorCount; break;
                case PartClass.Facility: material = f.CostFacilityMaterial[(int)p.Kind]; count = f.CostFacilityCount[(int)p.Kind]; break;
                default:
                    // 堡垒上的攻击组件收普通素材、活动机关收高级素材（TPL-R28）；份数照造车的那张表。别的载具类零件（浮空组件）还照造车的表
                    material = onVehicle ? rules.Vehicles.CostPartMaterial : VehicleSpec.IsArm(p.Vehicle) ? f.CostArmMaterial : Blueprint.IsMechanismKind(p.Vehicle) ? f.CostMechanismMaterial : rules.Vehicles.CostMaterial[(int)p.Vehicle];
                    count = rules.Vehicles.CostCount[(int)p.Vehicle];
                    // 机器人核心：和摆一台机器人的核心同价（TPL-R34 核心用高级素材做；细节设计第三节第 1 条“核心 1 份高级素材”）
                    if (p.Vehicle == VehicleKind.Core) { material = MatchRuleSet.MatCore; count = rules.Pve.Build.RobotCostCore; }
                    break;
            }
            if (material < 0 || material >= rules.Materials.Length) throw new ArgumentException("the price of a " + p.Class + " part names material " + material + "; there are " + rules.Materials.Length);
        }

        /// <summary>
        /// 产区换主人时原主人拿回多少素材（按素材的序号）：这一座堡垒每块零件的价钱加起来（就是当初落地时收的那张价目），每种素材各取 ColonyWorld.TakeoverRefundPercent%，零头不算。
        /// 按建好时的价值算，不看打坏了多少。
        /// </summary>
        public static int[] TakeoverRefund(Blueprint layout, MatchRuleSet rules)
        {
            int[] sum = Sum(layout.Parts, rules);
            for (int m = 0; m < sum.Length; m++) sum[m] = sum[m] * ColonyWorld.TakeoverRefundPercent / 100;
            return sum;
        }

        /// <summary>
        /// 仓库里不够付 cost 的说法（“还差几份什么”），够返回 null。have 是 null：cost 就是差的份数。哪里付素材都用这一句（客户端按开头那几个字翻成中文）。
        /// </summary>
        public static string Shortage(int[] cost, int[] have, string[] names)
        {
            var need = new List<string>();
            for (int m = 0; m < cost.Length; m++)
            {
                int lack = cost[m] - (have != null ? have[m] : 0);
                if (cost[m] > 0 && lack > 0) need.Add(lack + " more " + (names != null && m < names.Length ? names[m] : "material " + m));
            }
            return need.Count == 0 ? null : "not enough materials in your warehouse: " + string.Join(", ", need.ToArray());
        }

        /// <summary>这些零件一共要多少，按素材的序号。</summary>
        public static int[] Sum(IEnumerable<BlueprintPart> parts, MatchRuleSet rules)
        {
            var sum = new int[rules.Materials.Length];
            foreach (var p in parts) { int m, n; Of(p, rules, out m, out n); sum[m] += n; }
            return sum;
        }
    }

    /// <summary>落一次的结果：落完以后产区里的那一座、拆掉和新放的零件、要付（正）或退回（负）的素材。</summary>
    public sealed class ZonePlacement
    {
        public Blueprint Result;
        public int Added, Removed;
        /// <summary>按素材的序号：正的是要从仓库扣的，负的是退回仓库的（R317“多退少补”）。</summary>
        public int[] Pay;
        /// <summary>落完以后每块零件原来是旧的第几块（-1：新放的）。服务器用它把存着的损伤跟着零件走（ARC-R324）。</summary>
        public int[] OldIndex;
        public FortSpec Spec;
        public readonly List<string> Problems = new List<string>();
        public bool Valid { get { return Problems.Count == 0; } }
    }

    public static class ZoneFort
    {
        /// <summary>两块零件嵌进去超过这么深才算“重合”、要拆掉（米）；只是贴着不算。几何容差，不是玩法数值。</summary>
        public const float OverlapSkin = 0.05f;
        /// <summary>压着产区里已有的建筑、又不许拆它的时候说的话（好友加建、现场拼的粘到地上；客户端照它翻译）。</summary>
        public const string OverlapsStanding = "it overlaps a building that is already there";

        /// <summary>进攻方落点（WLD-52）的长方形：贴着离出生点最远的那条边，正对出生点（占位，见 FortRules.LandingWidth/LandingDepth）。</summary>
        public static void LandingPatch(MatchRuleSet rules, out float x0, out float z0, out float x1, out float z1)
        {
            var f = rules.Pve.Fort; float a = rules.ArenaSize, w = Math.Min(f.LandingWidth, a), d = Math.Min(f.LandingDepth, a);
            Vec2 s = Terrain.LandformSpawn(rules.Landform, a, rules.TerrainSeed, rules.Land);
            float west = s.X, east = a - s.X, south = s.Z, north = a - s.Z;
            float far = Math.Max(Math.Max(west, east), Math.Max(south, north));
            float cx = Math.Max(w * 0.5f, Math.Min(a - w * 0.5f, s.X)), cz = Math.Max(w * 0.5f, Math.Min(a - w * 0.5f, s.Z));
            if (far == west) { x0 = 0f; x1 = d; z0 = cz - w * 0.5f; z1 = cz + w * 0.5f; }
            else if (far == east) { x0 = a - d; x1 = a; z0 = cz - w * 0.5f; z1 = cz + w * 0.5f; }
            else if (far == south) { z0 = 0f; z1 = d; x0 = cx - w * 0.5f; x1 = cx + w * 0.5f; }
            else { z0 = a - d; z1 = a; x0 = cx - w * 0.5f; x1 = cx + w * 0.5f; }
        }

        /// <summary>产区的规矩（FortSpec 的 zone）：零件都在产区里、离边至少 ZoneEdgeMargin；不碰进攻方落点。</summary>
        public static void CheckInZone(Baked baked, MatchRuleSet rules, List<string> problems)
        {
            float m = rules.Pve.Fort.ZoneEdgeMargin, a = rules.ArenaSize;
            float lx0, lz0, lx1, lz1; LandingPatch(rules, out lx0, out lz0, out lx1, out lz1);
            for (int i = 0; i < baked.Solids.Items.Length; i++)
            {
                var b = baked.Solids.Items[i];
                if (b.Min.X < m || b.Min.Z < m || b.Max.X > a - m || b.Max.Z > a - m) { problems.Add("part " + i + " is outside the zone (keep " + m.ToString("0") + " m from its edge)"); return; }
                if (b.Max.X > lx0 && b.Min.X < lx1 && b.Max.Z > lz0 && b.Min.Z < lz1) { problems.Add("part " + i + " is on the attackers' landing ground, where nothing can be built (WLD-52)"); return; }
            }
        }

        /// <summary>只有地貌的地形（没有堡垒）：落地时量脚下的地面用。与对局里 LoadZone 生成的高度场逐位相同（同一个 LoadLandform）。</summary>
        public static Terrain Ground(MatchRuleSet rules)
        {
            var t = new Terrain(rules.ArenaSize);
            t.SetRooms(rules.MakeRooms());
            t.LoadLandform(rules.Landform, rules.TerrainSeed, rules.Land);
            return t;
        }

        /// <summary>
        /// 编辑器里的蓝图（原点是堡垒中心、地面高度）转 quarterTurns 个 90 度、摆到产区的 (x, z)：位置吸附到 PlaceSnap 的格子。高度还没贴地（见 Place）。
        /// 转法与 Solid.Turned 的偏航一样（绕竖直轴），所以零件的朝向加上同样的角度。
        /// </summary>
        public static Blueprint Moved(Blueprint bp, float x, float z, int quarterTurns, MatchRuleSet rules)
        {
            float snap = rules.Pve.Fort.PlaceSnap;
            if (snap > 0f) { x = (float)Math.Round(x / snap) * snap; z = (float)Math.Round(z / snap) * snap; }
            var o = new Blueprint { Name = bp.Name, Version = bp.Version, Parts = new BlueprintPart[bp.Parts.Length], Inner = (BuildingLevel[])bp.Inner.Clone(), Furniture = (Furnishing[])bp.Furniture.Clone() };
            for (int i = 0; i < bp.Parts.Length; i++)
            {
                var p = Turned(bp.Parts[i], 90f * quarterTurns);
                p.Pos = new Vec3(x + p.Pos.X, p.Pos.Y, z + p.Pos.Z);
                o.Parts[i] = p;
            }
            return o;
        }

        /// <summary>一件零件绕原点的竖直轴转 deg 度（和 Solid.Turned 的偏航同一个方向，所以朝向加上同样的角度）：摆蓝图转直角、抬起整体转 5 度一档都用它。直角是准的，没有零头。</summary>
        public static BlueprintPart Turned(BlueprintPart p, float deg)
        {
            deg = deg % 360f; if (deg < 0f) deg += 360f;
            double a = deg * Math.PI / 180.0;
            float cy = deg == 0f ? 1f : deg == 180f ? -1f : deg == 90f || deg == 270f ? 0f : (float)Math.Cos(a), sy = deg == 90f ? 1f : deg == 270f ? -1f : deg == 0f || deg == 180f ? 0f : (float)Math.Sin(a);
            p.Pos = new Vec3(cy * p.Pos.X + sy * p.Pos.Z, p.Pos.Y, cy * p.Pos.Z - sy * p.Pos.X);
            float yaw = p.Yaw + deg;
            while (yaw > 180f) yaw -= 360f;
            while (yaw <= -180f) yaw += 360f;
            p.Yaw = yaw;
            return p;
        }

        /// <summary>脚下最低的地面（R316 每栋按它脚下的地面放）：在 (x0,z0)-(x1,z1) 上每米量一次高度场。取最低：建筑不会悬空，坡上高的一侧埋进地里（Claude 先定）。</summary>
        public static float LowestGround(Terrain t, float x0, float z0, float x1, float z1)
        {
            float low = float.MaxValue;
            int nx = Math.Max(1, (int)Math.Ceiling(x1 - x0)), nz = Math.Max(1, (int)Math.Ceiling(z1 - z0));
            for (int iz = 0; iz <= nz; iz++)
                for (int ix = 0; ix <= nx; ix++)
                    low = Math.Min(low, t.FieldHeight(x0 + (x1 - x0) * ix / nx, z0 + (z1 - z0) * iz / nz));
            return low;
        }

        /// <summary>
        /// 落一座：current 是产区里现在立着的（没有为 null），bp 是编辑器里存的那一份。replace：整座换掉（R317，旧的全拆）；否则在原地加建（R318，重合的旧零件拆掉）。
        /// 新的每栋建筑按它脚下最低的地面抬高（R316）；拆掉旧零件后，没有粘在任何外墙、设施上的旧攻击组件、门、机关也一起拆（Claude 先定）。
        /// 价钱：新放的零件减去拆掉的零件（多退少补，100% 退，R317、R318）。结果交给 FortSpec 按产区的规矩查。
        /// 挂的内部关卡：旧建筑还剩零件的，跟着剩下的零件走；拆光了的就没了；两栋连成一栋、都挂了关卡时留新放的那张（Claude 先定）。
        /// </summary>
        /// <param name="oldHealth">现在立着的每块零件存着的耐久（ARC-R324；null 是全满）。拆掉打坏了的零件按 价钱 × 耐久 退（Claude 先定：与“按价钱的比例修”对得上），每种素材向下取整。</param>
        public static ZonePlacement Place(Blueprint current, Blueprint bp, float x, float z, int quarterTurns, bool replace, MatchRuleSet rules, Terrain ground, float[] oldHealth = null)
        {
            var r = new ZonePlacement { Pay = new int[rules.Materials.Length] };
            if (bp == null || bp.Parts.Length == 0) { r.Problems.Add("the blueprint has no parts"); return r; }
            var moved = Moved(bp, x, z, quarterTurns, rules);
            Baked fresh;
            try { fresh = Bake.Run(moved, new Vec3(0f, 0f, 0f)); }
            catch (ArgumentException e) { r.Problems.Add(e.Message); return r; }
            var lift = new float[fresh.Units.Length];
            for (int u = 0; u < lift.Length; u++) lift[u] = LowestGround(ground, fresh.Units[u].Min.X, fresh.Units[u].Min.Z, fresh.Units[u].Max.X, fresh.Units[u].Max.Z);
            // 摞在别的建筑上面的（设施立在板上、墙立在墙上）：跟着它脚下的那一栋放，不各量各的地面——不然地不平时上面的会陷进去或悬着（r320）
            var order = new int[lift.Length];
            for (int u = 0; u < order.Length; u++) order[u] = u;
            Array.Sort(order, (a, b) => fresh.Units[a].Min.Y != fresh.Units[b].Min.Y ? fresh.Units[a].Min.Y.CompareTo(fresh.Units[b].Min.Y) : a.CompareTo(b));
            foreach (int u in order)
            {
                float on = float.MinValue;
                for (int i = 0; i < moved.Parts.Length; i++)
                {
                    if (fresh.UnitOfSolid[i] != u) continue;
                    for (int j = 0; j < moved.Parts.Length; j++)
                    {
                        int v = fresh.UnitOfSolid[j];
                        if (v == u || fresh.Solids.Items[i].Min.Y < fresh.Solids.Items[j].Max.Y - Bake.GlueTolerance || !fresh.Solids.Items[i].Touches(fresh.Solids.Items[j], Bake.GlueTolerance)) continue;
                        on = Math.Max(on, lift[v]);   // 脚下有几栋、高低不一样时取高的：宁可悬一点，不陷进去
                    }
                }
                if (on > float.MinValue) lift[u] = on;
            }
            // 浮空组（ARC-R398）是粘成一串一起浮的：整组按同一个高度放——组里各栋脚下最低的那一处。各放各的话，摞在板上的设施会和板脱开，就不是一组了
            for (int g = 0; g < fresh.LiftGroups; g++)
            {
                float low = float.MaxValue;
                for (int i = 0; i < moved.Parts.Length; i++) if (fresh.LiftGroup[i] == g) low = Math.Min(low, lift[fresh.UnitOfSolid[i]]);
                for (int i = 0; i < moved.Parts.Length; i++) if (fresh.LiftGroup[i] == g) lift[fresh.UnitOfSolid[i]] = low;
            }
            for (int i = 0; i < moved.Parts.Length; i++) moved.Parts[i].Pos.Y += lift[fresh.UnitOfSolid[i]];
            var newSolids = new Solid[moved.Parts.Length];
            for (int i = 0; i < newSolids.Length; i++) { var p = moved.Parts[i]; newSolids[i] = Solid.Of(p); }

            var old = current != null ? current.Parts : new BlueprintPart[0];   // 新产区里什么都没有（ARC-R320）：current 没有零件
            var oldSolids = new Solid[old.Length]; var gone = new bool[old.Length];
            for (int i = 0; i < old.Length; i++)
            {
                oldSolids[i] = Solid.Of(old[i]);
                gone[i] = replace;
                for (int j = 0; j < newSolids.Length && !gone[i]; j++) if (oldSolids[i].Touches(newSolids[j], -OverlapSkin)) gone[i] = true;
            }
            // 拆掉以后悬空的旧攻击组件、门、机关：它们只挂在外墙、设施上（Bake），所以查一遍就够
            for (int i = 0; i < old.Length; i++)
            {
                if (gone[i] || !Bake.IsAttachment(old[i])) continue;
                bool held = false;
                for (int j = 0; j < old.Length && !held; j++) if (!gone[j] && !Bake.IsAttachment(old[j]) && oldSolids[i].Touches(oldSolids[j], Bake.GlueTolerance)) held = true;
                for (int j = 0; j < moved.Parts.Length && !held; j++) if (!Bake.IsAttachment(moved.Parts[j]) && oldSolids[i].Touches(newSolids[j], Bake.GlueTolerance)) held = true;
                if (!held) gone[i] = true;
            }
            if (oldHealth != null && oldHealth.Length != old.Length) throw new ArgumentException("health is stored for " + oldHealth.Length + " parts; the fortress has " + old.Length);
            var parts = new List<BlueprintPart>(); var keptIndex = new int[old.Length]; var oldIndex = new List<int>();
            var backF = new float[rules.Materials.Length]; int removedCount = 0;
            for (int i = 0; i < old.Length; i++)
            {
                if (gone[i]) { keptIndex[i] = -1; removedCount++; int m, c; PartCost.Of(old[i], rules, out m, out c); backF[m] += c * (oldHealth != null ? oldHealth[i] : 1f); }
                else { keptIndex[i] = parts.Count; parts.Add(old[i]); oldIndex.Add(i); }
            }
            int newFrom = parts.Count;
            parts.AddRange(moved.Parts);
            for (int i = 0; i < moved.Parts.Length; i++) oldIndex.Add(-1);
            var result = new Blueprint { Name = "zone", Parts = parts.ToArray() };
            r.OldIndex = oldIndex.ToArray();
            r.Added = moved.Parts.Length; r.Removed = removedCount;
            var add = PartCost.Sum(moved.Parts, rules);
            for (int m = 0; m < r.Pay.Length; m++) r.Pay[m] = add[m] - (int)Math.Floor(backF[m] + 1e-4f);

            Baked joined;
            try { joined = Bake.Run(result, new Vec3(0f, 0f, 0f)); }
            catch (ArgumentException e) { r.Problems.Add(e.Message); r.Result = result; return r; }
            var inner = new List<BuildingLevel>(); var taken = new bool[joined.Units.Length];
            foreach (var b in moved.Inner)
            {
                var c = b; c.Part = b.Part + newFrom;
                int u = joined.UnitOfSolid[c.Part];
                if (taken[u]) continue;
                taken[u] = true; inner.Add(c);
            }
            if (current != null && current.Inner.Length > 0)
            {
                var was = Bake.Run(current, new Vec3(0f, 0f, 0f));
                foreach (var b in current.Inner)
                {
                    int to = -1, unit = was.UnitOfSolid[b.Part];
                    for (int j = 0; j < old.Length && to < 0; j++) if (keptIndex[j] >= 0 && was.UnitOfSolid[j] == unit && !Bake.IsAttachment(old[j])) to = keptIndex[j];
                    if (to < 0 || taken[joined.UnitOfSolid[to]]) continue;
                    taken[joined.UnitOfSolid[to]] = true;
                    var c = b; c.Part = to; inner.Add(c);
                }
            }
            result.Inner = inner.ToArray();
            // 家具跟着它的设施走（ARC-R446）：留下来的旧设施带着旧的，新落的带着蓝图里的
            var furn = new List<Furnishing>();
            if (current != null) foreach (var f in current.Furniture) if (f.Part < keptIndex.Length && keptIndex[f.Part] >= 0) { var c = f; c.Part = keptIndex[f.Part]; furn.Add(c); }
            foreach (var f in moved.Furniture) { var c = f; c.Part = f.Part + newFrom; furn.Add(c); }
            result.Furniture = furn.ToArray();
            r.Result = result;
            r.Spec = FortSpec.Of(result, rules, null, true);
            r.Problems.AddRange(r.Spec.Problems);
            return r;
        }

        /// <summary>一份蓝图的零件离它的原点最远多少米（水平，两个方向里长的那一个）。</summary>
        public static float Reach(Blueprint bp) { return Reach(bp.Parts); }
        public static float Reach(IEnumerable<BlueprintPart> parts)
        {
            float far = 0f;
            foreach (var p in parts)
                far = Math.Max(far, Math.Max(Math.Abs(p.Pos.X) + VehicleEditor.Extent(p, new Vec3(1f, 0f, 0f)), Math.Abs(p.Pos.Z) + VehicleEditor.Extent(p, new Vec3(0f, 0f, 1f))));
            return far;
        }

        /// <summary>产区里那一座的外包范围（水平方向）：中心与半边长（取长的一边）。对局里土著围攻、信标、换装范围都按它（Terrain.FortCentre、FortHalf）。</summary>
        public static void Extent(Baked baked, out Vec2 centre, out float half)
        {
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            foreach (var b in baked.Solids.Items) { x0 = Math.Min(x0, b.Min.X); z0 = Math.Min(z0, b.Min.Z); x1 = Math.Max(x1, b.Max.X); z1 = Math.Max(z1, b.Max.Z); }
            centre = new Vec2((x0 + x1) * 0.5f, (z0 + z1) * 0.5f);
            half = Math.Max(x1 - x0, z1 - z0) * 0.5f;
        }

        /// <summary>
        /// 玩家在产区堡垒里的出生点（代码审查 2026-12-14 B3）：外包范围的正中心；正中心压着零件时，往外一圈一圈找最近的空地（每圈八个方向，先东后逆时针），
        /// 找到外包范围外面 SpawnClear 米为止。clear 是人身边要空出来的半径。
        /// </summary>
        public static Vec2 SpawnPoint(Baked baked, float clear)
        {
            Vec2 centre; float half; Extent(baked, out centre, out half);
            if (SpawnFree(baked, centre, clear)) return centre;
            for (float ring = SpawnRing; ring <= half + clear + SpawnRing; ring += SpawnRing)
                for (int k = 0; k < 8; k++)
                {
                    var p = new Vec2(centre.X + ring * SpawnDirX[k], centre.Z + ring * SpawnDirZ[k]);
                    if (SpawnFree(baked, p, clear)) return p;
                }
            return new Vec2(centre.X, centre.Z - half - clear - SpawnRing);   // 不会走到这里：最外一圈已经在外包范围外面
        }

        public const float LandingGap = 8f;      // 占位：运输船停在堡垒（或港口大门）外面这么远
        public const float ShipHalfLong = 7f, ShipHalfWide = 3.5f, ShipHeight = 4.5f;   // 占位：停着的运输船多大（和空间站机库里的那几艘一样）
        public const float ShipReach = 3f;
        // 港口（STN-R40：一个带斜坡的高台，上面有停机坪的标志，运输船落在高台上）：台面多高、斜坡水平多长、零件多大（占位）。
        // 台面要停得下整艘船、船旁边还站得下人；斜坡在零件自己 +x 的那一头
        public const float PortDeckHeight = 1.5f, PortRampRun = 4f;
        public static readonly Vec3 PortHalf = new Vec3(ShipHalfLong + 2f + PortRampRun * 0.5f, PortDeckHeight * 0.5f, ShipHalfWide + 3.5f);       // 占位：离船的边多近算“走到船边”

        /// <summary>p 离停着的运输船够不够近（船边 ShipReach 米以内）。船跟着港口转过 yaw（弧度）；客户端的提示和按键用。</summary>
        public static bool AtShip(Vec2 p, Vec2 ship, float yaw)
        {
            Vec2 at = (p - ship).Turned(-yaw);
            float dx = Math.Max(0f, Math.Abs(at.X) - ShipHalfLong), dz = Math.Max(0f, Math.Abs(at.Z) - ShipHalfWide);
            return dx * dx + dz * dz <= ShipReach * ShipReach;
        }

        public const float SpawnClear = 1.5f;   // 出生点四周离零件至少这么远（米，占位：比人的半径大一圈）
        const float SpawnRing = 2f;   // 找出生点时一圈往外挪多少（米，几何上的步长）
        static readonly float[] SpawnDirX = { 1f, 0.70710678f, 0f, -0.70710678f, -1f, -0.70710678f, 0f, 0.70710678f }, SpawnDirZ = { 0f, 0.70710678f, 1f, 0.70710678f, 0f, -0.70710678f, -1f, -0.70710678f };

        static bool SpawnFree(Baked baked, Vec2 p, float clear)
        {
            foreach (var b in baked.Solids.Items)
                if (p.X > b.Min.X - clear && p.X < b.Max.X + clear && p.Z > b.Min.Z - clear && p.Z < b.Max.Z + clear) return false;
            return true;
        }
    }

    /// <summary>
    /// 一名玩家的产区（WLD-48 持续世界）在服务器与客户端之间传的样子：地貌与种子、地主仓库里的素材、立着的那一座（ZoneFort 的坐标）。
    /// 写法：第一行 “zone 地貌 种子”，第二行 “materials 份数 份数 …”（按 MatchRuleSet.Materials 的序号），
    /// 第三行 “repair auto|manual 每块零件的耐久 维修的零头”（都是逗号分隔；耐久全满写 -，ARC-R324、R330、R333），之后是堡垒的蓝图文本。
    /// </summary>
    public sealed class ZoneState
    {
        public Landform Landform; public int Seed; public int[] Materials; public Blueprint Layout;
        /// <summary>这是哪颗星球的第几号产区（TPL-R06、R37：产区的内容按星球 + 编号存）。None：这个人还没有产区——只有仓库和钱包，Layout 是空的。</summary>
        public ZoneId Slot = ZoneId.None;
        /// <summary>这一号是不是问的这个人的（别人的产区只能看：游历时取它的地貌、种子、立着的那一座；Materials、Coins 仍是问的人自己的）。</summary>
        public bool Mine = true;
        /// <summary>地主给这个产区起的名字（STN-R70“另一种是用户自己重命名的”）；没起是空的。规矩在 ZoneNaming。</summary>
        public string Name = "";
        /// <summary>每块零件存着的耐久（ARC-R324；null 是全满）。</summary>
        public float[] Health;
        /// <summary>结算后自动从仓库修（ARC-R330 可以切换成自动维修）。</summary>
        public bool AutoRepair;
        /// <summary>维修按比例扣、还不满一份的零头（ARC-R333、R335；局内、局外同一本账），按素材序号。</summary>
        public float[] RepairOwed;
        /// <summary>每块零件还要多少秒建成（STN-R72.2：局外落下的也要 20 秒建造；0 是建好了，null 是都建好了）。是“服务器回话那一刻”的数——库里记的是什么时候建成（BuildPace）。</summary>
        public float[] BuildLeft;
        /// <summary>有没有零件还在建。</summary>
        public bool Building { get { return BuildLeft != null; } }
        /// <summary>这名玩家的货币（ARC-R339：素材不够修时用它去交易所买）。</summary>
        public long Coins;
        /// <summary>这个产区的供电计划（STN-R67 第 3 步：哪几栋关着、断电的先后；写法见 ZonePower.cs）。空的是没有计划。</summary>
        public string Power = "";
        /// <summary>这个产区收着几台车（停车场里的，服务器从存着的留存里数；STN-R122.3 面板的用电要算上传送门）。0 不写进文字。</summary>
        public int Cars;
        /// <summary>这一号此刻有房间开着（游历或对局）：那里实时的发电、用电（STN-R123.1“用电应该实时更新”）。Live 是 false 时不写进文字。</summary>
        public bool Live; public float LiveSupply, LiveDemand;

        public string ToText()
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("zone ").Append(Landform.ToString().ToLowerInvariant()).Append(' ').Append(Seed.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (Slot.Valid) sb.Append(' ').Append(Slot.ToString()).Append(Mine ? " mine" : " other");
            if (Slot.Valid && !string.IsNullOrEmpty(Name)) sb.Append(' ').Append(Uri.EscapeDataString(Name));   // 名字里可以有空格：转义以后写成第六个词
            sb.Append("\nmaterials");
            foreach (int m in Materials) sb.Append(' ').Append(m.ToString(System.Globalization.CultureInfo.InvariantCulture));
            sb.Append("\ncoins ").Append(Coins.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (!string.IsNullOrEmpty(Power)) sb.Append(' ').Append(Power);   // 有供电计划才多这一个词：没有的和原来一个样
            sb.Append("\nrepair ").Append(AutoRepair ? "auto" : "manual").Append(' ').Append(Health == null ? "-" : ZoneRepair.ListText(Health)).Append(' ').Append(ZoneRepair.ListText(RepairOwed ?? new float[Materials.Length]));
            if (BuildLeft != null) sb.Append(' ').Append(ZoneRepair.ListText(BuildLeft));   // 有在建的才多这一个词：都建好了的和原来一个样
            if (Cars > 0) sb.Append("\ncars ").Append(Cars.ToString(System.Globalization.CultureInfo.InvariantCulture));   // 有车才多这一行：没有的和原来一个样
            if (Live) sb.Append("\nlive ").Append(FloatText.Of(LiveSupply)).Append(' ').Append(FloatText.Of(LiveDemand));   // 有房间开着才多这一行
            sb.Append('\n').Append(Layout.ToText());
            return sb.ToString();
        }

        public static ZoneState Parse(string text)
        {
            int a = text.IndexOf('\n'), b = a < 0 ? -1 : text.IndexOf('\n', a + 1), w = b < 0 ? -1 : text.IndexOf('\n', b + 1), c = w < 0 ? -1 : text.IndexOf('\n', w + 1);
            if (c < 0) throw new FormatException("a zone is four header lines and a blueprint");
            string[] coin = text.Substring(b + 1, w - b - 1).Split(' ');
            long coins;
            if ((coin.Length != 2 && coin.Length != 3) || coin[0] != "coins" || !long.TryParse(coin[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out coins)) throw new FormatException("the third line of a zone is 'coins <amount> [<power plan>]'");
            string[] rep = text.Substring(w + 1, c - w - 1).Split(' ');
            if ((rep.Length != 4 && rep.Length != 5) || rep[0] != "repair" || (rep[1] != "auto" && rep[1] != "manual")) throw new FormatException("the fourth line of a zone is 'repair auto|manual <health> <owed> [<seconds left to build>]'");
            string[] head = text.Substring(0, a).Split(' '), mats = text.Substring(a + 1, b - a - 1).Split(' ');
            Landform lf;
            if ((head.Length != 3 && head.Length != 5 && head.Length != 6) || (head.Length >= 5 && head[4] != "mine" && head[4] != "other") || head[0] != "zone" || !Enum.TryParse(head[1], true, out lf) || !Enum.IsDefined(typeof(Landform), lf)) throw new FormatException("the first line of a zone is 'zone <landform> <seed> [<planet>:<number> mine|other [<name>]]'");
            if (mats[0] != "materials") throw new FormatException("the second line of a zone is 'materials <counts>'");
            var z = new ZoneState { Landform = lf, Seed = int.Parse(head[2], System.Globalization.CultureInfo.InvariantCulture), Materials = new int[mats.Length - 1] };
            for (int k = 1; k < mats.Length; k++) if (!int.TryParse(mats[k], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out z.Materials[k - 1])) throw new FormatException("'" + mats[k] + "' is not a material count");
            if (head.Length >= 5) { z.Slot = ColonyWorld.Parse(head[3]); z.Mine = head[4] == "mine"; }
            if (head.Length == 6) z.Name = Uri.UnescapeDataString(head[5]);
            string rest = text.Substring(c + 1);
            while (rest.StartsWith("cars ", StringComparison.Ordinal) || rest.StartsWith("live ", StringComparison.Ordinal))   // 可有可无的两行：收着几台车、此刻的电（在蓝图前面）
            {
                int e = rest.IndexOf('\n'); if (e < 0) throw new FormatException("a zone's 'cars' and 'live' lines come before its blueprint");
                string[] word = rest.Substring(0, e).Split(' ');
                if (word[0] == "cars") { if (word.Length != 2 || !int.TryParse(word[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out z.Cars)) throw new FormatException("the 'cars' line of a zone is 'cars <count>'"); }
                else
                {
                    if (word.Length != 3) throw new FormatException("the 'live' line of a zone is 'live <supply> <demand>'");
                    z.Live = true; z.LiveSupply = FloatText.Parse(word[1], "live supply"); z.LiveDemand = FloatText.Parse(word[2], "live demand");
                }
                rest = rest.Substring(e + 1);
            }
            z.Layout = Blueprint.Parse(rest);
            z.Coins = coins;
            if (coin.Length == 3) { ZonePower.Parse(coin[2]); z.Power = coin[2]; }
            z.AutoRepair = rep[1] == "auto";
            z.Health = rep[2] == "-" ? null : ZoneRepair.ParseHealth(rep[2], z.Layout.Parts.Length);
            z.RepairOwed = FloatText.ParseList(rep[3], "repair remainder");
            if (rep.Length == 5)
            {
                z.BuildLeft = FloatText.ParseList(rep[4], "seconds left to build");
                if (z.BuildLeft.Length != z.Layout.Parts.Length) throw new FormatException("the build times list " + z.BuildLeft.Length + " parts; the fortress has " + z.Layout.Parts.Length);
            }
            if (z.RepairOwed.Length != z.Materials.Length) throw new FormatException("the repair remainder lists " + z.RepairOwed.Length + " materials; the warehouse has " + z.Materials.Length);
            return z;
        }

        /// <summary>这个产区的规则集（落地算价钱、量地面用）：PvE 产区的规则集换上这里的地貌与种子。</summary>
        public static MatchRuleSet Rules(Landform landform, int seed)
        {
            var p = MatchRuleSet.Create("pve-zone").Params;
            p.Landform = landform; p.TerrainSeed = seed;
            return MatchRuleSet.Create("pve-zone", p);
        }
    }
}
