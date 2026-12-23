// 内部关卡用到的类型：定型好的关卡、机关零件、房间、守卫、关卡流程（2026-12-14 原样拆出：代码文件不超过 500 行）
using System;

namespace StarStaker.Sim
{
    /// <summary>一张方块体关卡：静止的一组，加上会动的几组。</summary>
    public sealed class SolidLevel
    {
        public SolidSet Statics; public SolidMover[] Movers;
        /// <summary>星球、壳房间里的会动的方块体（ARC-R166）：它们在 Movers 里占着位置（序号、受机关控制都照旧），但那一组没有关卡坐标里的方块，形状在这里。</summary>
        public CurvedMover[] CurvedMovers = new CurvedMover[0];
        /// <summary>放在星球、壳房间里的方块体，已经换成跟着球面弯的方块（ARC-R156、R158）：不在 Statics 里（那是关卡坐标里的方块体）。</summary>
        public CurvedPart[] Curved = new CurvedPart[0];
        /// <summary>内部关卡的那一半（统一架构 A4）；测试场没有，为 null。</summary>
        public InnerCourse Course;
        /// <summary>机关（统一架构 A4 第二步）；没有为 null。</summary>
        public MechPart[] Mech;
    }

    /// <summary>
    /// 机关的种类（IW-020、IW-037 的第一批）。前两种是触发器（给出“通 / 断”），后两种是被控制的东西（读触发器）。
    /// Plate 压力板：有人站在上面就通；Latch 为真时踩过一次就一直通。Switch 开关：挨一下攻击切换一次（ARC-R65）。
    /// Door 门：通了就开（它的方块体不再挡路），断了就关——门框里有人时等人走开再关（ARC-R66）。
    /// Platform 受控的平台、升降机：通着的时候沿自己的轨迹走，断了就停在原地；Return 为真的是另一种——通了走到另一头停住，断了自己走回起点。
    /// Key 钥匙卡（ARC-R68、R131）：碰到就捡起、带着走，失败回检查点也留在身上；队里任何人走到读它的那扇门跟前，门就开，钥匙卡用掉。它也是触发器：用掉了才算“通”。
    /// Sensor 感应器：它的范围里（一个球）有它认的人就通——不用踩着，路过、跳过去都算。
    /// Relay 线路（IW-020 的“能源传导”、IW-037 的“能源线路”）：自己不感应什么，把读到的几件按“任何一件 / 全部 / 反过来”合成一个通断，再给后面的用。
    /// Timer 定时器：不读别的时自己按“通 OnSec、断 OffSec”循环；读了别的时是延时——读到通就通，读到断之后再通 HoldSec 才断。
    /// Crate 箱子（ARC-R73，用户 2026-12-12 09:13：“搬运物体只有推”）：一个可以推着走的长方体，挡路、能站上去、压得住压力板、挡得住能源光束；没有托着就往下掉。
    /// Emitter 发射器、Mirror 镜子、Receiver 接收器（ARC-R74：“反射板是镜子，有独立的能源光束，不是玩家的子弹或者光束”）：
    ///   发射器沿自己的朝向射出一束能源光束（不读别的就一直开着）；光束碰到镜子按镜面反射，碰到方块体、箱子就断；照到接收器，接收器就通。
    ///   镜子读了别的机关时有两个角度：断着用 Turn，通了用 TurnOn（用开关把镜子转过去）。
    /// Bounce 弹跳垫（ARC-R86）：踩在上面就被弹起来，弹到 Power 米高。Wind 气流（ARC-R86）：一个长方体的范围（Pos 是中心、Half 是半边长），
    ///   里面的人沿它的朝向（Turn）被吹着走，速度 Power 米/秒：朝上的把人托起来，横着的把人推着走。两样读了别的机关都只在通的时候起作用。
    ///   这两样改的是人的移动，所以写在移动的规则里（Terrain.ApplyZones，Motor.Step 调），服务器与客户端预测是同一段。
    /// 压力板的 People（ARC-R86“多人同时触发”）：大于 0 时要这么多名玩家同时踩着才通，箱子不算；这一局人不够时按在场的人数算（ARC-R199）。
    /// Shooter 定期射击的装置（ARC-R82、R85）：每隔 PeriodSec 沿自己的朝向（Turn）射出一发，飞到碰上方块体为止；打中人扣 Damage 点护盾。读了别的机关就只在通的时候射。
    /// Teleport 传送装置（ARC-R82）：踩到 Pos 处的那一头就到 Track.B 处的另一头；Return 为真时两头都能进。读了别的机关就只在通的时候能用。
    /// 尖刺（ARC-R82）就是一根不动的周期障碍（Track.A 与 Track.B 相同）。触发倒计时的压力板（ARC-R82、R83）是 HoldSec 大于 0 的压力板：踩一下通 HoldSec 秒，时间到了就断。
    /// Hazard 周期障碍（ARC-R69）：一块按自己的轨迹来回走的长方体，不挡路，碰到它的人扣护盾。可以不读触发器（一直开着），读了就只在通的时候伤人。
    /// </summary>
    public enum MechKind : byte { Plate = 0, Switch = 1, Door = 2, Platform = 3, Key = 4, Hazard = 5, Sensor = 6, Relay = 7, Timer = 8, Crate = 9, Emitter = 10, Mirror = 11, Receiver = 12, Shooter = 13, Teleport = 14, Bounce = 15, Wind = 16, Gravity = 17, Rail = 18, Swing = 19, Magnet = 20, MagnetSwitch = 21, Seesaw = 22 }

