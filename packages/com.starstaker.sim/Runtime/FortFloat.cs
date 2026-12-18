// 空中堡垒第二步：坠落与升回、浮空组件自己的耐久（ARC-R402、R403、R405、R406、R409、R410；用户 2026-12-14 20:05–20:47）。
//
// 依据：
//   ARC-R405：浮空组件粘附在堡垒外墙上；攻击浮空组件、或者直接攻击外墙，都能破坏浮空效果。ARC-R406：粘着浮空组件的那栋外墙被毁，整座就掉。
//   ARC-R409：浮空组件是粘在墙上的组件，有自己的耐久。ARC-R410：耐久取一栋建筑的四分之一，打掉以后这一局修不回来；外墙被渗透它也停。
//   ARC-R403：断电就坠落，来电以后升回去。ARC-R402：落到地上的建筑照常工作、耐久不变。
//   ARC-R48（留下的读法）：坠落是整组受重力落到地面、停住，服务器和客户端同一段；翻滚只是画面。BLD-08 不做实时物理。
// 做法：一个浮空组里只要还有一件在工作的浮空组件（没被打掉、它粘着的那栋外墙还在、有电、没被渗透）就浮在这一组定的高度（Terrain.FortFloatHeight）；
//   一件都没有了就按重力落到 0，落地以后就是地面上的建筑；又有了（来电）就按 FloatRiseSpeed 升回去。
//   高度是模拟里的状态（Terrain.FortLift），随快照下发；每次变了就按新高度重摆方块体（Bake.Lift，与开局摆在高处是同一段）。
using System;

namespace StarStaker.Sim
{
    public sealed partial class Terrain
    {
        /// <summary>堡垒蓝图里的浮空组件是第几块零件（没有是空的）；FortFloatsGone：被单独打掉的那几件的位掩码（按 FortFloatPart 的序号）。</summary>
        /// <summary>每个浮空组浮起来以后的高度（米）：玩家在蓝图里定的（ARC-R436）；没定的是规则集里默认的。</summary>
        public float[] FortFloatHeight = new float[0];
        public int[] FortFloatPart = new int[0];
        public int FortFloatsGone;
        public const int MaxFortFloats = 32;   // “被打掉的浮空组件”是一个 32 位的位掩码
        float fortNavClear; int fortAirborne;  // 抬到多高以上寻路就把它底下当空地；此刻哪几组在这个高度以上

        void InitFortFloat(FortRules f)
        {
            var parts = new System.Collections.Generic.List<int>();
            for (int i = 0; i < Fort.Parts.Length; i++) if (Bake.IsFloat(Fort.Parts[i])) parts.Add(i);
            if (parts.Count > MaxFortFloats) throw new InvalidOperationException("the fortress has " + parts.Count + " float components; the 'float components gone' mask holds " + MaxFortFloats);
            FortFloatPart = parts.ToArray(); FortFloatsGone = 0; fortNavClear = f.FloatNavClear;
            FortLift = new float[Fort.LiftGroups];
            FortFloatHeight = new float[Fort.LiftGroups];
            for (int g = 0; g < FortLift.Length; g++) { FortFloatHeight[g] = Fort.LiftHeight[g] > 0f ? Fort.LiftHeight[g] : f.FloatHeight; FortLift[g] = FortFloatHeight[g]; }   // 开局浮在玩家给这一组定的高度；没定的是默认的高度（ARC-R436）
            if (FortLift.Length > 0) Bake.Lift(Fort, FortLift);
            fortAirborne = Airborne();
            foreach (var b in Fort.Solids.Items) FortTop = Math.Max(FortTop, b.Max.Y);
            InitFortColumns(f);
        }

        int Airborne() { int m = 0; for (int g = 0; g < FortLift.Length; g++) if (FortLift[g] >= fortNavClear) m |= 1 << g; return m; }

        /// <summary>第 i 块零件是不是一件已经被打掉的浮空组件（不挡、不画、不耗电）。</summary>
        public bool FortFloatGone(int part)
        {
            if (FortFloatPart.Length == 0 || !Bake.IsFloat(Fort.Parts[part])) return false;
            int k = Array.IndexOf(FortFloatPart, part);
            return k >= 0 && (FortFloatsGone & (1 << k)) != 0;
        }

