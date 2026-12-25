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
        public RoomFloor Floor;   // 房间：地板的形状（星球、壳各是目录里的一件，STN-R151）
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
        public float Yaw, YawOn;              // 箱庭里方块（STN-R142.3）、发射器、镜子的水平朝向（度；发射器、镜子任意角度，ARC-R138“不限角度”）；镜子通了之后的。横版里永远是 0
        public bool Latch, Return, All, Invert;
        public float Sec = 6f, OnSec, OffSec; public SensorWho Who;
        public int Weapon = -1;               // 射击装置开的武器（ARC-R177）
        public float Power; public int People;   // 弹跳垫弹多高、气流多快、滑轨多快；压力板要几个人
        public bool Water;                       // 平台：是水（画成水，规则一样）
        public GuardKind Guard;                  // 守卫：是哪种单位
        public bool Cloaked;                     // 守卫：隐形的
        public bool Hidden;                      // 方块：隐形的（眼照到才看得见）
        public List<int> Inputs { get; private set; } = new List<int>();   // 它读哪些东西（Id）
        /// <summary>抄一件（手上举着的样子用）：编号一样，线不抄。</summary>
        public EditItem Copy() { var c = (EditItem)MemberwiseClone(); c.Inputs = new List<int>(); return c; }

        public float CentreY { get { return Bottom ? Pos.Y + HalfY : Pos.Y; } }
    }

    public sealed partial class LevelEditor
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
            new EditPiece { Name = "planet room (radius 10)", Kind = EditKind.Room, HalfX = 10f, HalfY = 10f, Floor = RoomFloor.Planet },   // 半径占位；摆上以后能改
            new EditPiece { Name = "shell room (radius 10)", Kind = EditKind.Room, HalfX = 10f, HalfY = 10f, Floor = RoomFloor.Shell },
        };
        /// <summary>目录里叫 name 的是第几件（内置的关卡、测试按名字摆东西）；没有就报错。</summary>
        public static int PieceNamed(string name)
        {
            int k = Array.FindIndex(Catalogue, c => c.Name == name);
            if (k < 0) throw new InvalidOperationException("no editor piece named " + name);
            return k;
        }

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

    }
}