    /// <summary>感应器认谁：玩家、玩家的敌人（怪物与敌方单位）、谁都算。</summary>
    public enum SensorWho : byte { Players = 0, Hostiles = 1, Anyone = 2 }

    /// <summary>
    /// 一件机关。触发器用 Pos、Radius（压力板还有 Latch）；门用 Solid（它是关卡静止方块体里的第几块）；平台用 Mover（第几组会动的方块体）。
    /// 被控制的东西用 Inputs 指明读哪几件触发器（按它们在清单里的编号）：All 为假是“任何一件通了就算通”，为真是“全部通了才算”；Invert 把结果反过来。
    /// 连接的规矩（IW-037、IWA-05）：一件机关只能读清单里排在它前面的、给得出通断的机关。这样连不出环，每个 tick 按清单的次序算一遍就都是最新的；
    /// 编辑器保存时把玩家连的线排成这个次序（连成环的排不出来，保存不了）。
    /// </summary>
    public sealed class MechPart
    {
        public MechKind Kind;
        public Vec3 Pos; public float Radius; public bool Latch;
        public float Power;                       // 弹跳垫弹多高（米）；气流的速度（米/秒）
        public int People;                        // 压力板：要几名玩家同时踩着（0：谁踩都行，箱子也行）
        public int Solid = -1, Mover = -1;
        /// <summary>门在星球、壳房间里（ARC-R167）：它的方块体是一块弯方块，这是它在 SolidLevel.Curved 里的序号（这时 Solid 是 -1）；不是这种门的是 -1。</summary>
        public int Curved = -1;
        public bool Return;                       // 平台：通了走到另一头停住，断了自己走回起点
        public Vec3 Half; public SolidTrack Track;   // 周期障碍：半边长、轨迹（位置只由 tick 决定）；碰一下扣多少、隔多久再扣取自它的武器（Weapon）
        public float PeriodSec;                   // 周期障碍的轨迹一个来回多少秒（关卡蓝图里写秒；定型时换成 Track.PeriodTicks）
        public SensorWho Who;                     // 感应器认谁
        public float OnSec, OffSec, HoldSec;      // 定时器
        public Vec3 Turn, TurnOn;                 // 发射器、镜子的朝向（偏航、俯仰、滚转，度；含义同 Solid.Turned）；镜子通了之后用 TurnOn
        public float Face;                        // 在星球、壳上时，它的坐标系绕那里的“上”水平转了多少度（STN-R153.3；平地上不用；发射器、镜子用 Turn，门、平台写在方块体的 Yaw 里）
        public int Mover2 = -1;   // 跷跷板的另一头（Mover 是这一头）
        public int Weapon = -1;   // 射击装置、尖刺、横杆的武器（MatchRuleSet.Weapons 的编号，ARC-R177、R180）：伤害、冷却（射击装置还有攻击范围、弹速）都取自它
        public int[] Inputs = new int[0]; public bool All, Invert;
        /// <summary>给得出“通 / 断”、可以被后面的机关读的：压力板、开关、钥匙、感应器、线路、定时器。</summary>
        public bool IsSource { get { return Kind == MechKind.Plate || Kind == MechKind.Switch || Kind == MechKind.Key || Kind == MechKind.Sensor || Kind == MechKind.Relay || Kind == MechKind.Timer || Kind == MechKind.Receiver || Kind == MechKind.MagnetSwitch; } }
        /// <summary>自己感应外界、不读别的机关的。</summary>
        /// <summary>改变人怎么移动的范围类机关（弹跳垫、气流、重力区）：它们通没通要让移动的规则知道（Terrain.ZonesOn）。</summary>
        public bool IsZone { get { return Kind == MechKind.Bounce || Kind == MechKind.Wind || Kind == MechKind.Gravity || Kind == MechKind.Rail || Kind == MechKind.Swing || Kind == MechKind.Magnet; } }
        public bool IsSensing { get { return Kind == MechKind.Plate || Kind == MechKind.Switch || Kind == MechKind.Key || Kind == MechKind.Sensor || Kind == MechKind.Receiver || Kind == MechKind.Crate || Kind == MechKind.MagnetSwitch; } }
    }

