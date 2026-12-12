// 关卡编辑器的模型（统一架构 A4 第六步；IW-028“组件化编辑器支持放置、吸附、配置、事件连接；禁止任意用户脚本”）。
// 用户裁定（2026-12-12 09:35）：ARC-R78 横版关卡用横版侧视来摆；ARC-R79 方块体是固定尺寸的预制件；ARC-R80 连线是从触发的机关拖一条线到被控制的机关。
// 这里只有数据与规矩，不碰画面：界面（客户端）只管把鼠标的动作翻译成这里的几个操作，所以这些操作全部能在测试里跑。
// 编辑器里的东西只有一种存法：关卡蓝图（ARC-01）。打开一份蓝图 = FromBlueprint，编辑完 = ToBlueprint；没有另一种“草稿格式”。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public enum EditKind { Block, Door, Platform, Plate, Switch, Key, Hazard, Sensor, Relay, Timer, Crate, Emitter, Mirror, Receiver, Start, Goal, Checkpoint, Spikes, Shooter, Teleporter, Bounce, Wind, LowGravity, Rail, Swing, Guard, GuardPatrol, Magnet, MagnetSwitch, Seesaw, Car }

    /// <summary>目录里的一种预制件（ARC-R79）。Half：它在侧视平面里的半宽、半高（纵深由关卡定）。Bottom：它的位置指的是底边中点（踩在地上的东西）；否则是中心。</summary>
    public sealed class EditPiece
    {
        public string Name; public EditKind Kind; public float HalfX, HalfY; public bool Bottom;
        public bool Latch; public float Sec, Damage; public SensorWho Who;
        public float Power; public int People; public bool Water, Hidden, Cloaked; public GuardKind Guard;
    }

    public sealed class EditItem
    {
        public int Id, Piece;                 // Piece：目录里的编号；-1 是目录里没有的尺寸（从手写的蓝图里读进来的）
        public EditKind Kind; public float HalfX, HalfY;
        public Vec3 Pos;                      // 侧视平面里的位置（Z 是平面的 Z）：中心，或者底边中点（见 Bottom）
        public bool Bottom;
        public Vec3 PosB;                     // 平台、周期障碍：另一头
        public float Roll, RollOn;            // 方块体、发射器、镜子的角度；镜子通了之后的角度
        public bool Latch, Return, All, Invert;
        public float Sec = 6f, OnSec, OffSec, Damage; public SensorWho Who;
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
            new EditPiece { Name = "hazard bar", Kind = EditKind.Hazard, HalfX = 0.3f, HalfY = 0.6f, Sec = 3f, Damage = 60f },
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
            new EditPiece { Name = "water (rises)", Kind = EditKind.Platform, HalfX = 3f, HalfY = 1.5f, Sec = 8f, Water = true },
            new EditPiece { Name = "swing point", Kind = EditKind.Swing, HalfX = 0.3f, HalfY = 0.3f, Power = 3f },
            new EditPiece { Name = "low gravity", Kind = EditKind.LowGravity, HalfX = 3f, HalfY = 3f, Power = 0.3f },
            new EditPiece { Name = "gravity (upside down)", Kind = EditKind.LowGravity, HalfX = 3f, HalfY = 3f, Power = -1f },
            new EditPiece { Name = "car (placeholder)", Kind = EditKind.Car, HalfX = 0.9f, HalfY = 0.5f, Bottom = true },
            new EditPiece { Name = "seesaw", Kind = EditKind.Seesaw, HalfX = 1.5f, HalfY = 0.2f, Sec = 3f, Power = 2.5f },   // 两块板；Power 是板心离中点多远；每块板从中间上下各走 SeesawTravel
            new EditPiece { Name = "magnet strip", Kind = EditKind.Magnet, HalfX = 0.4f, HalfY = 0.15f },
            new EditPiece { Name = "magnet switch", Kind = EditKind.MagnetSwitch, HalfX = 1.2f, HalfY = 1.2f },
            new EditPiece { Name = "plate (countdown)", Kind = EditKind.Plate, HalfX = 0.8f, HalfY = 0.07f, Bottom = true, Sec = 5f },
            new EditPiece { Name = "spikes", Kind = EditKind.Spikes, HalfX = 1f, HalfY = 0.2f, Bottom = true, Damage = 60f },
            new EditPiece { Name = "shooter", Kind = EditKind.Shooter, HalfX = 0.4f, HalfY = 0.3f, Sec = 2f, Damage = 40f },
            new EditPiece { Name = "teleporter", Kind = EditKind.Teleporter, HalfX = 0.6f, HalfY = 0.1f, Bottom = true },
        };

        public string Name = "my-level";   // 蓝图的名字不能有空格
        public float Size = 64f, PlaneZ = 32f, FailBelowY = 0.5f;
        public readonly List<EditItem> Items = new List<EditItem>();
        int nextId = 1;

        public EditItem Find(int id) { foreach (var it in Items) if (it.Id == id) return it; return null; }

        static bool IsSource(EditKind k) { return k == EditKind.Plate || k == EditKind.Switch || k == EditKind.Key || k == EditKind.Sensor || k == EditKind.Relay || k == EditKind.Timer || k == EditKind.Receiver; }
        static bool TakesInputs(EditKind k) { return k == EditKind.Door || k == EditKind.Platform || k == EditKind.Relay || k == EditKind.Timer || k == EditKind.Emitter || k == EditKind.Mirror || k == EditKind.Hazard || k == EditKind.Spikes || k == EditKind.Shooter || k == EditKind.Teleporter || k == EditKind.Bounce || k == EditKind.Wind || k == EditKind.LowGravity || k == EditKind.Rail || k == EditKind.Swing; }
        static bool IsSolid(EditKind k) { return k == EditKind.Block || k == EditKind.Door; }
        static bool Turns(EditKind k) { return k == EditKind.Block || k == EditKind.Emitter || k == EditKind.Mirror || k == EditKind.Shooter || k == EditKind.Wind; }
        /// <summary>转的时候外形跟着转的（方块体、镜子）；发射器、射击装置、气流转的只是朝向。</summary>
        static bool BoxTurns(EditKind k) { return k == EditKind.Block || k == EditKind.Mirror; }
        /// <summary>有两头的东西（另一头可以单独拖）：平台、周期障碍的轨迹两端，传送装置的两头。</summary>
        public const float SeesawTravel = 1.5f;   // 占位：跷跷板的每块板从中间往上、往下各能走这么远

        public static bool TwoEnded(EditKind k) { return k == EditKind.Platform || k == EditKind.Hazard || k == EditKind.Teleporter || k == EditKind.Rail || k == EditKind.GuardPatrol || k == EditKind.Magnet; }

        // ------------------------------------------------------------------ 放置、移动、吸附、删除、转

        /// <summary>从目录里拿一件放到 at（鼠标指着的地方当作它的中心）。起点、终点各只有一个：再放就是把原来那个挪过来。</summary>
        public EditItem Place(int piece, float x, float y)
        {
            if (piece < 0 || piece >= Catalogue.Length) throw new ArgumentException("piece " + piece + " is not in the catalogue (0 to " + (Catalogue.Length - 1) + ")");
            var d = Catalogue[piece];
            EditItem it = null;
            if (d.Kind == EditKind.Start || d.Kind == EditKind.Goal) foreach (var o in Items) if (o.Kind == d.Kind) it = o;
            if (it == null)
            {
                it = new EditItem { Id = nextId++, Piece = piece, Kind = d.Kind, HalfX = d.HalfX, HalfY = d.HalfY, Bottom = d.Bottom, Latch = d.Latch, Sec = d.Sec, Damage = d.Damage, Who = d.Who, Power = d.Power, People = d.People, Water = d.Water, Guard = d.Guard, Hidden = d.Hidden, Cloaked = d.Cloaked };
                if (d.Water) it.Return = true;                 // 水：通了涨上去、断了落回来
                if (d.Kind == EditKind.Wind) it.Roll = 90f;   // 默认朝上吹
                if (d.Kind == EditKind.Mirror) { it.Roll = 45f; it.RollOn = -45f; }
                if (d.Kind == EditKind.Teleporter) it.Return = true;   // 默认两头都能进
                Items.Add(it);
                if (TwoEnded(d.Kind)) { it.Pos = new Vec3(x, y, PlaneZ); it.PosB = new Vec3(x + 4f, y, PlaneZ); }
            }
            Move(it.Id, x, y);
            return it;
        }

        /// <summary>把一件东西挪到（中心在）x、y 附近：它的边离别的方块体的边不到 SnapDist 就吸齐（BLD-03 不放格子、贴着表面对准；IW-028 吸附）。平台、障碍的另一头跟着走。</summary>
        public void Move(int id, float x, float y)
        {
            var it = Find(id); if (it == null) return;
            float cx = x, cy = y;
            if (!BoxTurns(it.Kind) || it.Roll % 90f == 0f)
            {
                bool flip = BoxTurns(it.Kind) && Math.Abs(it.Roll % 180f) == 90f;
                float hx = flip ? it.HalfY : it.HalfX, hy = flip ? it.HalfX : it.HalfY;
                float bestX = SnapDist, bestY = SnapDist, sx = 0f, sy = 0f;
                foreach (var o in Items)
                {
                    if (o == it || !IsSolid(o.Kind) || o.Roll % 90f != 0f) continue;
                    bool of = Math.Abs(o.Roll % 180f) == 90f;
                    float ox = of ? o.HalfY : o.HalfX, oy = of ? o.HalfX : o.HalfY, ocy = o.CentreY;
                    bool nearY = Math.Abs(cy - ocy) <= hy + oy + SnapDist, nearX = Math.Abs(cx - o.Pos.X) <= hx + ox + SnapDist;
                    if (nearY) foreach (float e in new[] { (o.Pos.X + ox) - (cx - hx), (o.Pos.X - ox) - (cx + hx), (o.Pos.X - ox) - (cx - hx), (o.Pos.X + ox) - (cx + hx) })
                        if (Math.Abs(e) < bestX) { bestX = Math.Abs(e); sx = e; }
                    if (nearX) foreach (float e in new[] { (ocy + oy) - (cy - hy), (ocy - oy) - (cy + hy), (ocy - oy) - (cy - hy), (ocy + oy) - (cy + hy) })
                        if (Math.Abs(e) < bestY) { bestY = Math.Abs(e); sy = e; }
                }
                cx += sx; cy += sy;
            }
            var to = new Vec3(cx, it.Bottom ? cy - it.HalfY : cy, PlaneZ);
            Vec3 d = to - it.Pos;
            it.Pos = to;
            if (TwoEnded(it.Kind)) it.PosB = new Vec3(it.PosB.X + d.X, it.PosB.Y + d.Y, PlaneZ);
        }

        /// <summary>平台、周期障碍的另一头挪到 x、y。</summary>
        public void MoveEnd(int id, float x, float y) { var it = Find(id); if (it != null && TwoEnded(it.Kind)) it.PosB = new Vec3(x, y, PlaneZ); }

        /// <summary>转一下（方块体、发射器、镜子）。on：转的是镜子“通了之后”的那个角度。</summary>
        public void Rotate(int id, bool on = false)
        {
            var it = Find(id); if (it == null || !Turns(it.Kind)) return;
            if (on && it.Kind == EditKind.Mirror) it.RollOn = Wrap(it.RollOn + RotateStep); else it.Roll = Wrap(it.Roll + RotateStep);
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
            for (int k = Items.Count - 1; k >= 0; k--)
            {
                var it = Items[k];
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

        bool Reads(EditItem it, int id, int depth)
        {
            if (depth > Items.Count) return true;
            foreach (int src in it.Inputs) { if (src == id) return true; var s = Find(src); if (s != null && Reads(s, id, depth + 1)) return true; }
            return false;
        }

        // ------------------------------------------------------------------ 变成关卡蓝图、从关卡蓝图读回来

        /// <summary>这份关卡此刻哪里还不行：编辑器自己的（缺起点终点）加上蓝图的全部检查。空表才能试玩。</summary>
        public List<string> Problems()
        {
            var problems = new List<string>();
            int starts = 0, goals = 0;
            foreach (var it in Items) { if (it.Kind == EditKind.Start) starts++; if (it.Kind == EditKind.Goal) goals++; }
            if (starts != 1) problems.Add("the level needs a start");
            if (goals != 1) problems.Add("the level needs a goal");
            if (problems.Count > 0) return problems;
            return ToBlueprint().Validate();
        }

        public LevelBlueprint ToBlueprint()
        {
            var bp = new LevelBlueprint { Name = Name, Version = 1, Side = true, PlaneZ = PlaneZ, FailBelowY = FailBelowY, Size = Size };
            var solids = new List<BlueprintPart>(); var movers = new List<LevelMover>(); var cps = new List<Vec3>(); var guardList = new List<LevelGuard>(); var carList = new List<Vec3>();
            var solidOf = new Dictionary<int, int>(); var moverOf = new Dictionary<int, int>(); var hiddenList = new List<int>();
            foreach (var it in Items)
            {
                if (IsSolid(it.Kind)) { solidOf[it.Id] = solids.Count; if (it.Hidden) hiddenList.Add(solids.Count); solids.Add(new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = new Vec3(it.Pos.X, it.CentreY, PlaneZ), Half = new Vec3(it.HalfX, it.HalfY, Depth), Roll = it.Roll }); }
                else if (it.Kind == EditKind.Platform)
                {
                    moverOf[it.Id] = movers.Count;
                    movers.Add(new LevelMover { Parts = new[] { new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = new Vec3(0f, -it.HalfY, 0f), Half = new Vec3(it.HalfX, it.HalfY, Depth) } },
                        A = new Vec3(it.Pos.X, it.Pos.Y + it.HalfY, PlaneZ), B = new Vec3(it.PosB.X, it.PosB.Y + it.HalfY, PlaneZ), PeriodSec = it.Sec, Water = it.Water });
                }
                else if (it.Kind == EditKind.Seesaw)
                {
                    // 跷跷板：两块板（各是一组会动的方块体），板顶在 it.Pos.Y + HalfY 上下各 SeesawTravel 之间走（it.Pos 是板的中心）
                    moverOf[it.Id] = movers.Count;
                    for (int side = -1; side <= 1; side += 2)
                        movers.Add(new LevelMover { Parts = new[] { new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = new Vec3(0f, -it.HalfY, 0f), Half = new Vec3(it.HalfX, it.HalfY, Depth) } },
                            A = new Vec3(it.Pos.X + side * it.Power, it.Pos.Y + it.HalfY + SeesawTravel, PlaneZ), B = new Vec3(it.Pos.X + side * it.Power, it.Pos.Y + it.HalfY - SeesawTravel, PlaneZ), PeriodSec = it.Sec * 2f });
                }
                else if (it.Kind == EditKind.Start) bp.Start = it.Pos;
                else if (it.Kind == EditKind.Goal) bp.Goal = it.Pos;
                else if (it.Kind == EditKind.Checkpoint) cps.Add(it.Pos);
                else if (it.Kind == EditKind.Guard) guardList.Add(new LevelGuard { Pos = it.Pos, Kind = it.Guard, Cloaked = it.Cloaked });
                else if (it.Kind == EditKind.Car) carList.Add(it.Pos);
                else if (it.Kind == EditKind.GuardPatrol) guardList.Add(new LevelGuard { Pos = it.Pos, Kind = it.Guard, Cloaked = it.Cloaked, Patrols = true, PatrolTo = it.PosB });
            }
            cps.Sort((a, b) => a.X.CompareTo(b.X));
            guardList.Sort((a, b) => a.Pos.X != b.Pos.X ? a.Pos.X.CompareTo(b.Pos.X) : a.Pos.Y.CompareTo(b.Pos.Y));
            carList.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
            bp.Guards = guardList.ToArray(); bp.HiddenSolids = hiddenList.ToArray(); bp.Cars = carList.ToArray();
            // 机关的次序：一件只能读排在它前面的（Level.CheckMech）。玩家不用管次序——这里按“先被读的在前”排好
            var order = new List<EditItem>(); var done = new HashSet<int>();
            Action<EditItem, int> visit = null;
            visit = (it, depth) =>
            {
                if (done.Contains(it.Id) || depth > Items.Count) return;
                foreach (int src in it.Inputs) { var s = Find(src); if (s != null) visit(s, depth + 1); }
                if (done.Add(it.Id)) order.Add(it);
            };
            // 先按“种类、位置”排一遍再走：同一关不管东西是按什么先后放的、是不是从蓝图读回来的，写出来的蓝图都一样
            var sorted = new List<EditItem>(Items);
            sorted.Sort((x, y) => x.Kind != y.Kind ? ((int)x.Kind).CompareTo((int)y.Kind) : x.Pos.X != y.Pos.X ? x.Pos.X.CompareTo(y.Pos.X) : x.Pos.Y != y.Pos.Y ? x.Pos.Y.CompareTo(y.Pos.Y) : x.Id.CompareTo(y.Id));
            foreach (var it in sorted) if (IsMech(it)) visit(it, 0);
            var index = new Dictionary<int, int>();
            for (int k = 0; k < order.Count; k++) index[order[k].Id] = k;
            var mech = new List<MechPart>();
            foreach (var it in order)
            {
                var p = new MechPart { Pos = it.Pos, All = it.All, Invert = it.Invert, Inputs = new int[it.Inputs.Count] };
                for (int k = 0; k < p.Inputs.Length; k++) p.Inputs[k] = index[it.Inputs[k]];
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
                    case EditKind.LowGravity: p.Kind = MechKind.Gravity; p.Half = new Vec3(it.HalfX, it.HalfY, Depth); p.Power = it.Power; break;
                    case EditKind.Wind: p.Kind = MechKind.Wind; p.Half = new Vec3(it.HalfX, it.HalfY, Depth); p.Power = it.Power; p.Turn = new Vec3(0f, 0f, it.Roll); break;
                    case EditKind.Spikes: p.Kind = MechKind.Hazard; p.Half = new Vec3(it.HalfX, it.HalfY, Depth); p.Damage = it.Damage; p.PeriodSec = 1f; p.Pos = new Vec3(it.Pos.X, it.CentreY, PlaneZ); p.Track = new SolidTrack { A = p.Pos, B = p.Pos }; break;
                    case EditKind.Shooter: p.Kind = MechKind.Shooter; p.Turn = new Vec3(0f, 0f, it.Roll); p.PeriodSec = it.Sec; p.Damage = it.Damage; break;
                    case EditKind.Teleporter: p.Kind = MechKind.Teleport; p.Radius = it.HalfX; p.Return = it.Return; p.Track = new SolidTrack { A = it.Pos, B = it.PosB }; break;
                    case EditKind.Switch: p.Kind = MechKind.Switch; p.Radius = it.HalfX; break;
                    case EditKind.Key: p.Kind = MechKind.Key; p.Radius = it.HalfX; break;
                    case EditKind.Hazard: p.Kind = MechKind.Hazard; p.Half = new Vec3(it.HalfX, it.HalfY, Depth); p.Damage = it.Damage; p.PeriodSec = it.Sec; p.Track = new SolidTrack { A = it.Pos, B = it.PosB }; break;
                    case EditKind.Sensor: p.Kind = MechKind.Sensor; p.Radius = it.HalfX; p.Who = it.Who; break;
                    case EditKind.Relay: p.Kind = MechKind.Relay; break;
                    case EditKind.Timer: p.Kind = MechKind.Timer; p.HoldSec = it.Sec; p.OnSec = it.OnSec; p.OffSec = it.OffSec; break;
                    case EditKind.Crate: p.Kind = MechKind.Crate; p.Half = new Vec3(it.HalfX, it.HalfY, it.HalfX); break;
                    case EditKind.Emitter: p.Kind = MechKind.Emitter; p.Turn = new Vec3(0f, 0f, it.Roll); break;
                    case EditKind.Mirror: p.Kind = MechKind.Mirror; p.Half = new Vec3(it.HalfX, it.HalfY, it.HalfX); p.Turn = new Vec3(0f, 0f, it.Roll); p.TurnOn = new Vec3(0f, 0f, it.RollOn); break;
                    case EditKind.Receiver: p.Kind = MechKind.Receiver; p.Radius = it.HalfX; break;
                }
                mech.Add(p);
            }
            bp.Solids = solids.ToArray(); bp.Movers = movers.ToArray(); bp.Mech = mech.ToArray(); bp.Checkpoints = cps.ToArray();
            return bp;
        }

        /// <summary>这件东西要不要写成一件机关：门没有线就是一块普通的墙（永远关着，检查会说它没读任何东西）；平台没有线就一直走，不用写。</summary>
        static bool IsMech(EditItem it)
        {
            if (it.Kind == EditKind.Block || it.Kind == EditKind.Start || it.Kind == EditKind.Goal || it.Kind == EditKind.Checkpoint || it.Kind == EditKind.Guard || it.Kind == EditKind.GuardPatrol || it.Kind == EditKind.Car) return false;
            if (it.Kind == EditKind.Platform) return it.Inputs.Count > 0;
            return true;
        }

        /// <summary>打开一份关卡蓝图来改（只认横版的）。尺寸对得上目录的认成目录里的那一件，对不上的照原样留着（Piece = -1）。</summary>
        /// <summary>按这一件的种类、大小和开关（远程、隐形）在目录里找到它是哪一件。</summary>
        static void Repiece(EditItem it)
        {
            for (int c = 0; c < Catalogue.Length; c++)
                if (Catalogue[c].Kind == it.Kind && Math.Abs(Catalogue[c].HalfX - it.HalfX) < 1e-3f && Math.Abs(Catalogue[c].HalfY - it.HalfY) < 1e-3f
                    && Catalogue[c].Guard == it.Guard && Catalogue[c].Cloaked == it.Cloaked && Catalogue[c].Hidden == it.Hidden) { it.Piece = c; return; }
        }

        public static LevelEditor FromBlueprint(LevelBlueprint bp)
        {
            if (!bp.Side) throw new ArgumentException("the editor only opens side-scroller levels for now; '" + bp.Name + "' is not one");
            var ed = new LevelEditor { Name = bp.Name, Size = bp.Size, PlaneZ = bp.PlaneZ, FailBelowY = bp.FailBelowY };
            var doorOf = new Dictionary<int, int>(); var platOf = new Dictionary<int, int>();
            for (int k = 0; k < bp.Mech.Length; k++) { if (bp.Mech[k].Kind == MechKind.Door) doorOf[bp.Mech[k].Solid] = k; if (bp.Mech[k].Kind == MechKind.Platform) platOf[bp.Mech[k].Mover] = k; }
            var idOfMech = new int[bp.Mech.Length];
            Func<EditKind, float, float, bool, EditItem> add = (kind, hx, hy, bottom) =>
            {
                var it = new EditItem { Id = ed.nextId++, Kind = kind, HalfX = hx, HalfY = hy, Bottom = bottom, Piece = -1 };
                for (int c = 0; c < Catalogue.Length; c++) if (Catalogue[c].Kind == kind && Math.Abs(Catalogue[c].HalfX - hx) < 1e-3f && Math.Abs(Catalogue[c].HalfY - hy) < 1e-3f) { it.Piece = c; break; }
                ed.Items.Add(it); return it;
            };
            for (int s = 0; s < bp.Solids.Length; s++)
            {
                var b = bp.Solids[s]; bool door = doorOf.ContainsKey(s);
                var it = add(door ? EditKind.Door : EditKind.Block, b.Half.X, b.Half.Y, door);
                it.Roll = b.Roll; it.Pos = new Vec3(b.Pos.X, door ? b.Pos.Y - b.Half.Y : b.Pos.Y, bp.PlaneZ);
                if (door) { idOfMech[doorOf[s]] = it.Id; it.Latch = bp.Mech[doorOf[s]].Latch; }
                if (Array.IndexOf(bp.HiddenSolids, s) >= 0) { it.Hidden = true; Repiece(it); }
            }
            var seesawEnd = new HashSet<int>();
            for (int k = 0; k < bp.Mech.Length; k++) if (bp.Mech[k].Kind == MechKind.Seesaw) { seesawEnd.Add(bp.Mech[k].Mover); seesawEnd.Add(bp.Mech[k].Mover2); }
            for (int m = 0; m < bp.Movers.Length; m++)
            {
                if (seesawEnd.Contains(m)) continue;   // 跷跷板的两块板：由下面那件机关变回一件
                var mv = bp.Movers[m]; var part = mv.Parts[0];
                var it = add(EditKind.Platform, part.Half.X, part.Half.Y, false);
                it.Water = mv.Water;
                it.Pos = new Vec3(mv.A.X, mv.A.Y - part.Half.Y, bp.PlaneZ); it.PosB = new Vec3(mv.B.X, mv.B.Y - part.Half.Y, bp.PlaneZ); it.Sec = mv.PeriodSec;
                if (platOf.ContainsKey(m)) { idOfMech[platOf[m]] = it.Id; it.Return = bp.Mech[platOf[m]].Return; }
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
                    case MechKind.Gravity: it = add(EditKind.LowGravity, p.Half.X, p.Half.Y, false); it.Power = p.Power; break;
                    case MechKind.Wind: it = add(EditKind.Wind, p.Half.X, p.Half.Y, false); it.Power = p.Power; it.Roll = p.Turn.Z; break;
                    case MechKind.Shooter: it = add(EditKind.Shooter, 0.4f, 0.3f, false); it.Roll = p.Turn.Z; it.Sec = p.PeriodSec; it.Damage = p.Damage; break;
                    case MechKind.Teleport: it = add(EditKind.Teleporter, p.Radius, 0.1f, true); it.Return = p.Return; it.PosB = p.Track.B; break;
                    case MechKind.Switch: it = add(EditKind.Switch, p.Radius, p.Radius, false); break;
                    case MechKind.Key: it = add(EditKind.Key, p.Radius, p.Radius, false); break;
                    case MechKind.Hazard:
                        if ((p.Track.B - p.Track.A).Len < 1e-4f) { it = add(EditKind.Spikes, p.Half.X, p.Half.Y, true); it.Damage = p.Damage; }   // 不动的周期障碍就是尖刺
                        else { it = add(EditKind.Hazard, p.Half.X, p.Half.Y, false); it.Damage = p.Damage; it.Sec = p.PeriodSec; it.PosB = p.Track.B; }
                        break;
                    case MechKind.Sensor: it = add(EditKind.Sensor, p.Radius, p.Radius, false); it.Who = p.Who; break;
                    case MechKind.Magnet: it = add(EditKind.Magnet, 0.4f, 0.15f, false); it.PosB = p.Track.B; break;
                    case MechKind.Seesaw:
                    {
                        var ml = bp.Movers[p.Mover]; var mr = bp.Movers[p.Mover2]; var pad = ml.Parts[0];
                        it = add(EditKind.Seesaw, pad.Half.X, pad.Half.Y, false);
                        it.Power = Math.Abs(mr.A.X - ml.A.X) * 0.5f; it.Sec = ml.PeriodSec * 0.5f;
                        it.Pos = new Vec3((ml.A.X + mr.A.X) * 0.5f, (ml.A.Y + ml.B.Y) * 0.5f - pad.Half.Y, bp.PlaneZ);
                        break;
                    }
                    case MechKind.MagnetSwitch: it = add(EditKind.MagnetSwitch, p.Radius, p.Radius, false); break;
                    case MechKind.Relay: it = add(EditKind.Relay, 0.25f, 0.25f, false); break;
                    case MechKind.Timer: it = add(EditKind.Timer, 0.25f, 0.25f, false); it.Sec = p.HoldSec; it.OnSec = p.OnSec; it.OffSec = p.OffSec; break;
                    case MechKind.Crate: it = add(EditKind.Crate, p.Half.X, p.Half.Y, true); break;
                    case MechKind.Emitter: it = add(EditKind.Emitter, 0.35f, 0.25f, false); it.Roll = p.Turn.Z; break;
                    case MechKind.Mirror: it = add(EditKind.Mirror, p.Half.X, p.Half.Y, false); it.Roll = p.Turn.Z; it.RollOn = p.TurnOn.Z; break;
                    case MechKind.Receiver: it = add(EditKind.Receiver, p.Radius, p.Radius, false); break;
                }
                if (it != null)
                {
                    it.Pos = p.Kind == MechKind.Hazard ? p.Track.A : p.Pos;
                    if (it.Kind == EditKind.Spikes) it.Pos = new Vec3(p.Track.A.X, p.Track.A.Y - p.Half.Y, bp.PlaneZ);
                    idOfMech[k] = it.Id;
                }
                var owner = ed.Find(idOfMech[k]);
                owner.All = p.All; owner.Invert = p.Invert;
            }
            for (int k = 0; k < bp.Mech.Length; k++) foreach (int src in bp.Mech[k].Inputs) ed.Find(idOfMech[k]).Inputs.Add(idOfMech[src]);
            var st = add(EditKind.Start, 0.45f, 0.9f, true); st.Pos = bp.Start;
            var go = add(EditKind.Goal, 0.45f, 0.9f, true); go.Pos = bp.Goal;
            foreach (var cr in bp.Cars) { var ci = add(EditKind.Car, 0.9f, 0.5f, true); ci.Pos = cr; }
            foreach (var gd in bp.Guards) { var gi = add(gd.Patrols ? EditKind.GuardPatrol : EditKind.Guard, 0.45f, 0.9f, true); gi.Pos = gd.Pos; gi.PosB = gd.PatrolTo; gi.Guard = gd.Kind; gi.Cloaked = gd.Cloaked; Repiece(gi); }
            foreach (var c in bp.Checkpoints) { var cp = add(EditKind.Checkpoint, 0.2f, 0.9f, true); cp.Pos = c; }
            return ed;
        }

        // ------------------------------------------------------------------ 保存（ARC-R71：“必须让玩家搭建完以后自己通关一遍才能保存为蓝图进行使用或分享”）

        /// <summary>
        /// 拿一份通关录像来保存：录像必须是在“此刻这一份”上通关的（改过一点就不算），重放确认过才给出要存的两段文本。
        /// 不行的时候 level、proofText 为 null，why 说原因。
        /// </summary>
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
