// 可殖民星球上的产区：每颗星球 60 个，一个产区用“星球 + 1 到 60 的编号”来指（TPL-R06：“产区号不要自增长，按星球+编号1-60即可”；WLD-07、41 每颗可殖民星球固定 60 个产区）。
// 木卫三：第一颗殖民星球（STN-R45），先定 1 级（占位）；土卫二：5 级文明（TPL-R05）。
// 土著堡垒只在 4 至 5 级文明的星球上随机有（TPL-R04：“带堡垒的无主产区是4-5级文明星球随机生成的，不一定每个产区都有”）。
// 这一版的占位：木卫三上 PlaceholderNumbers 那几号立着固定的占位堡垒，当作“别人的产区”；其余的是没人的空地（能降落参观，WLD-103a），
// 没有主人时地貌、种子由星球和编号定，两端各算一遍结果一样。有了主人的产区，地貌、种子、立着的那一座存在服务器上（TPL-R37，EstateStore）。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    /// <summary>一个产区：哪颗星球（ColonyWorld.Planets 里的第几个）、星球上的第几号（1 到 60）。Number 是 0 表示“没有”。写成文字是“星球名:编号”，例如 Enceladus:17。</summary>
    public struct ZoneId : IEquatable<ZoneId>
    {
        public int Planet, Number;
        public ZoneId(int planet, int number) { Planet = planet; Number = number; }
        public static readonly ZoneId None = new ZoneId(0, 0);
        public bool Valid { get { return Number >= 1 && Number <= ColonyWorld.Zones && Planet >= 0 && Planet < ColonyWorld.Planets.Length; } }
        public string PlanetName { get { return ColonyWorld.Planets[Planet]; } }
        public bool Equals(ZoneId o) { return Planet == o.Planet && Number == o.Number; }
        public override bool Equals(object o) { return o is ZoneId && Equals((ZoneId)o); }
        public override int GetHashCode() { return Planet * 1000 + Number; }
        public static bool operator ==(ZoneId a, ZoneId b) { return a.Equals(b); }
        public static bool operator !=(ZoneId a, ZoneId b) { return !a.Equals(b); }
        public override string ToString() { return Valid ? PlanetName + ":" + Number.ToString(System.Globalization.CultureInfo.InvariantCulture) : "none"; }
    }

    public static class ColonyWorld
    {
        /// <summary>产区在 PvP 里换了主人以后封闭多久（小时）：一个生态狂潮周期（WLD-106、WLD-108：现行周期 30 现实小时）。封闭的时候不能再被打。</summary>
        public const float PvpClosedHours = 30f;
        /// <summary>产区在 PvP 里换了主人，原主人拿回建筑价值的百分之几（旧档 D-G11、D-W12，V0.26.8；TPL-R145“把产权变化时的素材返回完成”）。</summary>
        public const int TakeoverRefundPercent = 80;

        /// <summary>每颗星球的产区数（WLD-07、41）。</summary>
        public const int Zones = 60;
        /// <summary>
        /// 可殖民的星球。文明等级是星球定的（STN-R54：“星球的文明等级是固定的，现在的手选文明等级只是测试工具的接口”；WLD-100 产区的“高级”指文明等级）。
        /// 木卫三先定 1 级（占位：归档里没有这个数）；土卫二 5 级（TPL-R05）。
        /// </summary>
        public static readonly string[] Planets = { "Ganymede", "Enceladus" }, PlanetsZh = { "木卫三", "土卫二" };
        static readonly int[] civ = { 1, 5 };
        /// <summary>这些星球在哪个星系（STN-R45：第一个星系照太阳系做）。</summary>
        public const string StarSystem = "Sol", StarSystemZh = "太阳系";
        /// <summary>
        /// 产区的标准名字（STN-R70“一种是某某星系某某星球几号产区”）：太阳系木卫三 1 号产区。界面上写产区是哪一个都用这一处；
        /// 玩家自己起的名字是另一种（ZoneState.Name，ZoneNaming）。
        /// </summary>
        public static string NameOf(ZoneId z, bool zh) { Check(z); return zh ? StarSystemZh + PlanetsZh[z.Planet] + " " + z.Number + " 号产区" : StarSystem + " " + Planets[z.Planet] + " zone " + z.Number; }
        public static int CivLevelOf(int planet) { if (planet < 0 || planet >= Planets.Length) throw new ArgumentException("planet " + planet + " is not a colony planet"); return civ[planet]; }
        public static int CivLevelOf(ZoneId z) { Check(z); return civ[z.Planet]; }
        /// <summary>按名字找星球；没有返回 -1。</summary>
        public static int PlanetIndex(string name) { return Array.IndexOf(Planets, name); }
        /// <summary>“星球名:编号”读成产区；读不出来、没有这颗星球、编号不在 1 到 60 都报错。</summary>
        public static ZoneId Parse(string text)
        {
            int at = text == null ? -1 : text.IndexOf(':'), n;
            if (at <= 0 || !int.TryParse(text.Substring(at + 1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out n)) throw new ArgumentException("zone '" + text + "': write it as planet:number, for example " + Planets[0] + ":1");
            return Of(text.Substring(0, at), n);
        }
        public static ZoneId Of(string planet, int number)
        {
            var z = new ZoneId(PlanetIndex(planet), number);
            if (z.Planet < 0) throw new ArgumentException("'" + planet + "' is not a colony planet (" + string.Join(", ", Planets) + ")");
            Check(z);
            return z;
        }
        /// <summary>所有星球的所有产区，按星球、编号排。</summary>
        public static IEnumerable<ZoneId> All() { for (int p = 0; p < Planets.Length; p++) for (int n = 1; n <= Zones; n++) yield return new ZoneId(p, n); }
        /// <summary>立着土著堡垒的那些产区（按星球、编号）。</summary>
        public static IEnumerable<ZoneId> NativeZones() { foreach (var z in All()) if (IsNative(z)) yield return z; }
        /// <summary>第一个立着土著堡垒的产区（自动对局、测试用）。</summary>
        public static ZoneId FirstNative() { foreach (var z in NativeZones()) return z; throw new InvalidOperationException("no zone has a native fortress"); }

        /// <summary>这个无主产区上有没有土著堡垒（TPL-R04：只在 4 至 5 级文明的星球上，随机，不是每个都有）。占位的比例：一成五。</summary>
        public static bool IsNative(ZoneId z) { return CivLevelOf(z) >= 4 && !IsPlaceholder(z) && Hash(Mix(z) + 5000) % 100u < 15u; }
        /// <summary>占领某个无主产区的那一局 PvE 的规则集的名字（STN-R51）：前缀加“星球名:编号”。</summary>
        public const string ClaimPrefix = "colony-claim:";
        public static string ClaimName(ZoneId z) { Check(z); return ClaimPrefix + z; }
        /// <summary>木卫三上立着占位堡垒的那几号（“别人的产区”，占位）。</summary>
        public static readonly int[] PlaceholderNumbers = { 8, 20, 32, 44, 56 };
        /// <summary>某个产区的游历规则集的名字：前缀加“星球名:编号”。</summary>
        public const string RulePrefix = "colony-zone:";
        public static string RuleName(ZoneId z) { Check(z); return RulePrefix + z; }

        static void Check(ZoneId z) { if (!z.Valid) throw new ArgumentException("zone (planet " + z.Planet + ", number " + z.Number + ") is not one of the " + Zones + " zones (1 to " + Zones + ") of " + string.Join(", ", Planets)); }
        public static bool IsPlaceholder(ZoneId z) { return z.Planet == 0 && Array.IndexOf(PlaceholderNumbers, z.Number) >= 0; }
        /// <summary>算地貌、种子用的数：只是给散列喂的，不是产区的号。</summary>
        static int Mix(ZoneId z) { return z.Planet * 1000 + z.Number - 1; }

        /// <summary>这个产区的地貌（占位的搭配：平原四成、峡谷两成、沙漠一成半、遗迹一成半、群岛一成）。占位堡垒、土著堡垒的那几个都是平原（落得下）。</summary>
        public static Landform LandformOf(ZoneId z)
        {
            Check(z);
            if (IsPlaceholder(z) || IsNative(z)) return Landform.Plain;
            uint h = Hash(Mix(z)) % 100u;
            return h < 40u ? Landform.Plain : h < 60u ? Landform.Canyon : h < 75u ? Landform.Desert : h < 90u ? Landform.Ruins : Landform.Archipelago;
        }
        public static int SeedOf(ZoneId z) { Check(z); return (int)(Hash(Mix(z) + 1000) & 0x3fffffffu); }
        static uint Hash(int v) { uint x = (uint)v * 2654435761u + 0x9e3779b9u; x ^= x >> 15; x *= 2246822519u; x ^= x >> 13; x *= 3266489917u; x ^= x >> 16; return x; }

        static readonly Dictionary<ZoneId, Blueprint> forts = new Dictionary<ZoneId, Blueprint>();
        /// <summary>
        /// 两座能源设施和指挥室排一排（每座 6 米见方），中心隔 spacing 米。占位堡垒隔 8 米（缝 2 米）；
        /// 土著堡垒的设施有入口（渗透），入口前要留够空地（TPL-R71 第 1 条“甲”）：缝至少两格寻路格宽，缝里总有一整格走得通（NativeSpacing）。
        /// </summary>
        static string Base(float spacing)
        {
            var c = System.Globalization.CultureInfo.InvariantCulture;
            return "blueprint colony-base 1\npart energy -1 " + (-spacing).ToString("R", c) + " 2 0 3 2 3 0 0 0\npart energy -1 0 2 0 3 2 3 0 0 0\npart command -1 " + spacing.ToString("R", c) + " 2 0 3 2 3 0 0 0\n";
        }
        const float FacilityWidth = 6f;
        static float NativeSpacing(MatchRuleSet rules) { return FacilityWidth + 2f * rules.NavCellSize; }
        const string Row = "blueprint colony-row 1\npart wall -1 -8 3 0 4 3 1 0 0 0\npart wall -1 0 3 0 4 3 1 0 0 0\npart wall -1 8 3 0 4 3 1 0 0 0\n";
        const string Hall = "blueprint colony-hall 1\npart bar -1 0 2 0 3 2 3 0 0 0\n";
        static string PortPiece { get { var h = ZoneFort.PortHalf; var c = System.Globalization.CultureInfo.InvariantCulture; return "blueprint colony-port 1\npart port -1 0 " + h.Y.ToString("R", c) + " 0 " + h.X.ToString("R", c) + " " + h.Y.ToString("R", c) + " " + h.Z.ToString("R", c) + " 0 0 0\n"; } }

        /// <summary>占位堡垒的那几个、有土著堡垒的那几个立着的那一座（坐标是产区里的位置）；别的是 null（空地）。土著堡垒的样子是占位，没有港口（土著没有运输船）。用玩家落地的那段代码一件一件落下去；算过一次就留着。</summary>
        public static Blueprint Fort(ZoneId z)
        {
            Check(z);
            int k = z.Planet == 0 ? Array.IndexOf(PlaceholderNumbers, z.Number) : -1;
            bool native = IsNative(z);
            if (k < 0 && !native) return null;
            lock (forts)
            {
                Blueprint bp;
                if (forts.TryGetValue(z, out bp)) return bp;
                var rules = ZoneState.Rules(LandformOf(z), SeedOf(z)); var ground = ZoneFort.Ground(rules);
                Vec2 at = Terrain.LandformSpawn(rules.Landform, rules.ArenaSize, rules.TerrainSeed, rules.Land);
                bp = Put(null, Base(native ? NativeSpacing(rules) : 8f), at.X, at.Z, rules, ground);
                if (native)
                {
                    // 土著堡垒（占位的样子）：前后都有墙排，有的多一排，有的带一间屋
                    uint h = Hash(Mix(z) + 7000);
                    // 墙顶上有武器（TPL-R58：“被占领之前，土著堡垒外墙上也应该有武器，会攻击玩家和玩家的载具和机器人”）
                    string armed = ArmedRow().ToText();
                    for (int w = 0; w <= (int)(h % 2u); w++) { bp = Put(bp, armed, at.X, at.Z + 14f + 6f * w, rules, ground); bp = Put(bp, armed, at.X, at.Z - 14f - 6f * w, rules, ground); }
                    if ((h >> 4) % 2u == 0u) bp = Put(bp, Hall, at.X + NativeSpacing(rules) + FacilityWidth + 2f * rules.NavCellSize, at.Z, rules, ground);   // 酒吧和指挥室之间也留同样宽的缝
                    bp = WithTestLevels(bp, z);
                }
                else
                {
                    // 五座各不一样（占位）：墙排的多少、有没有港口、有没有酒吧
                    for (int w = 0; w <= k % 3; w++) bp = Put(bp, Row, at.X, at.Z + 14f + 6f * w, rules, ground);
                    if (k % 2 == 0) bp = Put(bp, PortPiece, at.X, at.Z - 22f, rules, ground);
                    if (k >= 2) bp = Put(bp, Hall, at.X + 20f, at.Z, rules, ground);
                }
                forts[z] = bp;
                return bp;
            }
        }

        /// <summary>
        /// 土著堡垒的每一栋先挂内置的占位关（NativeLevels：每一栋挂哪一关；真进去时服务器照池子换）。有土著堡垒的都是四、五级文明，外墙横版、设施箱庭（IW-024）；
        /// 五级的“多阶段”是一关里自己分段，只看关卡怎么搭（STN-R149.2）。闯入方式占位：外墙裂缝、设施暗门。指挥室不挂（只能打毁，ARC-R354）。
        /// </summary>
        static Blueprint WithTestLevels(Blueprint bp, ZoneId zone)
        {
            var baked = Bake.Run(bp, new Vec3(0f, 0f, 0f));
            var first = new int[baked.Units.Length];
            for (int u = 0; u < first.Length; u++) first[u] = -1;
            for (int i = 0; i < baked.UnitOfSolid.Length && i < bp.Parts.Length; i++)
            {
                int u = baked.UnitOfSolid[i]; var c = bp.Parts[i].Class;
                if (u >= 0 && first[u] < 0 && (c == PartClass.Wall || c == PartClass.Facility)) first[u] = i;   // 挂在这一栋的墙体或设施那块上（不挂在武器上）
            }
            var inner = new List<BuildingLevel>(bp.Inner);
            var levels = NativeLevels.For(zone, baked, bp.Parts.Length, null, null);
            for (int u = 0; u < first.Length; u++)
            {
                var unit = baked.Units[u];
                if (first[u] < 0 || unit.IsCommand) continue;
                bool wall = unit.Class == PartClass.Wall;
                inner.Add(new BuildingLevel { Part = first[u], Entry = wall ? InnerEntry.WallPanel : InnerEntry.HiddenDoor, Level = levels[u] });
            }
            return new Blueprint { Name = bp.Name, Version = bp.Version, Parts = bp.Parts, Inner = inner.ToArray(), Furniture = bp.Furniture };
        }

        /// <summary>土著的一排墙：三段墙，墙顶上一门火炮、两门激光炮（占位的样子和数量）。</summary>
        static Blueprint ArmedRow()
        {
            var row = Blueprint.Parse(Row); var parts = new List<BlueprintPart>(row.Parts);
            var kinds = new[] { VehicleKind.Cannon, VehicleKind.Laser, VehicleKind.Laser };
            for (int k = 0; k < kinds.Length; k++)
            {
                var arm = kinds[k] == VehicleKind.Cannon ? new Vec3(0.5f, 0.25f, 0.2f) : new Vec3(0.3f, 0.2f, 0.2f);
                parts.Add(new BlueprintPart { Class = PartClass.Vehicle, Vehicle = kinds[k], Group = -1, Pos = new Vec3(-8f + 8f * k, 6f + arm.Y, 0f), Half = arm });
            }
            return new Blueprint { Name = "colony-armed-row", Version = row.Version, Parts = parts.ToArray() };
        }

        static Blueprint Put(Blueprint current, string piece, float x, float z, MatchRuleSet rules, Terrain ground)
        {
            var r = ZoneFort.Place(current, Blueprint.Parse(piece), x, z, 0, false, rules, ground);
            if (!r.Valid) throw new InvalidOperationException("colony placeholder fortress: a piece does not fit at (" + x + ", " + z + "): " + string.Join("; ", r.Problems.ToArray()));
            return r.Result;
        }
    }
}
