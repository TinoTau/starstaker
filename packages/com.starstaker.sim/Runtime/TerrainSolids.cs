// 方块体接进地形（ARC-04，统一架构 A1）：移动、落脚与滑落、头顶、视线、弹道、寻路问的都是 Terrain 的那几个函数，
// 方块体在这些函数里各加一处，所以玩家、机器人、怪物、客户端预测走的是同一条路。Solids 为 null（现有的所有玩法）时这些函数一步都不多走。
using System;

namespace StarStaker.Sim
{
    public sealed partial class Terrain
    {
        /// <summary>这张场地上的方块体；没有就是 null。由规则集决定（ApplyRules），模拟与客户端各自生成同一份。有会动的方块体时它也不是 null（可以是空的一组）。</summary>
        public SolidSet Solids;

        /// <summary>会动的方块体（移动平台、升降机；以后的载具）。它们的位置是 MoverTick 这个 tick 的位置。</summary>
        public SolidMover[] Movers = new SolidMover[0];
        public int MoverTick = int.MinValue;

        /// <summary>
        /// 把会动的方块体摆到 tick 这一刻的位置。模拟每个 tick 开头调一次；客户端在执行每一条输入之前，用那条输入在服务器上被执行的 tick 来调
        /// （ClientCore：快照的 tick 加上“这条输入比已确认的那条晚几条”），这样预测与服务器用的是同一个位置。
        /// </summary>
        /// <summary>内部关卡的路线（没有为 null）。</summary>
        public InnerCourse Course;

        // ---- 机关在地形里的那一半（统一架构 A4 第二步）：哪些门开着、受控的平台走到了哪。模拟与客户端各有一份，客户端的由快照更新 ----
        /// <summary>这张场地的机关清单（没有为 null）。</summary>
        public MechPart[] Mech;
        /// <summary>
        /// 射击装置最近几发（ARC-R138、R140、R175）：按“第几发 % ShotSlots”存。NaN 是那一发没开火（攻击范围里没人）；
        /// 开了火的：箱庭里是那一刻瞄好的水平方向（弧度），横版里是 0（沿装置自己的朝向）。
        /// 服务器在开火的那个 tick 写，随快照发给客户端；弹丸的位置由它和时间算出来（Bolts.At），两边用的是同一段。
        /// </summary>
        public const int ShotSlots = 4;
        float[][] shooterShots;
        public float[] ShotsOf(int k)
        {
            if (shooterShots == null) shooterShots = new float[Mech.Length][];
            if (shooterShots[k] == null)
            {
                shooterShots[k] = new float[ShotSlots]; for (int n = 0; n < ShotSlots; n++) shooterShots[k][n] = float.NaN;   // 还没开过火
            }
            return shooterShots[k];
        }
        /// <summary>这台射击装置是不是自动瞄准的：不锁平面的关卡（箱庭）里的都是。</summary>
        public bool Aims(int k) { return Course != null && !Course.Side && Mech[k].Kind == MechKind.Shooter; }
        Solid[] levelStatics;          // 关卡全部的静止方块体（含关着的门）；Solids 是其中此刻挡路的那些
        /// <summary>开着的门：第 k 位对应机关清单里的第 k 件。</summary>
        public int DoorsOpen;
        public MoverDrive[] Drive = new MoverDrive[0];

