// 堡垒在地形里的那一半（PVE-07、08；统一架构 A2、A3，ARC-R39 至 R46）：堡垒是一份蓝图（Blueprints.Fort）定型出来的方块体，
// 移动、视线、弹道、寻路走的都是方块体那一条路（TerrainSolids.cs）。建筑单位有两类：围墙按“连在一起算一栋”分成几栋外墙
//（现在的方墙被四个门断成四个拐角，所以是四栋）；功能设施每个自己一栋（ARC-R39）。外墙与功能设施是同一种东西、走同一段代码，只差一个类别。
// 一栋建筑被打到 0 就整栋变成废墟：它的方块体拿掉，不再挡路、挡弹道（ARC-R41）。
// 土著先拆外墙，外墙全部拆完才打功能设施（ARC-R43）：见 FortSiegeMask。
// 耐久不在这里：每栋建筑是模拟里的一个实体（单位 fortress-building），走同一条伤害管线；地形只管“哪几栋还在”。
// 服务器与客户端用同一段代码按规则集放置，之后只同步“还在的建筑”这一个位掩码。
using System;

namespace StarStaker.Sim
{
    public sealed partial class Terrain
    {
        public bool HasFort;
        public Vec2 FortCentre;        // 围墙外包范围的中心（PVE-07）
        public float FortHalf;         // 围墙外沿到中心的距离
        public float FortBase;         // 墙脚的高度（围墙范围内的地面整平到这个高度）
        public float FortTop;          // 墙顶的高度
        public Baked Fort;             // 堡垒的蓝图定型的结果：方块体与一栋一栋的建筑（外墙、功能设施）
        public const int MaxFortBuildings = 250; // 技术上的顶（TPL-R25 建筑数量没有上限；TPL-R26 留一个玩家实际碰不到的顶）：联网时栋数用一个字节发，BuildingSet 装得下 256 栋
        public int FortBuildings { get { return Fort == null ? 0 : Fort.Units.Length; } }
        public BuildingSet FortBuildingMask;       // 还在的建筑：第 k 位对应第 k 栋
        public BuildingSet FortWallBits;           // 哪几栋是外墙（其余是功能设施）；由蓝图决定，不变
        public BuildingSet FortDefenderBits;       // 哪几栋归守方玩家；其余归土著（Pve.Fort.NativeParts，TPL-R55）。别的对局是全部
        public bool FortBuildingIsNative(int b) { return (uint)b < (uint)FortBuildings && !FortDefenderBits.Has(b); }
        /// <summary>
        /// 守方自己的第一座还立着（不是废墟）的 kind 设施是哪一栋；没有返回 -1。没电、被渗透的也算立着。留下来的机器人、车停在它旁边，车位、展示位在它门口
        /// （土著的不算，TPL-R58）。模拟（ZoneKeep）和客户端（FortParking.Find）用的是这同一段。
        /// </summary>
        public int StandingFacility(FacilityKind kind)
        {
            if (!HasFort) return -1;
            for (int b = 0; b < Fort.Units.Length; b++) if (Fort.Units[b].Kind == kind && FortBuildingAlive(b) && !FortBuildingIsNative(b)) return b;
            return -1;
        }
        public bool FortBuildingAlive(int b) { return FortBuildingMask.Has(b); }

        // ---- 门（ARC-R305、R307）：堡垒蓝图里的门零件，第 k 扇是 FortDoorPart[k] 号零件。开着的门不挡路、不挡弹道；关着的就是一块墙 ----
        public const int MaxFortDoors = 32;     // “开着的门”是一个 32 位的位掩码
        public int[] FortDoorPart = new int[0];
        public int FortDoorOpen;                // 开着的门：第 k 位对应第 k 扇
        /// <summary>每个浮空组此刻抬了多高（米；没有浮空组是空的）。</summary>
        public float[] FortLift = new float[0];
        public bool FortDoorIsOpen(int k) { return (FortDoorOpen & (1 << k)) != 0; }
        /// <summary>寻路用的方块体：不算门（门开着、关着寻路都当能走：己方单位走到门口门就开；敌人走到门口门是关的，就去打墙）。没有堡垒时为 null，寻路用 Solids。</summary>
        public SolidSet NavSolids;

