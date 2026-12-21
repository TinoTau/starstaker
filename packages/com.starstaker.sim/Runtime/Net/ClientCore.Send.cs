// 客户端核心：发送（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：WriteHello、WriteBeacon、WriteRobotOrder、WriteUseElement、FieldNow、WriteBuildVehicle、WriteWear、WriteSpawnChoice、WriteDropGear、WriteDropMaterial……
using System;
using System.Collections.Generic;

namespace StarStaker.Sim.Net
{
    public sealed partial class ClientCore
    {
        // ------------------------------------------------------------------ 发送
        /// <summary>
        /// 入场。带什么主武器、副武器、防具不在这条消息里：服务器按玩家存着他上一次对局结束时身上的那一身，进场就穿上（EQP-69）；第一次来是一把单手剑。
        /// </summary>
        public int WriteHello(byte[] dst, int side, int tier, string name)
        {
            if (name.Length > Proto.MaxNameChars) name = name.Substring(0, Proto.MaxNameChars); // 名字只用来显示：取前面这么多个字符
            var w = new W(dst);
            w.U8(Proto.CHello); w.U8(Proto.Version); w.U8(side); w.U8(tier); w.Str(name);
            return w.N;
        }

        /// <summary>把己方的信标（运兵舱落点，同时是集合点）放到 pos（PvE）。服务器按“堡垒旁或己方机器人附近”校验，不合法时发 PodRefused 事件。</summary>
        public int WriteBeacon(byte[] dst, Vec2 pos)
        {
            var w = new W(dst); w.U8(Proto.CBeacon); w.F32(pos.X); w.F32(pos.Z);
            return w.N;
        }

        /// <summary>给机器人下指令（GDD-06-R012）。robots 为 null 或空是己方全部（最多 255 台）；pos 是移动的终点、巡逻的另一端、维修的地点；target 用于攻击与跟随。</summary>
        public int WriteRobotOrder(byte[] dst, RobotOrderKind kind, System.Collections.Generic.IList<int> robots, Vec2 pos, int target)
        {
            int n = robots == null ? 0 : Math.Min(255, robots.Count);
            var w = new W(dst); w.U8(Proto.CRobotOrder); w.U8((int)kind); w.U8(n);
            for (int k = 0; k < n; k++) w.U16(robots[k]);
            w.F32(pos.X); w.F32(pos.Z); w.U16(target + 1);
            return w.N;
        }

        /// <summary>用掉带着的一个肉鸽元素，给主武器（onSecondary 为假）或副武器的那个维度升一级。</summary>
        public int WriteUseElement(byte[] dst, int dim, bool onSecondary)
        {
            var w = new W(dst); w.U8(Proto.CUseElement); w.U8(dim); w.U8(onSecondary ? 1 : 0);
            return w.N;
        }

        readonly MotorField field = new MotorField();
        /// <summary>
        /// 预测自己的移动时用的“场上会挡人、拉人的实体”：取自最近一次快照里的副武器实体，与服务器给玩家用的是同一种数据（Simulation.Field）。
        /// 快照里的位置、尺寸是量化过的，又晚一点，所以贴着掩体边上走偶尔会被服务器校正一小下；看不见的敌方引力雷不在快照里，被它拉动只能靠校正。
        /// </summary>
        public MotorField FieldNow()
        {
            field.Clear();
            // 巨大化首领身上的方块（ARC-R497）：按最近一张快照里它的位置、朝向、姿势摆，和服务器用同一个函数
            if (Pve.Seen && Pve.BossId != null)
                for (int k = 0; k < Pve.Bosses; k++)
                {
                    RemoteEntity be; bool starved;
                    if (!GetRemote(Pve.BossId[k], (double)Pve.BossTick, out be, out starved) || !be.Alive) continue;
                    field.AddBody(VolumesOf(Pve.BossId[k], be.Unit, Pve.BossTick), be.Pos, be.Y, be.Facing, be.Room, be.Faction);
                }
            if (!Growth.Seen || Growth.Obj == null) return field;
            for (int k = 0; k < Growth.Objects; k++)
            {
                var o = Growth.Obj[k];
                field.Add(new Obstacle { Kind = o.Kind, Flags = o.Flags, Faction = o.Faction, Room = o.Room, Pos = o.Pos, Facing = o.Facing, Width = o.Width, Arc = o.Arc, Body = o.Body, Gravity = o.Gravity, Y = o.Y, Lift = o.Lift, Top = ObjectShape.TopOf(Rules, o.Kind, o.Y, o.Body) });
            }
            return field;
        }

