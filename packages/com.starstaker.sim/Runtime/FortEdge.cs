// 守方不会从自己的空中堡垒上走下来；真的掉下来也不摔伤（ARC-R422，用户 2026-12-14 21:36：
// “守卫不会从空中堡垒走下来，应该在地板边缘停住，真的因为其他原因摔落，也不摔伤”）。
//
// 做法（服务器与客户端预测同一段，Motor 里调）：
//   站在浮着的堡垒上（浮空组里的墙板顶上，或浮着的设施屋里的地板上）的守方单位，这一步横着走出去以后脚下不再是浮着的堡垒（高度差超过 EdgeStep 也算），
//   就停在边上：两个方向分开试，贴着边可以滑过去。只管“走”——跳起来、飞着的不拦。上下靠光柱（ARC-R400）。
//   从浮着的堡垒上掉下来的（被打飞、跳下去、脚下的东西没了）：MotorState.FromFort 记着“上一次踩的是浮着的己方堡垒”，落地那一下不结算坠落。
using System;

namespace StarStaker.Sim
{
    public sealed partial class Terrain
    {
        /// <summary>脚底在 y 的这一点是不是踩在浮在空中的堡垒上：浮空组里一块顶面是平的零件的顶上，或浮着的设施屋里的地板上。tol：高度差在这以内算。</summary>
        public bool OnAirFort(int room, Vec2 p, float y, float tol, bool defendersOnly = false)
        {
            if (room != MainRoom || FortLift.Length == 0) return false;
            var items = Fort.Solids.Items;
            for (int i = 0; i < items.Length; i++)
            {
                int g = Fort.LiftGroup[i];
                if (g < 0 || FortLift[g] <= 0f || !FortBuildingAlive(Fort.UnitOfSolid[i]) || FortFloatGone(i)) continue;
                if (defendersOnly && FortBuildingIsNative(Fort.UnitOfSolid[i])) continue;   // 守方自己的空中堡垒（TPL-R58：土著的不算）
                var s = items[i];
                if (s.AxisY.Y < 0.99f) continue;
                float dx = p.X - s.Centre.X, dz = p.Z - s.Centre.Z;
                if (Math.Abs(dx * s.AxisX.X + dz * s.AxisX.Z) > s.Half.X || Math.Abs(dx * s.AxisZ.X + dz * s.AxisZ.Z) > s.Half.Z) continue;
                int fr = i < FortRoomOfPart.Length ? FortRoomOfPart[i] : -1;
                if (Math.Abs(y - s.Max.Y) <= tol || (fr >= 0 && Math.Abs(y - FortRooms[fr].FloorY) <= tol)) return true;
            }
            return false;
        }

        /// <summary>半径 r 的身体整个踩在浮着的堡垒上（正中和前后左右四个边都在；身体探出去一半会从板边滑下去，ARC-R22）。</summary>
        bool BodyOnAirFort(int room, Vec2 p, float r, float y, float tol)
        {
            return OnAirFort(room, p, y, tol) && OnAirFort(room, new Vec2(p.X - r, p.Z), y, tol) && OnAirFort(room, new Vec2(p.X + r, p.Z), y, tol)
                && OnAirFort(room, new Vec2(p.X, p.Z - r), y, tol) && OnAirFort(room, new Vec2(p.X, p.Z + r), y, tol);
        }

        /// <summary>
        /// 站在浮着的堡垒上、想从 from 走到 to：到了 to 身体不再整个踩在浮着的堡垒上时停在边上——先试只走 x、只走 z（贴着边滑），剩下的那个方向再走到正好贴着边为止。
        /// 本来就有一部分探在外面的（刚被放到边上）不拦，让它走回来。
        /// 要走到“正好贴着边”（r322）：8 米的板上放了 6 米的设施，剩下的边只有 1 米宽，人要贴着板边才过得去设施的墙角；
        /// 原来这一步跨过边就整步不走，人停在离边还差小半步的地方，卡在墙角过不去（Unity 里看到的）。
        /// </summary>
        public Vec2 StopAtFortEdge(int room, Vec2 from, Vec2 to, float r, float y, float step)
        {
            if (BodyOnAirFort(room, to, r, y, step) || !BodyOnAirFort(room, from, r, y, step)) return to;
            var a = new Vec2(to.X, from.Z);
            if (BodyOnAirFort(room, a, r, y, step)) return UpToFortEdge(room, a, to, r, y, step);
            var b = new Vec2(from.X, to.Z);
            return UpToFortEdge(room, BodyOnAirFort(room, b, r, y, step) ? b : from, to, r, y, step);
        }

        /// <summary>从站得住的 p 往站不住的 q 走，走到最远还站得住的那一点（对半找 6 次，差不到这一步的 1/64）。</summary>
        Vec2 UpToFortEdge(int room, Vec2 p, Vec2 q, float r, float y, float step)
        {
            float lo = 0f, hi = 1f;
            for (int k = 0; k < 6; k++)
            {
                float mid = 0.5f * (lo + hi);
                if (BodyOnAirFort(room, p + (q - p) * mid, r, y, step)) lo = mid; else hi = mid;
            }
            return p + (q - p) * lo;
        }
    }

    public static partial class PlayerMotor
    {
        /// <summary>faction 一方的单位脚底在 y 的这一点是不是踩在自己一方浮着的堡垒上（堡垒属于守方，ARC-R422）。</summary>
        static bool OnOwnAirFort(Terrain t, MatchRuleSet rules, int faction, int room, Vec2 p, float y)
        {
            return t.FortLift.Length > 0 && rules.Pve != null && faction == rules.Pve.Defenders && t.OnAirFort(room, p, y, 0.05f, true);
        }
    }
}
