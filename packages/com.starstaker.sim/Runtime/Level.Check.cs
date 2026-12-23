// 关卡蓝图的检查（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：CheckMech、Dist3、PostDist、OnCurvedNow、NotOnCurvedYet、Validate、OnCurvedTop
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace StarStaker.Sim
{
    public sealed partial class LevelBlueprint
    {
        // ------------------------------------------------------------------ 检查
        /// <summary>机关清单合不合规矩。每一条问题一句话，加进 problems；没有问题就什么都不加。Terrain 加载关卡与 Validate 用的是这同一段。</summary>
        public static void CheckMech(MechPart[] mech, int solids, SolidMover[] movers, List<string> problems)
        {
            if (mech.Length > MaxMech) problems.Add("the level has " + mech.Length + " mechanism parts; at most " + MaxMech);
            var doorOf = new Dictionary<int, int>(); var platformOf = new Dictionary<int, int>();
            for (int k = 0; k < mech.Length; k++)
            {
                var p = mech[k]; string me = "mechanism " + k + " (" + p.Kind + ")";
                if (p.Kind == MechKind.Door && p.Curved < 0)   // 星球、壳房间里的门：方块体是弯方块（定型后才有 Curved，ARC-R167），在蓝图里已经按方块体的序号查过
                {
                    if ((uint)p.Solid >= (uint)solids) problems.Add(me + " names solid " + p.Solid + " of " + solids);
                    else if (doorOf.ContainsKey(p.Solid)) problems.Add(me + " and mechanism " + doorOf[p.Solid] + " are both the door for solid " + p.Solid);
                    else doorOf[p.Solid] = k;
                }
                if (p.Kind == MechKind.Seesaw)
                {
                    foreach (int m2 in new[] { p.Mover, p.Mover2 })
                    {
                        if ((uint)m2 >= (uint)movers.Length) { problems.Add(me + " names mover " + m2 + " of " + movers.Length); continue; }
                        if (platformOf.ContainsKey(m2)) problems.Add(me + " and mechanism " + platformOf[m2] + " both control mover " + m2); else platformOf[m2] = k;
                        if (movers[m2].Track.PeriodTicks < 4 || movers[m2].Track.A.Y <= movers[m2].Track.B.Y) problems.Add(me + ": each end of a seesaw travels from its high point (a) down to its low point (b) and needs a travel time");
                    }
                    if (p.Mover == p.Mover2) problems.Add(me + " needs two different ends");
                }
                if (p.Kind == MechKind.Platform)
                {
                    if ((uint)p.Mover >= (uint)movers.Length) problems.Add(me + " names mover " + p.Mover + " of " + movers.Length);
                    else
                    {
                        if (platformOf.ContainsKey(p.Mover)) problems.Add(me + " and mechanism " + platformOf[p.Mover] + " both control mover " + p.Mover); else platformOf[p.Mover] = k;
                        if (p.Return && movers[p.Mover].Track.PeriodTicks <= 0) problems.Add(me + " is a go-and-return platform but its mover does not travel");
                    }
                }
                if (p.Kind == MechKind.Hazard && (p.Half.X <= 0f || p.Half.Y <= 0f || p.Half.Z <= 0f || p.Weapon < 0 || p.Weapon >= MatchRuleSet.WeaponCount)) problems.Add(me + " needs a size and a weapon");
                if ((p.Kind == MechKind.Plate || p.Kind == MechKind.Switch || p.Kind == MechKind.Key || p.Kind == MechKind.Sensor || p.Kind == MechKind.Receiver) && p.Radius <= 0f) problems.Add(me + " needs a radius");
                if ((p.Kind == MechKind.Crate || p.Kind == MechKind.Mirror) && (p.Half.X <= 0f || p.Half.Y <= 0f || p.Half.Z <= 0f)) problems.Add(me + " needs a size");
                if (p.Kind == MechKind.Bounce && (p.Radius <= 0f || p.Power <= 0f)) problems.Add(me + " needs a radius and a height to bounce to");
                if (p.Kind == MechKind.Gravity && (p.Half.X <= 0f || p.Half.Y <= 0f || p.Half.Z <= 0f || p.Power == 0f || p.Power > 3f || p.Power < -3f)) problems.Add(me + " needs a size and a gravity between -3 and 3 times normal (negative: upside down), not 0");
                if (p.Kind == MechKind.Magnet && (p.Track.B - p.Pos).Len < 1f) problems.Add(me + " needs to be at least 1 m long");
                if (p.Kind == MechKind.MagnetSwitch && p.Radius <= 0f) problems.Add(me + " needs a radius");
                if (p.Kind == MechKind.Door && p.Latch && p.Inputs.Length > 0) problems.Add(me + " is a wall that blasts break, so it cannot also read other parts");
                if (p.Kind == MechKind.Swing && p.Radius < 1f) problems.Add(me + " needs a rope at least 1 m long");
                if (p.Kind == MechKind.Rail && (p.Power <= 0f || (p.Track.B - p.Pos).Len < 1f)) problems.Add(me + " needs a speed, and to be at least 1 m long");
                if (p.Kind == MechKind.Wind && (p.Half.X <= 0f || p.Half.Y <= 0f || p.Half.Z <= 0f || p.Power <= 0f)) problems.Add(me + " needs a size and a speed");
                if (p.Kind == MechKind.Plate && (p.People < 0 || p.People > 4)) problems.Add(me + " asks for " + p.People + " people; 0 to 4");
                if (p.Kind == MechKind.Shooter && (p.Weapon < 0 || p.Weapon >= MatchRuleSet.WeaponCount)) problems.Add(me + " needs a weapon");
                if (p.Kind == MechKind.Teleport && (p.Radius <= 0f || (p.Track.B - p.Pos).Len < p.Radius * 2f)) problems.Add(me + " needs a radius, and its two ends at least two radii apart");
                if (p.Kind == MechKind.Plate && (p.HoldSec < 0f || (p.HoldSec > 0f && p.Latch))) problems.Add(me + " is either a countdown plate or one that stays on, not both");
                if (p.Kind == MechKind.Timer && p.Inputs.Length == 0 && (p.OnSec <= 0f || p.OffSec <= 0f)) problems.Add(me + " reads nothing, so it cycles, and needs an on time and an off time");
                if (p.Kind == MechKind.Timer && p.Inputs.Length > 0 && p.HoldSec <= 0f) problems.Add(me + " reads other parts, so it is a delay, and needs a hold time");
                if (p.IsSensing && p.Inputs.Length > 0) problems.Add(me + " senses the world and cannot read other parts");
                if (((p.Kind == MechKind.Door && !p.Latch) || p.Kind == MechKind.Platform || p.Kind == MechKind.Relay) && p.Inputs.Length == 0) problems.Add(me + " reads no other part");
                foreach (int src in p.Inputs)
                {
                    if ((uint)src >= (uint)mech.Length) problems.Add(me + " reads part " + src + ", which does not exist");
                    else if (!mech[src].IsSource) problems.Add(me + " reads part " + src + " (" + mech[src].Kind + "), which gives no on/off");
                    else if (src >= k) problems.Add(me + " reads part " + src + ", which does not come before it (parts may only read earlier parts: no loops)");
                }
            }
        }

        /// <summary>这份蓝图合不合规矩：返回每一条问题（一句话一条）；空的就是可以用。保存、登记、定型之前都走这里。</summary>
        static float Dist3(Vec3 a, Vec3 b) { float dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z; return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz); }

        /// <summary>点 p 离守卫 g 的岗位多远：站岗的是一个点，巡逻的是它来回走的那一段路。</summary>
        float PostDist(LevelGuard g, Vec3 p)
        {
            int a = RoomAt(Rooms, g.Pos), b = RoomAt(Rooms, p);   // 隔着星球、壳：守卫追不过去（球面房间只有传送能进出）
            if (a != b && (a >= 0 && Rooms[a].Floor != RoomFloor.Flat || b >= 0 && Rooms[b].Floor != RoomFloor.Flat)) return float.MaxValue;
            if (!g.Patrols) return Dist3(g.Pos, p);
            Vec3 d = g.PatrolTo - g.Pos; float len2 = Vec3.Dot(d, d);
            if (len2 < 1e-6f) return Dist3(g.Pos, p);
            float t = Vec3.Dot(p - g.Pos, d) / len2; t = t < 0f ? 0f : t > 1f ? 1f : t;
            return Dist3(g.Pos + d * t, p);
        }

        /// <summary>
        /// 已经能放进星球、壳房间的机关（ARC-R166、R167）：传送装置；按“离机关那一点多远”判的触发器（压力板、开关、感应器、钥匙卡、磁力开关）；
        /// 不看位置的（线路、定时器）；门（它的方块体变成一块弯方块）；受控的平台、跷跷板（会动的方块体沿弧走、按球面的上下升降，ARC-R166）；范围类机关（弹跳垫、气流、重力区、滑轨、摆荡点、磁性表面）、周期障碍（尖刺、横杆）、射击装置、能源光束（发射器、镜子、接收器）、箱子：在它自己的弧面坐标里算（ARC-R169）。水和平台同一套（ARC-R171）。
        /// </summary>
        public static bool OnCurvedNow(MechKind kind)
        {
            switch (kind)
            {
                case MechKind.Teleport: case MechKind.Plate: case MechKind.Switch: case MechKind.Sensor: case MechKind.Key:
                case MechKind.MagnetSwitch: case MechKind.Relay: case MechKind.Timer: case MechKind.Door: case MechKind.Platform: case MechKind.Seesaw:
                case MechKind.Bounce: case MechKind.Wind: case MechKind.Gravity: case MechKind.Rail: case MechKind.Swing: case MechKind.Magnet: case MechKind.Hazard: case MechKind.Shooter: case MechKind.Emitter: case MechKind.Mirror: case MechKind.Receiver: case MechKind.Crate: return true;
                default: return false;
            }
        }

        /// <summary>what 在 p：落在星球、壳的房间里就记一条问题（见 Validate 里的说明）。</summary>
        void NotOnCurvedYet(List<string> problems, string what, Vec3 p)
        {
            int r = RoomAt(Rooms, p);
            if (r >= 0 && Rooms[r].Floor != RoomFloor.Flat)
                problems.Add(what + " is in room " + (r + 1) + ", which has a " + RoomFloors.Names[(int)Rooms[r].Floor] + " floor; for now only blocks, guards, cars, the start, checkpoints, goal, teleporter ends, plates, switches, sensors, keys, magnet switches, relays, timers, doors, moving platforms, platform controls, seesaws, bounce pads, wind, gravity zones, rails, swing points, magnets, spikes, moving obstacles, shooters, emitters, mirrors, receivers and crates can be there (other parts on a curved floor come later)");
        }

        public List<string> Validate()
        {
            var problems = new List<string>();
            if (NoStart) problems.Add("the level needs a start");
            if (NoGoal) problems.Add("the level needs a goal");
            if (problems.Count > 0) return problems;   // 后面的检查有的要用到起点、终点
            if (!NameOk(Name)) problems.Add(NeedsName);
            if (Size < 16f || Size > MaxSize) problems.Add("the level size " + Size + " m is outside 16 to " + MaxSize);
            if (Solids.Length == 0) problems.Add("the level has no solids");
            if (Solids.Length > MaxSolids) problems.Add("the level has " + Solids.Length + " solids; at most " + MaxSolids);
            if (Movers.Length > MaxMovers) problems.Add("the level has " + Movers.Length + " movers; at most " + MaxMovers);
            if (HasGoalZone && (GoalZoneHalf.X <= 0f || GoalZoneHalf.Y <= 0f || GoalZoneHalf.Z <= 0f)) problems.Add("the goal zone needs a size");
            if (Guards.Length > MaxGuards) problems.Add("the level has " + Guards.Length + " guards; at most " + MaxGuards);
            // 守卫追不到重生的地方（ARC-R106，用户 2026-12-12 13:29：“不应该追到重生点”）：起点、检查点都要在每个守卫的追踪距离之外
            if (Cars.Length > MaxCars) problems.Add("the level has " + Cars.Length + " cars; at most " + MaxCars);
            for (int c = 0; c < Cars.Length; c++) if (Side && Math.Abs(Cars[c].Z - PlaneZ) > 1e-3f) problems.Add("car " + c + " is not on the side-scroller's plane");
            if (Rooms.Length > MaxRooms) problems.Add("the level has " + Rooms.Length + " rooms; at most " + MaxRooms);
            for (int a = 0; a < Rooms.Length; a++)
            {
                if (Rooms[a].Half.X <= 0f || Rooms[a].Half.Y <= 0f || Rooms[a].Half.Z <= 0f) problems.Add("room " + (a + 1) + " has no size");
                if (Rooms[a].Floor != RoomFloor.Flat && Side) problems.Add("room " + (a + 1) + " has a " + RoomFloors.Names[(int)Rooms[a].Floor] + " floor; side-scroller levels only have flat rooms");
                // 房间可以放大（ARC-R145），但不能伸到关卡外面：关卡的大小有上限（Size 的检查），所以房间也就有了上限
                if (Rooms[a].Pos.X - Rooms[a].Half.X < -1e-3f || Rooms[a].Pos.X + Rooms[a].Half.X > Size + 1e-3f || (!Side && (Rooms[a].Pos.Z - Rooms[a].Half.Z < -1e-3f || Rooms[a].Pos.Z + Rooms[a].Half.Z > Size + 1e-3f))) problems.Add("room " + (a + 1) + " reaches outside the level");
                for (int b = a + 1; b < Rooms.Length; b++)
                    if (RoomsOverlap(Rooms[a], Rooms[b])) problems.Add("rooms " + (a + 1) + " and " + (b + 1) + " overlap" + (Rooms[a].Floor == RoomFloor.Planet || Rooms[b].Floor == RoomFloor.Planet ? " (a planet room reaches " + PlanetCeiling.ToString("0.#", CultureInfo.InvariantCulture) + " m above its surface)" : ""));
            }
            // 星球、壳的房间（ARC-R154、R156）：重构第 3 步做到“方块体跟着球面弯”（R158）。里面暂时只能放不动的方块体、起点、检查点、终点和传送装置的两头；
            // 会动的方块体、别的机关、守卫、车放进去会按关卡坐标算，和球面对不上，所以这里先拦下。
            // 弯的方块只认水平的转角，也不能是门、隐形的（门、隐形要机关和眼，那些在球面房间里还没有）
            for (int s = 0; s < Solids.Length; s++)
            {
                int r = RoomAt(Rooms, Solids[s].Pos);
                if (r < 0 || Rooms[r].Floor == RoomFloor.Flat) continue;
                string where = "solid " + s + " is in room " + (r + 1) + ", which has a " + RoomFloors.Names[(int)Rooms[r].Floor] + " floor; ";
                if (Solids[s].Pitch != 0f || Solids[s].Roll != 0f) problems.Add(where + "blocks there follow the curve and cannot be tilted");
                if (Array.IndexOf(HiddenSolids, s) >= 0) problems.Add(where + "it cannot be hidden there yet");
                for (int k = 0; k < Mech.Length; k++) if (Mech[k].Solid == s && Mech[k].Kind != MechKind.Door) problems.Add(where + "mechanism " + k + " (" + Mech[k].Kind + ") cannot use it there yet");   // 门可以（ARC-R167）
            }
            // 会动的方块体（ARC-R166）：可以放进星球、壳房间，沿着球面的弧走；两头要在同一个房间里。水也是（ARC-R171：海洋就是盖满整个星球的池塘，同一种）。整组转动、倾斜的块还不行
            for (int m = 0; m < Movers.Length; m++)
            {
                if (Movers[m].Parts.Length == 0) continue;
                int ra = RoomAt(Rooms, Movers[m].A + Movers[m].Parts[0].Pos), rb = RoomAt(Rooms, Movers[m].B + Movers[m].Parts[0].Pos);
                bool curvedA = ra >= 0 && Rooms[ra].Floor != RoomFloor.Flat, curvedB = rb >= 0 && Rooms[rb].Floor != RoomFloor.Flat;
                if (!curvedA && !curvedB) continue;
                string where = "mover " + m + " is in a room with a curved floor; ";
                if (ra != rb) problems.Add(where + "both of its ends must be in that room");
                if (Movers[m].YawDeg != 0f || Movers[m].YawDegPerSec != 0f) problems.Add(where + "it cannot turn there yet");
                foreach (var p in Movers[m].Parts) if (p.Pitch != 0f || p.Roll != 0f) { problems.Add(where + "its blocks follow the curve and cannot be tilted"); break; }
            }
            for (int k = 0; k < Mech.Length; k++) if (!OnCurvedNow(Mech[k].Kind)) NotOnCurvedYet(problems, "mechanism " + k + " (" + Mech[k].Kind + ")", Mech[k].Pos);
            // 守卫、车可以放进去（ARC-R166）；巡逻的两头要在同一个房间里（巡逻的路是在那个房间里走的）
            for (int g = 0; g < Guards.Length; g++)
                if (Guards[g].Patrols && RoomAt(Rooms, Guards[g].Pos) != RoomAt(Rooms, Guards[g].PatrolTo))
                    problems.Add("guard " + g + "'s patrol end is in another room than its post");
            for (int h = 0; h < HiddenSolids.Length; h++)
            {
                if (HiddenSolids[h] < 0 || HiddenSolids[h] >= Solids.Length) problems.Add("hidden solid " + HiddenSolids[h] + " does not exist");
                if (h > 0 && HiddenSolids[h] <= HiddenSolids[h - 1]) problems.Add("hidden solids must be listed once each, in rising order");
            }
            float leash = new InnerRules().GuardLeash;
            for (int g = 0; g < Guards.Length; g++)
            {
                if (PostDist(Guards[g], Start) <= leash) problems.Add("guard " + g + " can chase players to the start (it is " + PostDist(Guards[g], Start).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " m away; keep guards more than " + leash + " m from it)");
                for (int c = 0; c < Checkpoints.Length; c++) if (PostDist(Guards[g], Checkpoints[c]) <= leash) problems.Add("guard " + g + " can chase players to checkpoint " + c + " (keep guards more than " + leash + " m from it)");
            }
            for (int g = 0; g < Guards.Length; g++) if (Side && Guards[g].Patrols && Math.Abs(Guards[g].PatrolTo.Z - PlaneZ) > 1e-3f) problems.Add("guard " + g + "'s patrol point is not on the side-scroller's plane");
            for (int g = 0; g < Guards.Length; g++) if (Side && Math.Abs(Guards[g].Pos.Z - PlaneZ) > 1e-3f) problems.Add("guard " + g + " is not on the side-scroller's plane");
            if (Checkpoints.Length > MaxCheckpoints) problems.Add("the level has " + Checkpoints.Length + " checkpoints; at most " + MaxCheckpoints);
            for (int i = 0; i < Solids.Length; i++) if (Solids[i].Half.X <= 0f || Solids[i].Half.Y <= 0f || Solids[i].Half.Z <= 0f) problems.Add("solid " + i + " has no size");
            for (int m = 0; m < Movers.Length; m++)
            {
                if (Movers[m].Parts.Length == 0) problems.Add("mover " + m + " has no solids");
                foreach (var p in Movers[m].Parts) if (p.Half.X <= 0f || p.Half.Y <= 0f || p.Half.Z <= 0f) problems.Add("a solid of mover " + m + " has no size");
                if (Movers[m].PeriodSec < 0f) problems.Add("mover " + m + " has a negative period");
            }
            if (problems.Count > 0) return problems;   // 几何都不成立，后面的检查没有意义
            var level = BuildUnchecked(30);
            CheckMech(Mech, Solids.Length, level.Movers, problems);
            if (Movers.Length + CrateCount() > MaxMovers) problems.Add("the level has " + Movers.Length + " movers and " + CrateCount() + " crates; at most " + MaxMovers + " together");
            // 箱子：一开始要放得下（不嵌在方块体里）
            for (int k = 0; k < Mech.Length; k++)
            {
                if (Mech[k].Kind != MechKind.Crate || Mech[k].Half.X <= 0f || Mech[k].Half.Y <= 0f || Mech[k].Half.Z <= 0f) continue;
                var box = Solid.Aligned(new Vec3(Mech[k].Pos.X, Mech[k].Pos.Y + Mech[k].Half.Y, Mech[k].Pos.Z), Mech[k].Half);
                foreach (var st in level.Statics.Items) if (box.Touches(st, -Terrain.CrateSkin)) { problems.Add("mechanism " + k + " (Crate) starts inside a solid"); break; }
                if (Side && Math.Abs(Mech[k].Pos.Z - PlaneZ) > 1e-3f) problems.Add("mechanism " + k + " (Crate) is not on the side-scroller's plane");
            }
            // 起点、检查点、终点：都要站在某块静止的方块体顶面上、在失败线以上、在场地里；横版的还要在那个平面上
            var marks = new List<KeyValuePair<string, Vec3>> { new KeyValuePair<string, Vec3>("start", Start) };
            for (int k = 0; k < Checkpoints.Length; k++) marks.Add(new KeyValuePair<string, Vec3>("checkpoint " + k, Checkpoints[k]));
            marks.Add(new KeyValuePair<string, Vec3>("goal", Goal));
            var table = Rooms.Length <= MaxRooms ? RoomTable.ForLevel(Rooms, Size) : null;
            foreach (var mk in marks)
            {
                Vec3 at = mk.Value; float y;
                if (at.X < 1f || at.Z < 1f || at.X > Size - 1f || at.Z > Size - 1f) { problems.Add("the " + mk.Key + " is outside the level"); continue; }
                if (Side && Math.Abs(at.Z - PlaneZ) > 1e-3f) problems.Add("the " + mk.Key + " is not on the side-scroller's plane");
                // 星球、壳的房间里（ARC-R155 第 2、3 步）：地面是那个球面，和放在上面的弯方块的顶面。起点、检查点要站在其中一个上面（与“站在方块体顶面上”同一个容差）；
                // 终点可以悬空，但不能钻进球面里
                var spot = table != null ? table.ToRoom(at) : new Spot(0, new Vec2(at.X, at.Z), at.Y);
                if (table != null && !table.LevelSpace(spot.Room))
                {
                    bool ok = mk.Key == "goal" ? spot.Y >= -0.05f : Math.Abs(spot.Y) <= 0.05f || OnCurvedTop(level.Curved, table, spot);
                    if (!ok) problems.Add("the " + mk.Key + " does not stand on the " + RoomFloors.Names[(int)Rooms[spot.Room - 1].Floor] + " floor of room " + spot.Room + " (it is " + spot.Y.ToString("0.00", CultureInfo.InvariantCulture) + " m above it)");
                    continue;
                }
                if (mk.Key == "goal") { if (at.Y < FailBelowY) problems.Add("the goal is below the fail line"); continue; }   // 终点可以悬空（跳起来碰到、坐升降机上去）
                if (!level.Statics.GroundBelow(at.X, at.Z, 1e4f, out y) || Math.Abs(y - at.Y) > 0.05f) problems.Add("the " + mk.Key + " does not stand on top of a solid with open sky above it");
                else if (at.Y < FailBelowY) problems.Add("the " + mk.Key + " is below the fail line");
            }
            return problems;
        }

        /// <summary>at（球面房间里的一处）是不是正站在那个房间里某块弯方块的顶面上（水平范围按 Terrain 的同一条规则）。</summary>
        static bool OnCurvedTop(CurvedPart[] curved, RoomTable table, Spot at)
        {
            V3 w = table.Shape(at.Room).World(at.Pos, at.Y);
            foreach (var c in curved)
            {
                float lx, lz;
                if (c.Room == at.Room && Math.Abs(at.Y - c.Box.Top) <= 0.05f && Terrain.Beside(in c.Box, w, 0f, out lx, out lz)) return true;
            }
            return false;
        }
    }
}