        /// <summary>造一辆自己存过的载具（ARC-R250）：载具的编号。造好了有 VehicleBuilt 事件，造不了有 VehicleRefused。</summary>
        public int WriteBuildVehicle(byte[] dst, string vehicleId)
        {
            var w = new W(dst); w.U8(Proto.CBuildVehicle); w.Text(vehicleId);
            return w.N;
        }

        /// <summary>换装：想穿成的整身装备（Loadout.ToString 的文本）。结果由 SGear 回来。</summary>
        public int WriteWear(byte[] dst, string loadout)
        {
            var w = new W(dst); w.U8(Proto.CWear); w.Text(loadout);
            return w.N;
        }

        /// <summary>选出生点（SQD-11）：point 是 Growth.SpawnPoints 里的序号，下一次出生时生效。</summary>
        public int WriteSpawnChoice(byte[] dst, int point)
        {
            var w = new W(dst); w.U8(Proto.CSpawn); w.U8(point);
            return w.N;
        }

        /// <summary>把背包里带着的一件装备扔在脚下（EQP-60）：itemText 是这件装备的文本。</summary>
        public int WriteDropGear(byte[] dst, string itemText)
        {
            var w = new W(dst); w.U8(Proto.CBag); w.U8(0); w.Str(itemText);
            return w.N;
        }

        /// <summary>在储物箱跟前把一件装备从仓库拿进背包（toPack），或者从背包放回仓库（TPL-R150、R151）。</summary>
        public int WriteMoveGear(byte[] dst, string itemText, bool toPack)
        {
            var w = new W(dst); w.U8(Proto.CBag); w.U8(toPack ? 2 : 3); w.Str(itemText);
            return w.N;
        }

        /// <summary>交互键（ARC-R375）：在指挥室里，站在储物箱旁是存素材，站在传送门上是传送。</summary>
        public int WriteInteract(byte[] dst)
        {
            var w = new W(dst); w.U8(Proto.CInteract);
            return w.N;
        }

        /// <summary>游历时站在空中堡垒的光柱图案里选一样（ARC-R425）：1 进堡垒内部，2 渗透。</summary>
        public int WriteColumnChoice(byte[] dst, int choice)
        {
            var w = new W(dst); w.U8(Proto.CColumnChoice); w.U8(choice);
            return w.N;
        }

        /// <summary>把背包里的一种素材整堆扔在脚下。</summary>
        public int WriteDropMaterial(byte[] dst, int material)
        {
            var w = new W(dst); w.U8(Proto.CBag); w.U8(1); w.U16(material);
            return w.N;
        }

        void ReadBag(ref R r)
        {
            int n = r.U16(); var items = new string[n];
            for (int k = 0; k < n; k++) items[k] = r.Str();
            PackUsed = r.U8(); PackSlots = r.U8();
            var held = new string[r.U8()]; var temp = new bool[held.Length];
            for (int k = 0; k < held.Length; k++) { held[k] = r.Str(); temp[k] = r.U8() != 0; }
            Inventory = items; PackGear = held; PackTemp = temp;
        }

        /// <summary>把带着的一个肉鸽元素扔在脚下给别人。</summary>
        public int WriteDropElement(byte[] dst, int dim)
        {
            var w = new W(dst); w.U8(Proto.CDropElement); w.U8(dim);
            return w.N;
        }

        /// <summary>观战中入场（或被请出场后再进）。身上的装备同 WriteHello：服务器存着的那一身。</summary>
        public int WriteJoin(byte[] dst, int side)
        {
            var w = new W(dst); w.U8(Proto.CJoin); w.U8(side);
            RemovedReason = 0;
            return w.N;
        }

        /// <summary>
        /// 每个客户端 tick（30Hz）调用一次：记录输入、立即在本地执行（预测），并写出要发给服务器的消息。
        /// 返回消息长度；不在场或已死亡时返回 0。
        /// </summary>
        public int Tick(double nowMs, Vec2 move, float aimRad, byte buttons, byte[] dst) { return Tick(nowMs, move, aimRad, buttons, dst, 0f, 0f, true); }