        /// <summary>哪几扇门开着（模拟每个 tick 定，客户端按快照里带的设）。变了才重建方块体；不动 Version（不重发地形、不重建寻路，寻路本来就不算门）。</summary>
        public void SetFortDoors(int mask)
        {
            if (mask == FortDoorOpen) return;
            FortDoorOpen = mask;
            RebuildFortSolids();
        }

        /// <summary>第 i 块方块体此刻挡不挡（还在的建筑里的、不是开着的门）。</summary>
        bool FortSolidStands(int i, bool forNav)
        {
            if (!FortBuildingAlive(Fort.UnitOfSolid[i])) return false;
            if (FortFloatGone(i)) return false;                       // 被单独打掉的浮空组件（ARC-R409）
            if (forNav && !FortSolidOnTheGround(i)) return false;     // 浮在空中的那一组底下是空地（ARC-R398）
            if (Fort.Parts == null || Fort.Parts[i].Class != PartClass.Door) return true;
            if (forNav) return false;
            int k = Array.IndexOf(FortDoorPart, i);
            return k < 0 || !FortDoorIsOpen(k);
        }

        void RebuildFortSolids()
        {
            var stand = new System.Collections.Generic.List<Solid>(); var nav = new System.Collections.Generic.List<Solid>();
            for (int i = 0; i < Fort.Solids.Items.Length; i++)
            {
                // 功能设施（指挥室 ARC-R370，其余 ARC-R358）：挡人的是它的壳（四面墙、屋顶，朝外一面留着大门）和屋里的摆设（STN-R129）；寻路仍当它是实心的一块（土著进不去，不往里找路）
                if (FortSolidStands(i, false)) { if (FortRoomOfPart[i] >= 0) { stand.AddRange(FortRooms[FortRoomOfPart[i]].Shell); stand.AddRange(FortRooms[FortRoomOfPart[i]].Blocks); } else stand.Add(Fort.Solids.Items[i]); }
                if (FortSolidStands(i, true)) nav.Add(Fort.Solids.Items[i]);
            }
            Solids = new SolidSet(stand.ToArray()); NavSolids = new SolidSet(nav.ToArray());
        }
        public bool FortBuildingIsWall(int b) { return FortWallBits.Has(b); }
        /// <summary>土著与机器人此刻可以去拆的建筑（ARC-R43）：还有外墙就只有外墙；外墙全部拆完之后才是功能设施。</summary>
        /// 只算归守方玩家的（土著不拆自己的，TPL-R55）。
        public BuildingSet FortSiegeMask { get { var mine = FortBuildingMask & FortDefenderBits; var walls = mine & FortWallBits; return !walls.IsEmpty ? walls : mine; } }

        /// <summary>
        /// 在 centre 处放一座堡垒：整平地面，清掉范围里的天然障碍，把围墙的蓝图定型在这里，全部外墙都在。
        /// 模拟与客户端在生成地形之后各调一次，结果逐位相同。
        /// </summary>
        public void PlaceFortress(Vec2 centre, FortRules f)
        {
            centre = new Vec2((float)Math.Round(centre.X), (float)Math.Round(centre.Z)); // 中心落在格子的交点上
            var bp = Blueprints.Fort(f);
            int half = Math.Max((int)f.HalfSize, (int)Math.Ceiling(ZoneFort.Reach(bp) - 1e-3f));   // 玩家搭得比内置那一座大（STN-R126.1）：整平、清障碍按它占的那一块
            if (centre.X - half < 1 || centre.Z - half < 1 || centre.X + half > N - 1 || centre.Z + half > N - 1)
                throw new InvalidOperationException("a fortress of half-size " + half + " m does not fit at (" + centre.X + ", " + centre.Z + ") on a " + Size + " m map");
            if (Solids != null) throw new InvalidOperationException("this terrain already has solids; a fortress and a solid level on the same map are not supported yet");
            HasFort = true; FortCentre = centre; FortHalf = half;
            FortBase = FieldHeight(centre.X, centre.Z);
            FortTop = FortBase + f.WallHeight;
            if (H != null)
            {
                float inner = half + f.FlattenMargin;
                for (int vz = 0; vz <= HN; vz++)
                    for (int vx = 0; vx <= HN; vx++)
                    {
                        float d = Math.Max(Math.Abs(vx * Cell - centre.X), Math.Abs(vz * Cell - centre.Z));
                        if (d >= inner + f.FlattenBlend) continue;
                        int v = vz * (HN + 1) + vx;
                        H[v] = d <= inner ? FortBase : FortBase + (H[v] - FortBase) * ((d - inner) / f.FlattenBlend);
                    }
            }
            int cx0 = (int)centre.X, cz0 = (int)centre.Z;
            // 围墙与整平范围内原有的天然障碍（遗迹的残墙）清掉：堡垒建在清出来的空地上，四个门不会被堵住。画面用的障碍清单同样裁掉这一块
            int clear = half + (int)f.FlattenMargin;
            for (int dz = -clear; dz < clear; dz++)
                for (int dx = -clear; dx < clear; dx++)
                {
                    int c = (cz0 + dz) * N + cx0 + dx;
                    if ((uint)(cx0 + dx) < (uint)N && (uint)(cz0 + dz) < (uint)N && (solid[c] == 1 || solid[c] == 3)) solid[c] = 0;
                }
            Obstacles = ClipObstacles(Obstacles, cx0 - clear, cz0 - clear, cx0 + clear, cz0 + clear);
            AdoptFort(Bake.Run(bp, new Vec3(centre.X, FortBase, centre.Z)), f);
        }