    /// <summary>钥匙的状态（MechState 里的那个字节）。只有 Used 算“通”。</summary>
    /// <summary>关卡里的一个房间：一块长方体范围（见 LevelBlueprint.Rooms）。</summary>
    public struct LevelRoom { public Vec3 Pos, Half; public RoomFloor Floor; }

    /// <summary>
    /// 房间的地板是什么形状（ARC-R144、R153：“迷你星球的每个星球也应该是房间，只是把地板变成球形，壳中斗同理”“允许一个内部世界里存在不同地板的房间”）。
    /// Flat 平的；Planet 星球（站在球的外面）；Shell 壳（站在球壳的内壁上）。球的半径是房间三个方向里最小的那个半宽。
    /// 现在这只是关卡里记下来的数据：对局里按它来走路、受重力还没有做（见设计文档第四十六节的做法与分步）。
    /// </summary>
    public enum RoomFloor : byte { Flat = 0, Planet = 1, Shell = 2 }
    public static class RoomFloors
    {
        public static readonly string[] Names = { "flat", "planet", "shell" };
        public static bool TryParse(string s, out RoomFloor f) { int k = Array.IndexOf(Names, s); f = (RoomFloor)Math.Max(0, k); return k >= 0; }
    }

    public static class KeyState { public const byte Home = 0, Carried = 1, Used = 2; }

    /// <summary>
    /// 受机关控制的一组会动的方块体走到了哪：Phase 是 AtTick 那一刻的“轨迹时间”，之后每个 tick 加 Rate（1 往前、0 停、-1 往回），
    /// 夹在 Lo 与 Hi 之间（走到头就停住）。PrevRate 是 AtTick 之前的速率（算“上一个 tick 在哪”要用）。
    /// </summary>
    /// Free：这一组不走轨迹，位置由对局自己记着（箱子）：见 Terrain.FreePos。
    /// <summary>箱子的状态字节：低位是已经挨了几下（ARC-R77：打 3 下打破、回到原处、清零）；Lost：掉出关卡了，等着回原处。</summary>
    public static class CrateState { public const byte HitMask = 0x0F, Lost = 0x80; }

