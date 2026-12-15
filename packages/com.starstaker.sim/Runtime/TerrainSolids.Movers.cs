// 地形里的方块体：会动的东西（平台、水、箱子）的位置与推动（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：CurvedMoverInfo、StaticBoxCount、LoadCurvedMovers、LoadCurvedLevel、PlaceCurvedMovers、CarryOnCurved、Carry、MoverCentre、StandsOnMover、MoverPhase……
using System;

namespace StarStaker.Sim
{
    public sealed partial class Terrain
    {
        /// <summary>第 c 组：在哪个房间、是不是水、此刻走到了几分之几（位置只由它决定）、它的几块在那个房间的方块里排第几。</summary>
        public void CurvedMoverInfo(int c, out int room, out bool water, out float u, out int[] slots)
        {
            room = curvedMovers[c].Room; water = Movers[curvedMovers[c].Mover].Water; u = moverU[c]; slots = moverSlot[c];
        }
        /// <summary>room 号房间的方块里前多少块不会动（后面的是会动的方块体，每个 tick 变）。</summary>
        public int StaticBoxCount(int room) { return room < staticCount.Length ? staticCount[room] : BoxesIn(room).Length; }

        void LoadCurvedMovers(SolidLevel level)
        {
            curvedMovers = level.CurvedMovers ?? new CurvedMover[0];
            curvedOf = new int[level.Movers.Length]; for (int m = 0; m < curvedOf.Length; m++) curvedOf[m] = -1;
            moverSlot = new int[curvedMovers.Length][]; moverU = new float[curvedMovers.Length]; moverUPrev = new float[curvedMovers.Length];
            for (int c = 0; c < curvedMovers.Length; c++) { curvedOf[curvedMovers[c].Mover] = c; moverSlot[c] = new int[curvedMovers[c].AtA.Length]; }
        }

        /// <summary>按此刻哪些门开着，把关卡的弯方块分给各个球面房间（开着的门不算），会动的方块体按它此刻的位置排在后面。定型时、门开关时调。</summary>
        void LoadCurvedLevel()
        {
            var open = new bool[levelCurved.Length];
            if (Mech != null) for (int k = 0; k < Mech.Length; k++) if (Mech[k].Kind == MechKind.Door && Mech[k].Curved >= 0 && (DoorsOpen & (1 << k)) != 0) open[Mech[k].Curved] = true;
            staticCount = new int[RoomCount];
            for (int room = 0; room < RoomCount; room++)
            {
                var mine = new System.Collections.Generic.List<BoxObj>(); var sweep = new System.Collections.Generic.List<BoxObj[]>();
                bool any = false;
                for (int c = 0; c < levelCurved.Length; c++) { if (levelCurved[c].Room != room) continue; any = true; if (!open[c]) { mine.Add(levelCurved[c].Box); sweep.Add(null); } }
                staticCount[room] = mine.Count;
                for (int c = 0; c < curvedMovers.Length; c++)
                {
                    if (curvedMovers[c].Room != room) continue;
                    any = true;
                    for (int part = 0; part < curvedMovers[c].AtA.Length; part++)
                    {
                        moverSlot[c][part] = mine.Count;
                        mine.Add(curvedMovers[c].Pose(part, moverU[c]));
                        var path = new BoxObj[SweepSamples];
                        for (int q = 0; q < SweepSamples; q++) path[q] = curvedMovers[c].Pose(part, q / (float)(SweepSamples - 1));
                        sweep.Add(path);
                    }
                }
                // 球面房间里的箱子（ARC-R169）：一块能被推到任何地方的弯方块
                for (int m = 0; m < crateOf.Length; m++)
                {
                    if (!CurvedCrate(m) || views[crateOf[m]].Room != room) continue;
                    any = true; crateSlot[m] = mine.Count;
                    mine.Add(CrateBox(m, FreePos[m])); sweep.Add(new BoxObj[0]);
                }
                if (any) SetCurved(room, mine.ToArray(), sweep.ToArray());
            }
        }

        /// <summary>球面上的会动的方块体摆到这一个 tick 的位置（SetMoverTick 调）。</summary>
        void PlaceCurvedMovers(int tick)
        {
            for (int c = 0; c < curvedMovers.Length; c++)
            {
                var cm = curvedMovers[c]; var track = Movers[cm.Mover].Track;
                moverUPrev[c] = track.U(MoverPhase(cm.Mover, tick - 1)); moverU[c] = track.U(MoverPhase(cm.Mover, tick));
                var boxes = BoxesIn(cm.Room);
                for (int part = 0; part < cm.AtA.Length; part++) boxes[moverSlot[c][part]] = cm.Pose(part, moverU[c]);
            }
        }