        /// <summary>
        /// 放产区里立着的那一座（ZoneFort，ARC-R316）：蓝图的坐标就是产区里的位置、高度是绝对的，原样定型；不整平地形，只清掉每块零件底下原有的天然障碍。
        /// FortCentre、FortHalf 取它的外包范围（土著围攻、信标、换装范围都按它）。
        /// </summary>
        public void PlaceZoneFortress(Blueprint bp, FortRules f)
        {
            if (Solids != null) throw new InvalidOperationException("this terrain already has solids; a fortress and a solid level on the same map are not supported yet");
            var baked = Bake.Run(bp, new Vec3(0f, 0f, 0f));
            ZoneFort.Extent(baked, out FortCentre, out FortHalf);
            HasFort = true;
            FortBase = FieldHeight(FortCentre.X, FortCentre.Z);
            FortTop = float.MinValue;
            foreach (var b in baked.Solids.Items)
            {
                FortTop = Math.Max(FortTop, b.Max.Y);
                int x0 = (int)Math.Floor(b.Min.X) - 1, z0 = (int)Math.Floor(b.Min.Z) - 1, x1 = (int)Math.Ceiling(b.Max.X) + 1, z1 = (int)Math.Ceiling(b.Max.Z) + 1;
                for (int z = z0; z < z1; z++)
                    for (int x = x0; x < x1; x++)
                        if ((uint)x < (uint)N && (uint)z < (uint)N && (solid[z * N + x] == 1 || solid[z * N + x] == 3)) solid[z * N + x] = 0;
                Obstacles = ClipObstacles(Obstacles, x0, z0, x1, z1);
            }
            AdoptFort(baked, f);
        }

        /// <summary>
        /// 产区里还没有堡垒（ARC-R320）：HasFort 为 false，没有一栋建筑。FortCentre 是出生点、FortHalf 为 0：土著仍朝这里来，没有建筑可拆就打人（ARC-R322 时间到算失败）。
        /// Fort 是一份空的定型结果（不是 null），按建筑循环的地方都走零次。
        /// </summary>
        public void PlaceNoFortress(Vec2 spawn)
        {
            HasFort = false; FortCentre = spawn; FortHalf = 0f;
            FortBase = FieldHeight(spawn.X, spawn.Z); FortTop = FortBase;
            Fort = new Baked { Solids = new SolidSet(new Solid[0]), Units = new BuildingUnit[0], UnitOfSolid = new int[0], Parts = new BlueprintPart[0], Origin = new Vec3(spawn.X, FortBase, spawn.Z) };
            FortWallBits = BuildingSet.None; FortDefenderBits = BuildingSet.None; FortDoorPart = new int[0]; FortDoorOpen = 0; FortBuildingMask = BuildingSet.None;
            ClearFortRooms();
        }

        /// <summary>
        /// 对局里当场建造（TPL-R15，FortBuild.cs）：产区里立着的那一座换成 bp（null：一栋都没有了）。原来那一座的方块体、屋子都撤掉再照新的放；
        /// 每栋开局的血在 f.StartHealth。Version 递增（寻路失效）。底下清掉的天然障碍不会回来。
        /// </summary>
        public void ReplaceZoneFortress(Blueprint bp, FortRules f)
        {
            Solids = null; NavSolids = null;
            if (bp == null) { PlaceNoFortress(Spawn); Version++; }
            else PlaceZoneFortress(bp, f);
        }