    public struct MoverDrive { public bool Driven, Free; public int Rate, PrevRate, Phase, AtTick, Lo, Hi; }

    /// <summary>
    /// 一份内部关卡的路线：起点、检查点、终点、掉到多低算失败；横版关卡还有“锁在哪个平面上”（ARC-R60）。
    /// 起点与检查点上方必须是空的：人出现在那一处最高的方块体顶面上（Terrain.StandHeight）。
    /// </summary>
    /// <summary>关卡里的一个守卫（ARC-R105，用户 2026-12-12 13:01：“巡逻单位可以使用占位机器人，用于测试主副武器的攻击和套装效果”）：站在 Pos，近战或远程的机器人，敌对。</summary>
    /// <summary>
    /// 守卫是哪种单位（ARC-R108，用户 2026-12-12 13:29：“守卫就使用PVE机器人占位即可，土著堡垒里的守卫就是土著”；ARC-R118 提到小怪、精英、首领守卫）。
    /// 文本里的名字见 GuardKinds.Names；用的单位见 GuardKinds.Unit。
    /// </summary>
    public enum GuardKind : byte { Melee = 0, Ranged = 1, Native = 2, NativeShooter = 3, Elite = 4, Boss = 5 }

    public static class GuardKinds
    {
        public static readonly string[] Names = { "melee", "ranged", "native", "native-shooter", "elite", "boss" };
        static readonly short[] units = { MatchRuleSet.UnitRobotMelee, MatchRuleSet.UnitRobotRanged, MatchRuleSet.UnitNativeGrunt, MatchRuleSet.UnitNativeShooter, MatchRuleSet.UnitNativeElite, MatchRuleSet.UnitNativeBoss };
        public static short Unit(GuardKind k) { return units[(int)k]; }
        public static bool TryParse(string name, out GuardKind k) { int i = Array.IndexOf(Names, name); k = (GuardKind)Math.Max(i, 0); return i >= 0; }
    }

    public struct LevelGuard
    {
        public Vec3 Pos; public GuardKind Kind;
        public bool Patrols; public Vec3 PatrolTo;   // 巡逻的守卫（ARC-R122）：没有目标时在 Pos 和 PatrolTo 之间来回走
        public bool Cloaked;   // 隐形的守卫（ARC-R110）：一直带着迷彩，眼（反隐形）照得见；它出手时短暂显形，和烟雾迷彩同一条规则
    }

    public sealed class InnerCourse
    {
        public Vec3 Start;
        public Vec3[] Checkpoints = new Vec3[0];
        public Vec3 Goal;
        public bool HasGoalZone; public float GoalZoneFace; public Vec3 GoalZonePos, GoalZoneHalf;   // 终点区（ARC-R206、R207）：底面中心与半边长（见 LevelBlueprint.GoalZonePos）；里面有活着的守卫，停止按钮就碰不到
        public float FailBelowY;        // 脚底低于这个高度就算掉下去了
        public LevelGuard[] Guards = new LevelGuard[0];   // 守卫（占位的巡逻单位，ARC-R105）
        public LevelRoom[] Rooms = new LevelRoom[0];      // 房间（见 LevelBlueprint.Rooms）：对局里只画自己所在的那个房间（ARC-R146）
        public Vec3[] Cars = new Vec3[0];                 // 车停在哪（ARC-R99）
        public bool[] HiddenSolid = new bool[0];          // 第 k 块不动的方块体是不是隐形的（ARC-R110）：照样挡路、照样能站，只是要己方的眼照到才看得见
        public bool Side;               // 横版：所有玩家锁在 z = PlaneZ 这个竖直的平面上
        public float PlaneZ;
    }
}