        /// <summary>
        /// 每个浮空组此刻抬了多高、哪几件浮空组件被打掉了（模拟每个 tick 定，客户端按快照里带的设）。变了才重摆方块体和设施的屋子。
        /// 寻路：浮空组抬过 FloatNavClear 以后底下当空地，落回来重新当障碍——只有跨过这条线时才让 Version 递增（寻路失效），升降的半路上不动。
        /// </summary>
        public void SetFortFloat(float[] lift, int gone)
        {
            if (lift.Length != FortLift.Length) throw new ArgumentException("the fortress has " + FortLift.Length + " floating groups, got " + lift.Length + " heights");
            bool same = gone == FortFloatsGone;
            for (int g = 0; g < lift.Length && same; g++) same = lift[g] == FortLift[g];
            if (same) return;
            bool moved = false;
            for (int g = 0; g < lift.Length; g++) { if (lift[g] != FortLift[g]) moved = true; FortLift[g] = lift[g]; }
            FortFloatsGone = gone;
            if (moved) { Bake.Lift(Fort, FortLift); PlaceFortRooms(commandRules); }
            RebuildFortSolids();
            int air = Airborne();
            if (air != fortAirborne) { fortAirborne = air; Version++; }
        }

        /// <summary>寻路要不要把第 i 块当障碍：它那一组抬到 FloatNavClear 以上时底下是空地。</summary>
        bool FortSolidOnTheGround(int i) { int g = Fort.LiftGroup[i]; return g < 0 || (fortAirborne & (1 << g)) == 0; }

        /// <summary>一小段弹道（a 到 b）最先撞上堡垒的哪一块零件（还挡着的）；没有撞上返回 -1。</summary>
        public int FortSolidHit(Vec2 a, float ay, Vec2 b, float by)
        {
            if (!HasFort || FortBuildingMask.IsEmpty) return -1;
            int hit = -1; float best = 1f;
            Vec3 from = new Vec3(a.X, ay, a.Z), dir = new Vec3(b.X - a.X, by - ay, b.Z - a.Z);
            for (int i = 0; i < Fort.Solids.Items.Length; i++)
            {
                float t;
                if (FortBuildingAlive(Fort.UnitOfSolid[i]) && !FortFloatGone(i) && Fort.Solids.Items[i].Ray(from, dir, best, out t) && (hit < 0 || t < best)) { best = t; hit = i; }
            }
            return hit;
        }

        /// <summary>在 p、高度 y 炸开、半径 radius 的爆炸碰到了哪几件还在的浮空组件（按 FortFloatPart 的序号的位掩码）。</summary>
        public int FortFloatsInBlast(Vec2 p, float y, float radius)
        {
            int mask = 0; float r2 = radius * radius; var at = new Vec3(p.X, y, p.Z);
            for (int k = 0; k < FortFloatPart.Length; k++)
            {
                int i = FortFloatPart[k];
                if ((FortFloatsGone & (1 << k)) == 0 && FortBuildingAlive(Fort.UnitOfSolid[i]) && Fort.Solids.Items[i].DistSq(at) <= r2) mask |= 1 << k;
            }
            return mask;
        }
    }

    public sealed partial class Simulation
    {
        /// <summary>每件浮空组件剩下的耐久（按 Terrain.FortFloatPart 的序号）；每个浮空组此刻下落的速度（米每秒，往下为负）。</summary>
        public float[] FloatHealth = new float[0];
        float[] floatVel = new float[0];

        public float FloatHealthFull { get { return Rules.Units[MatchRuleSet.UnitFortBuilding].MaxShield * Rules.Pve.Fort.FloatHealthShare; } }

        void InitFortFloat()
        {
            FloatHealth = new float[Terrain.FortFloatPart.Length];
            for (int k = 0; k < FloatHealth.Length; k++) FloatHealth[k] = FloatHealthFull;
            floatVel = new float[Terrain.FortLift.Length];
        }

        /// <summary>第 k 件浮空组件在不在工作：没被打掉，它粘着的那栋外墙还在、有电、没被渗透（ARC-R405、R406、R403、R410）。</summary>
        public bool FloatWorking(int k)
        {
            if ((Terrain.FortFloatsGone & (1 << k)) != 0) return false;
            return FortBuildingWorking(Terrain.Fort.UnitOfSolid[Terrain.FortFloatPart[k]]);
        }

        /// <summary>
        /// 敌方打中了第 k 件浮空组件（ARC-R405、R409）：扣它自己的耐久；打光了它就没了，这一局修不回来（ARC-R410）。己方的攻击不算。
        /// </summary>
        public void DamageFloat(int k, int faction, float amount)
        {
            if ((uint)k >= (uint)FloatHealth.Length || (Terrain.FortFloatsGone & (1 << k)) != 0 || amount <= 0f) return;
            if (!Rules.IsHostile(faction, FortBuildingFaction(Terrain.Fort.UnitOfSolid[Terrain.FortFloatPart[k]]))) return;   // 按这件所在那一栋的阵营（土著的浮空组件玩家打得动，TPL-R58）
            FloatHealth[k] -= amount;
            if (FloatHealth[k] > 0f) return;
            FloatHealth[k] = 0f;
            Terrain.SetFortFloat(Terrain.FortLift, Terrain.FortFloatsGone | (1 << k));
            StepFortPower();   // 打掉的不再耗电
        }