        /// <summary>定型好的堡垒交给地形：哪几栋是外墙、门、全部建筑都在。两种放法（PlaceFortress、PlaceZoneFortress）共用。</summary>
        void AdoptFort(Baked baked, FortRules f)
        {
            Fort = baked;
            if (Fort.Units.Length > MaxFortBuildings) throw new InvalidOperationException("the fortress has " + Fort.Units.Length + " buildings; a fortress holds at most " + MaxFortBuildings);
            // 归属（TPL-R55）：用到前 NativeParts 块零件的建筑归土著。玩家建的不许和土著的连成一栋（BuiltFort.Check），所以一栋不会两边都有
            if (f.NativeParts < 0 || f.NativeParts > Fort.Parts.Length) throw new ArgumentException("Pve.Fort.NativeParts is " + f.NativeParts + "; the fortress has " + Fort.Parts.Length + " parts");
            FortDefenderBits = BuildingSet.First(Fort.Units.Length);
            for (int i = 0; i < f.NativeParts; i++) FortDefenderBits = FortDefenderBits.Without(Fort.UnitOfSolid[i]);
            InitFortFloat(f);   // 空中堡垒（ARC-R398、R399）：浮空组开局浮在固定的高度；之后的坠落与升回在 FortFloat.cs
            PlaceFortRooms(f.Command);   // 每座功能设施的壳，指挥室室内几处的位置（ARC-R370、R358）：下面重建方块体时用
            FortWallBits = BuildingSet.None;
            for (int b = 0; b < Fort.Units.Length; b++) if (Fort.Units[b].Class == PartClass.Wall) FortWallBits = FortWallBits.With(b);
            var doors = new System.Collections.Generic.List<int>();
            for (int i = 0; i < Fort.Parts.Length; i++) if (Fort.Parts[i].Class == PartClass.Door) doors.Add(i);
            if (doors.Count > MaxFortDoors) throw new InvalidOperationException("the fortress has " + doors.Count + " doors; the 'doors open' mask holds " + MaxFortDoors);
            FortDoorPart = doors.ToArray(); FortDoorOpen = 0;   // 一开始都关着
            // 上一局打成废墟、还没修的（ARC-R324，Pve.Fort.StartHealth）：这一局一开始就是废墟。放在场地这里定（服务器、客户端造场地是同一个函数）：
            // PvE 和游历（STN-R43）都按它开局，运输船落在哪（港口是废墟就落空地，STN-R40）也看得到
            FortStartHealth = f.StartHealth.Length == 0 ? null : Simulation.ParseFloats(f.StartHealth, "Pve.Fort.StartHealth");
            int n = Fort.Units.Length; var mask = BuildingSet.First(n);
            if (FortStartHealth != null)
            {
                if (FortStartHealth.Length != n) throw new ArgumentException("Pve.Fort.StartHealth lists " + FortStartHealth.Length + " buildings; the fortress has " + n);
                for (int k = 0; k < n; k++)
                {
                    if (FortStartHealth[k] < 0f || FortStartHealth[k] > 1f) throw new ArgumentException("Pve.Fort.StartHealth: building " + k + " is at " + FortStartHealth[k] + "; health is 0 to 1");
                    if (FortStartHealth[k] <= 0f) mask = mask.Without(k);
                }
            }
            FortBuildingMask = mask; RebuildFortSolids(); Version++;   // 新放的一座：一定重建（不走 SetFortBuildings 的“没变就不动”）
        }
        /// <summary>每栋建筑开局的耐久（0 到 1；null 是全满）。</summary>
        public float[] FortStartHealth;

