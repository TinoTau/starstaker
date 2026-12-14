// 关卡编辑器：变成关卡蓝图、从关卡蓝图读回、保存（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：Problems、BodyCentre、ToBlueprint、IsMech、Repiece、FromBlueprint、SaveDraft、TrySave
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public sealed partial class LevelEditor
    {
        // ------------------------------------------------------------------ 变成关卡蓝图、从关卡蓝图读回来

        /// <summary>这份关卡此刻哪里还不行：编辑器自己的（缺起点终点）加上蓝图的全部检查。空表才能试玩。</summary>
        public List<string> Problems()
        {
            return ToBlueprint().Validate();   // 缺起点、终点也由蓝图自己的检查说（ARC-R187：草稿就是缺东西的蓝图）
        }

        /// <summary>
        /// 一件方块体身体的中心在关卡里的哪一点：一般是 (x, CentreY, z)；底放在星球、壳球面上的（门）是从底沿那里的“上”升起半个高度（ARC-R167）。
        /// table：CurvedTable() 的结果（没有球面房间时是 null）。
        /// </summary>
        public static Vec3 BodyCentre(EditItem it, RoomTable table)
        {
            if (table != null && it.Bottom && it.Kind != EditKind.Room)
            {
                var spot = table.ToRoom(it.Pos);
                if (!table.LevelSpace(spot.Room)) return table.ToLevel(new Spot(spot.Room, spot.Pos, spot.Y + it.HalfY));
            }
            return new Vec3(it.Pos.X, it.CentreY, it.Pos.Z);
        }

        public LevelBlueprint ToBlueprint()
        {
            var table = CurvedTable();
            var bp = new LevelBlueprint { Name = Name, Version = 1, Side = Side, PlaneZ = PlaneZ, FailBelowY = FailBelowY, Size = Size, NoStart = true, NoGoal = true };
            var solids = new List<BlueprintPart>(); var movers = new List<LevelMover>(); var cps = new List<Vec3>(); var guardList = new List<LevelGuard>(); var carList = new List<Vec3>();
            var solidOf = new Dictionary<int, int>(); var moverOf = new Dictionary<int, int>(); var hiddenList = new List<int>();
            // 连在一起的水：一片是一组会动的方块体（几块），用最先放的那一块的另一头、秒数、回位方式（ARC-R178）
            var waterOf = new Dictionary<int, List<EditItem>>();
            foreach (var it in Items) if (it.Water && !waterOf.ContainsKey(it.Id)) { var g = WaterGroup(it); foreach (var m in g) waterOf[m.Id] = g; }
            foreach (var it in Items)
            {
                if (IsSolid(it.Kind)) { solidOf[it.Id] = solids.Count; if (it.Hidden) hiddenList.Add(solids.Count); solids.Add(new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = BodyCentre(it, table), Half = new Vec3(it.HalfX, it.HalfY, DepthOf(it)), Roll = it.Roll }); }
                else if (it.Kind == EditKind.Platform)
                {
                    List<EditItem> g = null;
                    if (it.Water) g = waterOf[it.Id];
                    if (g != null && g[0] != it) continue;   // 一片水里不是最先放的那块：并在那一块的组里（下面）
                    var a = new Vec3(it.Pos.X, it.Pos.Y + it.HalfY, it.Pos.Z);
                    var parts = new List<BlueprintPart> { new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = new Vec3(0f, -it.HalfY, 0f), Half = new Vec3(it.HalfX, it.HalfY, DepthOf(it)) } };
                    if (g != null)
                        for (int k = 1; k < g.Count; k++)
                        {
                            var m = g[k];   // 写在 a 那一片地面坐标里（球面上），平的地方就是关卡里差多少
                            parts.Add(new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = Mm(table != null ? table.ToAnchor(a, m.Pos) : m.Pos - a), Half = new Vec3(m.HalfX, m.HalfY, DepthOf(m)) });
                        }
                    int mv = movers.Count;
                    if (g != null) foreach (var m in g) moverOf[m.Id] = mv; else moverOf[it.Id] = mv;
                    movers.Add(new LevelMover { Parts = parts.ToArray(),
                        A = a, B = new Vec3(it.PosB.X, it.PosB.Y + it.HalfY, it.PosB.Z), PeriodSec = it.Sec, Water = it.Water });
                }
                else if (it.Kind == EditKind.Seesaw)
                {
                    // 跷跷板：两块板（各是一组会动的方块体），板顶在 it.Pos.Y + HalfY 上下各 SeesawTravel 之间走（it.Pos 是板的中心）
                    moverOf[it.Id] = movers.Count;
                    for (int side = -1; side <= 1; side += 2)
                        movers.Add(new LevelMover { Parts = new[] { new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = new Vec3(0f, -it.HalfY, 0f), Half = new Vec3(it.HalfX, it.HalfY, DepthOf(it)) } },
                            A = new Vec3(it.Pos.X + side * it.Power, it.Pos.Y + it.HalfY + SeesawTravel, it.Pos.Z), B = new Vec3(it.Pos.X + side * it.Power, it.Pos.Y + it.HalfY - SeesawTravel, it.Pos.Z), PeriodSec = it.Sec * 2f });
                }
                else if (it.Kind == EditKind.Start) { bp.Start = it.Pos; bp.NoStart = false; }
                else if (it.Kind == EditKind.Goal) { bp.Goal = it.Pos; bp.NoGoal = false; }
                else if (it.Kind == EditKind.GoalZone) { bp.HasGoalZone = true; bp.GoalZonePos = it.Pos; bp.GoalZoneHalf = new Vec3(it.HalfX, it.HalfY, DepthOf(it)); }   // 底面中心
                else if (it.Kind == EditKind.Checkpoint) cps.Add(it.Pos);
                else if (it.Kind == EditKind.Guard) guardList.Add(new LevelGuard { Pos = it.Pos, Kind = it.Guard, Cloaked = it.Cloaked });
                else if (it.Kind == EditKind.Car) carList.Add(it.Pos);
                else if (it.Kind == EditKind.GuardPatrol) guardList.Add(new LevelGuard { Pos = it.Pos, Kind = it.Guard, Cloaked = it.Cloaked, Patrols = true, PatrolTo = it.PosB });
            }
            if (Side) cps.Sort((a, b) => a.X.CompareTo(b.X));   // 横版：检查点按从左到右排。箱庭里没有“从左到右”，按摆放的先后
            guardList.Sort((a, b) => a.Pos.X != b.Pos.X ? a.Pos.X.CompareTo(b.Pos.X) : a.Pos.Y != b.Pos.Y ? a.Pos.Y.CompareTo(b.Pos.Y) : a.Pos.Z.CompareTo(b.Pos.Z));
            carList.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
            bp.Guards = guardList.ToArray(); bp.HiddenSolids = hiddenList.ToArray(); bp.Cars = carList.ToArray(); bp.Rooms = RoomList();
            // 机关的次序：一件只能读排在它前面的（Level.CheckMech）。玩家不用管次序——这里按“先被读的在前”排好
            var order = new List<EditItem>(); var done = new HashSet<int>();
            Action<EditItem, int> visit = null;
            visit = (it, depth) =>
            {
                if (done.Contains(it.Id) || depth > Items.Count) return;
                foreach (int src in InputsOf(it, waterOf)) { var s = Find(src); if (s != null) visit(s, depth + 1); }
                if (done.Add(it.Id)) order.Add(it);
            };
            // 先按“种类、位置”排一遍再走：同一关不管东西是按什么先后放的、是不是从蓝图读回来的，写出来的蓝图都一样
            var sorted = new List<EditItem>(Items);
            sorted.Sort((x, y) => x.Kind != y.Kind ? ((int)x.Kind).CompareTo((int)y.Kind) : x.Pos.X != y.Pos.X ? x.Pos.X.CompareTo(y.Pos.X) : x.Pos.Y != y.Pos.Y ? x.Pos.Y.CompareTo(y.Pos.Y) : x.Pos.Z != y.Pos.Z ? x.Pos.Z.CompareTo(y.Pos.Z) : x.Id.CompareTo(y.Id));
            foreach (var it in sorted) if (IsMech(it, waterOf)) visit(it, 0);
            var index = new Dictionary<int, int>();
            for (int k = 0; k < order.Count; k++) index[order[k].Id] = k;
            var mech = new List<MechPart>();
            foreach (var it in order)
            {
                var reads = InputsOf(it, waterOf);
                var p = new MechPart { Pos = it.Pos, All = it.All, Invert = it.Invert, Inputs = new int[reads.Count] };
                for (int k = 0; k < p.Inputs.Length; k++) p.Inputs[k] = index[reads[k]];
                Array.Sort(p.Inputs);
                switch (it.Kind)
                {
                    case EditKind.Door: p.Kind = MechKind.Door; p.Solid = solidOf[it.Id]; p.Latch = it.Latch; break;
                    case EditKind.Platform: p.Kind = MechKind.Platform; p.Mover = moverOf[it.Id]; p.Return = it.Return; break;
                    case EditKind.Seesaw: p.Kind = MechKind.Seesaw; p.Mover = moverOf[it.Id]; p.Mover2 = moverOf[it.Id] + 1; break;
                    case EditKind.Plate: p.Kind = MechKind.Plate; p.Radius = it.HalfX; p.Latch = it.Latch; p.HoldSec = it.Latch ? 0f : it.Sec; p.People = it.People; break;
                    case EditKind.Bounce: p.Kind = MechKind.Bounce; p.Radius = it.HalfX; p.Power = it.Power; break;
                    case EditKind.Rail: p.Kind = MechKind.Rail; p.Power = it.Power; p.Track = new SolidTrack { A = it.Pos, B = it.PosB }; break;
                    case EditKind.Magnet: p.Kind = MechKind.Magnet; p.Track = new SolidTrack { A = it.Pos, B = it.PosB }; break;
                    case EditKind.MagnetSwitch: p.Kind = MechKind.MagnetSwitch; p.Radius = it.HalfX; break;
                    case EditKind.Swing: p.Kind = MechKind.Swing; p.Radius = it.Power; break;
                    case EditKind.LowGravity: p.Kind = MechKind.Gravity; p.Half = new Vec3(it.HalfX, it.HalfY, DepthOf(it)); p.Power = it.Power; break;
                    case EditKind.Wind: p.Kind = MechKind.Wind; p.Half = new Vec3(it.HalfX, it.HalfY, DepthOf(it)); p.Power = it.Power; p.Turn = new Vec3(0f, 0f, it.Roll); break;
                    case EditKind.Spikes:
                    {
                        p.Kind = MechKind.Hazard; p.Half = new Vec3(it.HalfX, it.HalfY, DepthOf(it)); p.Weapon = it.Weapon; p.PeriodSec = 1f; p.Pos = new Vec3(it.Pos.X, it.CentreY, it.Pos.Z);
                        // 星球、壳房间里（ARC-R167 之后）：中心从底沿那里的“上”升起半个高度；Pos 记它的底（读回来就是它在编辑器里的位置，存下读回不变）
                        var centre = BodyCentre(it, table);
                        if (centre.X != p.Pos.X || centre.Y != p.Pos.Y || centre.Z != p.Pos.Z) p.Pos = it.Pos;
                        p.Track = new SolidTrack { A = centre, B = centre };
                        break;
                    }
                    case EditKind.Shooter: p.Kind = MechKind.Shooter; p.Turn = new Vec3(0f, 0f, it.Roll); p.Weapon = it.Weapon; break;
                    case EditKind.Teleporter: p.Kind = MechKind.Teleport; p.Radius = it.HalfX; p.Return = it.Return; p.Track = new SolidTrack { A = it.Pos, B = it.PosB }; break;
                    case EditKind.Switch: p.Kind = MechKind.Switch; p.Radius = it.HalfX; break;
                    case EditKind.Key: p.Kind = MechKind.Key; p.Radius = it.HalfX; break;
                    case EditKind.Hazard: p.Kind = MechKind.Hazard; p.Half = new Vec3(it.HalfX, it.HalfY, DepthOf(it)); p.Weapon = it.Weapon; p.PeriodSec = it.Sec; p.Track = new SolidTrack { A = it.Pos, B = it.PosB }; break;
                    case EditKind.Sensor: p.Kind = MechKind.Sensor; p.Radius = it.HalfX; p.Who = it.Who; break;
                    case EditKind.Relay: p.Kind = MechKind.Relay; break;
                    case EditKind.Timer: p.Kind = MechKind.Timer; p.HoldSec = it.Sec; p.OnSec = it.OnSec; p.OffSec = it.OffSec; break;
                    case EditKind.Crate: p.Kind = MechKind.Crate; p.Half = new Vec3(it.HalfX, it.HalfY, it.HalfX); break;
                    case EditKind.Emitter: p.Kind = MechKind.Emitter; p.Turn = new Vec3(it.Yaw, 0f, it.Roll); break;
                    case EditKind.Mirror: p.Kind = MechKind.Mirror; p.Half = new Vec3(it.HalfX, it.HalfY, it.HalfX); p.Turn = new Vec3(it.Yaw, 0f, it.Roll); p.TurnOn = new Vec3(it.YawOn, 0f, it.RollOn); break;
                    case EditKind.Receiver: p.Kind = MechKind.Receiver; p.Radius = it.HalfX; break;
                }
                mech.Add(p);
            }
            bp.Solids = solids.ToArray(); bp.Movers = movers.ToArray(); bp.Mech = mech.ToArray(); bp.Checkpoints = cps.ToArray();
            return bp;
        }

        /// <summary>这件东西要不要写成一件机关：门没有线就是一块普通的墙（永远关着，检查会说它没读任何东西）；平台没有线就一直走，不用写。</summary>
        bool IsMech(EditItem it, Dictionary<int, List<EditItem>> waterOf)
        {
            List<EditItem> g;
            if (it.Water && waterOf.TryGetValue(it.Id, out g) && g.Count > 1) return g[0] == it && InputsOf(it, waterOf).Count > 0;   // 一片水只写一件机关：最先放的那一块

            if (it.Kind == EditKind.Block || it.Kind == EditKind.Start || it.Kind == EditKind.Goal || it.Kind == EditKind.Checkpoint || it.Kind == EditKind.Guard || it.Kind == EditKind.GuardPatrol || it.Kind == EditKind.Car || IsArea(it.Kind)) return false;
            if (it.Kind == EditKind.Platform) return it.Inputs.Count > 0;
            return true;
        }

        /// <summary>打开一份关卡蓝图来改（只认横版的）。尺寸对得上目录的认成目录里的那一件，对不上的照原样留着（Piece = -1）。</summary>
        /// <summary>按这一件的种类、大小和开关（远程、隐形）在目录里找到它是哪一件。</summary>
        void Repiece(EditItem it)
        {
            for (int c = 0; c < Catalogue.Length; c++)
                if (Catalogue[c].Kind == it.Kind && SameSize(c, it.HalfX, it.HalfY, it.HalfZ, Side) && Catalogue[c].Water == it.Water && Catalogue[c].Weapon == it.Weapon
                    && Catalogue[c].Guard == it.Guard && Catalogue[c].Cloaked == it.Cloaked && Catalogue[c].Hidden == it.Hidden) { it.Piece = c; return; }
        }

        public static LevelEditor FromBlueprint(LevelBlueprint bp)
        {
            var ed = new LevelEditor { Name = bp.Name, Size = bp.Size, PlaneZ = bp.PlaneZ, FailBelowY = bp.FailBelowY, Side = bp.Side };
            var doorOf = new Dictionary<int, int>(); var platOf = new Dictionary<int, int>();
            for (int k = 0; k < bp.Mech.Length; k++) { if (bp.Mech[k].Kind == MechKind.Door) doorOf[bp.Mech[k].Solid] = k; if (bp.Mech[k].Kind == MechKind.Platform) platOf[bp.Mech[k].Mover] = k; }
            var idOfMech = new int[bp.Mech.Length];
            Func<EditKind, float, float, bool, EditItem> add = (kind, hx, hy, bottom) =>
            {
                var it = new EditItem { Id = ed.nextId++, Kind = kind, HalfX = hx, HalfY = hy, HalfZ = hx >= 1f ? hx : Depth, Bottom = bottom, Piece = -1 };
                ed.Items.Add(it); return it;   // 是目录里的哪一件：全部读完（纵深、是不是水、隐形……都定了）再认，见末尾
            };
            for (int s = 0; s < bp.Solids.Length; s++)
            {
                var b = bp.Solids[s]; bool door = doorOf.ContainsKey(s);
                var it = add(door ? EditKind.Door : EditKind.Block, b.Half.X, b.Half.Y, door);
                it.Roll = b.Roll; it.Pos = new Vec3(b.Pos.X, door ? b.Pos.Y - b.Half.Y : b.Pos.Y, b.Pos.Z); it.HalfZ = b.Half.Z;
                // 星球、壳房间里的门：方块体的中心是从底沿球面的“上”升起来的（BodyCentre），倒推不回关卡的上下；门那件机关的位置就是它的底（ARC-R167）
                if (door) { int r = LevelBlueprint.RoomAt(bp.Rooms, b.Pos); if (r >= 0 && bp.Rooms[r].Floor != RoomFloor.Flat) it.Pos = bp.Mech[doorOf[s]].Pos; }
                if (door) { idOfMech[doorOf[s]] = it.Id; it.Latch = bp.Mech[doorOf[s]].Latch; }
                if (Array.IndexOf(bp.HiddenSolids, s) >= 0) it.Hidden = true;
            }
            var seesawEnd = new HashSet<int>();
            for (int k = 0; k < bp.Mech.Length; k++) if (bp.Mech[k].Kind == MechKind.Seesaw) { seesawEnd.Add(bp.Mech[k].Mover); seesawEnd.Add(bp.Mech[k].Mover2); }
            var rt = TableFor(bp.Side, bp.Rooms, bp.Size);   // 球面房间里连在一起的水按地面坐标摆
            for (int m = 0; m < bp.Movers.Length; m++)
            {
                if (seesawEnd.Contains(m)) continue;   // 跷跷板的两块板：由下面那件机关变回一件
                var mv = bp.Movers[m]; var part = mv.Parts[0];
                var it = add(EditKind.Platform, part.Half.X, part.Half.Y, false);
                it.Water = mv.Water;
                it.Pos = new Vec3(mv.A.X, mv.A.Y - part.Half.Y, mv.A.Z); it.PosB = new Vec3(mv.B.X, mv.B.Y - part.Half.Y, mv.B.Z); it.Sec = mv.PeriodSec; it.HalfZ = part.Half.Z;
                if (platOf.ContainsKey(m)) { idOfMech[platOf[m]] = it.Id; it.Return = bp.Mech[platOf[m]].Return; }
                // 连在一起的水（ARC-R178）：一组里的其余几块各是一块水，跟第一块同升同降
                if (mv.Water)
                    for (int k = 1; k < mv.Parts.Length; k++)
                    {
                        var q = mv.Parts[k];
                        var w = add(EditKind.Platform, q.Half.X, q.Half.Y, false);
                        w.Water = true; w.HalfZ = q.Half.Z; w.Sec = it.Sec; w.Return = it.Return;
                        w.Pos = rt != null ? rt.FromAnchor(mv.A, q.Pos) : mv.A + q.Pos;
                        w.PosB = rt != null ? rt.FromAnchor(mv.B, q.Pos) : mv.B + q.Pos;
                    }
            }
            for (int k = 0; k < bp.Mech.Length; k++)
            {
                var p = bp.Mech[k]; EditItem it = null;
                switch (p.Kind)
                {
                    case MechKind.Plate: it = add(EditKind.Plate, p.Radius, 0.07f, true); it.Latch = p.Latch; it.Sec = p.HoldSec; it.People = p.People; break;
                    case MechKind.Bounce: it = add(EditKind.Bounce, p.Radius, 0.1f, true); it.Power = p.Power; break;
                    case MechKind.Rail: it = add(EditKind.Rail, 0.4f, 0.15f, false); it.Power = p.Power; it.PosB = p.Track.B; break;
                    case MechKind.Swing: it = add(EditKind.Swing, 0.3f, 0.3f, false); it.Power = p.Radius; break;
                    case MechKind.Gravity: it = add(EditKind.LowGravity, p.Half.X, p.Half.Y, false); it.Power = p.Power; it.HalfZ = p.Half.Z; break;
                    case MechKind.Wind: it = add(EditKind.Wind, p.Half.X, p.Half.Y, false); it.Power = p.Power; it.Roll = p.Turn.Z; it.HalfZ = p.Half.Z; break;
                    case MechKind.Shooter: it = add(EditKind.Shooter, 0.4f, 0.3f, false); it.Roll = p.Turn.Z; it.Weapon = p.Weapon; break;
                    case MechKind.Teleport: it = add(EditKind.Teleporter, p.Radius, 0.1f, true); it.Return = p.Return; it.PosB = p.Track.B; break;
                    case MechKind.Switch: it = add(EditKind.Switch, p.Radius, p.Radius, false); break;
                    case MechKind.Key: it = add(EditKind.Key, p.Radius, p.Radius, false); break;
                    case MechKind.Hazard:
                        if ((p.Track.B - p.Track.A).Len < 1e-4f) { it = add(EditKind.Spikes, p.Half.X, p.Half.Y, true); it.Weapon = p.Weapon; it.HalfZ = p.Half.Z; }   // 不动的周期障碍就是尖刺
                        else { it = add(EditKind.Hazard, p.Half.X, p.Half.Y, false); it.Weapon = p.Weapon; it.Sec = p.PeriodSec; it.PosB = p.Track.B; it.HalfZ = p.Half.Z; }
                        break;
                    case MechKind.Sensor: it = add(EditKind.Sensor, p.Radius, p.Radius, false); it.Who = p.Who; break;
                    case MechKind.Magnet: it = add(EditKind.Magnet, 0.4f, 0.15f, false); it.PosB = p.Track.B; break;
                    case MechKind.Seesaw:
                    {
                        var ml = bp.Movers[p.Mover]; var mr = bp.Movers[p.Mover2]; var pad = ml.Parts[0];
                        it = add(EditKind.Seesaw, pad.Half.X, pad.Half.Y, false);
                        it.Power = Math.Abs(mr.A.X - ml.A.X) * 0.5f; it.Sec = ml.PeriodSec * 0.5f;
                        it.Pos = new Vec3((ml.A.X + mr.A.X) * 0.5f, (ml.A.Y + ml.B.Y) * 0.5f - pad.Half.Y, ml.A.Z); it.HalfZ = pad.Half.Z;
                        break;
                    }
                    case MechKind.MagnetSwitch: it = add(EditKind.MagnetSwitch, p.Radius, p.Radius, false); break;
                    case MechKind.Relay: it = add(EditKind.Relay, 0.25f, 0.25f, false); break;
                    case MechKind.Timer: it = add(EditKind.Timer, 0.25f, 0.25f, false); it.Sec = p.HoldSec; it.OnSec = p.OnSec; it.OffSec = p.OffSec; break;
                    case MechKind.Crate: it = add(EditKind.Crate, p.Half.X, p.Half.Y, true); break;
                    case MechKind.Emitter: it = add(EditKind.Emitter, 0.35f, 0.25f, false); it.Roll = p.Turn.Z; it.Yaw = p.Turn.X; break;
                    case MechKind.Mirror: it = add(EditKind.Mirror, p.Half.X, p.Half.Y, false); it.Roll = p.Turn.Z; it.RollOn = p.TurnOn.Z; it.Yaw = p.Turn.X; it.YawOn = p.TurnOn.X; break;
                    case MechKind.Receiver: it = add(EditKind.Receiver, p.Radius, p.Radius, false); break;
                }
                if (it != null)
                {
                    it.Pos = p.Kind == MechKind.Hazard ? p.Track.A : p.Pos;
                    if (it.Kind == EditKind.Spikes) it.Pos = (p.Pos.X != p.Track.A.X || p.Pos.Y != p.Track.A.Y || p.Pos.Z != p.Track.A.Z) ? p.Pos : new Vec3(p.Track.A.X, p.Track.A.Y - p.Half.Y, p.Track.A.Z);   // 球面上的尖刺：Pos 就是它的底
                    idOfMech[k] = it.Id;
                }
                var owner = ed.Find(idOfMech[k]);
                owner.All = p.All; owner.Invert = p.Invert;
            }
            for (int k = 0; k < bp.Mech.Length; k++) foreach (int src in bp.Mech[k].Inputs) ed.Find(idOfMech[k]).Inputs.Add(idOfMech[src]);
            if (!bp.NoStart) { var st = add(EditKind.Start, 0.45f, 0.9f, true); st.Pos = bp.Start; }   // 草稿可能还没放（ARC-R187）
            if (!bp.NoGoal) { var go = add(EditKind.Goal, 0.45f, 0.9f, true); go.Pos = bp.Goal; }
            if (bp.HasGoalZone) { var gz = add(EditKind.GoalZone, bp.GoalZoneHalf.X, bp.GoalZoneHalf.Y, true); gz.Pos = bp.GoalZonePos; gz.HalfZ = bp.GoalZoneHalf.Z; }
            foreach (var rm in bp.Rooms) { var ri = add(EditKind.Room, rm.Half.X, rm.Half.Y, false); ri.Pos = rm.Pos; ri.HalfZ = rm.Half.Z; ri.Floor = rm.Floor; }
            foreach (var cr in bp.Cars) { var ci = add(EditKind.Car, 0.9f, 0.5f, true); ci.Pos = cr; }
            foreach (var gd in bp.Guards) { var gi = add(gd.Patrols ? EditKind.GuardPatrol : EditKind.Guard, 0.45f, 0.9f, true); gi.Pos = gd.Pos; gi.PosB = gd.PatrolTo; gi.Guard = gd.Kind; gi.Cloaked = gd.Cloaked; }
            foreach (var c in bp.Checkpoints) { var cp = add(EditKind.Checkpoint, 0.2f, 0.9f, true); cp.Pos = c; }
            foreach (var it in ed.Items) ed.Repiece(it);
            return ed;
        }

        // ------------------------------------------------------------------ 保存（ARC-R71：“必须让玩家搭建完以后自己通关一遍才能保存为蓝图进行使用或分享”）

        /// <summary>
        /// 拿一份通关录像来保存：录像必须是在“此刻这一份”上通关的（改过一点就不算），重放确认过才给出要存的两段文本。
        /// 不行的时候 level、proofText 为 null，why 说原因。
        /// </summary>
        /// <summary>
        /// 存在本机（ARC-R187：“允许用户建造内部世界以后不提交，暂存草稿，只是自己未通关时不能上传”）：什么时候都能存，缺东西也行。
        /// 通关录像对得上这一份（TrySave 的核对）才一起给出 proofText，否则 proofText 是 null、why 说明为什么还不能上传。
        /// 只有名字不能乱写（第一行就是名字）：名字是空的或有空格时返回 null，什么也不存。
        /// </summary>
        public string SaveDraft(LevelProof proof, out string proofText, out string why)
        {
            string level;
            if (TrySave(proof, out level, out proofText, out why)) return level;
            proofText = null;
            if (Name.Length == 0 || Name.IndexOf(' ') >= 0) { why = "the level needs a name without spaces"; return null; }   // 名字写在第一行：有空格就读不回来了
            return ToBlueprint().ToText();
        }

        public bool TrySave(LevelProof proof, out string level, out string proofText, out string why)
        {
            level = null; proofText = null;
            var problems = Problems();
            if (problems.Count > 0) { why = "the level is not valid: " + string.Join("; ", problems.ToArray()); return false; }
            var bp = ToBlueprint();
            if (!bp.VerifyClear(proof, out why)) return false;
            level = bp.ToText(); proofText = proof.ToText();
            return true;
        }
    }
}
