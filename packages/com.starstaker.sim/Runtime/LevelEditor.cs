// 关卡编辑器的模型（统一架构 A4 第六步；IW-028“组件化编辑器支持放置、吸附、配置、事件连接；禁止任意用户脚本”）。
// 用户裁定（2026-12-12 09:35）：ARC-R78 横版关卡用横版侧视来摆；ARC-R79 方块体是固定尺寸的预制件；ARC-R80 连线是从触发的机关拖一条线到被控制的机关。
// 这里只有数据与规矩，不碰画面：界面（客户端）只管把鼠标的动作翻译成这里的几个操作，所以这些操作全部能在测试里跑。
// 编辑器里的东西只有一种存法：关卡蓝图（ARC-01）。打开一份蓝图 = FromBlueprint，编辑完 = ToBlueprint；没有另一种“草稿格式”。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public enum EditKind { Block, Door, Platform, Plate, Switch, Key, Hazard, Sensor, Relay, Timer, Crate, Emitter, Mirror, Receiver, Start, Goal, Checkpoint, Spikes, Shooter, Teleporter, Bounce, Wind, LowGravity, Rail, Swing, Guard, GuardPatrol, Magnet, MagnetSwitch, Seesaw, Car, Room, GoalZone }

    /// <summary>目录里的一种预制件（ARC-R79）。Half：它在侧视平面里的半宽、半高（纵深由关卡定）。Bottom：它的位置指的是底边中点（踩在地上的东西）；否则是中心。</summary>
    public sealed class EditPiece
    {
        public string Name; public EditKind Kind; public float HalfX, HalfY; public bool Bottom;
        public float HalfZ;   // 箱庭里的半纵深；0 是按通常的规矩（宽的件前后与左右一样宽，薄的件 Depth）
        public int Weapon = -1;   // 射击装置开的武器（ARC-R177：攻击范围、伤害、几秒一发都取自武器；要别的节奏就在目录里放另一件）
        public bool Latch; public float Sec; public SensorWho Who;
        public float Power; public int People; public bool Water, Hidden, Cloaked; public GuardKind Guard;
    }

    /// <summary>一条连到别的房间的联动（见 LevelEditor.CrossRoomLinks）。</summary>
    public struct CrossLink { public int Other, Room; public bool From; }

    public sealed class EditItem
    {
        public int Id, Piece;                 // Piece：目录里的编号；-1 是目录里没有的尺寸（从手写的蓝图里读进来的）
        public EditKind Kind; public float HalfX, HalfY;
        public float HalfZ;                   // 半纵深：只在不锁平面的关卡（箱庭）里用；横版关卡里所有东西的纵深都是 LevelEditor.Depth
        public Vec3 Pos;                      // 侧视平面里的位置（Z 是平面的 Z）：中心，或者底边中点（见 Bottom）
        public bool Bottom;
        public Vec3 PosB;                     // 平台、周期障碍：另一头
        public float Roll, RollOn;            // 方块体、发射器、镜子的角度；镜子通了之后的角度
        public RoomFloor Floor;               // 房间：地板的形状（平的、星球、壳）
        public float Yaw, YawOn;              // 箱庭里发射器、镜子的水平朝向（度，任意角度，ARC-R138“不限角度”）；镜子通了之后的。横版里永远是 0
        public bool Latch, Return, All, Invert;
        public float Sec = 6f, OnSec, OffSec; public SensorWho Who;
        public int Weapon = -1;               // 射击装置开的武器（ARC-R177）
        public float Power; public int People;   // 弹跳垫弹多高、气流多快、滑轨多快；压力板要几个人
        public bool Water;                       // 平台：是水（画成水，规则一样）
        public GuardKind Guard;                  // 守卫：是哪种单位
        public bool Cloaked;                     // 守卫：隐形的
        public bool Hidden;                      // 方块：隐形的（眼照到才看得见）
        public readonly List<int> Inputs = new List<int>();   // 它读哪些东西（Id）

        public float CentreY { get { return Bottom ? Pos.Y + HalfY : Pos.Y; } }
    }

    public sealed class LevelEditor
    {
        public const float Depth = 1.5f;          // 横版关卡里方块体的半纵深（占位：与测试关相同）
        public const float SnapDist = 0.35f;      // 边与边差得不到这么多就吸过去（占位）
        public const float RotateStep = 45f;      // 转一下的角度（占位）

        /// <summary>零件目录（占位：BLD-21 说目录由用户之后审阅；尺寸全是 Claude 暂定的）。</summary>
        public static readonly EditPiece[] Catalogue =
        {
            new EditPiece { Name = "START", Kind = EditKind.Start, HalfX = 0.45f, HalfY = 0.9f, Bottom = true },
            new EditPiece { Name = "GOAL", Kind = EditKind.Goal, HalfX = 0.45f, HalfY = 0.9f, Bottom = true },
            new EditPiece { Name = "checkpoint", Kind = EditKind.Checkpoint, HalfX = 0.2f, HalfY = 0.9f, Bottom = true },
            new EditPiece { Name = "guard (melee)", Kind = EditKind.Guard, HalfX = 0.45f, HalfY = 0.9f, Bottom = true },
            new EditPiece { Name = "guard (ranged)", Kind = EditKind.Guard, HalfX = 0.45f, HalfY = 0.9f, Bottom = true, Guard = GuardKind.Ranged },
            new EditPiece { Name = "guard patrol (melee)", Kind = EditKind.GuardPatrol, HalfX = 0.45f, HalfY = 0.9f, Bottom = true },
            new EditPiece { Name = "guard (native)", Kind = EditKind.Guard, HalfX = 0.45f, HalfY = 0.9f, Bottom = true, Guard = GuardKind.Native },
            new EditPiece { Name = "guard (native shooter)", Kind = EditKind.Guard, HalfX = 0.45f, HalfY = 0.9f, Bottom = true, Guard = GuardKind.NativeShooter },
            new EditPiece { Name = "guard (elite)", Kind = EditKind.Guard, HalfX = 0.45f, HalfY = 0.9f, Bottom = true, Guard = GuardKind.Elite },
            new EditPiece { Name = "guard (boss)", Kind = EditKind.Guard, HalfX = 0.45f, HalfY = 0.9f, Bottom = true, Guard = GuardKind.Boss },
            new EditPiece { Name = "guard (melee, cloaked)", Kind = EditKind.Guard, HalfX = 0.45f, HalfY = 0.9f, Bottom = true, Cloaked = true },
            new EditPiece { Name = "floor 8x2", Kind = EditKind.Block, HalfX = 4f, HalfY = 1f },
            new EditPiece { Name = "floor 4x2", Kind = EditKind.Block, HalfX = 2f, HalfY = 1f },
            new EditPiece { Name = "block 2x2", Kind = EditKind.Block, HalfX = 1f, HalfY = 1f },
            new EditPiece { Name = "block 1x1", Kind = EditKind.Block, HalfX = 0.5f, HalfY = 0.5f },
            new EditPiece { Name = "ledge 3x0.5", Kind = EditKind.Block, HalfX = 1.5f, HalfY = 0.25f },
            new EditPiece { Name = "ledge 3x0.5 (hidden)", Kind = EditKind.Block, HalfX = 1.5f, HalfY = 0.25f, Hidden = true },
            new EditPiece { Name = "wall 1x4", Kind = EditKind.Block, HalfX = 0.5f, HalfY = 2f },
            new EditPiece { Name = "door", Kind = EditKind.Door, HalfX = 0.3f, HalfY = 1.75f, Bottom = true },
            new EditPiece { Name = "breakable wall", Kind = EditKind.Door, HalfX = 0.5f, HalfY = 1.75f, Bottom = true, Latch = true },
            new EditPiece { Name = "platform", Kind = EditKind.Platform, HalfX = 1.5f, HalfY = 0.2f, Sec = 6f },
            new EditPiece { Name = "plate (hold)", Kind = EditKind.Plate, HalfX = 0.8f, HalfY = 0.07f, Bottom = true },
            new EditPiece { Name = "plate (stays)", Kind = EditKind.Plate, HalfX = 0.8f, HalfY = 0.07f, Bottom = true, Latch = true },
            new EditPiece { Name = "switch", Kind = EditKind.Switch, HalfX = 0.5f, HalfY = 0.5f },
            new EditPiece { Name = "key", Kind = EditKind.Key, HalfX = 0.7f, HalfY = 0.7f },
            // 会动的横杆、尖刺是固定的预制件（ARC-R180）：大小、来回几秒、伤害都定在件上（伤害与隔多久再扣取自武器），编辑器里不改；尺寸、秒数占位
            new EditPiece { Name = "hazard bar", Kind = EditKind.Hazard, HalfX = 0.3f, HalfY = 0.6f, Sec = 3f, Weapon = MatchRuleSet.WeaponTrapBar },
            new EditPiece { Name = "hazard bar (tall)", Kind = EditKind.Hazard, HalfX = 0.3f, HalfY = 1.2f, Sec = 4f, Weapon = MatchRuleSet.WeaponTrapBar },
            new EditPiece { Name = "hazard bar (fast)", Kind = EditKind.Hazard, HalfX = 0.25f, HalfY = 0.4f, Sec = 1.5f, Weapon = MatchRuleSet.WeaponTrapBar },
            new EditPiece { Name = "sensor", Kind = EditKind.Sensor, HalfX = 1.5f, HalfY = 1.5f },
            new EditPiece { Name = "relay", Kind = EditKind.Relay, HalfX = 0.25f, HalfY = 0.25f },
            new EditPiece { Name = "timer", Kind = EditKind.Timer, HalfX = 0.25f, HalfY = 0.25f, Sec = 3f },
            new EditPiece { Name = "crate", Kind = EditKind.Crate, HalfX = 0.5f, HalfY = 0.5f, Bottom = true },
            new EditPiece { Name = "emitter", Kind = EditKind.Emitter, HalfX = 0.35f, HalfY = 0.25f },
            new EditPiece { Name = "mirror", Kind = EditKind.Mirror, HalfX = 0.7f, HalfY = 0.06f },
            new EditPiece { Name = "receiver", Kind = EditKind.Receiver, HalfX = 0.4f, HalfY = 0.4f },
            new EditPiece { Name = "plate (2 people)", Kind = EditKind.Plate, HalfX = 1.2f, HalfY = 0.07f, Bottom = true, People = 2 },
            new EditPiece { Name = "bounce pad", Kind = EditKind.Bounce, HalfX = 0.7f, HalfY = 0.1f, Bottom = true, Power = 4f },
            new EditPiece { Name = "wind (fan)", Kind = EditKind.Wind, HalfX = 1f, HalfY = 3f, Power = 8f },
            new EditPiece { Name = "rail (slide)", Kind = EditKind.Rail, HalfX = 0.4f, HalfY = 0.15f, Power = 8f },
            // 水是预制件（ARC-R176）：几种形状，多放几块就是更大的水面；不给放大缩小。都能涨（两头），尺寸占位
            new EditPiece { Name = "water 2x2", Kind = EditKind.Platform, HalfX = 1f, HalfY = 1.5f, Sec = 8f, Water = true },
            new EditPiece { Name = "water 6x6", Kind = EditKind.Platform, HalfX = 3f, HalfY = 1.5f, Sec = 8f, Water = true },
            new EditPiece { Name = "water 12x12", Kind = EditKind.Platform, HalfX = 6f, HalfY = 1.5f, Sec = 8f, Water = true },
            new EditPiece { Name = "water 12x4", Kind = EditKind.Platform, HalfX = 6f, HalfY = 1.5f, HalfZ = 2f, Sec = 8f, Water = true },
            new EditPiece { Name = "swing point", Kind = EditKind.Swing, HalfX = 0.3f, HalfY = 0.3f, Power = 3f },
            new EditPiece { Name = "low gravity", Kind = EditKind.LowGravity, HalfX = 3f, HalfY = 3f, Power = 0.3f },
            new EditPiece { Name = "gravity (upside down)", Kind = EditKind.LowGravity, HalfX = 3f, HalfY = 3f, Power = -1f },
            new EditPiece { Name = "car (placeholder)", Kind = EditKind.Car, HalfX = 0.9f, HalfY = 0.5f, Bottom = true },
            new EditPiece { Name = "room 24x10", Kind = EditKind.Room, HalfX = 12f, HalfY = 5f },
            // 终点区（ARC-R206）：一块范围，和房间一样能放大缩小；里面有活着的守卫，停止按钮就罩着。一关最多一块
            new EditPiece { Name = "goal zone (guards inside keep the stop button covered)", Kind = EditKind.GoalZone, HalfX = 5f, HalfY = 3f, Bottom = true },   // 底面贴地：星球、壳上贴着球面（ARC-R207）   // 房间：一块范围（占位的大小），不挡路；放在里面的东西算这个房间的
            new EditPiece { Name = "seesaw", Kind = EditKind.Seesaw, HalfX = 1.5f, HalfY = 0.2f, Sec = 3f, Power = 2.5f },   // 两块板；Power 是板心离中点多远；每块板从中间上下各走 SeesawTravel
            new EditPiece { Name = "magnet strip", Kind = EditKind.Magnet, HalfX = 0.4f, HalfY = 0.15f },
            new EditPiece { Name = "magnet switch", Kind = EditKind.MagnetSwitch, HalfX = 1.2f, HalfY = 1.2f },
            new EditPiece { Name = "plate (countdown)", Kind = EditKind.Plate, HalfX = 0.8f, HalfY = 0.07f, Bottom = true, Sec = 5f },
            new EditPiece { Name = "spikes", Kind = EditKind.Spikes, HalfX = 1f, HalfY = 0.2f, Bottom = true, Weapon = MatchRuleSet.WeaponTrapSpikes },
            new EditPiece { Name = "spikes (small)", Kind = EditKind.Spikes, HalfX = 0.5f, HalfY = 0.2f, Bottom = true, Weapon = MatchRuleSet.WeaponTrapSpikes },
            new EditPiece { Name = "spikes (wide)", Kind = EditKind.Spikes, HalfX = 2f, HalfY = 0.2f, Bottom = true, Weapon = MatchRuleSet.WeaponTrapSpikes },
            new EditPiece { Name = "shooter", Kind = EditKind.Shooter, HalfX = 0.4f, HalfY = 0.3f, Weapon = MatchRuleSet.WeaponTrapShooter },
            new EditPiece { Name = "teleporter", Kind = EditKind.Teleporter, HalfX = 0.6f, HalfY = 0.1f, Bottom = true },
        };

        public string Name = "my-level";   // 蓝图的名字不能有空格
        public float Size = 64f, PlaneZ = 32f, FailBelowY = 0.5f;
        /// <summary>
        /// 横版关卡（真）还是不锁平面的关卡（箱庭，假）。ARC-R125、R132：3D 是一般情况，横版是特例——横版里所有东西都在 PlaneZ 这一个平面上、
        /// 纵深都是 Depth、只能在侧视里编辑；箱庭里每件东西有自己的前后位置和纵深。两种走的是同一套放置、吸附、连线、变成蓝图的代码。
        /// </summary>
        public bool Side = true;
        /// <summary>这一件的半纵深。</summary>
        public float DepthOf(EditItem it) { return Side ? Depth : it.HalfZ; }
        /// <summary>目录里的一件在箱庭里的半纵深（占位的定法；件的大小是固定的，ARC-R78）：宽不到 2 米的薄件（墙、门）纵深 3 米，其余的前后与左右一样宽。</summary>
        public static float BoxDepth(EditPiece d) { return d.HalfZ > 0f ? d.HalfZ : d.HalfX >= 1f ? d.HalfX : Depth; }

        /// <summary>
        /// 目录里第 c 件是不是这个大小：左右、上下对得上；箱庭里前后也要对得上，转过四分之一圈（左右、前后对调）的也认（T 键）。
        /// 横版里纵深都一样，不比。打开蓝图、改完重新认件都走这一处。
        /// </summary>
        static bool SameSize(int c, float hx, float hy, float hz, bool side)
        {
            var d = Catalogue[c];
            if (Math.Abs(d.HalfY - hy) >= 1e-3f) return false;
            if (side) return Math.Abs(d.HalfX - hx) < 1e-3f;
            float dz = BoxDepth(d);
            return (Math.Abs(d.HalfX - hx) < 1e-3f && Math.Abs(dz - hz) < 1e-3f) || (Math.Abs(d.HalfX - hz) < 1e-3f && Math.Abs(dz - hx) < 1e-3f);
        }
        public readonly List<EditItem> Items = new List<EditItem>();
        int nextId = 1;

        public EditItem Find(int id) { foreach (var it in Items) if (it.Id == id) return it; return null; }

        static bool IsSource(EditKind k) { return k == EditKind.Plate || k == EditKind.Switch || k == EditKind.Key || k == EditKind.Sensor || k == EditKind.Relay || k == EditKind.Timer || k == EditKind.Receiver || k == EditKind.MagnetSwitch; }
        static bool TakesInputs(EditKind k) { return k == EditKind.Door || k == EditKind.Platform || k == EditKind.Relay || k == EditKind.Timer || k == EditKind.Emitter || k == EditKind.Mirror || k == EditKind.Hazard || k == EditKind.Spikes || k == EditKind.Shooter || k == EditKind.Teleporter || k == EditKind.Bounce || k == EditKind.Wind || k == EditKind.LowGravity || k == EditKind.Rail || k == EditKind.Swing || k == EditKind.Magnet; }
        static bool IsSolid(EditKind k) { return k == EditKind.Block || k == EditKind.Door; }
        public static bool Turns(EditKind k) { return k == EditKind.Block || k == EditKind.Emitter || k == EditKind.Mirror || k == EditKind.Shooter || k == EditKind.Wind; }
        /// <summary>转的时候外形跟着转的（方块体、镜子）；发射器、射击装置、气流转的只是朝向。</summary>
        static bool BoxTurns(EditKind k) { return k == EditKind.Block || k == EditKind.Mirror; }
        /// <summary>有两头的东西（另一头可以单独拖）：平台、周期障碍的轨迹两端，传送装置的两头。</summary>
        public const float SeesawTravel = 1.5f;   // 占位：跷跷板的每块板从中间往上、往下各能走这么远

        public static bool TwoEnded(EditKind k) { return k == EditKind.Platform || k == EditKind.Hazard || k == EditKind.Teleporter || k == EditKind.Rail || k == EditKind.GuardPatrol || k == EditKind.Magnet; }

        // ------------------------------------------------------------------ 放置、移动、吸附、删除、转

        /// <summary>从目录里拿一件放到 at（鼠标指着的地方当作它的中心）。起点、终点各只有一个：再放就是把原来那个挪过来。</summary>
        public EditItem Place(int piece, float x, float y) { return Place(piece, x, y, PlaneZ); }

        /// <summary>同上，带前后位置（箱庭）。横版关卡里 z 不起作用：一律在 PlaneZ 上。</summary>
        public EditItem Place(int piece, float x, float y, float z)
        {
            if (piece < 0 || piece >= Catalogue.Length) throw new ArgumentException("piece " + piece + " is not in the catalogue (0 to " + (Catalogue.Length - 1) + ")");
            var d = Catalogue[piece];
            EditItem it = null;
            if (d.Kind == EditKind.Start || d.Kind == EditKind.Goal || d.Kind == EditKind.GoalZone) foreach (var o in Items) if (o.Kind == d.Kind) it = o;   // 一关只有一个：再放就是挪过去
            if (it == null)
            {
                it = new EditItem { Id = nextId++, Piece = piece, Kind = d.Kind, HalfX = d.HalfX, HalfY = d.HalfY, HalfZ = BoxDepth(d), Bottom = d.Bottom, Latch = d.Latch, Sec = d.Sec, Who = d.Who, Power = d.Power, People = d.People, Water = d.Water, Guard = d.Guard, Hidden = d.Hidden, Cloaked = d.Cloaked, Weapon = d.Weapon };
                if (d.Water) it.Return = true;                 // 水：通了涨上去、断了落回来
                if (d.Kind == EditKind.Wind) it.Roll = 90f;   // 默认朝上吹
                if (d.Kind == EditKind.Mirror) { it.Roll = 45f; it.RollOn = -45f; }
                if (d.Kind == EditKind.Teleporter) it.Return = true;   // 默认两头都能进
                Items.Add(it);
                float z0 = Side ? PlaneZ : z;
                if (TwoEnded(d.Kind)) { it.Pos = new Vec3(x, y, z0); it.PosB = new Vec3(x + 4f, y, z0); }
            }
            MoveItem(it, x, y, z, true);
            if (it.Water) SyncWater(WaterGroup(it)[0].Id);   // 接上了别的水：跟着那一片同升同降（ARC-R178）
            return it;
        }

        /// <summary>把一件东西挪到（中心在）x、y、z 附近：它的边离别的方块体的边不到 SnapDist 就吸齐（BLD-03 不放格子、贴着表面对准；IW-028 吸附），三个方向各吸各的。平台、障碍的另一头跟着走。横版关卡里 z 一律是 PlaneZ。</summary>
        public void Move(int id, float x, float y) { Move(id, x, y, PlaneZ); }

        public void Move(int id, float x, float y, float z)
        {
            var it = Find(id); MoveItem(it, x, y, z, false);
            if (it != null && it.Water) SyncWater(WaterGroup(it)[0].Id);
        }

        /// <summary>fresh：刚放下（Place）——在球面房间里贴到 SphereLift，不沿用“原来的高度”。</summary>
        void MoveItem(EditItem it, float x, float y, float z, bool fresh)
        {
            if (it == null) return;
            if (Side) z = PlaneZ;
            // 星球、壳房间里（ARC-R165，第 5 步）：贴着球面摆——从球心看过去的方向不变，落到球面上（底放在球面上；起点、检查点这些是脚踩在球面上）
            var table = it.Kind == EditKind.Room ? null : CurvedTable();   // 终点区贴着球面摆（ARC-R207），房间不贴
            if (table != null)
            {
                var spot = table.ToRoom(new Vec3(x, y, z));
                if (!table.LevelSpace(spot.Room))
                {
                    var on = table.ToLevel(new Spot(spot.Room, spot.Pos, fresh ? (it.Bottom ? 0f : SphereLift(it)) : KeepLift(it, table, spot.Room, it.Pos)));
                    Vec3 dd = on - it.Pos;
                    it.Pos = on;
                    if (TwoEnded(it.Kind)) it.PosB = it.PosB + dd;
                    return;
                }
            }
            var c = new[] { x, y, z };
            if (!BoxTurns(it.Kind) || it.Roll % 90f == 0f)
            {
                float[] h = Halves(it);
                var best = new[] { SnapDist, SnapDist, SnapDist }; var snap = new float[3];
                foreach (var o in Items)
                {
                    if (o == it || !(IsSolid(o.Kind) || o.Water) || o.Roll % 90f != 0f) continue;   // 水也吸：几块水拼成一片（ARC-R176）
                    float[] oh = Halves(o); var oc = new[] { o.Pos.X, o.CentreY, o.Pos.Z };
                    for (int a = 0; a < 3; a++)
                    {
                        int b1 = (a + 1) % 3, b2 = (a + 2) % 3;
                        if (Math.Abs(c[b1] - oc[b1]) > h[b1] + oh[b1] + SnapDist || Math.Abs(c[b2] - oc[b2]) > h[b2] + oh[b2] + SnapDist) continue;   // 另外两个方向上挨不着的不吸
                        foreach (float e in new[] { (oc[a] + oh[a]) - (c[a] - h[a]), (oc[a] - oh[a]) - (c[a] + h[a]), (oc[a] - oh[a]) - (c[a] - h[a]), (oc[a] + oh[a]) - (c[a] + h[a]) })
                            if (Math.Abs(e) < best[a]) { best[a] = Math.Abs(e); snap[a] = e; }
                    }
                }
                for (int a = 0; a < 3; a++) c[a] += snap[a];
            }
            var to = new Vec3(c[0], it.Bottom ? c[1] - it.HalfY : c[1], c[2]);
            Vec3 d = to - it.Pos;
            it.Pos = to;
            if (TwoEnded(it.Kind)) it.PosB = it.PosB + d;
        }

        /// <summary>这一件在横、竖、纵三个方向上的半宽（转了 90 度的方块体横竖对调）。</summary>
        float[] Halves(EditItem it)
        {
            bool flip = BoxTurns(it.Kind) && Math.Abs(it.Roll % 180f) == 90f;
            return new[] { flip ? it.HalfY : it.HalfX, flip ? it.HalfX : it.HalfY, DepthOf(it) };
        }

        /// <summary>平台、周期障碍的另一头挪到 x、y。</summary>
        public void MoveEnd(int id, float x, float y) { MoveEnd(id, x, y, PlaneZ); }
        /// <summary>
        /// 把一件东西升高、降低 step 米（编辑器的“工作高度升降一档”；both：有两头的另一头也跟着）。平的房间里是关卡的上下；
        /// 星球、壳房间里是那里的“上”（底贴着球面的东西不动，别的最低到 SphereLift）。
        /// </summary>
        public void Raise(int id, float step, bool both)
        {
            var it = Find(id); if (it == null) return;
            var table = it.Kind == EditKind.Room ? null : CurvedTable();   // 终点区贴着球面摆（ARC-R207），房间不贴
            Func<Vec3, float, Vec3> up = (p, add) =>
            {
                if (table != null) { var sp = table.ToRoom(p); if (!table.LevelSpace(sp.Room)) return table.ToLevel(new Spot(sp.Room, sp.Pos, sp.Y + add)); }
                return new Vec3(p.X, p.Y + add, p.Z);
            };
            if (table != null && !table.LevelSpace(table.ToRoom(it.Pos).Room))
            {
                // 星球、壳房间里：沿那里的“上”直接挪（Move 会贴回原来的高度）；底贴着球面的不动，别的最低到 SphereLift
                if (it.Bottom) return;
                Func<Vec3, Vec3> lift = p => { var sp = table.ToRoom(p); return table.ToLevel(new Spot(sp.Room, sp.Pos, Math.Max(SphereLift(it), sp.Y + step))); };
                it.Pos = lift(it.Pos);
                if (TwoEnded(it.Kind) && both) it.PosB = lift(it.PosB);
                return;
            }
            var c = up(new Vec3(it.Pos.X, it.CentreY, it.Pos.Z), step);
            var b = up(it.PosB, step);
            Move(it.Id, c.X, c.Y, c.Z);
            if (TwoEnded(it.Kind) && both) MoveEnd(it.Id, b.X, b.Y, b.Z);
        }

        /// <summary>
        /// 摆到星球、壳房间里时，这件东西的位置离球面多高：底放在球面上的是 0；跷跷板的中心抬到板走到最低时刚好贴着球面（半个厚度 + 能走的距离）；
        /// 别的东西中心离球面半个高度（ARC-R165、R166）。
        /// </summary>
        /// <summary>
        /// 摆到 room 号球面房间里这件东西离球面多高：底贴着球面的是 0；别的照它原来的高度（was 是它挪动之前在哪——已经在这个房间里、被升高过的，拖着走时保持那个高度），
        /// 最低到 SphereLift；从别的房间拖过来的是 SphereLift（ARC-R165：指着房间里哪儿都贴到球面上；刚放下的见 MoveItem 的 fresh）。
        /// </summary>
        static float KeepLift(EditItem it, RoomTable table, int room, Vec3 was)
        {
            if (it.Bottom) return 0f;
            var before = table.ToRoom(was);
            return before.Room == room ? Math.Max(SphereLift(it), before.Y) : SphereLift(it);
        }

        static float SphereLift(EditItem it)
        {
            if (it.Bottom) return 0f;
            if (it.Kind == EditKind.Seesaw) return it.HalfY + SeesawTravel;
            return it.HalfY;
        }

        public void MoveEnd(int id, float x, float y, float z)
        {
            var it = Find(id); if (it == null || !TwoEnded(it.Kind)) return;
            it.PosB = new Vec3(x, y, Side ? PlaneZ : z);
            // 另一头落在星球、壳房间里：也贴着球面，与这一头同一条（底放在球面上的离球面 0；别的中心离球面半个高度，比如平台，ARC-R166）
            var table = CurvedTable();
            if (table == null) { if (it.Water) SyncWater(id); return; }
            var spot = table.ToRoom(it.PosB);
            if (!table.LevelSpace(spot.Room)) it.PosB = table.ToLevel(new Spot(spot.Room, spot.Pos, KeepLift(it, table, spot.Room, it.PosB)));
            if (it.Water) SyncWater(id);   // 拖的是哪一块的另一头，那一片都照它（ARC-R178）
        }

        /// <summary>摆着的房间，照蓝图里的写法（ToBlueprint 也用它）。</summary>
        public LevelRoom[] RoomList()
        {
            var list = new List<LevelRoom>();
            foreach (var it in Items) if (it.Kind == EditKind.Room) list.Add(new LevelRoom { Pos = new Vec3(it.Pos.X, it.CentreY, it.Pos.Z), Half = new Vec3(it.HalfX, it.HalfY, DepthOf(it)), Floor = it.Floor });
            return list.ToArray();
        }

        /// <summary>有星球、壳房间的箱庭的房间表（与对局里同一个 RoomTable.ForLevel）；横版、没有这种房间（或者房间多到放不下）的是 null。</summary>
        public RoomTable CurvedTable() { return TableFor(Side, RoomList(), Size); }

        static RoomTable TableFor(bool side, LevelRoom[] rooms, float size)
        {
            if (side || rooms == null) return null;
            bool curved = false;
            foreach (var r in rooms) if (r.Floor != RoomFloor.Flat) curved = true;
            if (!curved || rooms.Length >= RoomTable.MaxRooms) return null;
            return RoomTable.ForLevel(rooms, size);
        }

        /// <summary>箱庭里把一件东西水平转四分之一圈：左右的宽和前后的宽对调（墙、门横着摆还是竖着摆）。横版关卡里没有这回事。</summary>
        public void Turn90(int id)
        {
            var it = Find(id); if (it == null || Side) return;
            float t = it.HalfX; it.HalfX = it.HalfZ; it.HalfZ = t;
        }

        /// <summary>
        /// 一条射线（3D 视角里鼠标指着的方向）最先碰到的那件东西；没有返回 null。每件东西按它的长方体算（太小的按 0.3 米算，好点中）；有两头的东西另一头也算。
        /// end：碰到的是不是它的另一头。
        /// </summary>
        public EditItem AtRay(Vec3 from, Vec3 dir, out bool end)
        {
            EditItem hit = null; float bestT = float.MaxValue; end = false;
            for (int pass = 0; pass < 2 && hit == null; pass++)   // 房间是一大块范围：先找里面的东西，什么都没碰到才算碰的是房间
            foreach (var it in Items)
            {
                if (IsArea(it.Kind) != (pass == 1)) continue;
                float[] h = Halves(it);
                for (int a = 0; a < 3; a++) h[a] = Math.Max(h[a], 0.3f);
                float t;
                if (RayBox(from, dir, new Vec3(it.Pos.X, it.CentreY, it.Pos.Z), h, out t) && t < bestT) { bestT = t; hit = it; end = false; }
                if (TwoEnded(it.Kind) && RayBox(from, dir, new Vec3(it.PosB.X, it.PosB.Y + (it.Bottom ? it.HalfY : 0f), it.PosB.Z), h, out t) && t < bestT) { bestT = t; hit = it; end = true; }
            }
            return hit;
        }

        static bool RayBox(Vec3 from, Vec3 dir, Vec3 centre, float[] half, out float t)
        {
            float t0 = 0f, t1 = float.MaxValue; t = 0f;
            float[] o = { from.X - centre.X, from.Y - centre.Y, from.Z - centre.Z }, d = { dir.X, dir.Y, dir.Z };
            for (int a = 0; a < 3; a++)
            {
                if (Math.Abs(d[a]) < 1e-6f) { if (Math.Abs(o[a]) > half[a]) return false; continue; }
                float u = (-half[a] - o[a]) / d[a], v = (half[a] - o[a]) / d[a];
                if (u > v) { float w = u; u = v; v = w; }
                t0 = Math.Max(t0, u); t1 = Math.Min(t1, v);
                if (t0 > t1) return false;
            }
            t = t0; return true;
        }

        /// <summary>转一下（方块体、发射器、镜子）。on：转的是镜子“通了之后”的那个角度。</summary>
        public void Rotate(int id, bool on = false)
        {
            var it = Find(id); if (it == null || !Turns(it.Kind)) return;
            if (!Side && it.Kind == EditKind.Wind) return;   // 箱庭里气流只朝上吹（ARC-R138“气流是纵向方向”）
            if (on && it.Kind == EditKind.Mirror) it.RollOn = Wrap(it.RollOn + RotateStep); else it.Roll = Wrap(it.Roll + RotateStep);
        }
        /// <summary>箱庭里把发射器、镜子的水平朝向定到任意一个角度（ARC-R138：解谜用的激光发射器和镜子“不限角度”）。on：定的是镜子通了之后的。横版里没有这回事。</summary>
        public void SetYaw(int id, float deg, bool on = false)
        {
            var it = Find(id); if (it == null || Side || (it.Kind != EditKind.Emitter && it.Kind != EditKind.Mirror)) return;
            if (on && it.Kind == EditKind.Mirror) it.YawOn = Wrap(deg); else it.Yaw = Wrap(deg);
        }

        static float Wrap(float deg) { while (deg > 180f) deg -= 360f; while (deg <= -180f) deg += 360f; return deg; }

        /// <summary>删掉一件；读它的那些线一起断掉。</summary>
        public void Remove(int id)
        {
            Items.RemoveAll(it => it.Id == id);
            foreach (var it in Items) it.Inputs.Remove(id);
        }

        /// <summary>x、y 处最上面（最后放的）那件东西；没有返回 null。</summary>
        public EditItem At(float x, float y)
        {
            for (int pass = 0; pass < 2; pass++)   // 房间是一大块范围：先找里面的东西，什么都没点到才算点的是房间
            for (int k = Items.Count - 1; k >= 0; k--)
            {
                var it = Items[k];
                if (IsArea(it.Kind) != (pass == 1)) continue;
                float r = Math.Max(it.HalfX, 0.3f), ry = Math.Max(it.HalfY, 0.3f);
                bool flip = BoxTurns(it.Kind) && Math.Abs(it.Roll % 180f) == 90f; if (flip) { float t = r; r = ry; ry = t; }
                if (Math.Abs(x - it.Pos.X) <= r && Math.Abs(y - it.CentreY) <= ry) return it;
                if (TwoEnded(it.Kind) && Math.Abs(x - it.PosB.X) <= r && Math.Abs(y - it.PosB.Y) <= ry) return it;
            }
            return null;
        }

        // ------------------------------------------------------------------ 连线（ARC-R80：从触发的拖到被控制的）

        /// <summary>连一条线：to 读 from。连不了的返回一句话说为什么（界面拿给玩家看的是这句话对应的图示，不是文字——现在占位直接显示）；连上了返回 null。</summary>
        public string Connect(int from, int to)
        {
            EditItem a = Find(from), b = Find(to);
            if (a == null || b == null) return "nothing there";
            if (a == b) return "a part cannot read itself";
            if (!IsSource(a.Kind)) return a.Kind + " gives no on/off to read";
            if (!TakesInputs(b.Kind)) return b.Kind + " is not controlled by anything";
            if (a.Kind == EditKind.Key && b.Kind != EditKind.Door) return "a key only opens doors";
            if (b.Inputs.Contains(from)) return null;
            if (Reads(a, to, 0)) return "that would make a loop";
            b.Inputs.Add(from);
            return null;
        }

        public void Disconnect(int from, int to) { var b = Find(to); if (b != null) b.Inputs.Remove(from); }

        /// <summary>
        /// 联动的标签（ARC-R130：“连线画法用颜色+数字标签来辨识，选中对应开关或机关时才显示”）：每一件被别的东西读着的触发器有一个编号，
        /// 按摆放的先后从 1 起排；颜色跟着编号走。读它的那些件标同一个编号。没有被读着的触发器没有编号。
        /// </summary>
        public const float RoomStep = 1f, RoomMinHalf = 2f;   // 占位：房间一次放大、缩小多少（半宽），最小多大

        /// <summary>一块范围（房间、终点区）：不挡路，大小可以放大缩小，不贴球面，点选时排在最后（先选里面的东西）。</summary>
        public static bool IsArea(EditKind k) { return k == EditKind.Room || k == EditKind.GoalZone; }

        /// <summary>
        /// 把房间、终点区放大或缩小一档（ARC-R145：“房间尺寸不固定大小，允许用户自行扩大，但地图尺寸不应该超过外部世界的最大尺寸”）。
        /// axis：0 左右、1 上下、2 前后（横版里没有前后）。两边一起长，中心不动。上限是关卡的大小：伸到关卡外面的由关卡检查拦住。
        /// </summary>
        public void ResizeRoom(int id, int axis, int steps)
        {
            var it = Find(id); if (it == null || !IsArea(it.Kind)) return;
            float max = Size * 0.5f, d = steps * RoomStep;
            if (axis == 0) it.HalfX = Math.Min(max, Math.Max(RoomMinHalf, it.HalfX + d));
            else if (axis == 1) it.HalfY = Math.Min(max, Math.Max(RoomMinHalf, it.HalfY + d));
            else if (axis == 2 && !Side) it.HalfZ = Math.Min(max, Math.Max(RoomMinHalf, it.HalfZ + d));
            it.Piece = -1; Repiece(it);
        }

        /// <summary>把房间的地板换成下一种：平的 → 星球 → 壳 → 平的（ARC-R144、R153）。横版关卡里的房间只有平的。</summary>
        public void NextFloor(int id)
        {
            var it = Find(id); if (it == null || it.Kind != EditKind.Room || Side) return;
            it.Floor = (RoomFloor)(((int)it.Floor + 1) % RoomFloors.Names.Length);
        }

        /// <summary>房间自己的名字：room-编号（从 1 起）。</summary>
        public static string RoomName(int room) { return room >= 0 ? "room-" + (room + 1) : "outside"; }

        /// <summary>
        /// 连接开关在提示里的名字（ARC-R147：“room-1_1 是指第一个房间的第一个连接开关”）：room-房间编号_它是这个房间里第几个连接开关，都从 1 起，按摆放的先后数。
        /// 连接开关 = 被别的东西读着的触发器。不在任何房间里的叫 outside_N。
        /// 提示写在数字标签旁边（ARC-R151：“开关的名字加为 to，受控机关的名字加 from”）：开关这一头写 “to 开关的名字”，受它控制的机关那一头写 “from 开关的名字”——两头是同一个名字，对得上。
        /// </summary>
        public Dictionary<int, string> LinkNames()
        {
            var read = new HashSet<int>();
            foreach (var it in Items) foreach (int src in it.Inputs) read.Add(src);
            var count = new Dictionary<int, int>(); var names = new Dictionary<int, string>();
            foreach (var it in Items)
            {
                if (!read.Contains(it.Id)) continue;
                int room = RoomOf(it), n;
                count.TryGetValue(room, out n); count[room] = ++n;
                names[it.Id] = (room >= 0 ? "room-" + (room + 1) : "outside") + "_" + n;
            }
            return names;
        }

        /// <summary>这件东西在第几个房间里（按房间摆放的先后，从 0 起）；不在任何房间里是 -1。房间自己不算在房间里。</summary>
        public int RoomOf(EditItem it)
        {
            if (it.Kind == EditKind.Room) return -1;
            return LevelBlueprint.RoomAt(RoomList(), new Vec3(it.Pos.X, it.CentreY, it.Pos.Z));   // 与蓝图、对局同一条（星球房间是一个球，ARC-R168）
        }

        /// <summary>
        /// 这件东西有哪些联动连到了别的房间（ARC-R130：“跨房间时可以使用线的来源提示用户线连到哪个房间”）：
        /// 每一条给出对面那一件、它在第几个房间（-1 是房间外面）、以及方向（from：对面是触发它的；否则对面是被它控制的）。
        /// </summary>
        public List<CrossLink> CrossRoomLinks(int id)
        {
            var list = new List<CrossLink>(); var me = Find(id);
            if (me == null) return list;
            int mine = RoomOf(me);
            foreach (int src in me.Inputs) { var s = Find(src); if (s != null && RoomOf(s) != mine) list.Add(new CrossLink { Other = s.Id, Room = RoomOf(s), From = true }); }
            foreach (var o in Items) if (o.Inputs.Contains(id) && RoomOf(o) != mine) list.Add(new CrossLink { Other = o.Id, Room = RoomOf(o), From = false });
            return list;
        }

        /// <summary>
        /// 传送装置的两头在不在同一个房间（ARC-R185：多星球之间穿梭就是两头在不同房间的传送装置，逻辑与跨房间联动一样——同一份关卡、同一份模拟，
        /// 编辑器里也照跨房间联动那样只提示对面在哪个房间，不把线拉过去）。roomA、roomB 是两头的房间（-1 是房间外面）。
        /// </summary>
        public bool TeleportAcross(EditItem it, out int roomA, out int roomB)
        {
            roomA = roomB = -1;
            if (it == null || it.Kind != EditKind.Teleporter) return false;
            var rooms = RoomList();
            roomA = LevelBlueprint.RoomAt(rooms, it.Pos); roomB = LevelBlueprint.RoomAt(rooms, it.PosB);
            return roomA != roomB;
        }

        public Dictionary<int, int> LinkNumbers()
        {
            var read = new HashSet<int>();
            foreach (var it in Items) foreach (int src in it.Inputs) read.Add(src);
            var numbers = new Dictionary<int, int>();
            foreach (var it in Items) if (read.Contains(it.Id)) numbers[it.Id] = numbers.Count + 1;
            return numbers;
        }

        bool Reads(EditItem it, int id, int depth)
        {
            if (depth > Items.Count) return true;
            foreach (int src in it.Inputs) { if (src == id) return true; var s = Find(src); if (s != null && Reads(s, id, depth + 1)) return true; }
            return false;
        }


        // ------------------------------------------------------------------ 连在一起的水（ARC-R178：“连在一起的水，给它们设置成同升同降就可以了”）

        /// <summary>
        /// 两块水连在一起：在同一个房间里，三个方向上都挨着或叠着（边与边差得不到 SnapDist）。星球、壳房间里按 a 那一片地面坐标量（RoomTable.ToAnchor）。
        /// </summary>
        bool WaterTouches(EditItem a, EditItem b, RoomTable table)
        {
            Vec3 ca = BodyCentre(a, table), cb = BodyCentre(b, table), d = cb - ca;
            if (table != null)
            {
                int ra = table.RoomOfPoint(ca);
                if (table.RoomOfPoint(cb) != ra) return false;
                if (!table.LevelSpace(ra)) d = table.ToAnchor(ca, cb);
            }
            float[] ha = Halves(a), hb = Halves(b);
            return Math.Abs(d.X) <= ha[0] + hb[0] + SnapDist && Math.Abs(d.Y) <= ha[1] + hb[1] + SnapDist && Math.Abs(d.Z) <= ha[2] + hb[2] + SnapDist;
        }

        /// <summary>和这一块连成一片的全部水（含它自己，一块接一块地连过去），按放下的先后（Id）排。不是水的只有它自己。</summary>
        public List<EditItem> WaterGroup(EditItem it)
        {
            var group = new List<EditItem> { it };
            if (!it.Water) return group;
            var table = CurvedTable();
            for (int k = 0; k < group.Count; k++)
                foreach (var o in Items)
                    if (o.Water && !group.Contains(o) && WaterTouches(group[k], o, table)) group.Add(o);
            group.Sort((x, y) => x.Id.CompareTo(y.Id));
            return group;
        }

        /// <summary>以 id 这一块为准：同一片的别的水块用它的另一头（同样的偏移；球面上写在各自那一片地面坐标里）、秒数、回位方式。</summary>
        public void SyncWater(int id)
        {
            var src = Find(id); if (src == null || !src.Water) return;
            var group = WaterGroup(src); if (group.Count < 2) return;
            var table = CurvedTable();
            Vec3 off = table != null ? table.ToAnchor(src.Pos, src.PosB) : src.PosB - src.Pos;
            foreach (var m in group)
            {
                if (m == src) continue;
                m.PosB = table != null ? table.FromAnchor(m.Pos, off) : m.Pos + off;
                m.Sec = src.Sec; m.Return = src.Return;
            }
        }

        /// <summary>取到毫米：球面上的偏移是换算出来的，读回来再写出去末几位会差一点；取整之后蓝图写出来一字不差。</summary>
        static Vec3 Mm(Vec3 v) { return new Vec3((float)Math.Round(v.X, 3), (float)Math.Round(v.Y, 3), (float)Math.Round(v.Z, 3)); }

        /// <summary>一片水变成蓝图时读哪些线：这一片里每一块连的线合在一起（谁连了线都算这一片的）。</summary>
        List<int> InputsOf(EditItem it, Dictionary<int, List<EditItem>> waterOf)
        {
            List<EditItem> g;
            if (!it.Water || waterOf == null || !waterOf.TryGetValue(it.Id, out g) || g.Count < 2) return it.Inputs;
            var all = new List<int>();
            foreach (var m in g) foreach (int src in m.Inputs) if (!all.Contains(src)) all.Add(src);
            return all;
        }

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