        /// <summary>
        /// 站在球面上的会动的方块体顶上的身体被它带着走（与 CarryOnMovers 同一条：上一个 tick 结束时脚底正落在它顶面上、正中在它上面）：
        /// 绕球心转它这一个 tick 转的角度，高度跟着它的顶面升降。返回被抬高了多少。
        /// </summary>
        float CarryOnCurved(int room, ref Vec2 pos, ref float y, float r)
        {
            var shape = ShapeOf(room);
            for (int c = 0; c < curvedMovers.Length; c++)
            {
                var cm = curvedMovers[c];
                if (cm.Room != room) continue;
                for (int part = 0; part < cm.AtA.Length; part++)
                {
                    var was = cm.Pose(part, moverUPrev[c]);
                    if (Math.Abs(y - was.Top) > 2f * StepEps) continue;
                    float la, lh, lb; was.P.ToFlat(shape.World(pos, y), out la, out lh, out lb);   // 人在平台那一片地面坐标里的位置
                    if (Math.Abs(la) > was.HalfU || Math.Abs(lb) > was.HalfV) continue;
                    var now = cm.Pose(part, moverU[c]);
                    float rise = now.Top - was.Top;
                    V3 to = now.P.ToWorld(la, lh + rise, lb);   // 在平台上的位置不变：跟着平台那一片挪过去（与平地上“跟着平移”同一句话，ARC-R170）
                    Vec2 np; float ny;
                    shape.ToChart(to.X, to.Y, to.Z, out np, out ny);
                    pos = np; y = y + rise;
                    return rise;
                }
            }
            return 0f;
        }

        /// <summary>站在会动的方块体上的身体被它带着走：关卡坐标里的房间按 CarryOnMovers，球面房间按 CarryOnCurved。玩家、机器人、怪物、守卫都调这一个。返回被抬高了多少。</summary>
        public float Carry(int room, ref Vec2 pos, ref float y, float r)
        {
            if (LevelSpace(room)) return Movers.Length > 0 ? CarryOnMovers(ref pos, ref y, r) : 0f;
            return curvedMovers.Length > 0 ? CarryOnCurved(room, ref pos, ref y, r) : 0f;
        }

        /// <summary>第 m 组会动的方块体此刻在关卡（画面）里的哪一点：关卡坐标里是它的位置；球面上的是它第一块的中心。</summary>
        public Vec3 MoverCentre(int m)
        {
            int c = m < curvedOf.Length ? curvedOf[m] : -1;
            if (c < 0) return Movers[m].Group.Pose.Pos;
            var b = BoxesIn(curvedMovers[c].Room)[moverSlot[c][0]];
            return CurvedCentre(curvedMovers[c].Room, in b);
        }

        /// <summary>
        /// 脚底在 (pos, y) 的东西是不是正踩在第 m 组会动的方块体的顶面上（按它此刻的位置、它第一块的外包范围；左右多算 radius）。跷跷板数两头各站了几个用的是它。
        /// </summary>
        public bool StandsOnMover(int m, int room, Vec2 pos, float y, float radius)
        {
            int c = m < curvedOf.Length ? curvedOf[m] : -1;
            if (c >= 0)
            {
                // 球面上的（ARC-R166）：在它那块弯方块的坐标里量
                if (room != curvedMovers[c].Room) return false;
                var b = BoxesIn(room)[moverSlot[c][0]];
                float la, lb; BoxLocal(in b, ShapeOf(room).World(pos, y), out la, out lb);
                return Math.Abs(y - b.Top) <= 0.06f && Math.Abs(la) <= b.HalfU + radius && Math.Abs(lb) <= b.HalfV + radius;
            }
            if (!LevelSpace(room)) return false;
            var box = Movers[m].Group.Local.Items[0]; var at = Movers[m].Group.Pose.Pos;
            float top = at.Y + box.Centre.Y + box.Half.Y;
            return Math.Abs(y - top) <= 0.06f && Math.Abs(pos.X - (at.X + box.Centre.X)) <= box.Half.X + radius && Math.Abs(pos.Z - (at.Z + box.Centre.Z)) <= box.Half.Z + radius;
        }

