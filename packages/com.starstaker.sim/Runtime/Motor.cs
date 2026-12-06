// 玩家角色的移动与出手判定。客户端预测和服务器调用的是同一个函数，输入是量化后的 InputCmd，
// 所以在没有别的单位挤占时两边结果逐位相同。计时器按“已处理的输入数”递减，而不是按服务器时钟。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public struct MotorState
    {
        public Vec2 Pos, Vel;
        public float Facing;
        public int DodgeCd, InvulnLeft, DashLeft, AttackCd, SafeLeft;
        public int StallLeft, LungeCd; // 出手后的停顿；突进冷却
        public Vec2 DashDir;
        public float DashSpeed;        // 当前冲刺的速度（闪避或突进）
        public byte Heat;
        public byte Ammo;              // 弹匣余量；0 表示尚未装填（首次出手时装满）
    }

    public struct MotorResult
    {
        public bool Dodged;
        public bool FiredLight, FiredHeavy, Overheated;
        public bool Reloading;
        public float Lunged; // 本次出手突进了多远（米）；0 为没有突进
    }

    public static class PlayerMotor
    {
        public static int Ticks(float seconds, int hz) { return (int)Math.Ceiling(seconds * hz - 1e-4f); }

        public static bool InsideOwnSafeZone(Vec2 p, List<ZoneVolume> zones, int faction)
        {
            for (int i = 0; i < zones.Count; i++)
                if ((zones[i].Flags & ZoneFlags.SafeZone) != 0 && zones[i].Owner == faction && zones[i].Contains(p)) return true;
            return false;
        }

        /// <summary>地形，或对方的安全区（ARE-26：敌方玩家本人不能进入对方安全区）。</summary>
        public static bool Blocked(float x, float z, float r, Terrain t, List<ZoneVolume> zones, int faction)
        {
            if (t.CircleBlocked(x, z, r)) return true;
            for (int i = 0; i < zones.Count; i++)
            {
                var zv = zones[i];
                if ((zv.Flags & ZoneFlags.SafeZone) == 0 || zv.Owner == faction) continue;
                if (x + r > zv.Min.X && x - r < zv.Max.X && z + r > zv.Min.Z && z - r < zv.Max.Z) return true;
            }
            return false;
        }

        public static MotorResult Step(ref MotorState s, InputCmd c, Terrain terrain, MatchRuleSet rules, UnitDef def, int faction)
        {
            var res = new MotorResult();
            int hz = rules.TickHz;
            float dt = 1f / hz;
            if (s.DodgeCd > 0) s.DodgeCd--;
            if (s.InvulnLeft > 0) s.InvulnLeft--;
            if (s.DashLeft > 0) s.DashLeft--;
            if (s.AttackCd > 0) s.AttackCd--;
            if (s.SafeLeft > 0) s.SafeLeft--;
            if (s.StallLeft > 0) s.StallLeft--;
            if (s.LungeCd > 0) s.LungeCd--;

            Vec2 mv = c.Move;
            float aim = c.AimRad;
            s.Facing = aim;

            // 闪避：冷却 6 秒，无敌 0.3 秒（GDD-01-R005.1、R005.2）
            if ((c.Buttons & InputCmd.Dodge) != 0 && s.DodgeCd == 0)
            {
                int inv = Ticks(rules.DodgeInvulnSec, hz);
                s.DodgeCd = Ticks(rules.DodgeCooldownSec, hz);
                s.InvulnLeft = inv;
                s.DashLeft = inv;
                s.DashSpeed = rules.DodgeSpeed * rules.Weapons[def.Weapon].DodgeDistanceMul;
                s.StallLeft = 0;
                s.DashDir = mv.LenSq > 0.01f ? mv.Normalized : new Vec2((float)Math.Cos(aim), (float)Math.Sin(aim));
                res.Dodged = true;
            }

            // 出手。安全区无敌期间不能攻击（ARE-25）。出手放在移动之前：突进与减速从这一 tick 就生效
            var w = rules.Weapons[def.Weapon];
            if (s.AttackCd == 0 && s.SafeLeft == 0)
            {
                bool heavy = (c.Buttons & InputCmd.Heavy) != 0 && w.HeavyDamage > 0f;
                bool light = !heavy && (c.Buttons & InputCmd.Light) != 0;
                if (heavy)
                {
                    s.AttackCd = Ticks(w.HeavyCooldownSec, hz);
                    res.FiredHeavy = true;
                    // 电磁步枪 5 次轻击积热后，过热重击伤害 2 倍（GDD-02-R005.1）
                    if (w.HeatMax > 0 && s.Heat >= w.HeatMax) res.Overheated = true;
                    s.Heat = 0;
                }
                else if (light)
                {
                    s.AttackCd = Ticks(w.CooldownSec, hz);
                    res.FiredLight = true;
                    if (w.HeatMax > 0 && s.Heat < w.HeatMax) s.Heat++;
                }
                if (heavy || light)
                {
                    // 弹匣：轻击耗一发，重击打空；打空后换弹，期间不能出手
                    if (w.MagSize > 0)
                    {
                        if (s.Ammo == 0) s.Ammo = (byte)w.MagSize;
                        if (heavy) s.Ammo = 0; else s.Ammo--;
                        if (s.Ammo == 0) { s.Ammo = (byte)w.MagSize; s.AttackCd = Ticks((heavy ? w.HeavyCooldownSec : 0f) + w.ReloadSec, hz); res.Reloading = true; }
                    }
                    // 出手后移动受限：远程是减速，近战挥砍期间不能另外走动
                    s.StallLeft = Ticks(heavy ? w.HeavyStallSec : w.FireStallSec, hz);
                    // 近战轻击带突进：朝瞄准方向冲出客户端请求的距离，不超过武器上限
                    if (light && w.LungeMax > 0f && c.Lunge > 0 && s.LungeCd == 0 && s.DashLeft == 0)
                    {
                        float dist = Math.Min(c.Lunge * InputCmd.LungeUnit, w.LungeMax);
                        int lt = Math.Max(1, Ticks(w.LungeSec, hz));
                        s.DashLeft = lt;
                        s.DashDir = new Vec2((float)Math.Cos(aim), (float)Math.Sin(aim));
                        s.DashSpeed = dist / (lt * dt);
                        s.LungeCd = Ticks(w.LungeCooldownSec, hz);
                        s.StallLeft += lt;
                        res.Lunged = dist;
                    }
                }
            }

            s.Vel = s.DashLeft > 0 ? s.DashDir * s.DashSpeed : mv * (def.Speed * (s.StallLeft > 0 ? w.FireMoveFactor : 1f));
            float r = def.Radius;
            float nx = s.Pos.X + s.Vel.X * dt;
            if (!Blocked(nx, s.Pos.Z, r, terrain, rules.Zones, faction)) s.Pos.X = nx;
            float nz = s.Pos.Z + s.Vel.Z * dt;
            if (!Blocked(s.Pos.X, nz, r, terrain, rules.Zones, faction)) s.Pos.Z = nz;

            // 离开安全区即失去无敌，回来也不再获得（ARE-19）
            if (s.SafeLeft > 0 && !InsideOwnSafeZone(s.Pos, rules.Zones, faction)) s.SafeLeft = 0;

            return res;
        }
    }
}