        void LoadMech(SolidLevel level)
        {
            Mech = level.Mech; DoorsOpen = 0; ZonesOn = 0; HasZones = false; HasRails = false; HasSwings = false; HasMagnets = false;
            if (Mech != null) foreach (var part in Mech) { if (part.IsZone) HasZones = true; if (part.Kind == MechKind.Rail) HasRails = true; if (part.Kind == MechKind.Swing) HasSwings = true; if (part.Kind == MechKind.Magnet) HasMagnets = true; }
            levelStatics = level.Statics.Items;
            levelCurved = level.Curved; levelCurvedDoors = false;
            if (Mech != null) foreach (var part in Mech) if (part.Kind == MechKind.Door && part.Curved >= 0) levelCurvedDoors = true;
            Drive = new MoverDrive[level.Movers.Length];
            LoadCurvedMovers(level);
            views = new MechView[Mech != null ? Mech.Length : 0]; viewB = new Vec3[views.Length];
            for (int k = 0; k < views.Length; k++)
            {
                views[k] = ViewAt(Mech[k].Kind == MechKind.Hazard ? Mech[k].Track.A : Mech[k].Pos, Mech[k].Face);   // 障碍、尖刺以轨迹的起点（中心）为原点
                viewB[k] = Mech[k].Track.B;
                if (!views[k].Flat) { var sb = Rooms.ToRoom(Mech[k].Track.B); if (sb.Room == views[k].Room) viewB[k] = ToView(k, sb.Pos, sb.Y); }
            }
            FreePos = new Vec3[level.Movers.Length]; FreeCount = 0;
            crateOf = new int[level.Movers.Length]; crateSlot = new int[level.Movers.Length];
            for (int m = 0; m < crateOf.Length; m++) { crateOf[m] = -1; crateSlot[m] = -1; }
            if (Mech == null) return;
            var problems = new System.Collections.Generic.List<string>();
            LevelBlueprint.CheckMech(Mech, levelStatics.Length, level.Movers, problems);
            if (problems.Count > 0) throw new InvalidOperationException("the level's mechanisms are not valid: " + string.Join("; ", problems.ToArray()));
            for (int k = 0; k < Mech.Length; k++)
            {
                var p = Mech[k];
                if (p.Kind == MechKind.Crate)
                {
                    Drive[p.Mover] = new MoverDrive { Free = true }; FreePos[p.Mover] = p.Pos; Movers[p.Mover].Group.Pose = new SolidPose(p.Pos, 0f); Movers[p.Mover].Prev = Movers[p.Mover].Group.Pose; FreeCount++;
                    crateOf[p.Mover] = k;   // FreePos 在箱子自己的坐标系里（关卡坐标里的房间就是关卡坐标；球面上按弧面，ARC-R169）
                }
                if (p.Kind == MechKind.Seesaw)
                {
                    // 跷跷板（ARC-R86）：两头各是一块只在自己的轨道（高处 A 到低处 B）上走的板，一开始都停在中间
                    foreach (int m2 in new[] { p.Mover, p.Mover2 })
                    {
                        int half = Movers[m2].Track.PeriodTicks / 2;
                        Drive[m2] = new MoverDrive { Driven = true, Rate = 0, PrevRate = 0, Lo = 0, Hi = half, Phase = half / 2, AtTick = 0 };
                    }
                    continue;
                }
                if (p.Kind != MechKind.Platform) continue;
                int period = Movers[p.Mover].Track.PeriodTicks;
                // 来回走的：轨迹时间不设限；“通了过去、断了回来”的：只在起点（0）与另一头（半个周期）之间
                Drive[p.Mover] = new MoverDrive { Driven = true, Rate = p.Return ? -1 : 0, PrevRate = p.Return ? -1 : 0, Lo = p.Return ? 0 : int.MinValue / 2, Hi = p.Return ? period / 2 : int.MaxValue / 2 };
            }
        }

        /// <summary>哪些门开着。变了才重建挡路的方块体，并让 Version 递增。</summary>
        /// <summary>一个身体放在这里会不会嵌进方块体（静止的与会动的）。</summary>
        public bool BlocksBodyAt(int room, float x, float z, float r, float y, float height)
        {
            if (!LevelSpace(room)) { float sg, sh; return SphereBody(room, x, z, r, y, out sg, out sh); }   // 球面房间：弯方块（含会动的）
            if (Solids != null && Solids.BlocksBody(x, z, r, y + StepEps, height - StepEps)) return true;
            for (int m = 0; m < Movers.Length; m++) if (Movers[m].Group.BlocksBody(x, z, r, y + StepEps, height - StepEps)) return true;
            return false;
        }

        /// <summary>弹跳垫、气流此刻哪几件在起作用（每件一位）。模拟每个 tick 算出来；客户端从快照里的机关状态得到。Motor.Step 看它。</summary>
        public int ZonesOn;
        public bool HasZones, HasRails, HasSwings, HasMagnets;