        /// <summary>第 m 组会动的方块体在 tick 这一刻的“轨迹时间”：不受机关控制的就是 tick 本身。</summary>
        public int MoverPhase(int m, int tick)
        {
            var d = Drive[m];
            if (!d.Driven) return tick;
            long ph = tick >= d.AtTick ? d.Phase + (long)d.Rate * (tick - d.AtTick) : d.Phase - (long)d.PrevRate * (d.AtTick - tick);
            return (int)(ph < d.Lo ? d.Lo : ph > d.Hi ? d.Hi : ph);
        }

        /// <summary>受控的平台从 atTick 起按 rate 走（phase 是它在 atTick 的轨迹时间；prevRate：在那之前的速率）。</summary>
        public void SetMoverDrive(int m, int phase, int atTick, int rate, int prevRate)
        {
            Drive[m].Phase = phase; Drive[m].AtTick = atTick; Drive[m].Rate = rate; Drive[m].PrevRate = prevRate;
            MoverTick = int.MinValue;   // 下一次 SetMoverTick 一定重摆
        }

        /// <summary>
        /// 一个单位出现在 (x, z) 时脚底的高度。平常是地面（高度场）；内部关卡里是那一处最高的方块体顶面——关卡整个是方块体搭的，
        /// 底下的地面是“掉下去了”。那一处没有方块体就是地面（随后会判为掉下去）。
        /// </summary>
        public float StandHeight(int room, float x, float z)
        {
            if (!LevelSpace(room)) return 0f;   // 球面的房间：地面就是球面（高度 0）
            float y;
            // 浮在空中的设施屋里（ARC-R398）：站在屋子的地板上（在屋里出生、复活的人落在这里，不是落到底下的地面）
            // 港口高台的台面上（STN-R40）：站在台面上（坐船来的人出现在船旁边，船停在台面上）
            if (HasFort && room == MainRoom)
            {
                for (int k = 0; k < FortRooms.Length; k++)   // 出生、复活落在哪：只看平面位置（这时还没有高度）
                {
                    if (!FortBuildingAlive(FortRooms[k].Building)) continue;
                    if (FortRooms[k].Aloft && FortRooms[k].Holds(new Vec2(x, z))) return FortRooms[k].FloorY;
                    if (FortRooms[k].OverDeck(new Vec2(x, z))) return FortRooms[k].DeckY;
                }
            }
            if (Course != null && Solids != null && Solids.GroundBelow(x, z, 1e4f, out y)) return y;
            return FieldHeight(x, z);
        }

        public void SetMoverTick(int tick)
        {
            if (tick == MoverTick) return;
            MoverTick = tick;                    // 没有会动的方块体也要记：周期障碍、射击装置的弹丸画在哪也看它
            if (Movers.Length == 0) return;
            for (int i = 0; i < Movers.Length; i++)
            {
                if (Drive.Length > i && Drive[i].Free) { Movers[i].Group.Pose = new SolidPose(FreePos[i], 0f); Movers[i].Prev = Movers[i].Group.Pose; continue; }   // 箱子：不带着站在上面的人走（占位）
                Movers[i].Prev = Movers[i].Track.At(MoverPhase(i, tick - 1)); Movers[i].Group.Pose = Movers[i].Track.At(MoverPhase(i, tick));
            }
            if (curvedMovers.Length > 0) PlaceCurvedMovers(tick);
        }

        // ---- 箱子（ARC-R73）：位置由对局记着。推它的规则写在这里，Motor.Step 调（服务器与客户端预测共用） ----
        /// <summary>每组不走轨迹的方块体（箱子）此刻在哪：它的底面中心。不是箱子的那几项没有意义。</summary>
        public Vec3[] FreePos = new Vec3[0];
        public int FreeCount;
        int[] crateOf = new int[0];      // 第 m 组是第几件机关（箱子）；不是箱子的是 -1
        int[] crateSlot = new int[0];    // 球面房间里的箱子：它在那个房间的方块里排第几；别的是 -1

        /// <summary>第 m 组箱子是不是在球面房间里（它的 FreePos 在它自己的弧面坐标里，挡路的是一块弯方块）。</summary>
        bool CurvedCrate(int m) { return m < crateOf.Length && crateOf[m] >= 0 && !views[crateOf[m]].Flat; }

