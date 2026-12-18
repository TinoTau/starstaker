// 空中堡垒第三步：升降光柱，与光柱处的渗透（ARC-R400、R410、R411、R415；R417–R421 改过，用户 2026-12-14 20:05–21:36）。
//
// 依据：
//   ARC-R400：守方玩家上下空中堡垒——靠飞行装备和浮空载具；浮空组件下方有升降光柱。
//   ARC-R410：光柱站进去自动升降（不用按键）、每秒 6 米，只有守方玩家能用，机器人和载具不能。
//   ARC-R420：一座浮空堡垒有多个浮空组件就给多个光柱；在地面给出光柱图案即可，不真的打一束光。
//   ARC-R419、R421：己方玩家通过光柱进入堡垒内部；敌方的堡垒，玩家在光柱处渗透，直接进入浮空组件粘着的那栋外墙的内部世界（R415：解除浮空效果）。
//   ARC-R417：光柱吸人要有动画，原地升起（画面按“站了几成”把人画在半路上；模拟里是站满了送过去，与传送门同一条 Warps）。
// 做法：每件还在的浮空组件正下方的地面上一处光柱，只在它那一组完全浮在空中的时候有。上面那一头是这一组里离它最近、站得下人的一块外墙板顶上。
//   己方的堡垒（规则集不是“渗透敌方堡垒”）：守方玩家在任一头的圈里站满“高度 ÷ 每秒 6 米”那么久，就到了另一头。
//   渗透：浮着的建筑里只有粘着浮空组件的外墙能从地面进，入口就是它的光柱；其余浮着的建筑要等落地（FortEntranceReachable）。
using System;

namespace StarStaker.Sim
{
    public sealed partial class Terrain
    {
        FortRules fortFloatRules;
        Vec2[] columnTopAt = new Vec2[0]; float[] columnTopY = new float[0]; bool[] columnTopOk = new bool[0]; ulong columnTopKey = ulong.MaxValue; BuildingSet columnTopStanding;

        void InitFortColumns(FortRules f) { fortFloatRules = f; columnTopKey = ulong.MaxValue; }

        /// <summary>光柱有几处：每件浮空组件一处（ARC-R420），序号就是 FortFloatPart 的序号。</summary>
        public int FortColumns { get { return FortFloatPart.Length; } }

        /// <summary>第 k 处光柱此刻有没有：这件浮空组件还在、它粘着的那栋外墙还在、它那一组完全浮在空中（升降的半路上、落地以后都没有）。</summary>
        public bool FortColumnOn(int k)
        {
            if ((uint)k >= (uint)FortFloatPart.Length || fortFloatRules == null || (FortFloatsGone & (1 << k)) != 0) return false;
            int i = FortFloatPart[k], g = Fort.LiftGroup[i];
            return FortBuildingAlive(Fort.UnitOfSolid[i]) && FortLift[g] >= FortFloatHeight[g];
        }

        /// <summary>第 k 处光柱升降多高：它那一组浮起来的高度。</summary>
        public float FortColumnHeight(int k) { return FortFloatHeight[Fort.LiftGroup[FortFloatPart[k]]]; }

        /// <summary>第 k 处光柱在地面上的那一头：这件浮空组件的正下方。</summary>
        public Vec2 FortColumnBase(int k) { var c = Fort.Rest[FortFloatPart[k]].Centre; return new Vec2(c.X, c.Z); }

        /// <summary>
        /// 第 k 处光柱地面那一头的高度：地面；正下方有一栋没浮起来的建筑时是它的房顶（ARC-R426：“光柱地面那头落在地面建筑上时，光柱图标出现在房顶上，
        /// 玩家可以跳到房顶再进入光柱图标”）。从浮着的这一组底下往下找到的第一层能站的表面。
        /// </summary>
        public float FortColumnBaseY(int k)
        {
            var b = FortColumnBase(k); int g = Fort.LiftGroup[FortFloatPart[k]];
            float bottom = float.MaxValue;   // 这一组落在地面时最低的那一处（落到产区的堡垒，高度是产区里的绝对高度）
            for (int i = 0; i < Fort.Rest.Length; i++) if (Fort.LiftGroup[i] == g) bottom = Math.Min(bottom, Fort.Rest[i].Min.Y);
            return Ground(MainRoom, b.X, b.Z, 0f, bottom + FortFloatHeight[g] - 0.5f);
        }