        // ---- 机关自己的坐标系（ARC-R167 之后：范围类机关放进球面房间） ----
        /// <summary>
        /// 一件机关看周围用的坐标系。关卡坐标里的房间：就是关卡坐标（换来换去逐位不变）。球面房间：原点是机关在关卡里写的位置 P，
        /// 在那一处的切平面里摊开——关卡的 X 是那里的长边方向（关卡 X 投到切平面上），Y 是那里的“上”，Z 是宽边方向；离机关不远的地方近似成平地。
        /// 范围类机关（弹跳垫、气流、重力区、滑轨、摆荡点、磁性表面）的算法照原样写，只把人的位置换进这个坐标系、算完再换回去。
        /// </summary>
        public struct MechView
        {
            public bool Flat; public int Room;
            public Vec3 P; public GroundPatch G; public float Alt0;   // 机关在关卡里写的位置、它那一片地面坐标（ARC-R170）、它离球面多高
        }
        MechView[] views = new MechView[0];
        Vec3[] viewB = new Vec3[0];   // 每件机关的另一头（滑轨、磁性表面的 Track.B）在它自己的坐标系里

        /// <summary>关卡里的一点 at（落在 room 号房间）那一处的坐标轴：长边方向（关卡 X 投到切平面上）、上、宽边方向。机关的画法也按它（客户端 SetMechFrame）。</summary>
        public void MechAxes(Vec3 at, out int room, out V3 e1, out V3 up, out V3 e2)
        {
            var spot = Rooms.ToRoom(at); room = spot.Room;
            if (LevelSpace(room)) { e1 = new V3(1f, 0f, 0f); up = new V3(0f, 1f, 0f); e2 = new V3(0f, 0f, 1f); return; }
            V3 eu, ev; ShapeOf(room).Frame(spot.Pos, out eu, out up, out ev);
            e1 = CurvedPart.LevelX(up, eu); e2 = V3.Cross(e1, up);
        }

        /// <summary>第 k 件机关自己的坐标系挪到 q（写在它自己的坐标系里）那一处，三个方向朝哪：画法和模拟同一套轴（带着它水平转的角度 Face；会走的，朝向跟着平移）。平地上返回 false。</summary>
        public bool ViewAxes(int k, Vec3 q, out V3 up, out V3 e2)
        {
            var v = views[k]; up = new V3(0f, 1f, 0f); e2 = new V3(0f, 0f, 1f); if (v.Flat) return false;
            var g = v.G.Moved(q.X - v.P.X, q.Z - v.P.Z); up = g.Up; e2 = g.E2; return true;
        }

        MechView ViewAt(Vec3 at, float face)
        {
            var v = new MechView { P = at };
            V3 e1, up, e2; MechAxes(at, out v.Room, out e1, out up, out e2);
            v.Flat = LevelSpace(v.Room);
            if (v.Flat) return v;
            var spot = Rooms.ToRoom(at);
            v.G = ShapeOf(v.Room).PatchAt(spot.Pos, e1); if (face != 0f) v.G = ShapeOf(v.Room).PatchAt(spot.Pos, v.G.Turned(face)); v.Alt0 = spot.Y;
            return v;
        }

        /// <summary>第 k 件机关管不管 room 号房间里的人：关卡坐标里的房间之间互通（与原来一样）；球面房间里的只管自己那个房间。</summary>
        bool ZoneHere(int k, int room) { return LevelSpace(room) ? views[k].Flat : views[k].Room == room; }

        /// <summary>周期障碍（尖刺、横杆）在 tick 这一刻的中心，在它自己的坐标系里（关卡坐标里的房间就是 Track.At）。</summary>
        public Vec3 HazardCentre(int k, int tick)
        {
            var p = Mech[k];
            if (views[k].Flat) return p.Track.At(tick).Pos;
            return p.Track.A + (viewB[k] - p.Track.A) * p.Track.U(tick);
        }

        /// <summary>
        /// 球面房间里：从第 k 件机关坐标系里的 from 朝 dir（单位向量）直着走（在球面上就是沿弧），走多远碰到弯方块或钻进地面；最远 range。
        /// 每 ViewRayStep 米看一下（占位的精度）。射击装置的弹丸用。
        /// </summary>
        public float ViewRayRange(int k, Vec3 from, Vec3 dir, float range)
        {
            var v = views[k];
            for (float d = ViewRayStep; d < range; d += ViewRayStep)
            {
                Vec2 pos; float y; FromView(k, from + dir * d, out pos, out y);
                if (BlocksAt(v.Room, pos, y)) return d;
            }
            return range;
        }
        public const float ViewRayStep = 0.2f;