        /// <summary>moveY：升降（-1..1）。autoPitch 为真时俯仰由服务器朝瞄中的目标取（MOBA 视角）；否则用 pitchRad（第一、第三人称）。</summary>
        public int Tick(double nowMs, Vec2 move, float aimRad, byte buttons, byte[] dst, float moveY, float pitchRad, bool autoPitch)
        {
            LastResult = default(MotorResult);
            if (!Welcomed || Entity < 0 || Terrain == null) return 0;
            // 近战突进距离：按我此刻画面上的目标算出，写进输入里；服务器执行同一个数，所以不会被纠正
            float lunge = 0f, lungePitch = 0f;
            if (Alive && (buttons & (InputCmd.Light | InputCmd.Heavy)) != 0)
            {
                var lw = Rules.Weapons[Rules.Units[Unit].Weapon];
                if (lw.LungeMax > 0f && Predicted.LungeCd <= 1)   // 无敌时按攻击就解除无敌、照常出手（TPL-R83），突进也照常
                {
                    var ldir = new Vec2((float)Math.Cos(aimRad), (float)Math.Sin(aimRad));
                    int lt = MeleeTargetOnScreen(Predicted.Pos, Predicted.Y, ldir, lw.Range + lw.LungeMax, nowMs);
                    Vec2 tp;
                    lastEntRt = RenderTick(nowMs);
                    // 前方有目标：冲到刚好够得着的位置，不冲过头；没有目标：照常往前冲
                    lunge = lw.LungeMax;
                    if (lt >= 0) buttons |= InputCmd.LungeTarget;
                    if (lt >= 0 && ScreenPos(lt, out tp))
                    {
                        // 空中突进：连同高度差一起冲向目标（ARN-28）。距离按自己所在处的坐标系算（壳体里两人的“上”方向不同）
                        float lv = 0f; RemoteEntity le; bool lst; Vec2 lrel = OwnShape.Delta(Predicted.Pos, tp); float lrelY = 0f;
                        bool gotLe = GetRemote(lt, lastEntRt, out le, out lst);
                        if (gotLe) OwnShape.Local(Predicted.Pos, Predicted.Y, le.Pos, le.Y, out lrel, out lrelY);
                        float lh = lrel.Len - lw.Range * lw.LungeStopRangeFraction;
                        if (lh < 0f) lh = 0f;
                        bool airborne = Predicted.Y > Terrain.Ground(Predicted.Room, Predicted.Pos.X, Predicted.Pos.Z, Rules.Units[Unit].Radius, Predicted.Y) + PlayerMotor.GroundEps;
                        if (airborne && gotLe) lv = lrelY;
                        lunge = (float)Math.Sqrt(lh * lh + lv * lv);
                        lungePitch = lunge > 1e-3f ? (float)Math.Atan2(lv, lh) : 0f;
                        if (lunge < InputCmd.LungeUnit) lunge = 0f; else if (lunge > lw.LungeMax) lunge = lw.LungeMax;
                    }
                }
            }
            var cmd = InputCmd.From(move, aimRad, buttons, lunge).WithVertical(moveY, pitchRad, autoPitch).WithLungePitch(lungePitch);
            if (Alive) cmd = PlayerMotor.GateFlask(cmd, Shield, OwnMaxShield);   // 满护盾不喝血瓶（EQP-51）：与服务器同一个函数
            uint seq = nextSeq++;
            if (Alive)
            {
                var def = Rules.Units[Unit];
                preFirePos = Predicted.Pos; preFireY = Predicted.Y;
                PlayerMotor.ApplyPending(ref Predicted, seq);
                Terrain.SetMoverTick(TickOfInput(seq));
                LastResult = PlayerMotor.Step(ref Predicted, cmd, Terrain, Rules, def, Faction, FieldNow());
                if (LastResult.FiredLight || LastResult.FiredHeavy) PredictShot(seq, nowMs, def, cmd);
            }
            int h = (int)(seq % Hist);
            hCmd[h] = cmd; hState[h] = Predicted; hSeq[h] = seq; hLive[h] = Alive; hView[h] = (float)RenderTick(nowMs);
            M.Inputs++;

            var w = new W(dst);
            int count = Unreliable ? (int)Math.Min((uint)Math.Max(1, Math.Min(Redundancy, 16)), seq) : 1;
            w.U8(Proto.CInput); w.U8(epoch); w.U32((uint)nowMs); w.U32(seq); w.U8(count);
            for (uint q = seq - (uint)(count - 1); q <= seq; q++)
            {
                int i = (int)(q % Hist);
                w.F32(hView[i]);
                w.U8((byte)hCmd[i].MoveX); w.U8((byte)hCmd[i].MoveZ); w.U16(hCmd[i].Aim); w.U8(hCmd[i].Buttons); w.U8(hCmd[i].Lunge); w.U8((byte)hCmd[i].MoveY); w.U8((byte)hCmd[i].Pitch); w.U8((byte)hCmd[i].LungePitch);
            }
            StepGhosts(nowMs);
            return w.N;
        }

        public int Unit;
        Vec2 preFirePos; float preFireY;
    }
}
