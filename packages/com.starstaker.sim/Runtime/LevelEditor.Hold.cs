// 关卡编辑器：拼装台上举着一件（横版关卡，STN-R85.1、R135）——举起来是什么样、摆上、把摆好的一件拿起来挪；零件库分几页、每一件的中文名。
// 不要求贴着东西，悬空也能摆（STN-R135）；靠近别的方块自动对齐和旧编辑器同一段（MoveItem）。45 度一档、5 度一档（STN-R135.3，和载具、建筑同一对数）。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public sealed partial class LevelEditor
    {
        /// <summary>按目录里第 piece 件的默认做一件新的（还没放进关卡，编号是 0）：位置在 x、y、z，两头的另一头在右边 4 米。</summary>
        EditItem Make(int piece, float x, float y, float z)
        {
            var d = Catalogue[piece];
            var it = new EditItem { Piece = piece, Kind = d.Kind, HalfX = d.HalfX, HalfY = d.HalfY, HalfZ = BoxDepth(d), Bottom = d.Bottom, Latch = d.Latch, Sec = d.Sec, Who = d.Who, Power = d.Power, People = d.People, Water = d.Water, Guard = d.Guard, Hidden = d.Hidden, Cloaked = d.Cloaked, Weapon = d.Weapon, Floor = Side ? RoomFloor.Flat : d.Floor };
            if (d.Water) it.Return = true;                 // 水：通了涨上去、断了落回来
            if (d.Kind == EditKind.Wind) it.Roll = 90f;   // 默认朝上吹
            if (d.Kind == EditKind.Mirror) { it.Roll = 45f; it.RollOn = -45f; }
            if (d.Kind == EditKind.Teleporter) it.Return = true;   // 默认两头都能进
            float z0 = Side ? PlaneZ : z;
            if (TwoEnded(d.Kind)) { it.Pos = new Vec3(x, y, z0); it.PosB = new Vec3(x + 4f, y, z0); }
            return it;
        }

        /// <summary>目录里第 piece 件刚举起来时朝哪边（气流朝上、镜子 45 度，别的是 0）。</summary>
        public static float FirstRoll(int piece) { return new LevelEditor().Make(piece, 0f, 0f, 0f).Roll; }

        /// <summary>举着目录里第 piece 件、手在 x、y、转成 roll 度：会摆成什么样（对齐过的）。还没放进关卡。</summary>
        public EditItem Held(int piece, float x, float y, float roll) { return Held(piece, new Vec3(x, y, PlaneZ), roll, 0f); }
        /// <summary>同上，带前后位置和水平朝向（箱庭）；横版里都不起作用。</summary>
        public EditItem Held(int piece, Vec3 at, float roll, float yaw) { return HeldAt(Make(piece, at.X, at.Y, at.Z), at, roll, yaw); }
        /// <summary>把摆好的第 id 件拿起来、手在 x、y、转成 roll 度：会摆成什么样。原来那件还在原处，Put 以后才挪；不拿自己对齐自己。</summary>
        public EditItem Held(int id, float x, float y, float roll, bool standing) { return HeldAgain(id, new Vec3(x, y, PlaneZ), roll, 0f); }
        /// <summary>同上，带前后位置和水平朝向（从 YawOf 算起）。</summary>
        public EditItem HeldAgain(int id, Vec3 at, float roll, float yaw) { var it = Find(id); return it == null ? null : HeldAt(it.Copy(), at, roll, yaw); }
        EditItem HeldAt(EditItem it, Vec3 at, float roll, float yaw)
        {
            if (Tilts(it.Kind)) it.Roll = Angles.WrapDeg(roll);
            Face(it, yaw);
            MoveItem(it, at.X, at.Y, at.Z, true, true);
            return it;
        }

        /// <summary>
        /// 摆上：held 是 Held 给的样子。从零件库举起来的加进关卡（起点、终点、终点区一关只有一个：原来那个挪过来）；从关卡里拿起来的挪到新的地方，连着的线、改过的设置都还在。返回关卡里的那一件。
        /// </summary>
        public EditItem Put(EditItem held)
        {
            var it = held.Id != 0 ? Find(held.Id) : null;
            if (it == null && (held.Kind == EditKind.Start || held.Kind == EditKind.Goal || held.Kind == EditKind.GoalZone)) it = Items.Find(o => o.Kind == held.Kind);
            if (it == null) { it = held.Copy(); it.Id = nextId++; Items.Add(it); }
            else Carry(it, () => { it.Pos = held.Pos; it.PosB = held.PosB; it.Roll = held.Roll; it.Yaw = held.Yaw; if (held.Id != 0) { it.HalfX = held.HalfX; it.HalfZ = held.HalfZ; } });   // 转了 90 度的宽和深对调了；挪的是星球、壳：里面的东西跟着走
            if (it.Water) SyncWater(WaterGroup(it)[0].Id);   // 接上了别的水：跟着那一片同升同降（ARC-R178）
            return it;
        }

        /// <summary>举着的转一下：45 度一档，fine 是 5 度一档；back 反着转。转不了的（门、平台……）角度不起作用。</summary>
        public static float Turned(float roll, bool fine, bool back) { return Angles.WrapDeg(roll + (fine ? VehicleEditor.FineStep : RotateStep) * (back ? -1f : 1f)); }

        // ---- 零件库 ----

        /// <summary>零件库分几页：地面和墙、机关、陷阱、守卫、起点终点和房间。</summary>
        public const int Pages = 5;
        public static int PageOf(EditKind k)
        {
            switch (k)
            {
                case EditKind.Block: case EditKind.Door: case EditKind.Platform: case EditKind.Crate: case EditKind.Seesaw: return 0;
                case EditKind.Hazard: case EditKind.Spikes: case EditKind.Shooter: return 2;
                case EditKind.Guard: case EditKind.GuardPatrol: return 3;
                case EditKind.Start: case EditKind.Goal: case EditKind.Checkpoint: case EditKind.Room: case EditKind.GoalZone: case EditKind.Car: return 4;
                default: return 1;
            }
        }

        /// <summary>目录里每一件的中文名（和 Catalogue 一一对应；占位）。</summary>
        public static readonly string[] CatalogueZh =
        {
            "起点", "终点", "检查点", "近战守卫", "远程守卫", "巡逻守卫", "土著", "土著射手", "精英", "首领", "隐形守卫",
            "地板 8×2", "地板 4×2", "方块 2×2", "方块 1×1", "台阶 3 米", "隐形台阶", "墙 1×4", "门", "可破坏墙", "平台",
            "压力板", "常通压力板", "开关", "钥匙卡", "横杆", "长横杆", "快横杆", "感应器", "线路", "定时器", "箱子", "发射器", "镜子", "接收器",
            "双人压力板", "弹跳垫", "气流", "滑轨", "水 2×2", "水 6×6", "水 12×12", "水 12×4", "摆荡点", "低重力", "倒重力", "小车", "房间", "终点区",
            "跷跷板", "磁条", "磁力开关", "倒计时压板", "尖刺", "小尖刺", "宽尖刺", "射击装置", "传送装置", "星球房间", "壳房间",
        };
    }

    /// <summary>
    /// 按住一个按钮越来越快（STN-R135“默认0.25米，按住越来越快”）：按下去马上走一步，停一下，之后越走越密。界面每帧问一次这一帧该走几步。
    /// </summary>
    public struct HoldRepeat
    {
        public const float Pause = 0.35f, FirstPerSec = 5f, MorePerSec = 12f, MostPerSec = 60f;   // 停多久才开始连着走、一开始每秒几步、每多按一秒加几步、最快每秒几步（占位）
        float held, owed;

        /// <summary>按着的这一帧（过了 dt 秒）走几步；first：刚按下的那一帧。</summary>
        public int Steps(bool first, float dt)
        {
            if (first) { held = owed = 0f; return 1; }
            held += dt;
            if (held <= Pause) return 0;
            owed += Math.Min(MostPerSec, FirstPerSec + MorePerSec * (held - Pause)) * dt;
            int n = (int)owed; owed -= n;
            return n;
        }
    }
}
