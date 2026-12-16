// 移动与碰撞、弹道。从 Simulation.cs 原样拆出（2026-12-14：代码文件不超过 500 行）。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        // ------------------------------------------------------------------ 移动与碰撞
        void Move()
        {
            float max = Rules.ArenaSize;
            for (int i = 0; i < Count; i++)
            {
                if (cellOf[i] < 0 || !E[i].Alive || E[i].Kind == EntityKind.Player) continue; // 玩家已在 StepPlayer 中移动
                var def = Rules.Units[E[i].Unit];
                float r = def.Radius;
                bool flying = def.FlyHeight > 0f;
                int room = E[i].M.Room;
                // 与玩家同一条通行规则（Terrain.MoveBlocked）；涉水减速也相同（WLD-87）。会飞的悬在地面以上，所以坡、水都碰不到它
                float step = Dt * (!flying && Terrain.WaterLevel - E[i].M.Y > Rules.ShallowWaterDepth ? Rules.ShallowWaterSpeedFactor : 1f);
                if (!flying && Terrain.Movers.Length > 0) Terrain.Carry(room, ref E[i].M.Pos, ref E[i].M.Y, r);   // 站在会动的方块体上：与玩家同一条规则（球面上的也是，ARC-R166）
                if (!flying && Field.Bodies > 0) Field.Carry(room, ref E[i].M.Pos, ref E[i].M.Y, r, Terrain, Rules.Pve.Boss.GripSpeed * Dt, i);   // 站在首领的方块上：与玩家同一条（ARC-R519）
                Vec2 from = E[i].M.Pos; float y = E[i].M.Y;
                // 与玩家同一条走法（ARC-R166）：按房间的形状走一步（平地上就是加上位移）；顶着墙（方块体、球面上的弯方块）就沿墙面走，走不成再两个方向分开试。
                // 关卡坐标里的场地有边（离边不到半径不走）；球面房间没有边
                var shape = Terrain.ShapeOf(room);
                bool edged = Terrain.LevelSpace(room);
                Vec2 v = E[i].M.Vel * step;
                bool alongWall = false;
                Vec2 slid;
                if (Terrain.HasWalls(room) && v.LenSq > 0f && Terrain.SlideAlongWall(room, from, y, y, v, 1f, r, out slid)   // 与玩家同一段（Terrain.SlideAlongWall）
                    && (!edged || (slid.X > r && slid.X < max - r && slid.Z > r && slid.Z < max - r)) && !Terrain.MoveBlocked(room, from.X, from.Z, slid.X, slid.Z, r, y)) { E[i].M.Pos = slid; alongWall = true; }
                if (!alongWall)
                {
                    Vec2 n1 = shape.Step(from, y, new Vec2(v.X, 0f));
                    if ((!edged || (n1.X > r && n1.X < max - r)) && !Terrain.MoveBlocked(room, from.X, from.Z, n1.X, n1.Z, r, y))
                    {
                        E[i].M.Pos = n1;
                        float f1 = Terrain.FieldHeight(n1.X, n1.Z);
                        if (f1 > y) y = f1;
                    }
                    Vec2 at1 = E[i].M.Pos;
                    Vec2 n2 = shape.Step(at1, y, new Vec2(0f, v.Z));
                    if ((!edged || (n2.Z > r && n2.Z < max - r)) && !Terrain.MoveBlocked(room, at1.X, at1.Z, n2.X, n2.Z, r, y)) E[i].M.Pos = n2;
                }
                if (solidCount > 0) SolidBlocksMove(i, from);
                if (Field.Bodies > 0 && Field.BodyStopsUnit(room, from, E[i].M.Pos, E[i].M.Y, Rules.HeightOf(def), i)) E[i].M.Pos = from;   // 首领身上的方块也挡小怪、机器人（ARC-R513）
                if (Terrain.FortRooms.Length > 0 && Terrain.FortRoomKeepsOut(room, E[i].M.Pos, r, E[i].M.Y) && !Terrain.FortRoomKeepsOut(room, from, r, E[i].M.Y)) E[i].M.Pos = from;   // 指挥室只有己方玩家本人进得去（ARC-R354）：土著、机器人挡在门外
                // 高度：会飞的保持在地面或水面以上 FlyHeight（不超过天花板）；地面单位站在地面上，走下可行走的坡时贴着地面，落差更大则按重力坠落
                Vec2 at = E[i].M.Pos;
                if (flying)
                {
                    E[i].M.Y = Math.Min(Rules.Ceiling, Math.Max(Terrain.FieldHeight(at.X, at.Z), Terrain.WaterLevel) + def.FlyHeight);
                    continue;
                }
                float ground = Terrain.Ground(room, at.X, at.Z, r, E[i].M.Y);
                if (E[i].Jumping || E[i].M.Y - ground > Rules.MaxWalkSlope * shape.GroundDist(from, at) + Terrain.StepEps)
                {
                    // 跳在空中的机器人受的重力按它的滞空等级减小，和玩家同一个系数（PVE-132）；别的单位是普通的坠落
                    float g = Rules.Gravity * (E[i].Jumping ? Math.Max(Rules.RobotMaxFlightScale, Rules.GravityScale(AttrOf(i, Attr.Flight))) : 1f);
                    E[i].M.VelY -= g * Dt;
                    E[i].M.Y += E[i].M.VelY * Dt;
                    if (E[i].M.Y > ground) continue;
                }
                E[i].M.Y = ground; E[i].M.VelY = 0f; E[i].Jumping = false;
                // 踩在站不住的方块体表面上：与玩家同一条规则，从一边滑下去（ARC-R17、R22；Terrain.SlidesOffSolid）
                Vec2 slide;
                if (Terrain.SlidesOffSolid(room, at.X, at.Z, r, ground, out slide))
                {
                    Vec2 to = at + slide * (Rules.SolidSlideSpeed * Dt);
                    if (to.X > r && to.X < max - r && to.Z > r && to.Z < max - r && !Terrain.MoveBlocked(room, at.X, at.Z, to.X, to.Z, r, ground)) E[i].M.Pos = to;
                }
            }
            // 单位互相挤开（一遍）
            for (int i = 0; i < Count; i++)
            {
                int c0 = cellOf[i];
                if (c0 < 0 || !E[i].Alive) continue;
                int cx = c0 % gridN, cz = c0 / gridN;
                for (int z = Math.Max(0, cz - 1); z <= Math.Min(gridN - 1, cz + 1); z++)
                for (int x = Math.Max(0, cx - 1); x <= Math.Min(gridN - 1, cx + 1); x++)
                {
                    int c = z * gridN + x;
                    for (int k = cellStart[c]; k < cellStart[c + 1]; k++)
                    {
                        int j = cellItems[k];
                        if (j <= i || !E[j].Alive || E[j].M.Room != E[i].M.Room) continue; // 不同房间的互不相碰（ARC-R155）
                        if (!Terrain.LevelSpace(E[i].M.Room)) continue;   // 球面房间里的两两相挤在下面另一遍里（地面坐标的格子在接缝两边不相邻）
                        Vec2 d = E[j].M.Pos - E[i].M.Pos;
                        PushPair(i, j, d, d);
                    }
                }
            }
            // 球面房间：同一个房间里的每两个人都比（人少：内部关卡的一个球面房间、PvP 的一张球场），距离、方向按各自脚下的切平面量
            bool spheres = false;
            for (int rm = 0; rm < Terrain.RoomCount; rm++) if (Terrain.ShapeOf(rm).Sphere) spheres = true;
            if (spheres)
                for (int i = 0; i < Count; i++)
                {
                    if (cellOf[i] < 0 || !E[i].Alive || Terrain.LevelSpace(E[i].M.Room)) continue;
                    var shape = Terrain.ShapeOf(E[i].M.Room);
                    for (int j = i + 1; j < Count; j++)
                    {
                        if (cellOf[j] < 0 || !E[j].Alive || E[j].M.Room != E[i].M.Room) continue;
                        Vec2 dij = shape.Delta(E[i].M.Pos, E[j].M.Pos), dji = shape.Delta(E[j].M.Pos, E[i].M.Pos);
                        PushPair(i, j, dij, new Vec2(-dji.X, -dji.Z));
                    }
                }
        }

        /// <summary>
        /// 两个单位挤一下（同一个房间里、都活着）：d 是 j 相对 i 在哪（按 i 脚下的坐标量），dAtJ 是“离开 i 的方向”按 j 脚下的坐标量。
        /// 平地上两者都是两人位置相减；球面房间里各在各的切平面里量（ARC-R166 之后：接缝两边也挤得开）。
        /// </summary>
        void PushPair(int i, int j, Vec2 d, Vec2 dAtJ)
        {
            // 谁和谁有碰撞体积（PVE-47、64，所有场地同一条）：
            // 玩家与玩家互相穿过；玩家与自己一方的机器人互相穿过（友军不挡路）；
            // 玩家碰到敌方的机器人、怪物，碰到能源动物：对方被挤开、被挡住，玩家自己不被推（NET-01：自己的角色不因别人挤过来而被服务器纠正）；
            // 挤不动的单位（首领）谁也穿不过：碰到它的一方被挡开，玩家也一样；
            // 其余的机器人、怪物之间各让一半。
            float ri = Rules.Units[E[i].Unit].Radius;
            bool pi = E[i].Kind == EntityKind.Player, pj = E[j].Kind == EntityKind.Player;
            if (pi && pj) return;
            UnitDef di = Rules.Units[E[i].Unit], dj = Rules.Units[E[j].Unit];
            if (di.Immovable && dj.Immovable) return;
            // 有方块体的首领不按一个圆挡：挡人的是它身上的方块（MotorField.AddBody，ARC-R497）；小怪、机器人、载具也一样（ARC-R513，原来照旧被这个圆挡开）
            if (dj.Body != null || di.Body != null) return;
            bool solid = di.Immovable || dj.Immovable;
            // 正在归位的守卫（ARC-R115、R119）从玩家身上穿过去：横版里它绕不开、跳不过，不然路上站个人它就回不了岗位
            if ((pi || pj) && !solid && (E[i].Homing || E[j].Homing)) return;
            if ((pi || pj) && !solid && !Rules.IsHostile(E[i].Faction, E[j].Faction) && (pi ? dj : di).Brain != UnitBrain.Animal) return;
            float rr = ri + dj.Radius;
            float d2 = d.LenSq;
            if (d2 >= rr * rr) return;
            float dist = (float)Math.Sqrt(d2);
            Vec2 push = dist > 1e-4f ? d * ((rr - dist) * 0.5f / dist) : new Vec2(0.01f * ((i & 1) == 0 ? 1 : -1), 0.01f);
            Vec2 pushJ = dist > 1e-4f ? dAtJ * ((rr - dist) * 0.5f / dist) : push;   // 推 j 的方向，在 j 脚下量（平地上就是 push）
            if (pi || pj || solid)
            {
                // 有玩家参与时看高度：一个在天上一个在地上，碰不到
                float hi = Rules.HeightOf(di), hj = Rules.HeightOf(dj);
                if ((pi || pj) && (E[i].M.Y >= E[j].M.Y + hj || E[j].M.Y >= E[i].M.Y + hi)) return;
                bool moveJ = di.Immovable || (!dj.Immovable && pi); // 让路的一方：挤不动的不让；否则是不是玩家的那一方
                if (moveJ) TryNudge(j, pushJ * 2f, dj.Radius); else TryNudge(i, new Vec2(-push.X * 2f, -push.Z * 2f), ri);
                return;
            }
            TryNudge(i, new Vec2(-push.X, -push.Z), ri);
            TryNudge(j, pushJ, rr - ri);
        }

        void TryNudge(int i, Vec2 d, float r)
        {
            Vec2 from = E[i].M.Pos;
            int room = E[i].M.Room;
            float nx, nz;
            if (Terrain.LevelSpace(room))
            {
                nx = E[i].M.Pos.X + d.X; nz = E[i].M.Pos.Z + d.Z;
                if (nx <= r || nz <= r || nx >= Rules.ArenaSize - r || nz >= Rules.ArenaSize - r) return;
            }
            else { Vec2 to = Terrain.ShapeOf(room).Step(from, E[i].M.Y, d); nx = to.X; nz = to.Z; }   // 球面房间：按房间的形状走这一小步，没有边
            if (E[i].Kind == EntityKind.Player ? PlayerMotor.Blocked(room, from, nx, nz, r, Terrain, Rules.Zones, E[i].Faction, E[i].M.Y) : Terrain.MoveBlocked(room, from.X, from.Z, nx, nz, r, E[i].M.Y)) return;
            E[i].M.Pos.X = nx; E[i].M.Pos.Z = nz;
        }

        // ------------------------------------------------------------------ 弹道
        void StepProjectiles()
        {
            for (int p = ProjCount - 1; p >= 0; p--)
            {
                Vec2 a = Proj[p].Pos;
                int room = Proj[p].Room; var shape = Terrain.ShapeOf(room); // 弹道在它自己的房间里飞
                if (Proj[p].Lock >= 0)
                {
                    // 锁定弹道：追向目标当前位置。掩体挡住则作废；到达时由伤害管线判定闪避（闪避优先于命中）
                    int t = Proj[p].Lock;
                    float speed = Rules.Weapons[Proj[p].Weapon].ProjectileSpeed;
                    bool gone = false;
                    // 追的是出手时瞄中的那一点：身体中心；瞄中的是部位时是那个部位的球心（首领的头在 8 米高处，不能朝它脚边飞）
                    Vec2 aimAt = E[t].M.Pos; float aimY = E[t].M.Y + Rules.SightHeight, aimRadius = Rules.Units[E[t].Unit].Radius;
                    if (Proj[p].Part >= 0)
                    {
                        PartCentreOf(t, Proj[p].Part, out aimAt, out aimY, out aimRadius);
                    }
                    if (Tick >= Proj[p].DieTick || !E[t].Alive || !E[t].Deployed || E[t].M.Room != room) { gone = true; EmitHit(Proj[p].Owner, t, Proj[p].ShotSeq, Proj[p].Id, HitVerdict.TargetGone, 0f); }
                    else if (!Terrain.Los(room, a, Proj[p].Y, aimAt, aimY)) { gone = true; EmitHit(Proj[p].Owner, t, Proj[p].ShotSeq, Proj[p].Id, HitVerdict.Blocked, 0f); }
                    if (!gone && AnyStoppers)
                    {
                        // 屏障挡敌方的弹道（GDD-03-R016.2）：这一步要走的那一小段穿过屏障就停在那里
                        Vec2 toAim = aimAt - a; float al = toAim.Len;
                        Vec2 stepEnd = al <= speed * Dt ? aimAt : a + toAim * (speed * Dt / al);
                        float frac = al <= speed * Dt ? 1f : speed * Dt / al;   // 这一步走到瞄准点的几分之几：高度按同样的比例算（屏障、掩体有高度，ARC-R116）
                        if (ObjectStops(Proj[p].Room, Proj[p].Faction, Proj[p].Owner, a, Proj[p].Y, stepEnd, Proj[p].Y + (aimY - Proj[p].Y) * frac, Proj[p].Damage)) { gone = true; EmitHit(Proj[p].Owner, t, Proj[p].ShotSeq, Proj[p].Id, HitVerdict.Blocked, 0f); }
                    }
                    if (!gone && HitGeometry.Chase(shape, ref Proj[p].Pos, ref Proj[p].Y, ref Proj[p].Vel, ref Proj[p].VelY, aimAt, aimY, speed, Dt, aimRadius))
                    {
                        ProjectileHit(p, t, Proj[p].Part);
                        gone = true;
                    }
                    if (gone) Proj[p] = Proj[--ProjCount];
                    continue;
                }
                bool arc = Proj[p].Arc;
                if (arc) Proj[p].VelY -= Rules.Weapons[Proj[p].Weapon].ArcGravity * shape.GravityScale(Proj[p].Y) * Dt;
                // 在弹道当前所在处的坐标系里前进一步；壳体里换算回内壁坐标
                Vec2 b; float pya = Proj[p].Y, pyb;
                shape.FromLocal(a, pya, Proj[p].Vel * Dt, Proj[p].VelY * Dt, out b, out pyb);
                if (Terrain.Mech != null) MechShot(room, a, pya, b, pyb);   // 子弹打开关（ARC-R65）
                if (AnyStoppers && ObjectStops(Proj[p].Room, Proj[p].Faction, Proj[p].Owner, a, pya, b, pyb, Proj[p].Damage))
                {
                    if (arc) Explode(p, a, Math.Max(Terrain.FieldHeight(a.X, a.Z), pya)); // 榴弹撞在屏障上：就地爆炸
                    Proj[p] = Proj[--ProjCount]; continue;
                }
                // 落到地面（Terrain.BlocksAt 含地面高度）、撞上掩体或山坡、飞出天花板；榴弹飞进另一个高度分带的上空会被当场引爆（WLD-86）
                bool dead = Tick >= Proj[p].DieTick || !Terrain.Los(room, a, pya, b, pyb) || Terrain.BlocksAt(room, b, pyb)
                            || (arc && pyb > Rules.Ceiling + Rules.ArcCeilingMargin)
                            || (arc && Terrain.BandsApart(Proj[p].Band, Terrain.Band(Terrain.FieldHeight(b.X, b.Z))));
                if (!dead)
                {
                    float pym = (pya + pyb) * 0.5f;
                    int part;
                    float hitT;
                    int hit = SegmentHit(room, a, b, Proj[p].Faction, pym, out part, out hitT);
                    if (hit >= 0)
                    {
                        if (arc) { Explode(p, E[hit].M.Pos, E[hit].M.Y + Rules.SightHeight); Proj[p] = Proj[--ProjCount]; continue; }
                        int owner = Proj[p].Owner;
                        Proj[p].Y = pya + (pyb - pya) * hitT;   // 碰到它的那一点的高度：算不算打在头上按这个高度（原来用这一步起点的高度，仰着打高个子时差得多，ARC-R481）
                        ProjectileHit(p, hit, part);
                        dead = true;
                    }
                }
                else if (!arc && Terrain.HasFort)
                {
                    // 直射弹道撞上了堡垒的墙：伤害记到那个象限上（同一条伤害管线；自己人的子弹过不了阵营那一关）
                    int solidHit = Terrain.FortSolidHit(a, pya, b, pyb), octant = solidHit < 0 ? -1 : Terrain.Fort.UnitOfSolid[solidHit];
                    // 打中的是浮空组件：扣它自己的耐久（ARC-R405、R409），不算在那栋外墙上
                    if (solidHit >= 0 && Bake.IsFloat(Terrain.Fort.Parts[solidHit])) { DamageFloat(Array.IndexOf(Terrain.FortFloatPart, solidHit), Proj[p].Faction, Proj[p].Damage); octant = -1; }
                    if (octant >= 0) Damage(Proj[p].Owner, Proj[p].Faction, Proj[p].Band, octFirst + octant, Rules.Weapons[Proj[p].Weapon], Proj[p].Damage, Proj[p].ShotSeq, Proj[p].Id, -1);
                }
                if (dead)
                {
                    // 榴弹落地、撞到掩体或天花板：在上一个位置爆炸（不会炸在掩体里面）
                    if (arc) Explode(p, a, Math.Max(Terrain.FieldHeight(a.X, a.Z), pya));
                    Proj[p] = Proj[--ProjCount]; continue;
                }
                shape.Carry(a, b, ref Proj[p].Vel, ref Proj[p].VelY); // 方向在真实空间里不变
                Proj[p].Pos = b; Proj[p].Y = pyb;
            }
        }

        /// <summary>
        /// 没有锁定的弹道（没瞄中的直射弹道、榴弹、机器人与怪物的射击）这一小段擦到了谁：按各实体此刻的位置判，取最靠前的。
        /// 几何在 HitGeometry.Segment，客户端预测用的是同一个函数。平面场地用空间网格筛候选；弯曲场地的地面坐标不连续，逐个实体判。
        /// </summary>
        int SegmentHit(int room, Vec2 a, Vec2 b, int faction, float y, out int part, out float bestT)
        {
            part = -1;
            int best = -1; bestT = 2f;
            var shape = Terrain.ShapeOf(room);
            if (shape.Shell)
            {
                for (int j = 0; j < Count; j++)
                {
                    if (!E[j].Alive || !E[j].Deployed || E[j].M.Room != room || !Rules.IsHostile(faction, E[j].Faction)) continue;
                    float t;
                    if (HitGeometry.Segment(Rules, shape, a, b, y, E[j].M.Pos, E[j].M.Y, Rules.Units[E[j].Unit].Radius * SizeOf(j), Rules.HeightOf(Rules.Units[E[j].Unit]), out t) && t < bestT) { bestT = t; best = j; }
                }
                return best;
            }
            float pad = segmentPad;
            int x0 = Math.Max(0, (int)((Math.Min(a.X, b.X) - pad) / CellSize)), x1 = Math.Min(gridN - 1, (int)((Math.Max(a.X, b.X) + pad) / CellSize));
            int z0 = Math.Max(0, (int)((Math.Min(a.Z, b.Z) - pad) / CellSize)), z1 = Math.Min(gridN - 1, (int)((Math.Max(a.Z, b.Z) + pad) / CellSize));
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                int c = z * gridN + x;
                for (int k = cellStart[c]; k < cellStart[c + 1]; k++)
                {
                    int j = cellItems[k];
                    if (!E[j].Alive || E[j].M.Room != room || !Rules.IsHostile(faction, E[j].Faction)) continue;
                    float t; int hitPart;
                    if (HitGeometry.SegmentUnit(Rules, shape, a, b, y, Rules.Units[E[j].Unit], SizeOf(j), VolumesOf(j), E[j].M.Pos, E[j].M.Y, E[j].M.Facing, out t, out hitPart) && t < bestT) { bestT = t; best = j; part = hitPart; }
                }
            }
            return best;
        }

        void Regen()
        {
            // 自动护盾恢复不因受击中断（GDD-01-R004）
            for (int i = 0; i < Count; i++)
            {
                if (!E[i].Alive || !E[i].Deployed) continue;
                if (RegenBlocked(i)) { RegenDenied(i); continue; }
                var def = Rules.Units[E[i].Unit];
                // 玩家：每秒恢复最大护盾的（1% + 每级 1 个百分点）（GDD-05-R006）；机器人：每秒 2%，“护盾恢复”强化每级再加 1 个百分点（GDD-06-R005.1）；怪物、建筑按单位表里的数
                float max = MaxShieldOf(i);
                if (E[i].Shield < max)
                {
                    float before = E[i].Shield;
                    E[i].Shield += (E[i].Kind == EntityKind.Player ? max * Rules.Equip.RegenFraction(AttrOf(i, Attr.Regen))
                                    : E[i].Kind == EntityKind.Robot ? max * (Rules.RobotRegenFraction + Rules.Equip.RegenPerLevel * AttrOf(i, Attr.Regen))
                                    : def.RegenPerSec) * Dt;
                    if (E[i].Shield > max) E[i].Shield = max;
                    if (Regenerated != null && SlotOf[i] >= 0) Regenerated[SlotOf[i]] += E[i].Shield - before;
                }
            }
        }

        /// <summary>状态摘要，用于确定性检查。</summary>
        public ulong StateHash()
        {
            ulong h = 1469598103934665603UL;
            for (int i = 0; i < Count; i++)
            {
                h = (h ^ (uint)BitConverter.SingleToInt32Bits(E[i].M.Pos.X)) * 1099511628211UL;
                h = (h ^ (uint)BitConverter.SingleToInt32Bits(E[i].M.Pos.Z)) * 1099511628211UL;
                h = (h ^ (uint)BitConverter.SingleToInt32Bits(E[i].M.Y)) * 1099511628211UL;
                h = (h ^ (uint)BitConverter.SingleToInt32Bits(E[i].Shield)) * 1099511628211UL;
                h = (h ^ (E[i].Alive ? 1u : 0u)) * 1099511628211UL;
            }
            for (int b = 0; b < FortDown.Length; b++) h = (h ^ (uint)FortDown[b]) * 1099511628211UL;
            for (int b = 0; b < fortDeploy.Length; b++) h = (h ^ (uint)fortDeploy[b] ^ ((uint)fortNearTick[b] << 8)) * 1099511628211UL;   // 堡垒攻击组件展开到几成（ARC-R300）
            h = (h ^ (uint)Terrain.FortDoorOpen) * 1099511628211UL;   // 开着的门（ARC-R305）
            h = (h ^ (uint)Terrain.FortFloatsGone) * 1099511628211UL; // 空中堡垒：被打掉的浮空组件、每组的高度、每件的耐久
            foreach (float v in Terrain.FortLift) h = (h ^ (uint)BitConverter.SingleToInt32Bits(v)) * 1099511628211UL;
            foreach (float v in FloatHealth) h = (h ^ (uint)BitConverter.SingleToInt32Bits(v)) * 1099511628211UL;
            h = FortRepairMask.Fold(h);         // 正在修的建筑（ARC-R328）
            foreach (var spent in RepairSpentOf) foreach (float v in spent) h = (h ^ (uint)BitConverter.SingleToInt32Bits(v)) * 1099511628211UL;
            for (int k = 0; k < MechState.Length; k++) h = (h ^ MechState[k]) * 1099511628211UL;
            for (int m = 0; m < Terrain.FreePos.Length; m++)
                if (Terrain.Drive[m].Free) { h = (h ^ (uint)BitConverter.SingleToInt32Bits(Terrain.FreePos[m].X)) * 1099511628211UL; h = (h ^ (uint)BitConverter.SingleToInt32Bits(Terrain.FreePos[m].Y)) * 1099511628211UL; h = (h ^ (uint)BitConverter.SingleToInt32Bits(Terrain.FreePos[m].Z)) * 1099511628211UL; }
            return h;
        }

        public int AliveCount()
        {
            int n = 0;
            for (int i = 0; i < Count; i++) if (E[i].Alive && E[i].Deployed) n++;
            return n;
        }
    }
}