        /// <summary>关卡里的一点换进第 k 件机关的坐标系；不在它那个房间里返回 false。</summary>
        public bool LevelToView(int k, Vec3 level, out Vec3 q)
        {
            q = level;
            if (views[k].Flat) return true;
            var sp = Rooms.ToRoom(level);
            if (sp.Room != views[k].Room) return false;
            q = ToView(k, sp.Pos, sp.Y);
            return true;
        }

        /// <summary>第 k 件机关的另一头（滑轨、磁性表面、横杆的 Track.B）在它自己的坐标系里。</summary>
        public Vec3 ViewB(int k) { return viewB[k]; }
        /// <summary>第 k 件机关是不是在球面房间里（它的坐标系不是关卡坐标）。</summary>
        public bool ViewCurved(int k) { return !views[k].Flat; }

        /// <summary>第 k 件机关的坐标系里的一点在关卡（画面）里的哪一点。</summary>
        public Vec3 ViewToLevel(int k, Vec3 q)
        {
            if (views[k].Flat) return q;
            Vec2 pos; float y; FromView(k, q, out pos, out y);
            return Rooms.ToLevel(new Spot(views[k].Room, pos, y));
        }

        /// <summary>room 号房间里的一处（地面坐标、高度）换进第 k 件机关的坐标系。</summary>
        public Vec3 ToView(int k, Vec2 pos, float y)
        {
            var v = views[k];
            if (v.Flat) return new Vec3(pos.X, y, pos.Z);
            float a, h, b; v.G.ToFlat(ShapeOf(v.Room).World(pos, y), out a, out h, out b);   // 换进它那一片地面坐标（ARC-R170）
            return new Vec3(v.P.X + a, v.P.Y + h - v.Alt0, v.P.Z + b);
        }

        /// <summary>第 k 件机关的坐标系里的一点换回房间的地面坐标与高度。</summary>
        public void FromView(int k, Vec3 q, out Vec2 pos, out float y)
        {
            var v = views[k];
            if (v.Flat) { pos = new Vec2(q.X, q.Z); y = q.Y; return; }
            y = v.Alt0 + (q.Y - v.P.Y);
            V3 w = v.G.ToWorld(q.X - v.P.X, y, q.Z - v.P.Z);   // 它那一片地面坐标里的一点在真实空间里（ARC-R170）
            float ignore; ShapeOf(v.Room).ToChart(w.X, w.Y, w.Z, out pos, out ignore);
        }

        /// <summary>第 k 件机关的坐标系里的一段横向位移 d，换成站在 pos（高度 y）的人脚下的地面方向（ShapeOf(room).Step 用的那种）。</summary>
        Vec2 StepFromView(int k, Vec2 pos, float y, Vec2 d)
        {
            var v = views[k];
            if (v.Flat) return d;
            // 在机关的坐标系里走 d，看落到哪，再换成这个人脚下的方向（沿弧走，ARC-R169）
            var q = ToView(k, pos, y);
            Vec2 to; float ty;
            FromView(k, new Vec3(q.X + d.X, q.Y, q.Z + d.Z), out to, out ty);
            return ShapeOf(v.Room).Delta(pos, to);
        }