        /// <summary>把障碍清单里落在方框（x0,z0）到（x1,z1）里的部分裁掉：与方框相交的长方体换成它在方框外面的几块。</summary>
        static Obstacle[] ClipObstacles(Obstacle[] list, float x0, float z0, float x1, float z1)
        {
            var kept = new System.Collections.Generic.List<Obstacle>(list.Length);
            foreach (var o in list)
            {
                if (o.MaxX <= x0 || o.MinX >= x1 || o.MaxZ <= z0 || o.MinZ >= z1) { kept.Add(o); continue; }
                Obstacle piece;
                if (o.MinX < x0) { piece = o; piece.MaxX = x0; kept.Add(piece); }
                if (o.MaxX > x1) { piece = o; piece.MinX = x1; kept.Add(piece); }
                float ix0 = Math.Max(o.MinX, x0), ix1 = Math.Min(o.MaxX, x1);
                if (o.MinZ < z0) { piece = o; piece.MinX = ix0; piece.MaxX = ix1; piece.MaxZ = z0; kept.Add(piece); }
                if (o.MaxZ > z1) { piece = o; piece.MinX = ix0; piece.MaxX = ix1; piece.MinZ = z1; kept.Add(piece); }
            }
            return kept.ToArray();
        }

        /// <summary>哪几栋外墙还在。变了才重建方块体，并让 Version 递增（寻路失效，宿主重发）。</summary>
        public void SetFortBuildings(BuildingSet mask)
        {
            if (mask == FortBuildingMask) return;
            FortBuildingMask = mask;
            RebuildFortSolids();
            Version++;
        }

        /// <summary>
        /// 第 b 栋的入口（ARC-R210）：从堡垒中心朝这栋的中心看过去，在这栋外包范围的那一面外面 gap 米（占位，建筑编辑器做好以后由建造者摆）。
        /// 外墙的入口在墙外；墙里面的功能设施的入口在它朝外的那一面，也就是院子里。服务器（Simulation.FortEntrance）与客户端（画入口）都用它。
        /// </summary>
        public Vec2 FortEntrance(int b, float gap)
        {
            int aloft;
            if (FortBuildingAloft(b, out aloft))   // 浮在空中的、粘着浮空组件的外墙：入口在它的光柱地面那一头（ARC-R411、R419；有几件就有几处，这里给第一处）
                for (int k = 0; k < FortFloatPart.Length; k++) if (Fort.UnitOfSolid[FortFloatPart[k]] == b && (FortFloatsGone & (1 << k)) == 0) return FortColumnBase(k);
            var u = Fort.Units[b];
            Vec2 c = u.Centre;
            Vec2 d = c - FortCentre;
            float len = (float)Math.Sqrt(d.X * d.X + d.Z * d.Z);
            d = len > 1e-4f ? new Vec2(d.X / len, d.Z / len) : new Vec2(0f, 1f);
            float hx = (u.Max.X - u.Min.X) * 0.5f, hz = (u.Max.Z - u.Min.Z) * 0.5f;
            float t = Math.Min(Math.Abs(d.X) > 1e-4f ? hx / Math.Abs(d.X) : float.MaxValue, Math.Abs(d.Z) > 1e-4f ? hz / Math.Abs(d.Z) : float.MaxValue);
            return c + d * (t + gap);
        }

        /// <summary>第 wall 栋外墙的位置：它的外包范围离堡垒中心最远的那一角，再往外 outside 米（画面、“最薄弱的一栋”的进攻点用）。</summary>
        public Vec2 FortBuildingCorner(int wall, float outside)
        {
            var u = Fort.Units[wall];
            float x = Math.Abs(u.Max.X - FortCentre.X) >= Math.Abs(u.Min.X - FortCentre.X) ? u.Max.X + outside : u.Min.X - outside;
            float z = Math.Abs(u.Max.Z - FortCentre.Z) >= Math.Abs(u.Min.Z - FortCentre.Z) ? u.Max.Z + outside : u.Min.Z - outside;
            return new Vec2(x, z);
        }

        /// <summary>
        /// 离 p 最近、此刻可以去拆的建筑（FortSiegeMask：先外墙、后功能设施，ARC-R43；水平距离量到墙体上最近的一点），不超过 range。
        /// 找到时 point 是墙体上的那一点。only 不小于 0：只找第 only 栋（4 级文明起集中打最薄弱的一栋）。返回建筑的编号；没有返回 -1。
        /// </summary>
        public int NearestSiegeBuilding(Vec2 p, float range, int only, out Vec2 point) { return NearestBuilding(p, range, FortSiegeMask, only, out point); }