        /// <summary>
        /// 第 k 处光柱上面的那一头：它那一组里离这件浮空组件最近、站得下人的一块外墙板顶上（每隔半米试一处，离得一样近取先试到的）。y 是那里的高度。没有这样的地方返回 false。
        /// 只在建筑被毁、浮空组件被打掉、哪几组浮着变了的时候重找。
        /// </summary>
        public bool FortColumnTop(int k, out Vec2 at, out float y)
        {
            ulong up = 0; for (int g = 0; g < FortLift.Length; g++) if (FortLift[g] >= FortFloatHeight[g]) up |= 1ul << g;
            ulong key = (up << 32) ^ ((ulong)(uint)FortFloatsGone * 0x9E3779B97F4A7C15ul);
            if (key != columnTopKey || FortBuildingMask != columnTopStanding || columnTopOk.Length != FortFloatPart.Length)
            {
                int n = FortFloatPart.Length;
                var a = new Vec2[n]; var h = new float[n]; var ok = new bool[n];
                for (int c = 0; c < n; c++) ok[c] = FindColumnTop(c, out a[c], out h[c]);
                columnTopAt = a; columnTopY = h; columnTopOk = ok; columnTopKey = key; columnTopStanding = FortBuildingMask;
            }
            at = columnTopAt[k]; y = columnTopY[k];
            return columnTopOk[k];
        }

        bool FindColumnTop(int k, out Vec2 at, out float y)
        {
            Vec2 from = FortColumnBase(k); int g = Fort.LiftGroup[FortFloatPart[k]];
            at = from; y = 0f;
            float best = float.MaxValue, clear = fortFloatRules.ColumnClear; bool found = false;
            for (int i = 0; i < Fort.Solids.Items.Length; i++)
            {
                if (Fort.LiftGroup[i] != g || Fort.Parts[i].Class != PartClass.Wall || !FortBuildingAlive(Fort.UnitOfSolid[i])) continue;
                var s = Fort.Solids.Items[i];
                if (s.AxisY.Y < 0.99f) continue;   // 顶面是平的才站得住
                for (float lx = -s.Half.X + clear; lx <= s.Half.X - clear + 1e-3f; lx += 0.5f)
                    for (float lz = -s.Half.Z + clear; lz <= s.Half.Z - clear + 1e-3f; lz += 0.5f)
                    {
                        float px = s.Centre.X + s.AxisX.X * lx + s.AxisZ.X * lz, pz = s.Centre.Z + s.AxisX.Z * lx + s.AxisZ.Z * lz, top = s.Max.Y;
                        float d = (px - from.X) * (px - from.X) + (pz - from.Z) * (pz - from.Z);
                        if (d >= best) continue;
                        if (FortRoomKeepsOut(MainRoom, new Vec2(px, pz), clear, top) || CircleBlocked(MainRoom, px, pz, clear, top + 0.05f)) continue;
                        best = d; at = new Vec2(px, pz); y = top; found = true;
                    }
            }
            return found;
        }

        /// <summary>第 b 栋是不是浮空组里此刻离了地的一栋；是的话 g 是哪一组。</summary>
        public bool FortBuildingAloft(int b, out int g)
        {
            g = Fort.LiftGroups > 0 ? Fort.LiftGroup[Fort.Units[b].Solids[0]] : -1;
            return g >= 0 && FortLift[g] > 0f;
        }

        /// <summary>第 b 栋上有没有还在的浮空组件（ARC-R415、R419：光柱处进的是粘着浮空组件的外墙）。</summary>
        public bool FortBuildingCarriesFloat(int b)
        {
            foreach (int i in Fort.Units[b].Solids) if (Bake.IsFloat(Fort.Parts[i]) && !FortFloatGone(i)) return true;
            return false;
        }

        /// <summary>第 b 栋的入口此刻从地面够不够得着（ARC-R419）：浮着的建筑里只有粘着浮空组件的外墙够得着（在它的光柱处），其余的要等落地。</summary>
        public bool FortEntranceReachable(int b) { int g; return !FortBuildingAloft(b, out g) || FortBuildingCarriesFloat(b); }