        /// <summary>
        /// 抓钩摆荡点（ARC-R92，用户 2026-12-12：“人人都能用”——靠近摆荡点按跳跃键就钩上，不需要装备）。
        /// 人在摆荡点下方、离它不超过 Radius（绳长）加 SwingCatch 时按住跳跃键：被一根长 Radius 的绳子拴在点上——离点不会超过绳长，
        /// 所以掉不下去、可以挂着左右荡过去；松开跳跃键就脱钩。to、y 是这一步走完打算到的位置，被绳子拉住时改成绳子够得着的地方。
        /// 没有另记“钩在哪个点上”：每一步都按“按着键、够得着”重新判断（占位：没有甩出去的惯性）。
        /// </summary>
        public bool HangOnSwing(int room, ref Vec2 to, ref float y, ref float velY, InnerRules rules)
        {
            for (int k = 0; k < Mech.Length; k++)
            {
                var p = Mech[k];
                if (p.Kind != MechKind.Swing || (ZonesOn & (1 << k)) == 0 || !ZoneHere(k, room)) continue;
                var q = ToView(k, to, y);
                float dx = q.X - p.Pos.X, dy = q.Y - p.Pos.Y, dz = q.Z - p.Pos.Z;
                float dist = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
                if (dy > 0f || dist > p.Radius + rules.SwingCatch) continue;      // 要在点的下方、够得着
                if (dist <= p.Radius) return true;                                 // 绳子松着：钩上了，但没拉着
                float s = p.Radius / dist;
                FromView(k, new Vec3(p.Pos.X + dx * s, p.Pos.Y + dy * s, p.Pos.Z + dz * s), out to, out y);
                if (velY < 0f) velY = 0f;
                return true;
            }
            return false;
        }

    }

    /// <summary>手写的方块体关卡（A1 的测试关；蓝图与定型做出来之后由蓝图取代，ARC-03）。按名字取，模拟与客户端各自生成同一份。</summary>
    public static class SolidLevels
    {
        /// <summary>A1 的方块体测试场：手写的，不是关卡蓝图。</summary>
        public const string YardName = "yard";
        /// <summary>载具试验场的坡道与台阶（ARC-R229）：手写的，不是关卡蓝图。地面与池塘是 Landform.Yard 的高度场。</summary>
        public const string VehicleYardName = "vehicle-yard";
        /// <summary>手写的（不是关卡蓝图，没有房间表）。</summary>
        public static bool HandWritten(string name) { return name == YardName || name == VehicleYardName; }
        public static SolidLevel Build(string name, int tickHz)
        {
            switch (name)
            {
                case YardName: return Yard(tickHz);
                case VehicleYardName: return VehicleYard();
                default: return Blueprint(name).Build(tickHz);   // 其余的都是关卡蓝图：内置的，或者登记进来的（玩家搭的）
            }
        }

        // ---- 关卡蓝图的登记处：按名字取。内置的两份写在 Level.cs；玩家搭的由宿主（验证通关、开房间）登记进来 ----
        static readonly Registry<LevelBlueprint> registered = new Registry<LevelBlueprint>();

        /// <summary>内置关卡的名字（建筑挂关卡时编辑器列出来给建造者选，ARC-R203）。</summary>
        public static readonly string[] BuiltInLevels = { "side-test", "lift-test", "puzzle-test", "showcase", "box-test", "rooms-test" };

        /// <summary>登记进来的那一份（玩家搭的、传上来的）；内置的、手写的、没登记过的是 null。</summary>
        public static LevelBlueprint Registered(string name) { return registered.Find(name); }

        /// <summary>内置的第几张是不是横版（造一份关卡要时间：只算一次）。</summary>
        public static bool BuiltInSide(int level)
        {
            if (builtInSide == null) { var side = new bool[BuiltInLevels.Length]; for (int i = 0; i < side.Length; i++) side[i] = Blueprint(BuiltInLevels[i]).Side; builtInSide = side; }
            return builtInSide[level];
        }
        static bool[] builtInSide;

        /// <summary>
        /// 能挂在一栋建筑上的关卡的编号，按列出来的先后（STN-R135 第 4 步）：自己传的在最前，再是内置的，再是别人传的；外墙只列横版、设施只列箱庭（ARC-R14）。
        /// served：服务器 GET /levels 的每一行（编号、side 或 box、mine 或 -、名字……），同一类里照服务器的先后（新传的在前）；null 是没取到。
        /// </summary>
        public static System.Collections.Generic.List<string> Hangable(bool side, System.Collections.Generic.List<string[]> served)
        {
            var mine = new System.Collections.Generic.List<string>(); var others = new System.Collections.Generic.List<string>();
            if (served != null) foreach (var row in served) if ((row[1] == "side") == side) (row[2] == "mine" ? mine : others).Add(row[0]);
            for (int i = 0; i < BuiltInLevels.Length; i++) if (BuiltInSide(i) == side) mine.Add(BuiltInLevels[i]);
            mine.AddRange(others); return mine;
        }

