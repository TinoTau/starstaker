// 地形：运输船落在产区的哪里（V0.27.5 第十七节，STN-R33、R35；NPC-28、29、34，WLD-52）。
// 有港口（一座带斜坡的高台，STN-R40）落在高台上；没有港口、港口被毁落在堡垒外面的空地上；堡垒把产区占满了又没有港口，落在产区边上那片沼泽或森林里。
// 服务器和客户端造场地走的是同一个函数（LoadZone），所以两边算出来的落点一样，不用下发。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    /// <summary>一艘停着的运输船：在哪、船身朝哪（弧度）、停的是哪一种地方。</summary>
    public struct ShipSpot
    {
        public Vec2 Pos; public float Yaw; public ShipLandingKind Kind;
        /// <summary>下船的地方：船身旁边一步（跟着船转）。</summary>
        public Vec2 Doorstep { get { float d = ZoneFort.ShipHalfWide + 2f; return new Vec2(Pos.X - (float)Math.Sin(Yaw) * d, Pos.Z + (float)Math.Cos(Yaw) * d); } }
        /// <summary>p 在不在船边（走到这里按 G 上船）。</summary>
        public bool Near(Vec2 p) { return Kind != ShipLandingKind.None && ZoneFort.AtShip(p, Pos, Yaw); }
    }

    /// <summary>
    /// 场地上的一块安全区，归一方：一个圆（At、Radius），或者一个长方形（At 是中心，HalfX、HalfZ 是半边长；Radius 为 0）。
    /// Ruin 不是 -1：堡垒的那一栋成了废墟以后才有（产区 PvP 守方的指挥室废墟，TPL-R82）。
    /// </summary>
    public struct SafeRing
    {
        public Vec2 At; public float Radius, HalfX, HalfZ; public int Faction, Ruin;
        public bool Contains(Vec2 p) { return Overlaps(p.X, p.Z, 0f); }
        /// <summary>半径 r 的身体站在 (x, z) 碰不碰得到它。</summary>
        public bool Overlaps(float x, float z, float r)
        {
            float dx = x - At.X, dz = z - At.Z;
            if (Radius > 0f) return dx * dx + dz * dz <= (Radius + r) * (Radius + r);
            return Math.Abs(dx) < HalfX + r && Math.Abs(dz) < HalfZ + r;
        }
    }

    /// <summary>运输船落在了哪一种地方。</summary>
    public enum ShipLandingKind : byte { None = 0, Port = 1, OpenGround = 2, Wild = 3 }

    public sealed partial class Terrain
    {
        /// <summary>运输船停在哪（船身中心）、是哪一种落点；不是坐船来的玩法是 None。</summary>
        public Vec2 ShipLanding; public ShipLandingKind ShipLandingKind;
        /// <summary>
        /// 场地自己带的安全区，各归一方：占领局运输船周围的那一圈（TPL-R23）；产区 PvP 进攻方船边的几个复活点、守方的指挥室废墟（TPL-R80 至 R82）。
        /// 和规则集里的安全区（八角笼的红门、蓝门）是同一套规矩（PlayerMotor.InsideOwnSafeZone、Blocked）：入场、复活后在里面无敌，时限 SafeInvulnSec，
        /// 走出去或按攻击就没有了；对方玩家走不进来（TPL-R81“都按安全区域的规则进行复活”）。
        /// </summary>
        public SafeRing[] SafeRings = new SafeRing[0];
        /// <summary>
        /// 产区 PvP 进了决战：安全区失效（TPL-R99“决战开始后安全区失效”）——场地带的那几圈都撤掉（对方走得进来、里面的人不再无敌），走出指挥室也不再给无敌。
        /// 服务器在决战开始那一步调；客户端收到“决战开始了”时对自己那份地形调同一个函数，人的运动两端算的才一样。
        /// </summary>
        public bool SafeZonesEnded;
        public void EndSafeZones() { SafeZonesEnded = true; SafeRings = new SafeRing[0]; }
        /// <summary>第 k 块此刻有没有（等某一栋成了废墟才有的，那一栋还立着时没有）。</summary>
        public bool SafeRingOn(int k) { return SafeRings[k].Ruin < 0 || !FortBuildingAlive(SafeRings[k].Ruin); }
        /// <summary>f 方的运输船停在哪：对称地貌上每方一艘（ShipSpots，SquadGround.cs）；别的对局全场一艘，在 ShipLanding。</summary>
        public Vec2 ShipSpotOf(int f) { return f >= 0 && f < ShipSpots.Length ? ShipSpots[f] : ShipLanding; }
        /// <summary>船身朝哪（弧度；落在港口上时跟着高台转，别处是 0）。</summary>
        public float ShipYaw;
        /// <summary>p 在不在自动定的那艘船边（没挑落点的人的船）。挑了落点的人看 SpotFor(...).Near。</summary>
        public bool AtShip(Vec2 p) { return SpotFor(default(Vec2), false).Near(p); }

        /// <summary>港口那一间（FortRooms 里的编号）；没有港口、港口那栋已经被毁是 -1。有几座时是编号最小的一座。</summary>
        public int PortRoom
        {
            get
            {
                for (int k = 0; k < FortRooms.Length; k++) if (FortRooms[k].Kind == FacilityKind.Port && FortBuildingAlive(FortRooms[k].Building)) return k;
                return -1;
            }
        }

        /// <summary>这一点在不在港口的高台上（台面或斜坡上；从港口也能上船走，STN-R35）。</summary>
        public bool AtPort(int room, Vec2 p, float y)
        {
            int k = PortRoom;
            return k >= 0 && room == MainRoom && FortRooms[k].OnDeck(p, y, ZoneFort.PortDeckHeight + 0.5f);   // 斜坡脚比台面低一整个台面的高度
        }

        /// <summary>
        /// 某一个玩家的船停在哪（STN-R51：两个玩家落在同一个产区还在同一场游历里，各有各的船，只看得到自己的）。
        /// 没挑落点（picked 为 false）、挑的是港口的台面、或者挑的地方落不了：照这个产区自动定的那一处（港口、堡垒外空地、沼泽森林）；
        /// 挑的是空地、整艘船放得下：就停在那。服务器定他出现在哪、客户端画他自己的船，用的是这同一个函数。
        /// </summary>
        public ShipSpot SpotFor(Vec2 pick, bool picked)
        {
            if (picked && LandingAt(pick) == ShipLandingKind.OpenGround) return new ShipSpot { Pos = pick, Yaw = 0f, Kind = ShipLandingKind.OpenGround };
            return new ShipSpot { Pos = ShipLanding, Yaw = ShipYaw, Kind = ShipLandingKind };
        }

        /// <summary>
        /// 玩家开着船想落在 p（STN-R49）：p 在港口的台面上 → 落在港口；整艘船在 p 放得下 → 落在这块空地；都不是 → None（这里落不了）。
        /// 客户端低空飞行时用它标“能不能落”，服务器定落点用的是同一个函数。
        /// </summary>
        public ShipLandingKind LandingAt(Vec2 p)
        {
            int port = PortRoom;
            if (port >= 0 && FortRooms[port].OverDeck(p)) return ShipLandingKind.Port;
            return ShipFits(p) ? ShipLandingKind.OpenGround : ShipLandingKind.None;
        }

        /// <summary>
        /// 测试开关用（start-land.txt，STN-R79）：p 落不了整艘船时，在它周围由近到远找最近的一处放得下的空地（每圈 2 米、16 个方向，最远 reach 米）；找不到还是 p。
        /// 玩家自己挑落点不走这里（STN-R50：挑的地方落不了就照自动的）。服务器（带 --test-data、地址里有 landnear=1）和编辑器里的客户端各算一遍，同一个函数。
        /// </summary>
        public Vec2 NearestLanding(Vec2 p, float reach)
        {
            if (LandingAt(p) == ShipLandingKind.OpenGround) return p;
            for (float d = 2f; d <= reach; d += 2f)
                for (int k = 0; k < 16; k++)
                {
                    double a = 6.283185307179586 * k / 16;
                    var q = new Vec2(p.X + (float)Math.Cos(a) * d, p.Z + (float)Math.Sin(a) * d);
                    if (ShipFits(q)) return q;
                }
            return p;
        }
        public const float TestLandingReach = 80f;

        /// <summary>整艘船停在 p 放不放得下：在地图里面、不在水里、不压着堡垒的任何零件和天然障碍、不在设施屋占的地上（下船的那一步也要空着）。</summary>
        bool ShipFits(Vec2 p)
        {
            float r = ZoneFort.ShipHalfLong, margin = r + 2f;
            if (p.X < margin || p.Z < margin || p.X > Size - margin || p.Z > Size - margin) return false;
            for (float dx = -r; dx <= r; dx += r * 0.5f)
                for (float dz = -ZoneFort.ShipHalfWide - 2f; dz <= ZoneFort.ShipHalfWide + 2f; dz += ZoneFort.ShipHalfWide + 2f)
                {
                    var q = new Vec2(p.X + dx, p.Z + dz);
                    if (WaterLevel != NoWater && FieldHeight(q.X, q.Z) < WaterLevel) return false;
                    if (CircleBlocked(MainRoom, q.X, q.Z, 1.5f)) return false;
                    for (int k = 0; k < FortRooms.Length; k++) if (FortRooms[k].Touches(q, 1.5f)) return false;
                }
            return true;
        }

        /// <summary>
        /// 定下运输船的落点（造完场地、放完堡垒之后调）：
        /// 一、有港口、台面停得下：落在高台的台面上（STN-R40；NPC-28：港口是主人和访客共用的）；港口被毁不算（旧蓝图里的小港口读进来时已经更新成高台，STN-R41）；
        /// 二、堡垒外面的空地：外包范围外 LandingGap 处，东、北、西、南依次试，每个方向再往外退两次（NPC-29），试中的离建筑不远就落在那里；
        ///    不然（分散的据点把外包范围撑大了、那几处都落不了）落在离建筑最近的空地（LandNearFort；用户 2026-12-22：整座堡垒就是一个）；没有堡垒就在这张地图的出生点；
        /// 三、都放不下（产区建满了）：产区边上那片不能建设的沼泽或森林的正中（NPC-34、WLD-52）。
        /// </summary>
        public void PlaceShip(MatchRuleSet rules)
        {
            ShipLanding = Spawn; ShipLandingKind = ShipLandingKind.None;
            if (!rules.ArriveByShip) return;
            ShipYaw = 0f;
            float x0, z0, x1, z1; ZoneFort.LandingPatch(rules, out x0, out z0, out x1, out z1);
            if (rules.Pve.Pvp)
            {
                // 产区 PvP：进攻方的船强行着陆在进攻方落点（WLD-52、57）——那块长方形的正中；正中放不下（水、天然障碍）就在长方形里找离正中最近、放得下的一处
                if (rules.Pve.PvpTestLandingDist > 0f && HasFort)
                {
                    // 测试用的落点（Pve.PvpTestLandingDist）：堡垒西边外墙外那么远，往外一圈圈找放得下的一处
                    Vec2 want = new Vec2(FortCentre.X - FortHalf - rules.Pve.PvpTestLandingDist, FortCentre.Z);
                    for (float r = 0f; r <= 40f; r += 4f)
                        for (float dx = -r; dx <= r; dx += 4f)
                            for (float dz = -r; dz <= r; dz += 4f)
                            {
                                if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                                var p = new Vec2(want.X + dx, want.Z + dz);
                                if (p.X < FortCentre.X - FortHalf - ZoneFort.ShipHalfLong - 8f && ShipFits(p)) { ShipLanding = p; ShipLandingKind = ShipLandingKind.Wild; return; }
                            }
                }
                Vec2 mid = new Vec2((x0 + x1) * 0.5f, (z0 + z1) * 0.5f), best = mid; float bestD = float.MaxValue;
                for (float x = x0 + ZoneFort.ShipHalfLong; x <= x1 - ZoneFort.ShipHalfLong; x += 4f)
                    for (float z = z0 + ZoneFort.ShipHalfLong; z <= z1 - ZoneFort.ShipHalfLong; z += 4f)
                    {
                        var p = new Vec2(x, z); float d = Vec2.DistSq(p, mid);
                        if (d < bestD && ShipFits(p)) { bestD = d; best = p; }
                    }
                ShipLanding = best; ShipLandingKind = ShipLandingKind.Wild;
                return;
            }
            int port = PortRoom;
            if (port >= 0)
            {
                // 落在高台的台面正中，船身顺着高台（船头朝斜坡那一头）
                var room = FortRooms[port];
                ShipLanding = room.Point(room.DeckX, 0f); ShipYaw = (float)Math.Atan2(room.Box.AxisX.Z, room.Box.AxisX.X); ShipLandingKind = ShipLandingKind.Port;
                return;
            }
            bool fort = rules.HasFortress && !Forts.IsNone(rules.Pve.Fort.Layout);
            if (!fort && ShipFits(Spawn)) { ShipLanding = Spawn; ShipLandingKind = ShipLandingKind.OpenGround; return; }
            // 堡垒外面的空地：先试外包范围外正东北西南（NPC-29，每个方向再往外退两次）——试中的那一处离建筑不远（一座紧凑的堡垒都是这样）就落在那里；
            // 有分散的据点时外包范围撑得很大，那几处在地图边上、离建筑很远：改落在离建筑最近的空地（STN-R120.4；用户 2026-12-22 08:53：整座堡垒就是一个，不分主基地）
            if (fort)
                for (int back = 0; back < 3; back++)
                    for (int k = 0; k < 4; k++)
                    {
                        float d = FortHalf + ZoneFort.LandingGap + ZoneFort.ShipHalfLong + back * 8f;
                        var p = new Vec2(FortCentre.X + d * LandDirX[k], FortCentre.Z + d * LandDirZ[k]);
                        if (p.X > x0 && p.X < x1 && p.Z > z0 && p.Z < z1) continue;   // 落进了产区边上那片沼泽森林：那不是“堡垒外面的空地”，留给最后一条
                        if (ShipFits(p) && NearestBuilding(p) <= ZoneFort.LandingGap + ZoneFort.ShipHalfLong + NearSlack) { ShipLanding = p; ShipLandingKind = ShipLandingKind.OpenGround; return; }
                    }
            if (fort && LandNearFort(x0, z0, x1, z1)) return;
            ShipLanding = new Vec2((x0 + x1) * 0.5f, (z0 + z1) * 0.5f); ShipLandingKind = ShipLandingKind.Wild;
        }

        /// <summary>
        /// 场地带的安全区，和产区 PvP 双方复活的地方（TPL-R80 至 R82）：
        ///   占领局：船周围一整圈（TPL-R23；只有玩家一方，没有人被挡在外面）。
        ///   产区 PvP 进攻方：船边几个固定复活点，各带一小圈安全区——不是船周围一整圈，船在圈外，守方的近战照样够得着它。
        ///   产区 PvP 守方：指挥室还在就在指挥室里复活（ARC-R350）；被打毁以后，指挥室废墟那块地变成守方的安全区，在那里复活（TPL-R82“没有的话就把指挥室废墟变成安全区域”）；
        ///   蓝图里根本没有指挥室的堡垒：堡垒中心一小圈（TPL-R84 确认）。
        ///   双船：两边都是“坐船来的一方”，都在自己船边的复活点（TPL-R124；第一百四十四节）。
        /// 复活点记在 SquadSpawns 里（每方几个出生点，和小队、双船是同一张表）。个数、距离、半径是占位。
        /// </summary>
        void PlaceSpawnRings(MatchRuleSet rules)
        {
            var p = rules.Pve; var rings = new System.Collections.Generic.List<SafeRing>();
            if (p.Ship && !p.Pvp) rings.Add(new SafeRing { At = ShipLanding, Radius = p.ShipSafeRadius, Faction = p.ShipFaction, Ruin = -1 });
            if (p.Pvp)
            {
                // 坐船来的一方（产区 PvP 的进攻方、双船的两边）：自己船边的几个复活点，各带一小圈安全区。
                // 对称地貌上这几个点是场地摆好的（船朝中场一侧的一段弧，相邻两个之间有掩体，SquadGround.cs）；产区上是绕着船等角度分开的几个
                if (!rules.MirroredGround) SquadSpawns = new Vec2[rules.Factions.Length][];
                foreach (int f in new[] { p.Attackers, p.Defenders })
                {
                    if (!p.HasShip(f)) continue;
                    if (SquadSpawns[f] == null) SquadSpawns[f] = SpawnRing(ShipSpotOf(f), p.PvpShipSpawnRing, p.PvpSpawnPoints);
                    foreach (var at in SquadSpawns[f]) rings.Add(new SafeRing { At = at, Radius = p.PvpSpawnSafeRadius, Faction = f, Ruin = -1 });
                }
                // 有堡垒的一方（产区 PvP 的守方）：指挥室，或它的废墟；蓝图里没有指挥室的在堡垒中心
                if (!p.HasShip(p.Defenders) && HasCommandRoom)
                {
                    // 每一间指挥室一个（STN-R80）：序号和 CommandRooms 对得上——守方选复活在哪一间、和全打掉以后选在哪一间的废墟上是同一个序号
                    SquadSpawns[p.Defenders] = new Vec2[CommandRooms.Length];
                    for (int n = 0; n < CommandRooms.Length; n++)
                    {
                        int b = CommandBuildingOf(n); var u = Fort.Units[b];
                        SquadSpawns[p.Defenders][n] = u.Centre;
                        rings.Add(new SafeRing { At = u.Centre, HalfX = (u.Max.X - u.Min.X) * 0.5f, HalfZ = (u.Max.Z - u.Min.Z) * 0.5f, Faction = p.Defenders, Ruin = b });
                    }
                }
                else if (!p.HasShip(p.Defenders))
                {
                    SquadSpawns[p.Defenders] = new[] { HasFort ? FortCentre : Spawn };
                    rings.Add(new SafeRing { At = SquadSpawns[p.Defenders][0], Radius = p.PvpSpawnSafeRadius, Faction = p.Defenders, Ruin = -1 });
                }
            }
            SafeRings = rings.ToArray();
        }

        /// <summary>围着 centre、离它 ring 米、等角度分开的 n 个站得住的点。</summary>
        Vec2[] SpawnRing(Vec2 centre, float ring, int n)
        {
            var pts = new Vec2[n];
            for (int k = 0; k < n; k++)
            {
                pts[k] = centre;
                for (int turn = 0; turn < 12; turn++)
                {
                    double a = 6.283185307179586 * k / n + 1.5707963267948966 + turn * 0.17453292519943295 * (turn % 2 == 0 ? 1 : -1);   // 先正着转 10 度的倍数，再反着
                    var q = new Vec2(centre.X + (float)Math.Cos(a) * ring, centre.Z + (float)Math.Sin(a) * ring);
                    if (SpawnStands(q)) { pts[k] = q; break; }
                }
            }
            return pts;
        }

        bool SpawnStands(Vec2 q)
        {
            if (q.X < 2f || q.Z < 2f || q.X > Size - 2f || q.Z > Size - 2f || CircleBlocked(MainRoom, q.X, q.Z, 1f)) return false;
            if (WaterLevel != NoWater && FieldHeight(q.X, q.Z) < WaterLevel) return false;
            for (int k = 0; k < FortRooms.Length; k++) if (FortRooms[k].Touches(q, 1f)) return false;
            return true;
        }

        const float LandStep = 4f;    // 占位：找落点时隔多远试一处
        const float NearSlack = 30f;  // 占位：外包范围外正东北西南那几处，离最近一栋建筑比“留出的空当”远多少以内还算挨着堡垒
        static readonly float[] LandDirX = { 1f, 0f, -1f, 0f }, LandDirZ = { 0f, 1f, 0f, -1f };   // 东、北、西、南

        /// <summary>p 到最近一栋建筑外包范围的水平距离（在建筑里面是 0）。</summary>
        float NearestBuilding(Vec2 p)
        {
            var units = Fort.Units; float near = float.MaxValue;
            for (int b = 0; b < units.Length; b++)
            {
                float dx = Math.Max(0f, Math.Max(units[b].Min.X - p.X, p.X - units[b].Max.X)), dz = Math.Max(0f, Math.Max(units[b].Min.Z - p.Z, p.Z - units[b].Max.Z));
                near = Math.Min(near, (float)Math.Sqrt(dx * dx + dz * dz));
            }
            return near;
        }

        /// <summary>
        /// 堡垒外面离建筑最近的空地（NPC-29：堡垒外的空地；用户 2026-12-22 08:53：整座堡垒就是一个，落在离建筑最近的空地）：
        /// 在整座的外包范围往外再放一圈的那一片里，隔 LandStep 试一处，船身离每栋建筑都至少 LandingGap、在地图里面、不在产区边上的沼泽森林里、整艘船放得下；
        /// 离最近那栋建筑最近的一处胜出（一样近的，离外包范围中心近的先）。分散的据点之间、围墙围起来的院子里的空地也算。找到了记下落点、返回 true。
        /// </summary>
        bool LandNearFort(float x0, float z0, float x1, float z1)
        {
            float reach = FortHalf + ZoneFort.LandingGap + ZoneFort.ShipHalfLong + 80f, edge = ZoneFort.ShipHalfLong + 2f;
            float clear = ZoneFort.LandingGap + ZoneFort.ShipHalfLong;   // 船中心离建筑至少这么远：船身和建筑之间留出 LandingGap
            var tries = new List<KeyValuePair<float, Vec2>>();
            for (float x = Math.Max(edge, FortCentre.X - reach); x <= Math.Min(Size - edge, FortCentre.X + reach); x += LandStep)
                for (float z = Math.Max(edge, FortCentre.Z - reach); z <= Math.Min(Size - edge, FortCentre.Z + reach); z += LandStep)
                {
                    if (x > x0 && x < x1 && z > z0 && z < z1) continue;   // 产区边上那片沼泽森林：那不是“堡垒外面的空地”，留给最后一条
                    var p = new Vec2(x, z); float near = NearestBuilding(p);
                    if (near < clear) continue;
                    tries.Add(new KeyValuePair<float, Vec2>(near + Vec2.DistSq(p, FortCentre) * 1e-7f, p));   // 一样近的，离中心近的在前
                }
            tries.Sort((a, b) => a.Key.CompareTo(b.Key));
            foreach (var t in tries)
                if (ShipFits(t.Value)) { ShipLanding = t.Value; ShipLandingKind = ShipLandingKind.OpenGround; return true; }
            return false;
        }
    }
}