        /// <summary>球面房间里的箱子在 at（它自己坐标系里底面中心）时是哪一块弯方块。</summary>
        BoxObj CrateBox(int m, Vec3 at)
        {
            int k = crateOf[m]; var half = Mech[k].Half; var v = views[k];
            float y = v.Alt0 + (at.Y - v.P.Y);
            // 箱子那一片 = 它原处那一片沿地面挪到 at（ARC-R170）
            return new BoxObj { P = v.G.Moved(at.X - v.P.X, at.Z - v.P.Z), HalfU = half.X, HalfV = half.Z, Bottom = y, Top = y + 2f * half.Y };
        }

        /// <summary>把第 m 组（一个箱子）放到 at。</summary>
        public void SetFree(int m, Vec3 at)
        {
            FreePos[m] = at; Movers[m].Group.Pose = new SolidPose(at, 0f); Movers[m].Prev = Movers[m].Group.Pose;
            if (CurvedCrate(m) && crateSlot[m] >= 0) BoxesIn(views[crateOf[m]].Room)[crateSlot[m]] = CrateBox(m, at);
        }

        /// <summary>箱子在 at 处放不放得下：不嵌进任何静止的方块体，也不嵌进别的会动的方块体（按箱子的外包范围、留一点余量）。</summary>
        public bool FreeFits(int m, Vec3 at, float skin = CrateSkin)
        {
            if (CurvedCrate(m))
            {
                // 球面房间（ARC-R169）：箱子不钻进球面，箱子里取的几处点都不在别的弯方块里（自己那块不算）
                int k = crateOf[m], room = views[k].Room; var half = Mech[k].Half;
                var shape = ShapeOf(room);
                foreach (float fx in new[] { -1f, 0f, 1f })
                    foreach (float fz in new[] { -1f, 0f, 1f })
                        foreach (float fy in new[] { 0f, 1f, 2f })
                        {
                            float ox = fx * (half.X - skin), oz = fz * (half.Z - skin), oy = fy == 0f ? skin : fy == 2f ? 2f * half.Y - skin : half.Y;
                            Vec2 pos; float y; FromView(k, new Vec3(at.X + ox, at.Y + oy, at.Z + oz), out pos, out y);
                            if (y < 0f || SphereBlocksPoint(room, shape.World(pos, y), crateSlot[m])) return false;
                        }
                return true;
            }
            var box = Movers[m].Group.Local.Items[0];
            var world = global::StarStaker.Sim.Solid.Aligned(new Vec3(at.X + box.Centre.X, at.Y + box.Centre.Y, at.Z + box.Centre.Z), box.Half);
            if (at.X - box.Half.X < 0f || at.Z - box.Half.Z < 0f || at.X + box.Half.X > ArenaSize || at.Z + box.Half.Z > ArenaSize) return false;
            if (Solids != null) foreach (var s in Solids.Items) if (world.Touches(s, -skin)) return false;
            for (int j = 0; j < Movers.Length; j++)
            {
                if (j == m) continue;
                foreach (var l in Movers[j].Group.Local.Items)
                {
                    var p = Movers[j].Group.Pose.Pos;
                    if (world.Touches(global::StarStaker.Sim.Solid.Aligned(new Vec3(p.X + l.Centre.X, p.Y + l.Centre.Y, p.Z + l.Centre.Z), l.Half), -skin)) return false;   // 别的会动的方块体按没有转过的算（占位）
                }
            }
            return true;
        }
        public const float CrateSkin = 0.02f;      // 横着推的时候允许嵌进这么多（贴着地面、墙滑动不算嵌进去）
        public const float CrateRestSkin = 0.001f; // 往下落的时候只允许嵌进这么多（落稳之后的高度差不超过它）

        /// <summary>
        /// 一个身体（在 pos、脚底高 y、半径 r、身高 height）这一步想走 step：挡在它前面的箱子被推着走，最多 maxPush。
        /// 只沿这一步里较大的那个水平方向推；箱子前面放不下（墙、别的箱子、平台）就推不动。站在箱子顶上的人不推它。
        /// </summary>
        public void PushFree(int room, Vec2 pos, float r, float y, float height, Vec2 step, float maxPush)
        {
            for (int m = 0; m < Movers.Length; m++)
            {
                if (!Drive[m].Free) continue;
                if (CurvedCrate(m))
                {
                    // 球面房间里的箱子（ARC-R169）：人和这一步都换进箱子的坐标系，下面照平地的规则推
                    int k = crateOf[m];
                    if (room != views[k].Room) continue;
                    Vec3 q0 = ToView(k, pos, y), q1 = ToView(k, ShapeOf(room).Step(pos, y, step), y);
                    var half = Mech[k].Half; var a = FreePos[m];
                    var body = global::StarStaker.Sim.Solid.Aligned(new Vec3(a.X, a.Y + half.Y, a.Z), half);
                    if (!body.BlocksBody(q1.X, q1.Z, r, q0.Y, height) || body.BlocksBody(q0.X, q0.Z, r - CrateSkin, q0.Y, height)) continue;
                    PushOne(m, new Vec2(q1.X - q0.X, q1.Z - q0.Z), maxPush);
                    continue;
                }
                if (!LevelSpace(room)) continue;
                var g = Movers[m].Group;
                if (!g.BlocksBody(pos.X + step.X, pos.Z + step.Z, r, y, height) || g.BlocksBody(pos.X, pos.Z, r - CrateSkin, y, height)) continue;
                PushOne(m, step, maxPush);
            }
        }