        /// <summary>离 p 最近的一栋建筑，只在 among 这几栋里找。</summary>
        int NearestBuilding(Vec2 p, float range, BuildingSet among, int only, out Vec2 point)
        {
            point = p;
            if (!HasFort || among.IsEmpty) return -1;
            float reach = FortHalf + range;
            if (Math.Abs(p.X - FortCentre.X) > reach || Math.Abs(p.Z - FortCentre.Z) > reach) return -1;
            float best = range * range; int bw = -1;
            for (int i = 0; i < Fort.Solids.Items.Length; i++)
            {
                int w = Fort.UnitOfSolid[i];
                if (!among.Has(w) || (only >= 0 && w != only)) continue;
                var s = Fort.Solids.Items[i];
                // 墙体上离 p 最近的一点：换到墙自己的坐标里夹到它的范围内，再换回来（墙是竖直的，所以只看水平的两条轴）
                Vec3 l = s.ToLocal(new Vec3(p.X, s.Centre.Y, p.Z));
                Vec3 c = s.Centre + s.AxisX * Math.Max(-s.Half.X, Math.Min(s.Half.X, l.X)) + s.AxisZ * Math.Max(-s.Half.Z, Math.Min(s.Half.Z, l.Z));
                float dx = c.X - p.X, dz = c.Z - p.Z, d = dx * dx + dz * dz;
                if (d < best) { best = d; bw = w; point = new Vec2(c.X, c.Z); }
            }
            return bw;
        }

        /// <summary>占着堡垒中心某一侧（东或西、南或北）那个拐角的是第几栋外墙；那一侧没有外墙返回 -1。只对“每个拐角一栋”的围墙有意义（测试与画面用）。</summary>
        public int FortBuildingAt(bool east, bool north)
        {
            for (int w = 0; w < FortBuildings; w++)
            {
                Vec2 c = Fort.Units[w].Centre;
                if (FortBuildingIsWall(w) && c.X >= FortCentre.X == east && c.Z >= FortCentre.Z == north) return w;
            }
            return -1;
        }

        /// <summary>第 b 栋建筑在竖直方向的中点（朝它射击时瞄的高度）。</summary>
        public float FortBuildingAimHeight(int b) { return (Fort.Units[b].Min.Y + Fort.Units[b].Max.Y) * 0.5f; }

        /// <summary>一小段弹道（a 到 b）撞上了哪一栋外墙；没有撞上返回 -1。</summary>
        public int FortBuildingHit(Vec2 a, float ay, Vec2 b, float by) { int i = FortSolidHit(a, ay, b, by); return i < 0 ? -1 : Fort.UnitOfSolid[i]; }

        /// <summary>在 p、高度 y 炸开、半径 radius 的一次爆炸碰到了哪几栋外墙（EQP-70）：返回哪几栋。爆炸中心到墙体最近的一点不超过 radius 就算碰到。</summary>
        public BuildingSet FortBuildingsInBlast(Vec2 p, float y, float radius)
        {
            if (!HasFort || FortBuildingMask.IsEmpty) return BuildingSet.None;
            float reach = FortHalf + radius + 1f;
            if (Math.Abs(p.X - FortCentre.X) > reach || Math.Abs(p.Z - FortCentre.Z) > reach) return BuildingSet.None;
            var mask = BuildingSet.None; float r2 = radius * radius; var at = new Vec3(p.X, y, p.Z);
            for (int i = 0; i < Fort.Solids.Items.Length; i++)
                if (FortBuildingAlive(Fort.UnitOfSolid[i]) && Fort.Solids.Items[i].DistSq(at) <= r2) mask = mask.With(Fort.UnitOfSolid[i]);
            return mask;
        }

        /// <summary>p 周围 dist 以内有没有墙（堡垒的墙、残墙、石桥、掩体都算）：飓风来时“躲好了”的判断（PVE-09）。</summary>
        public bool NearWall(Vec2 p, float dist)
        {
            if (HasFort && !FortBuildingMask.IsEmpty)
            {
                Vec2 at;
                if (NearestBuilding(p, dist, FortBuildingMask, -1, out at) >= 0) return true;
            }
            int x0 = (int)Math.Floor(p.X - dist), x1 = (int)Math.Floor(p.X + dist), z0 = (int)Math.Floor(p.Z - dist), z1 = (int)Math.Floor(p.Z + dist);
            for (int cz = z0; cz <= z1; cz++)
                for (int cx = x0; cx <= x1; cx++)
                {
                    if ((uint)cx >= (uint)N || (uint)cz >= (uint)N) continue;
                    int k = solid[cz * N + cx];
                    if (k != 0 && k != 2) return true;
                }
            return false;
        }
    }
}