        public static LevelBlueprint Blueprint(string name)
        {
            switch (name)
            {
                case "side-test": return Levels.SideTest();
                case "lift-test": return Levels.LiftTest();
                case "puzzle-test": return Levels.PuzzleTest();
                case "showcase": return Levels.Showcase();
                case "box-test": return Levels.BoxTest();
                case "rooms-test": return Levels.RoomsTest();
            }
            var found = registered.Find(name);
            if (found != null) return found;
            throw new ArgumentException("solid level '" + name + "' is not known; built in: yard, side-test, lift-test, puzzle-test, showcase, box-test, rooms-test; and whatever was registered");
        }

        /// <summary>登记一份关卡蓝图，返回取它用的名字（由它的内容算出来：同一份内容得到同一个名字）。不合规矩的蓝图直接报错。</summary>
        public static string Register(LevelBlueprint bp)
        {
            var problems = bp.Validate();
            if (problems.Count > 0) throw new ArgumentException("level blueprint '" + bp.Name + "' is not valid: " + string.Join("; ", problems.ToArray()));
            string name = "level:" + bp.Hash().ToString("x16");
            registered.Put(name, bp);
            return name;
        }

        /// <summary>
        /// 测试场（48 米见方的平地上）：一堵转了 30 度的宽墙（顶上站得住）、一堵转了 60 度的窄墙（顶上站不住）、
        /// 一段 25 度的坡道通到一个平台、一块 55 度的陡板（站不住）、两块拼成的矮台、一块悬空的板（底下能走、头会顶到）；
        /// 会动的：一块贴着地面来回平移的板、一台在地面与平台高度之间升降的升降机、一块原地慢慢转的转盘。尺寸与速度都是为了试验，不是规则。
        /// </summary>
        // 载具试验场的坡道、台阶：角度、高度对着载具的占位数值挑的（轮子 0.6、履带 1.0、步足 1.4 的坡度；轮子 0.3、履带 0.6、步足 1.2 的台阶，ARC-R233）
        public static readonly float[] VehicleYardRampDeg = { 20f, 30f, 40f, 50f }, VehicleYardRampZ = { 68f, 75f, 82f, 89f };
        public static readonly float[] VehicleYardStepHeight = { 0.25f, 0.5f, 1f, 1.5f }, VehicleYardStepZ = { 8f, 15f, 22f, 29f };
        public const float VehicleYardRampTopX = 48f, VehicleYardRampTop = 2.5f, VehicleYardStepX = 48f, VehicleYardLaneHalf = 2.75f;

        /// <summary>
        /// 载具试验场的方块体：北边四条坡道（20、30、40、50 度，各自通到一个 2.5 米高的平台，沿 +x 升高），南边四级台阶（0.25、0.5、1、1.5 米高的方台），
        /// 出生点正东一根梁底离地 2.3 米的低梁。
        /// 平地与池塘在高度场里（Landform.Yard）。尺寸为了试验，不是规则。
        /// </summary>
        static SolidLevel VehicleYard()
        {
            var list = new System.Collections.Generic.List<Solid>();
            float top = VehicleYardRampTop, x1 = VehicleYardRampTopX, w = VehicleYardLaneHalf;
            for (int k = 0; k < VehicleYardRampDeg.Length; k++)
            {
                double a = VehicleYardRampDeg[k] * Math.PI / 180.0;
                float len = top / (2f * (float)Math.Sin(a)), run = (float)Math.Cos(a) * len, rise = (float)Math.Sin(a) * len, z = VehicleYardRampZ[k];
                list.Add(Solid.Turned(new Vec3(x1 - run, rise - 0.2f, z), new Vec3(len, 0.2f, w), 0f, 0f, VehicleYardRampDeg[k]));   // 坡道：沿 +x 升高
                list.Add(Solid.Aligned(new Vec3(x1 + 4f, top * 0.5f - 0.1f, z), new Vec3(4f, top * 0.5f, w)));                          // 平台
            }
            for (int k = 0; k < VehicleYardStepHeight.Length; k++)
            {
                float h = VehicleYardStepHeight[k];
                list.Add(Solid.Aligned(new Vec3(VehicleYardStepX, h * 0.5f, VehicleYardStepZ[k]), new Vec3(4f, h * 0.5f, w)));   // 台阶：一块方台
            }
            // 一根悬空的低梁（ARC-R247 车身多高就按多高算）：梁底离地 VehicleYardBeamBottom，矮的车从底下钻过去，高的过不去
            list.Add(Solid.Aligned(new Vec3(VehicleYardBeamX, VehicleYardBeamBottom + 0.15f, VehicleYardBeamZ), new Vec3(0.3f, 0.15f, 4f)));
            return new SolidLevel { Statics = new SolidSet(list.ToArray()), Movers = new SolidMover[0] };
        }
        public const float VehicleYardBeamX = 40f, VehicleYardBeamZ = 48f, VehicleYardBeamBottom = 2.3f;