        /// <summary>把第 m 个箱子沿 step 里较大的那个方向推一下（最多 maxPush），前面放得下才动。step 在箱子自己的坐标系里。</summary>
        void PushOne(int m, Vec2 step, float maxPush)
        {
            bool alongX = Math.Abs(step.X) >= Math.Abs(step.Z);
            float want = alongX ? step.X : step.Z, d = Math.Sign(want) * Math.Min(Math.Abs(want), maxPush);
            var to = new Vec3(FreePos[m].X + (alongX ? d : 0f), FreePos[m].Y, FreePos[m].Z + (alongX ? 0f : d));
            if (FreeFits(m, to)) SetFree(m, to);
        }

        /// <summary>
        /// 站在会动的方块体上的身体被它带着走：上一个 tick 结束时脚底正落在它的表面上（按它上一个 tick 的位置看），就跟着它这一个 tick 的移动与转动一起动。
        /// 返回被抬高了多少（没有被带着走是 0）。玩家、机器人、怪物在各自移动之前调同一个函数。
        /// </summary>
        public float CarryOnMovers(ref Vec2 pos, ref float y, float r)
        {
            for (int i = 0; i < Movers.Length; i++)
            {
                var m = Movers[i];
                var now = m.Group.Pose;
                m.Group.Pose = m.Prev;
                float top;
                bool on = m.Group.GroundBelow(pos.X, pos.Z, y + FootClear(r) + StepEps, out top) && Math.Abs(y - top) <= 2f * StepEps;
                m.Group.Pose = now;
                if (!on) continue;
                Vec3 to = m.Group.Carried(new Vec3(pos.X, y, pos.Z), m.Prev);
                float dy = to.Y - y;
                pos = new Vec2(to.X, to.Z); y = to.Y;
                return dy;
            }
            return 0f;
        }

        /// <summary>
        /// 身体的脚边留出的一截：比脚底高出不到这么多的表面归“地面”管（Ground），不算挡路。
        /// 胶囊底部的球站在可行走的最陡坡面上时，会比脚底正下方的表面低 r·(√(1+坡度²) − 1)；不留这一截，人在斜面上每一步都被自己脚下的板挡住。
        /// 自带走法的载具（Terrain.StepUp）：再加上迈得上去的台阶——取两者大的；浮空的就是离地的那一截（它浮着，坡度不管）。走路的 StepUp 是 0，与原来逐位相同。
        /// </summary>
        public float FootClear(float r)
        {
            if (HoverMove) return StepUp + StepEps;
            return Math.Max(r * ((float)Math.Sqrt(1f + MaxWalkSlope * MaxWalkSlope) - 1f) + StepEps, StepUp + StepEps);
        }

        bool SolidsBlockBody(float x, float z, float r, float y)
        {
            float clear = FootClear(r);
            if (RoundedBody) { if (RoundedBlocks(x, z, r, y + clear, BodyHeight - clear)) return true; }
            else
            {
                if (Solids.BlocksBody(x, z, r, y + clear, BodyHeight - clear)) return true;
                for (int i = 0; i < Movers.Length; i++) if (Movers[i].Group.BlocksBody(x, z, r, y + clear, BodyHeight - clear)) return true;
            }
            // 脚下的表面比脚底高、而且陡得站不住：上不去（与高度场的崖壁同一条规则，MoveBlocked）。不拦往下走、不拦站在上面往下滑
            float top; Vec3 n;
            if (!Solids.GroundBelow(x, z, y + clear + StepEps, out top, out n) || top <= y + ClimbEps) return false;
            return n.Y <= 0f || (float)Math.Sqrt(n.X * n.X + n.Z * n.Z) > MaxWalkSlope * n.Y;
        }
    }
}
