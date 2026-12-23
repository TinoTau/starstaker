// 关卡编辑器：拼装台上的机关（横版关卡拼装第 3 步，STN-R85.1、R135）——连线不分先点哪头、剪线、两头的东西单独挪一头、每一件能改的设置、台子上旁观的人看到的那一件。
// 改设置的范围和一档多少只在这里（Adjust）：拼装台和旧编辑器都走它。连线本身的规矩在 LevelEditor.Wires.cs（Connect）。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    /// <summary>机关能改的设置：踩过就一直通、要几个人、断了就回来（传送装置是两头都能进）、全部通才算、反过来、感应器认谁、几秒、没连线的定时器通几秒断几秒、多大劲、镜子通了以后的角度、房间和终点区的宽高；箱庭里还有：发射器、镜子朝哪边（任意角度，ARC-R138），镜子通了以后朝哪边，房间和终点区的深；星球、壳房间只有一个半径。</summary>
    public enum LevelSetting { Latch, People, Return, All, Invert, Who, Sec, OnSec, OffSec, Power, RollOn, Wide, Tall, Yaw, YawOn, Deep, Radius }

    public sealed partial class LevelEditor
    {
        // ---- 连线：先点哪一头都行 ----

        public const string AlreadyLinked = "these two are already linked";

        /// <summary>这一件能不能连线（给得出通断的，或者能被控制的）；炸得开的墙不能。</summary>
        public static bool Links(EditItem it) { return IsSource(it.Kind) || Takes(it); }
        static bool Takes(EditItem it) { return TakesInputs(it.Kind) && !(it.Kind == EditKind.Door && it.Latch); }

        /// <summary>把两件连起来：从触发的到被控制的（ARC-R80）；先点了被控制的那一头也行，自己认方向（两头都行的，先点的那一件控制后点的）。连不了返回原因。</summary>
        public string Link(int one, int other)
        {
            EditItem a = Find(one), b = Find(other);
            if (a != null && b != null && !(IsSource(a.Kind) && Takes(b)) && IsSource(b.Kind) && Takes(a)) { var t = a; a = b; b = t; }
            if (a != null && b != null && a != b && b.Inputs.Contains(a.Id)) return AlreadyLinked;
            return Connect(a != null ? a.Id : one, b != null ? b.Id : other);
        }

        // ---- 有两头的：单独挪一头 ----

        /// <summary>
        /// 只挪第 id 件的一头，手在 x、y：会成什么样（还没挪，PutEnd 才算）。first：挪的是它自己这一头，另一头不动；否则挪的是另一头。
        /// 和别的方块对齐照 MoveItem；和不动的那一头差不多一样高、一样左右（箱庭还有前后）就对平（走得横平竖直）。没有两头的返回 null。
        /// </summary>
        public EditItem HeldEnd(int id, float x, float y, bool first) { return HeldEnd(id, new Vec3(x, y, PlaneZ), first); }
        public EditItem HeldEnd(int id, Vec3 hand, bool first)
        {
            var it = Find(id); if (it == null || !TwoEnded(it.Kind)) return null;
            EditItem c = it.Copy(), end = it.Copy(); Vec3 stay = first ? it.PosB : it.Pos;
            MoveItem(end, hand.X, hand.Y, hand.Z, true, true);
            float ex = end.Pos.X, ey = end.Pos.Y, ez = end.Pos.Z, stayMid = stay.Y + (it.CentreY - it.Pos.Y);
            var table = CurvedTable();
            bool apart = table != null && table.RoomOfPoint(stay) != table.RoomOfPoint(end.Pos) && (!table.LevelSpace(table.RoomOfPoint(stay)) || !table.LevelSpace(table.RoomOfPoint(end.Pos)));   // 一头在球上、一头在别处（传送装置）：不对平，不然会离开脚下的地面
            if (!apart && Math.Abs(hand.X - stay.X) < SnapDist) ex = stay.X;
            if (!apart && Math.Abs(hand.Y - stayMid) < SnapDist) ey = stay.Y;
            if (!apart && Math.Abs(hand.Z - stay.Z) < SnapDist) ez = stay.Z;
            var to = new Vec3(ex, ey, Side ? PlaneZ : ez);
            if (table != null && !table.LevelSpace(table.RoomOfPoint(end.Pos))) to = LevelledOnSphere(table, stay, end.Pos);
            if (first) c.Pos = to; else c.PosB = to;
            return c;
        }

        /// <summary>挪好的那一头定下来（held 是 HeldEnd 给的样子）；水照这一块，整片同升同降（ARC-R178）。</summary>
        public void PutEnd(EditItem held)
        {
            var it = Find(held.Id); if (it == null) return;
            it.Pos = held.Pos; it.PosB = held.PosB;
            if (it.Water) SyncWater(it.Id);
        }

        /// <summary>刚摆上的这一件要不要接着摆另一头：有两头的都要；接在别的水上的水不用（跟着那一片）。</summary>
        public bool AsksForEnd(EditItem it) { return TwoEnded(it.Kind) && !(it.Water && WaterGroup(it).Count > 1); }

        // ---- 设置 ----

        /// <summary>这一件此刻能改哪些设置（用不上的不列：没连线的没有“反过来”，只连了一根的没有“全部通才算”）。side：是横版——箱庭多几样。</summary>
        public static List<LevelSetting> SettingsOf(EditItem it, bool side = true)
        {
            var s = new List<LevelSetting>(); var k = it.Kind; int reads = it.Inputs.Count;
            if (k == EditKind.Plate) { s.Add(LevelSetting.Latch); if ((!it.Latch && it.Sec <= 0f) || it.People > 0) s.Add(LevelSetting.People); }
            if (k == EditKind.Sensor) s.Add(LevelSetting.Who);
            if (k == EditKind.Timer && reads == 0) { s.Add(LevelSetting.OnSec); s.Add(LevelSetting.OffSec); }
            else if (k == EditKind.Platform || k == EditKind.Timer || (k == EditKind.Plate && it.Sec > 0f && !it.Latch)) s.Add(LevelSetting.Sec);
            if (k == EditKind.Bounce || k == EditKind.Wind || k == EditKind.Rail || k == EditKind.Swing || k == EditKind.LowGravity) s.Add(LevelSetting.Power);
            if (!side && (k == EditKind.Emitter || k == EditKind.Mirror)) s.Add(LevelSetting.Yaw);
            if (k == EditKind.Mirror) { s.Add(LevelSetting.RollOn); if (!side) s.Add(LevelSetting.YawOn); }
            if ((k == EditKind.Platform && reads > 0) || k == EditKind.Teleporter) s.Add(LevelSetting.Return);
            if (reads > 1) s.Add(LevelSetting.All);
            if (reads > 0) s.Add(LevelSetting.Invert);
            if (!side && IsBall(it)) s.Add(LevelSetting.Radius);
            else if (IsArea(k)) { s.Add(LevelSetting.Wide); s.Add(LevelSetting.Tall); if (!side) s.Add(LevelSetting.Deep); }
            return s;
        }

        /// <summary>改一档（steps 是几档，负的往小改；开关的那几种换一下，认谁往后换一种）。这一件没有这个设置就不动。</summary>
        public void Adjust(int id, LevelSetting set, int steps)
        {
            var it = Find(id); if (it == null || !SettingsOf(it, Side).Contains(set)) return;
            switch (set)
            {
                case LevelSetting.Latch: it.Latch = !it.Latch; break;
                case LevelSetting.Return: it.Return = !it.Return; break;
                case LevelSetting.All: it.All = !it.All; break;
                case LevelSetting.Invert: it.Invert = !it.Invert; break;
                case LevelSetting.Who: it.Who = (SensorWho)(((int)it.Who + 1) % 3); break;
                case LevelSetting.People: it.People = Math.Min(4, Math.Max(0, it.People + steps)); break;
                case LevelSetting.Sec: it.Sec = Within(it.Sec + steps * 0.5f, 1f, 60f); break;
                case LevelSetting.OnSec: it.OnSec = Within(it.OnSec + steps * 0.5f, 1f, 60f); break;
                case LevelSetting.OffSec: it.OffSec = Within(it.OffSec + steps * 0.5f, 1f, 60f); break;
                case LevelSetting.Power:
                    if (it.Kind == EditKind.LowGravity) it.Power = (it.Power < 0f ? -1f : 1f) * (float)Math.Round(Within(Math.Abs(it.Power) + steps * 0.1f, 0.1f, 3f), 1);   // 倒着的还是倒着的，只改多大
                    else it.Power = it.Kind == EditKind.Swing ? Within(it.Power + steps * 0.5f, 1.5f, 12f) : Within(it.Power + steps * 0.5f, 1f, 30f);
                    break;
                case LevelSetting.RollOn: it.RollOn = Angles.WrapDeg(it.RollOn + steps * VehicleEditor.FineStep); break;
                case LevelSetting.Wide: ResizeRoom(id, 0, steps); break;
                case LevelSetting.Tall: ResizeRoom(id, 1, steps); break;
                case LevelSetting.Deep: ResizeRoom(id, 2, steps); break;
                case LevelSetting.Radius: ResizeBall(id, steps); break;
                case LevelSetting.Yaw: SetYaw(id, it.Yaw + steps); break;          // 一档 1 度；大的转法用滑条（SetYaw）或者拿起来转
                case LevelSetting.YawOn: SetYaw(id, it.YawOn + steps, true); break;
            }
            if (it.Water) SyncWater(id);   // 连在一起的水：整片都照它（ARC-R178）
        }

        // ---- 场地多大 ----

        public const float SizeStep = 16f, LeastSize = 32f;   // 占位：一档多少、最小多大（米）
        /// <summary>
        /// 场地放大、缩小 steps 档（ARC-R145“房间尺寸……允许用户自行扩大”、R150 上限 768 米：房间不能伸到场地外面，场地不能变大的话房间也大不了）。
        /// 只往右、往里长（左边、前边是 0）；缩小时不会把已经摆的东西留在外面。
        /// </summary>
        public void Grow(int steps)
        {
            float need = LeastSize; var table = CurvedTable();
            foreach (var it in Items)
                for (int end = 0; end < (TwoEnded(it.Kind) ? 2 : 1); end++) { var b = Body(it, table, 1e-3f, end == 1); need = Math.Max(need, Side ? b.Max.X : Math.Max(b.Max.X, b.Max.Z)); }
            float least = Math.Min(LevelBlueprint.MaxSize, (float)Math.Ceiling(need / SizeStep) * SizeStep), to = ((float)(steps > 0 ? Math.Floor(Size / SizeStep) : Math.Ceiling(Size / SizeStep)) + steps) * SizeStep;
            Size = steps > 0 ? Math.Min(LevelBlueprint.MaxSize, Math.Max(to, Size)) : Math.Min(Size, Math.Max(to, least));
        }
        static float Within(float v, float lo, float hi) { return Math.Min(hi, Math.Max(lo, v)); }

        // ---- 旁观的人看到的 ----

        /// <summary>这一件叫目录里的哪一件：认不出尺寸的（房间改过大小）用同一种的第一件。</summary>
        public static int PieceOf(EditItem it) { return it.Piece >= 0 ? it.Piece : Math.Max(0, Array.FindIndex(Catalogue, c => c.Kind == it.Kind && c.Floor == it.Floor)); }

        /// <summary>这一件写成发给旁观的人的样子；picked：没举着，只是选中了。</summary>
        public static LevelHold HoldOf(EditItem it, bool picked)
        {
            return new LevelHold { Piece = PieceOf(it), Picked = picked, At = new Vec2(it.Pos.X, it.Pos.Y), End = new Vec2(it.PosB.X, it.PosB.Y), Half = new Vec2(it.HalfX, it.HalfY), Roll = it.Roll,
                Depth = it.Pos.Z, EndDepth = it.PosB.Z, HalfDepth = it.HalfZ, Yaw = it.Yaw };
        }

        /// <summary>旁观的人：别人手上举着的那一件是什么样。</summary>
        public EditItem HeldFrom(LevelHold h)
        {
            var it = Make(h.Piece, h.At.X, h.At.Z, PlaneZ);
            it.Pos = new Vec3(h.At.X, h.At.Z, PlaneZ); it.PosB = new Vec3(h.End.X, h.End.Z, PlaneZ); it.Roll = h.Roll; it.HalfX = h.Half.X; it.HalfY = h.Half.Z;
            if (!Side) { it.Pos.Z = h.Depth; it.PosB.Z = h.EndDepth; it.HalfZ = h.HalfDepth; it.Yaw = h.Yaw; }
            return it;
        }

        /// <summary>旁观的人：别人选中的是关卡里的哪一件（两边的编号不一样，按种类和位置认）；找不到是 null。</summary>
        public EditItem PickedBy(LevelHold h)
        {
            var kind = Catalogue[h.Piece].Kind;
            return h.Picked ? Items.Find(o => o.Kind == kind && Math.Abs(o.Pos.X - h.At.X) < 0.01f && Math.Abs(o.Pos.Y - h.At.Z) < 0.01f && (Side || Math.Abs(o.Pos.Z - h.Depth) < 0.01f)) : null;
        }

        /// <summary>
        /// 连线的编号写不写给这个人看（builder：是拼的人）：箱庭按摆放的先后数，旁观的人从蓝图读出来数得不一样，不写（STN-R142.5“不用给旁观的人看到编号”），只看得到线和颜色；横版都写。
        /// </summary>
        public bool ShowsNumbers(bool builder) { return builder || Side; }

        /// <summary>
        /// 编号、起名字时按什么先后数：横版从左到右（一样的从下到上），拼的人和旁观的人各自从蓝图读出来也数得一样；箱庭按摆放的先后。
        /// </summary>
        List<EditItem> CountOrder()
        {
            var list = new List<EditItem>(Items);
            if (Side) list.Sort((a, b) => a.Pos.X != b.Pos.X ? a.Pos.X.CompareTo(b.Pos.X) : a.Pos.Y != b.Pos.Y ? a.Pos.Y.CompareTo(b.Pos.Y) : a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Id.CompareTo(b.Id));
            return list;
        }
    }
}