        /// <summary>
        /// 脚底在 y 的 p 离第 b 栋的入口多远（平方）。浮着的、粘着浮空组件的外墙：它的每件浮空组件底下都是入口（ARC-R420），取最近的——
        /// 入口在房顶上的（ARC-R426）要人也站在那个高度才算。别的建筑就是 entrance 那一点，不看高度。
        /// </summary>
        public float FortEntranceDistSq(int b, Vec2 p, float y, Vec2 entrance)
        {
            int g;
            if (FortLift.Length == 0 || !FortBuildingAloft(b, out g)) return Vec2.DistSq(p, entrance);
            float best = float.MaxValue;
            for (int k = 0; k < FortFloatPart.Length; k++)
                if (Fort.UnitOfSolid[FortFloatPart[k]] == b && (FortFloatsGone & (1 << k)) == 0 && Math.Abs(y - FortColumnBaseY(k)) < fortFloatRules.ColumnReachY)
                    best = Math.Min(best, Vec2.DistSq(p, FortColumnBase(k)));
            return best;
        }
    }

    public sealed partial class Simulation
    {
        /// <summary>
        /// 代打的队友下空中堡垒（第五步）：守方玩家单位 e 站在浮着的己方堡垒上时，to 是它该走去的地方——最近一处光柱上面那一头（站进去 2 秒下到地面）。
        /// 刚被送上来、还没走出圈的：先往里走出圈（不然站着不动就一直下不去）。不在浮着的堡垒上、或者没有光柱可用时返回 false。
        /// </summary>
        public bool WayDownFromAirFort(int e, out Vec2 to)
        {
            to = new Vec2(0f, 0f);
            var t = Terrain;
            if (t.FortLift.Length == 0 || (uint)e >= (uint)Count || E[e].Kind != EntityKind.Player || E[e].Faction != Rules.Pve.Defenders || !t.OnAirFort(E[e].M.Room, E[e].M.Pos, E[e].M.Y, 0.3f)) return false;
            float best = float.MaxValue; Vec2 top = to, down = to;
            for (int k = 0; k < t.FortColumns; k++)
            {
                Vec2 up; float upY;
                if (t.FortBuildingIsNative(t.Fort.UnitOfSolid[t.FortFloatPart[k]])) continue;   // 土著的光柱玩家用不了（TPL-R58）
                if (!t.FortColumnOn(k) || !t.FortColumnTop(k, out up, out upY) || Math.Abs(upY - E[e].M.Y) > Rules.Pve.Fort.EdgeStep) continue;
                float d = Vec2.DistSq(E[e].M.Pos, up);
                if (d < best) { best = d; top = up; down = t.FortColumnBase(k); }
            }
            if (best == float.MaxValue) return false;
            int q = SlotOf[e];
            bool leave = q >= 0 && q < columnArrived.Length && columnArrived[q] && columnTop[q];
            to = leave ? top + (top - down).Normalized * (Rules.Pve.Fort.ColumnRadius + 1f) : top;
            // 直着走过去会穿过一间设施的屋子（指挥室占着板的正中）：先去屋子的一个角外面，绕过去
            Vec2 from = E[e].M.Pos;
            foreach (var room in t.FortRooms)
            {
                if (!room.Aloft || !room.Level(E[e].M.Y)) continue;
                var b = room.Box; float x0 = b.Min.X, x1 = b.Max.X, z0 = b.Min.Z, z1 = b.Max.Z;
                if (from.X > x0 && from.X < x1 && from.Z > z0 && from.Z < z1) { to = room.DoorOut; break; }   // 还在门洞里（墙厚的那一截）：先走出大门
                if (!SegmentCrossesBox(from, to, x0, z0, x1, z1)) continue;
                const float off = 0.5f; float bestLen = float.MaxValue; Vec2 via = to;
                for (int c = 0; c < 4; c++)
                {
                    var corner = new Vec2((c & 1) == 0 ? x0 - off : x1 + off, (c & 2) == 0 ? z0 - off : z1 + off);
                    if (SegmentCrossesBox(from, corner, x0, z0, x1, z1)) continue;
                    float len = (corner - from).Len + (to - corner).Len;
                    if (len < bestLen) { bestLen = len; via = corner; }
                }
                to = via;
                break;
            }
            return true;
        }