        static SolidLevel Yard(int tickHz)
        {
            float rampLen = 4f, rampRise = (float)Math.Sin(25.0 * Math.PI / 180.0) * rampLen, rampRun = (float)Math.Cos(25.0 * Math.PI / 180.0) * rampLen;
            float deck = 2f * rampRise;   // 坡道顶端的高度：平台与它齐平
            float deckTop = deck - 0.1f;
            var statics = new SolidSet(new[]
            {
                Solid.Turned(new Vec3(14f, 1.5f, 34f), new Vec3(5f, 1.5f, 1.5f), 30f, 0f, 0f),            // 宽墙：顶面 3 米宽
                Solid.Turned(new Vec3(34f, 1.5f, 34f), new Vec3(5f, 1.5f, 0.25f), 60f, 0f, 0f),           // 窄墙：顶面 0.5 米宽
                Solid.Turned(new Vec3(24f - rampRun, rampRise - 0.2f, 14f), new Vec3(rampLen, 0.2f, 1.5f), 0f, 0f, 25f),   // 坡道：沿 +x 升高
                Solid.Aligned(new Vec3(27f, deck * 0.5f - 0.1f, 14f), new Vec3(3f, deck * 0.5f - 0.1f + 0.1f, 3f)),       // 平台：坡道通上来
                Solid.Turned(new Vec3(38f, 1.6f, 14f), new Vec3(2.5f, 0.2f, 2f), 0f, 0f, 55f),            // 陡板
                Solid.Aligned(new Vec3(9f, 0.5f, 20f), new Vec3(1f, 0.5f, 1.5f)),                         // 矮台（两块拼成）
                Solid.Aligned(new Vec3(11f, 0.5f, 20f), new Vec3(1f, 0.5f, 1.5f)),
                Solid.Aligned(new Vec3(24f, 3.2f, 26f), new Vec3(3f, 0.2f, 3f)),                          // 悬空的板：板底离地 3 米
            });
            // 会动的三组：形状写在各自的坐标里（顶面在各自的 y = 0）
            var plate = new SolidSet(new[] { Solid.Aligned(new Vec3(0f, -0.1f, 0f), new Vec3(2f, 0.1f, 2f)) });
            var movers = new[]
            {
                // 平移的板：顶面离地 0.2 米（迈得上去），在 x = 8 到 16 之间来回，一个来回 8 秒
                new SolidMover { Group = new SolidGroup(plate, new SolidPose()), Track = new SolidTrack { A = new Vec3(8f, 0.2f, 6f), B = new Vec3(16f, 0.2f, 6f), PeriodTicks = 8 * tickHz } },
                // 升降机：贴着平台的 +z 一侧，在离地 0.2 米与平台顶面之间升降，一个来回 6 秒
                new SolidMover { Group = new SolidGroup(plate, new SolidPose()), Track = new SolidTrack { A = new Vec3(27f, 0.2f, 19f), B = new Vec3(27f, deckTop, 19f), PeriodTicks = 6 * tickHz } },
                // 转盘：原地每秒转 30 度
                new SolidMover { Group = new SolidGroup(plate, new SolidPose()), Track = new SolidTrack { A = new Vec3(40f, 0.2f, 24f), B = new Vec3(40f, 0.2f, 24f), PeriodTicks = 0, YawDegPerTick = 30f / tickHz } },
            };
            return new SolidLevel { Statics = statics, Movers = movers };
        }
    }
}