        /// <summary>每个 tick 一次（供电算完以后）：每个浮空组该浮着还是该落下，高度走一步；站在上面的跟着动；落地时把压在底下的单位挤到旁边。</summary>
        void StepFortFloat()
        {
            int n = Terrain.FortLift.Length;
            if (n == 0) return;
            var f = Rules.Pve.Fort; float dt = 1f / Rules.TickHz;
            var lift = (float[])Terrain.FortLift.Clone(); bool landed = false, moved = false;
            for (int g = 0; g < n; g++)
            {
                bool up = false;
                for (int k = 0; k < Terrain.FortFloatPart.Length && !up; k++) up = Terrain.Fort.LiftGroup[Terrain.FortFloatPart[k]] == g && FloatWorking(k);
                float was = lift[g];
                if (up)
                {
                    floatVel[g] = 0f;
                    if (was < Terrain.FortFloatHeight[g]) lift[g] = Math.Min(Terrain.FortFloatHeight[g], was + f.FloatRiseSpeed * dt);
                }
                else if (was > 0f)
                {
                    floatVel[g] -= Rules.Gravity * dt;
                    lift[g] = was + floatVel[g] * dt;
                    if (lift[g] <= 0f) { lift[g] = 0f; floatVel[g] = 0f; landed = true; }
                }
                if (lift[g] != was) moved = true;
            }
            if (!moved) return;
            // 站在浮空组上面的（屋里的、踩在零件顶上的）跟着升降，不算摔（ARC-R410）：先按原来的位置找出谁站在哪一组上，摆好以后挪同样的一截
            int[] rides = null;
            for (int i = 0; i < Count; i++)
            {
                if (!E[i].Alive || !E[i].Deployed || E[i].Kind == EntityKind.Structure || E[i].M.Room != Terrain.MainRoom) continue;
                int g = FloatGroupUnder(i);
                if (g < 0 || lift[g] == Terrain.FortLift[g]) continue;
                if (rides == null) { rides = new int[Count]; for (int j = 0; j < Count; j++) rides[j] = -1; }
                rides[i] = g;
            }
            var before = (float[])Terrain.FortLift.Clone();
            Terrain.SetFortFloat(lift, Terrain.FortFloatsGone);
            if (rides != null)
                for (int i = 0; i < Count; i++)
                    if (rides[i] >= 0) { float d = lift[rides[i]] - before[rides[i]]; E[i].M.Y += d; E[i].M.PeakY += d; E[i].M.VelY = 0f; }
            if (landed) PushOutFromFort(rides);
        }

        /// <summary>实体 i 脚下踩着的是哪个浮空组（在它的设施屋里、或者踩在它的零件顶上）；没踩着返回 -1。</summary>
        int FloatGroupUnder(int i)
        {
            var t = Terrain; Vec2 p = E[i].M.Pos; float y = E[i].M.Y; const float near = 0.3f;
            int room = t.FortRoomAt(E[i].M.Room, p, y);
            if (room >= 0)
            {
                int g = t.Fort.LiftGroup[t.FortRooms[room].Part]; var b = t.FortRooms[room].Box;
                return g >= 0 && Math.Abs(y - (b.Centre.Y - b.Half.Y)) < near ? g : -1;
            }
            for (int s = 0; s < t.Fort.Solids.Items.Length; s++)
            {
                int g = t.Fort.LiftGroup[s]; float top;
                if (g < 0 || !t.FortBuildingAlive(t.Fort.UnitOfSolid[s]) || t.FortFloatGone(s)) continue;
                if (t.Fort.Solids.Items[s].TopBelow(p.X, p.Z, y + near, out top) && Math.Abs(top - y) < near) return g;
            }
            return -1;
        }

        /// <summary>浮空组落地的那一下：正好被它压住的单位挤到旁边最近的空地上，不受伤（ARC-R410）。站在它上面跟着下来的不动。</summary>
        void PushOutFromFort(int[] rides)
        {
            for (int i = 0; i < Count; i++)
            {
                if (!E[i].Alive || !E[i].Deployed || E[i].Kind == EntityKind.Structure || E[i].M.Room != Terrain.MainRoom) continue;
                if (rides != null && rides[i] >= 0) continue;
                float r = Rules.Units[E[i].Unit].Radius;
                if (!Terrain.CircleBlocked(E[i].M.Room, E[i].M.Pos.X, E[i].M.Pos.Z, r, E[i].M.Y)) continue;
                for (float reach = 2f; reach <= 32f; reach *= 2f)
                {
                    Vec2 at = FindFree(E[i].M.Room, E[i].M.Pos, reach);
                    if (at.X == E[i].M.Pos.X && at.Z == E[i].M.Pos.Z) continue;
                    E[i].M = OnGround(E[i].M, E[i].M.Room, at); E[i].M.Vel = new Vec2(0f, 0f); E[i].M.VelY = 0f;
                    break;
                }
            }
        }
    }
}