        /// <summary>平面上 a 到 b 的线段穿不穿过长方形（x0..x1、z0..z1）的里面；只是擦着边不算。</summary>
        static bool SegmentCrossesBox(Vec2 a, Vec2 b, float x0, float z0, float x1, float z1)
        {
            const float skin = 0.05f; x0 += skin; z0 += skin; x1 -= skin; z1 -= skin;
            float t0 = 0f, t1 = 1f, dx = b.X - a.X, dz = b.Z - a.Z;
            if (!Clip(-dx, a.X - x0, ref t0, ref t1) || !Clip(dx, x1 - a.X, ref t0, ref t1) || !Clip(-dz, a.Z - z0, ref t0, ref t1) || !Clip(dz, z1 - a.Z, ref t0, ref t1)) return false;
            return t1 > t0;
        }
        static bool Clip(float p, float q, ref float t0, ref float t1)
        {
            if (p == 0f) return q >= 0f;
            float r = q / p;
            if (p < 0f) { if (r > t1) return false; if (r > t0) t0 = r; }
            else { if (r < t0) return false; if (r < t1) t1 = r; }
            return true;
        }

        /// <summary>游历（安保测试）时站在光柱图案里选的是哪一样（ARC-R425）：进堡垒内部，还是渗透。</summary>
        public const int ColumnEnter = 1, ColumnInfiltrate = 2;

        /// <summary>按席位：在第几处光柱里（-1 不在）、站的是不是上面那一头、已经站了几个 tick；刚被送到的那一头要先走出圈才重新算。</summary>
        int[] columnAt = new int[0], columnTicks = new int[0]; bool[] columnTop = new bool[0], columnArrived = new bool[0];
        /// <summary>按席位：游历时选了哪一样（0 还没选）、此刻是不是正等着他选（画面给出两个图示）。走出圈、被送走、进了内部世界就清掉。</summary>
        int[] columnChoice = new int[0]; bool[] columnAsk = new bool[0];

        /// <summary>席位 q 在光柱里站了几成（0 到 1；不在光柱里是 0）；ColumnOf：在第几处光柱里（正在升降或正等着选，否则 -1）；ColumnFromTop：站的是不是上面那一头。画面按这几样把人画在半路上（ARC-R417）。</summary>
        public float ColumnProgress01(int q)
        {
            if ((uint)q >= (uint)columnAt.Length || columnAt[q] < 0) return 0f;
            return Math.Min(1f, columnTicks[q] / (float)ColumnRideTicks(columnAt[q]));
        }
        public int ColumnOf(int q) { return (uint)q < (uint)columnAt.Length && (columnTicks[q] > 0 || columnAsk[q]) ? columnAt[q] : -1; }
        public bool ColumnFromTop(int q) { return (uint)q < (uint)columnTop.Length && columnTop[q]; }
        /// <summary>席位 q 此刻是不是站在光柱图案里等着选“进堡垒内部”还是“渗透”（ARC-R425）。</summary>
        public bool ColumnAsks(int q) { return (uint)q < (uint)columnAsk.Length && columnAsk[q]; }
        /// <summary>第 k 处光柱要站多久：它那一组的高度 ÷ 每秒升降的米数。</summary>
        int ColumnRideTicks(int k) { return Math.Max(1, Ticks(Terrain.FortColumnHeight(k) / Rules.Pve.Fort.ColumnSpeed)); }

        /// <summary>玩家在光柱图案里选了一样（ARC-R425）。只有正等着他选的时候算数。</summary>
        public void SubmitColumnChoice(int entity, int choice) { cmds.Add(new Cmd { Kind = CmdKind.ColumnChoice, Robot = entity, Target = choice }); }
        void ChooseAtColumn(int player, int choice)
        {
            int q = (uint)player < (uint)Count ? SlotOf[player] : -1;
            if (q < 0 || !ColumnAsks(q) || (choice != ColumnEnter && choice != ColumnInfiltrate)) return;
            columnChoice[q] = choice; columnAsk[q] = false;
        }

        /// <summary>
        /// 游历里席位 q 还没在光柱图案里选“渗透”：这时浮着的外墙不算渗透的倒计时（ARC-R425、R428“不需要自动5秒渗透”）。
        /// 不管他此刻站在哪：刚坐光柱下来还站在圈里的、站在入口那一圈里却在光柱圈外面的，都一样不数（r323，Unity 里看到刚下来站着就被送进了内部世界）。
        /// </summary>
        bool ColumnHoldsInfiltration(int q)
        {
            return Rules.Infiltration.Mode == InfiltrationMode.SecurityTest && !((uint)q < (uint)columnChoice.Length && columnChoice[q] == ColumnInfiltrate);
        }

        /// <summary>
        /// 每个 tick：守方玩家站在光柱的一头，站满升降要的时间就到另一头（ARC-R400、R410、R419）。只有守方玩家本人；开着载具的、机器人、敌方都不行。
        /// 规则集是“渗透敌方堡垒”时这座堡垒是敌方的：光柱不送人，站在那里是渗透（ARC-R421）。
        /// 游历（安保测试，ARC-R425）：站在地面那一头、这件浮空组件粘着的外墙又能进去测的时候，两样都行——等他选了“进堡垒内部”才开始升。
        /// 游历里没有守方不守方，都是游客（ARC-R428）：谁站进来都一样，渗透也不会自己开始。
        /// </summary>
        void StepFortColumns()
        {
            var t = Terrain;
            if (t.FortLift.Length == 0 || Rules.Infiltration.Mode == InfiltrationMode.Infiltrate) return;
            int slots = SlotEntity.Length;
            if (columnAt.Length != slots)
            {
                columnAt = new int[slots]; columnTicks = new int[slots]; columnTop = new bool[slots]; columnArrived = new bool[slots]; columnChoice = new int[slots]; columnAsk = new bool[slots];
                for (int q = 0; q < slots; q++) columnAt[q] = -1;
            }
            var f = Rules.Pve.Fort; float r2 = f.ColumnRadius * f.ColumnRadius;
            bool test = Rules.Infiltration.Mode == InfiltrationMode.SecurityTest;
            for (int q = 0; q < slots; q++)
            {
                int i = SlotEntity[q]; int at = -1; bool top = false; Vec2 other = new Vec2(0f, 0f); float otherY = 0f;
                if (E[i].Deployed && E[i].Alive && !Ended && E[i].Kind == EntityKind.Player && (test || E[i].Faction == Rules.Pve.Defenders) && E[i].M.Room == Terrain.MainRoom && !IsDriving(i) && !Untouchable(i))
                    for (int k = 0; k < t.FortColumns && at < 0; k++)
                    {
                        Vec2 up; float upY;
                        if (!test && t.FortBuildingIsNative(t.Fort.UnitOfSolid[t.FortFloatPart[k]])) continue;   // 土著的光柱不把玩家送上去（TPL-R58；从光柱渗透是第四步的事）
                        if (!t.FortColumnOn(k) || !t.FortColumnTop(k, out up, out upY)) continue;
                        Vec2 down = t.FortColumnBase(k); float downY = t.FortColumnBaseY(k);
                        if (Vec2.DistSq(E[i].M.Pos, down) <= r2 && Math.Abs(E[i].M.Y - downY) < f.ColumnReachY) { at = k; top = false; other = up; otherY = upY; }
                        else if (Vec2.DistSq(E[i].M.Pos, up) <= r2 && Math.Abs(E[i].M.Y - upY) < f.ColumnReachY) { at = k; top = true; other = down; otherY = downY; }
                    }
                columnAsk[q] = false;
                if (at < 0) { columnAt[q] = -1; columnTicks[q] = 0; columnArrived[q] = false; columnChoice[q] = 0; continue; }
                if (columnArrived[q]) continue;   // 刚被送到这一头：先走出圈
                if (at != columnAt[q] || top != columnTop[q]) { columnAt[q] = at; columnTop[q] = top; columnTicks[q] = 0; columnChoice[q] = 0; }
                if (test && !top && columnChoice[q] != ColumnEnter && EntranceOpen(t.Fort.UnitOfSolid[t.FortFloatPart[at]]))
                {
                    columnTicks[q] = 0; columnAsk[q] = columnChoice[q] == 0;   // 等他选；选了“渗透”的由 StepInfiltration 去数
                    continue;
                }
                if (++columnTicks[q] < ColumnRideTicks(at)) continue;
                E[i].M.Pos = other; E[i].M.Y = otherY; E[i].M.PeakY = otherY; E[i].M.Vel = new Vec2(0f, 0f); E[i].M.VelY = 0f;
                E[i].M.Warps = (byte)((E[i].M.Warps + 1) & MotorState.WarpMask);   // 服务器送过去的（与传送门、传送装置同一条）
                columnTicks[q] = 0; columnTop[q] = !top; columnArrived[q] = true; columnChoice[q] = 0;
            }
        }
    }
}
