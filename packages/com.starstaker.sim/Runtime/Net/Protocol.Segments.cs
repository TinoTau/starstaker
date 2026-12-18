// 协议：快照里的 PvE 对局状态段、局内成长段（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：WriteMech、ReadMech、WritePve、WriteGrowth、ReadGrowth、ReadPve、ReadSnapshotHeader
using System;
using System.Collections.Generic;
using System.Text;

namespace StarStaker.Sim.Net
{
    public static partial class Proto
    {
        // ------------------------------------------------------------------ PvE 对局状态段：只有开了 PvE 对局的规则集的快照带它，在事件段后面
        // u8 这一次带不带（每 StateEverySnapshots 次快照带一次）。带的时候：
        //   u8 阶段（PvePhase）、u16 剩余 tick、u16 在场小怪、u16 击杀的土著、u8 已出场的精英、u8 捕获的能源动物、u8 在场的机器人、u8 车间里待发的；
        //   8 × u8 象限耐久（0 到 255）；u16 u16 信标位置；
        //   u8 地貌事件标志（1 飓风 2 暴雨已发生 4 顶已破 8 沙脊连通）、u8 沙虫阶段（ZoneStage）、u16 u16 事件位置（飓风中心；沙虫的虫头）；
        //   u16 首领实体（不在场为 NoEntity）、u16 首领血量（0 到 65535）、u8 部位数、每个部位 u8（高 2 位：阶段；低 6 位：这一阶段的进度 0 到 63）；
        //   u8 能源动物数、每只 u16 实体 + u8 捕获进度（0 到 255）。
        public const int ZoneHurricane = 1, ZoneFlooded = 2, ZoneRoofBroken = 4, ZoneLandBridges = 8;

        // 内部关卡的机关（协议 52；箱子也带三个 f32：它的位置）：u8 件数；每件 u8 状态；受控的平台再带 u32：它在这一个 tick 的轨迹时间；钥匙再带三个 f32：它此刻在哪。没有机关的关卡件数为 0。
        static void WriteMech(ref W w, Simulation sim)
        {
            var parts = sim.Terrain.Mech;
            int n = parts == null ? 0 : parts.Length;
            w.U8(n);
            for (int k = 0; k < n; k++)
            {
                w.U8(sim.MechState[k]);
                if (parts[k].Kind == MechKind.Platform) w.U32((uint)sim.Terrain.MoverPhase(parts[k].Mover, sim.Tick));
                if (parts[k].Kind == MechKind.Seesaw) { w.U32((uint)sim.Terrain.MoverPhase(parts[k].Mover, sim.Tick)); w.U32((uint)sim.Terrain.MoverPhase(parts[k].Mover2, sim.Tick)); }
                if (parts[k].Kind == MechKind.Shooter) { float[] shots = sim.Terrain.ShotsOf(k); for (int a = 0; a < Terrain.ShotSlots; a++) w.F32(shots[a]); }
                if (parts[k].Kind == MechKind.Key) { w.F32(sim.KeyAt[k].X); w.F32(sim.KeyAt[k].Y); w.F32(sim.KeyAt[k].Z); }
                if (parts[k].Kind == MechKind.Crate) { var c = sim.Terrain.FreePos[parts[k].Mover]; w.F32(c.X); w.F32(c.Y); w.F32(c.Z); }
            }
        }

        /// <summary>读机关的状态并套到客户端自己的地形上（门开没开、平台走到哪），这样预测与服务器用的是同一份。tick：这张快照的 tick。</summary>
        public static void ReadMech(ref R r, Terrain t, int tick, ref byte[] state, ref Vec3[] keyAt)
        {
            int n = r.U8();
            if (n == 0) return;
            if (t == null || t.Mech == null || t.Mech.Length != n) throw new InvalidOperationException("the snapshot carries " + n + " mechanism parts but this client's level has " + (t == null || t.Mech == null ? 0 : t.Mech.Length));
            if (state == null || state.Length != n) { state = new byte[n]; keyAt = new Vec3[n]; }
            int doors = 0;
            for (int k = 0; k < n; k++)
            {
                state[k] = (byte)r.U8();
                if (t.Mech[k].Kind == MechKind.Door && state[k] != 0) doors |= 1 << k;
                if (t.Mech[k].Kind == MechKind.Platform)
                {
                    int phase = (int)r.U32(); bool on = state[k] != 0;
                    int rate = t.Mech[k].Return ? (on ? 1 : -1) : (on ? 1 : 0);   // 与 Simulation.StepMech 同一条规则
                    var d = t.Drive[t.Mech[k].Mover];
                    // 只在与自己推算的不一样时才改：一样的话不动它，免得把“上一个 tick 在哪”冲掉
                    if (d.Rate != rate || t.MoverPhase(t.Mech[k].Mover, tick) != phase) t.SetMoverDrive(t.Mech[k].Mover, phase, tick, rate, rate);
                }
                if (t.Mech[k].Kind == MechKind.Seesaw)
                {
                    // 跷跷板的两头：状态减 1 是这一头的速率，另一头相反（与 Simulation.StepMech 同一条规则）
                    int ph1 = (int)r.U32(), ph2 = (int)r.U32(), rate = state[k] - 1;
                    if (t.Drive[t.Mech[k].Mover].Rate != rate || t.MoverPhase(t.Mech[k].Mover, tick) != ph1) t.SetMoverDrive(t.Mech[k].Mover, ph1, tick, rate, rate);
                    if (t.Drive[t.Mech[k].Mover2].Rate != -rate || t.MoverPhase(t.Mech[k].Mover2, tick) != ph2) t.SetMoverDrive(t.Mech[k].Mover2, ph2, tick, -rate, -rate);
                }
                if (t.Mech[k].Kind == MechKind.Shooter) { float[] shots = t.ShotsOf(k); for (int a = 0; a < Terrain.ShotSlots; a++) shots[a] = r.F32(); }
                if (t.Mech[k].Kind == MechKind.Key) keyAt[k] = new Vec3(r.F32(), r.F32(), r.F32());
                if (t.Mech[k].Kind == MechKind.Crate) t.SetFree(t.Mech[k].Mover, new Vec3(r.F32(), r.F32(), r.F32()));   // 箱子回到服务器说的位置；之后把还没确认的输入重放一遍（ClientCore）
            }
            t.SetDoorsOpen(doors);
            int zones = 0;
            for (int k = 0; k < t.Mech.Length; k++) if (t.Mech[k].IsZone && state[k] != 0) zones |= 1 << k;
            t.ZonesOn = zones;
        }

        static void WritePve(ref W w, Simulation sim, bool full, int viewerFaction)
        {
            // 每一只在场的首领此刻的姿势与各部位的阶段（v101，ARC-R452）：每张快照都带——画面按它摆方块体、掉护甲，预测按它算命中体积
            int bossAt = w.N, bosses = 0; w.U8(0);
            for (int k = 0; k < sim.BossCount; k++)
            {
                int b = sim.BossAt(k);
                if (b < 0 || !sim.E[b].Alive || sim.Parts[b] == null) continue;
                var pose = sim.BossPoseOf(b);
                int stages = 0;
                for (int q = 0; q < sim.Parts[b].Length && q < 8; q++) stages |= sim.Parts[b][q].Stage << (2 * q);
                w.U16(b); w.U8(pose.Kind); w.U8(Math.Min(255, pose.Ticks)); w.U16(stages);
                bosses++;
            }
            w.PatchU8(bossAt, bosses);
            // 正在读条变身的首领（v103，ARC-R475、R476）：读条走了几成、挨了几次、要几次——画面按它画头顶的读条
            int growAt = w.N, grows = 0; w.U8(0);
            for (int k = 0; k < sim.BossCount; k++)
            {
                int b = sim.BossAt(k);
                if (b < 0 || !sim.E[b].Alive || !sim.Growing(b)) continue;
                w.U16(b); w.U8((int)(255f * sim.Grow01(b))); w.U8(sim.E[b].GrowHits); w.U8(sim.E[b].GrowNeed);
                grows++;
            }
            w.PatchU8(growAt, grows);
            w.U8(full ? 1 : 0);
            if (!full) return;
            var rules = sim.Rules;
            int f = rules.Pve.Pvp && viewerFaction == rules.Pve.Attackers ? viewerFaction : rules.Pve.Defenders, robots = 0;   // 产区 PvP 的进攻方看自己这一方的机器人和运兵舱（r447 写死成守方的：进攻方看到的是对面的数）
            if (rules.Factions[f].HasPods) for (int i = sim.Pods[f].First; i < sim.Pods[f].First + rules.Pods.TotalUnits; i++) if (sim.E[i].Alive) robots++;   // 没有机器人的一方（产区 PvP 现在还没有）是 0
            w.U8((int)sim.Phase); w.U16(sim.MatchTicksLeft); w.U16(sim.MonstersAlive); w.U16(Math.Min(65535, sim.NativeKills));
            w.U8(Math.Min(255, sim.ElitesSpawned)); w.U8(Math.Min(255, sim.AnimalsCaptured)); w.U8(robots); w.U8(sim.Rules.Pve.Pvp ? Math.Min(sim.Pods[f].Charges, (sim.Pods[f].Remaining + rules.Pods.PodSize - 1) / rules.Pods.PodSize) : sim.Pods[f].Waiting);   // 产区 PvP 没有车间持续生产：这一格是还能投几次运兵舱——充能次数和没投的舱数里小的那个（100 台投完了，充能还在攒，但投不出去；r456 在 Unity 里看到“可投 5”却一直被拒）
            w.U8(sim.Terrain.FortBuildings);   // 外墙有几栋由围墙的蓝图决定，不是固定的八个
            for (int k = 0; k < sim.Terrain.FortBuildings; k++) { w.U8(Math.Min(255, (int)Math.Ceiling(255f * sim.E[sim.FortBuildingEntity(k)].Shield / sim.FortBuildingFull(k))));   // 封顶 255：满耐久时浮点误差会算出 255.00002，向上取整成 256、写成一个字节就成了 0（七栋时出过）
                w.U8((int)sim.FortDown[k]); w.U8((int)Math.Round(255f * sim.FortArmDeploy01(k))); }
            w.Buildings(sim.FortRepairMask);   // 正在修的建筑（ARC-R328）
            w.U16(sim.PortalMask);             // v89：指挥室里能用的传送门（ARC-R30）
            w.U16((int)Math.Min(65535f, sim.PowerSupply)); w.U16((int)Math.Min(65535f, sim.PowerDemand));
            w.U16(QPos(sim.Beacon[f].X, rules.ArenaSize)); w.U16(QPos(sim.Beacon[f].Z, rules.ArenaSize));
            w.U8((sim.HurricaneOn ? ZoneHurricane : 0) | (sim.Flooded ? ZoneFlooded : 0) | (sim.RoofBroken ? ZoneRoofBroken : 0) | (sim.LandBridges ? ZoneLandBridges : 0));
            w.U8((int)sim.WormStage);
            Vec2 at = sim.HurricaneOn ? sim.HurricanePos : new Vec2(sim.WormHeadX, sim.WormCentreX);
            w.U16(QPos(at.X, rules.ArenaSize)); w.U16(QPos(at.Z, rules.ArenaSize));
            int boss = sim.BossEntity;
            bool bossHere = sim.E[boss].Alive;
            var bossDef = rules.Units[sim.E[boss].Unit];
            float bossFull = sim.MaxShieldOf(boss); // 首领的护盾随人数变（PVE-97）
            w.U16(bossHere ? boss : NoEntity); w.U16(bossHere ? (int)(65535f * sim.E[boss].Shield / bossFull) : 0);
            int partN = bossDef.Parts != null && sim.Parts[boss] != null ? bossDef.Parts.Length : 0;   // 没巨大化的首领没有部位（ARC-R464）
            w.U8(partN);
            // 各部位只发阶段（完好、已破坏、已切断），一个部位 2 位、四个部位一个字节；破坏到几成不发（v109，ARC-R510：界面不显示，累计只在服务器上）
            for (int k = 0; k < partN; k += 4)
            {
                int packed = 0;
                for (int j = 0; j < 4 && k + j < partN; j++) packed |= (sim.Parts[boss][k + j].Stage & 3) << (j * 2);
                w.U8(packed);
            }
            // 在场的每一只首领各一条血条（v108，ARC-R508）：它在首领小队里排第几（界面上的名字按这个编号）、实体、血量比例
            int barsAt = w.N, bars = 0; w.U8(0);
            for (int k = 0; k < sim.BossCount; k++)
            {
                int b = sim.BossAt(k);
                if (b < 0 || !sim.E[b].Alive || !sim.E[b].Deployed) continue;
                w.U8(k); w.U16(b); w.U16((int)(65535f * Math.Max(0f, Math.Min(1f, sim.E[b].Shield / sim.MaxShieldOf(b)))));
                bars++;
            }
            w.PatchU8(barsAt, bars);
            int countAt = w.N; w.U8(0);
            int n = 0;
            for (int i = sim.AnimalFirst; i < sim.AnimalFirst + sim.AnimalSlots; i++)
            {
                float prog = sim.AnimalProgress(i);
                if (prog < 0f) continue;
                w.U16(i); w.U8((int)Math.Min(255f, 255f * prog));
                n++;
            }
            w.B[countAt] = (byte)n;
        }

        // ------------------------------------------------------------------ 局内成长段：开了成长的规则集里，跟在带内容的 PvE 对局状态段后面（同样每秒 5 次）
        //   u8 带不带观看者自己的成长状态（观战时不带）。带的时候：u8 副武器（255 为没有）、u8 现有次数、u16 离下一次充好还有多少 tick（0 为没在充）、
        //     3 × u8 主武器三个维度的等级、3 × u8 副武器的、u8 带着的元素（按维度的位）、u16 能量站增益还剩多少 tick；
        //   u8 地上的元素数，每个 u8 房间、u16 X、u16 Z、u8 维度；
        //   u8 场上的副武器实体数，每个 u8 种类、u16 性质（ObjFlags）、u8 阵营、u8 房间、u16 X、u16 Z、u8 朝向、u16 半径（厘米；烟是此刻散到的半径）、u8 护盾比例、u16 宽度（厘米）、u8 弯过的角度（255 为一整圈）、
        //     u16 还剩多少 tick（三角雷：离爆炸；别的：离消失；65535 为不会自己消失）；
        //   u8 素材种数，每种 u16 这一局掉了多少份。

        static void WriteGrowth(ref W w, Simulation sim, int viewer)
        {
            var rules = sim.Rules;
            int q = viewer >= 0 ? sim.SlotOf[viewer] : -1;
            w.U8(q >= 0 ? 1 : 0);
            if (q >= 0)
            {
                w.U8(sim.SecKind[q] < 0 ? 255 : sim.SecKind[q]); w.U8(sim.SecCharges[q]);
                w.U16(sim.SecReadyTick[q] == 0 ? 0 : Math.Min(65535, Math.Max(1, sim.SecReadyTick[q] - sim.Tick)));
                for (int d = 0; d < Rog.Dims; d++) w.U8(sim.RogMain[q][d]);
                for (int d = 0; d < Rog.Dims; d++) w.U8(sim.RogSec[q][d]);
                int carry = 0;
                for (int d = 0; d < Rog.Dims; d++) if (sim.Carry[q][d]) carry |= 1 << d;
                w.U8(carry);
                w.U16(Math.Min(65535, Math.Max(0, sim.BuffUntilTick[q] - sim.Tick)));
                // 自己的装备属性（五种）、能不能在这里换装、换装冷却还剩多少 tick、身上三种状态各还剩多少 tick（0 为没有）
                for (int a = 0; a < Attr.Count; a++) w.U8(sim.Attrs[q][a]);
                w.U8(sim.CanSwitchHere(viewer) ? 1 : 0);
                w.U16(Math.Min(65535, Math.Max(0, sim.SwitchReadyTick[q] - sim.Tick)));
                for (int k = 0; k < (int)StatusKind.Count; k++) w.U16(Math.Min(65535, Math.Max(0, sim.Status[k][viewer].UntilTick - sim.Tick)));
            }
            // 地上的东西：只归一方的元素（Pickup.SidePlus1，TPL-R85）只发给还捡得了它的人；旁观的都看得到
            int vslot = viewer >= 0 ? sim.SlotOf[viewer] : -1, open = 0;
            for (int k = 0; k < sim.PickupCount; k++) if (vslot < 0 || sim.PickupOpenTo(k, vslot)) open++;
            w.U8(open);
            for (int k = 0; k < sim.PickupCount; k++)
            {
                if (vslot >= 0 && !sim.PickupOpenTo(k, vslot)) continue;
                w.U8(sim.Pickups[k].Room); w.U16(QPos(sim.Pickups[k].Pos.X, rules.ArenaSize)); w.U16(QPos(sim.Pickups[k].Pos.Z, rules.ArenaSize)); w.U8(sim.Pickups[k].Dim);
                // v39：素材带这一堆的份数，装备带清单里的序号；v85：一堆钱带数额。带几个字节问 Pickup.ExtraBytes
                int extra = Pickup.ExtraBytes(sim.Pickups[k].Dim);
                if (extra == 2) w.U16(sim.Pickups[k].Extra); else if (extra == 1) w.U8(sim.Pickups[k].Extra);
            }
            // 敌方隐形、还没被自己一方的真眼发现过的实体不下发（GDD-03-R012.2）
            // 例外：正在拉着这名玩家的引力雷，即使他看不见也下发（标上 Unseen，客户端不画）——他的移动预测要用它，否则被拉动只能靠校正，画面一顿一顿（用户 2026-12-10：引力是持续牵引）
            int vf = viewer >= 0 ? sim.E[viewer].Faction : -1, shown = 0;
            for (int k = 0; k < sim.ObjectCount; k++) if (sim.ObjectSentTo(viewer, vf, in sim.Objects[k])) shown++;
            w.U8(shown);
            for (int k = 0; k < sim.ObjectCount; k++)
            {
                var o = sim.Objects[k];
                if (!sim.ObjectSentTo(viewer, vf, in o)) continue;
                if (!sim.ObjectVisibleTo(vf, in o)) o.Flags |= ObjFlags.Unseen;
                float fa = o.Facing % 6.28318548f; if (fa < 0) fa += 6.28318548f;
                float radius = o.Kind == SecondaryKind.Smoke ? sim.SmokeRadius(in o) : o.Radius;
                int end = o.DieTick;
                w.U8((int)o.Kind); w.U16((int)o.Flags); w.U8(o.Faction); w.U8(o.Room); w.U16(QPos(o.Pos.X, rules.ArenaSize)); w.U16(QPos(o.Pos.Z, rules.ArenaSize));
                w.U8((int)(fa * (256f / 6.28318548f)) & 255); w.U16((int)Math.Min(65535f, radius * 100f));
                w.U8(o.MaxHp > 0f ? (int)Math.Ceiling(255f * Math.Max(0f, o.Hp) / o.MaxHp) : 0);
                w.U16((int)Math.Min(65535f, o.Width * 100f)); w.U8((int)Math.Round(255f * o.Arc / 6.28318548f));
                w.U16(end == int.MaxValue ? 65535 : Math.Min(65534, Math.Max(0, end - sim.Tick)));
                // 实体半径、引力范围、身体中心离地多高，各 u8、单位 0.1 米：客户端预测玩家被掩体挡住、被引力拉动要用前两项，画头顶的真眼用第三项
                w.U8((int)Math.Min(255f, (float)Math.Round(o.Body * 10f))); w.U8((int)Math.Min(255f, (float)Math.Round(o.Gravity * 10f))); w.U8((int)Math.Min(255f, (float)Math.Round(o.Lift * 10f)));
                // 放它的那个人用的机体：残影照着这个模型画（ROG-07）。主人不在了记 255
                w.U8(o.Owner >= 0 && o.Owner < sim.Count ? sim.E[o.Owner].Unit : 255);
                // 它立在多高（厘米，带符号）：有顶面的物理掩体，客户端要用它预测“站上去”（ARC-R104）
                w.U16((ushort)(short)Math.Max(-32768f, Math.Min(32767f, (float)Math.Round(o.Y * 100f))));
            }
            // v40：自己背包里的素材（谁捡归谁，没有全队合计，EQP-65）；观战的没有背包，全是 0
            int vq = viewer >= 0 ? sim.SlotOf[viewer] : -1;
            w.U8(sim.Rules.Materials.Length);
            for (int k = 0; k < sim.Rules.Materials.Length; k++) w.U16(vq >= 0 ? Math.Min(65535, sim.MaterialsOf[vq][k]) : 0);
            w.U32(vq >= 0 && sim.CoinsOf != null ? (uint)sim.CoinsOf[vq] : 0u);   // v85：自己这一局捡到的货币
            for (int k = 0; k < sim.Rules.Materials.Length; k++) w.U16(vq >= 0 && sim.StoredOf != null ? Math.Min(65535, sim.StoredOf[vq][k]) : 0);   // v89：自己存进储物箱的素材（ARC-R363）
            // v43：自己还剩几个肉鸽升级道具；战术小队的目标（每方的船、占旗的累计、离决战还有多久）
            w.U8(vq >= 0 && sim.UpgradeItems != null ? Math.Min(255, sim.UpgradeItems[vq]) : 0);
            bool squad = rules.Squad.Active;
            // 这一格：0 没有，1 战术小队那一段，2 产区 PvP 的复活点（v127：己方几个固定复活点在哪、自己选的是第几个，255 是自动；TPL-R80）
            bool zonePvp = rules.Pve.Pvp;
            w.U8(squad ? 1 : zonePvp ? 2 : 0);
            if (zonePvp)
            {
                var own = vf >= 0 && vf < sim.SquadSpawns.Length ? sim.SquadSpawns[vf] : null;
                w.U8(own != null ? own.Length : 0);
                if (own != null) { for (int k = 0; k < own.Length; k++) { w.U16(QPos(own[k].X, rules.ArenaSize)); w.U16(QPos(own[k].Z, rules.ArenaSize)); } int mine = sim.SpawnChoiceOf(vq); w.U8(mine >= 0 ? mine : Simulation.AutoSpawn); }
            }
            if (squad)
            {
                int hz = rules.TickHz;
                w.U8(sim.ShipEntity.Length);
                for (int f = 0; f < sim.ShipEntity.Length; f++)
                {
                    int ship = sim.ShipEntity[f];
                    w.U16(ship >= 0 ? ship : NoEntity);
                    w.U8(ship >= 0 && sim.E[ship].Alive ? (int)Math.Ceiling(255f * sim.E[ship].Shield / sim.MaxShieldOf(ship)) : 0);
                    w.U16(Math.Min(65535, sim.FlagHeldTicks[f] / hz));
                }
                w.U8(sim.FlagHolder >= 0 ? sim.FlagHolder : 255);
                w.U16(QPos(sim.FlagPos.X, rules.ArenaSize)); w.U16(QPos(sim.FlagPos.Z, rules.ArenaSize));
                w.U8(sim.Showdown ? 1 : 0);
                w.U16(Math.Min(65535, (sim.TicksToShowdown + hz - 1) / hz));
                // v45：分出胜负了没有、谁赢、怎么赢的（结算画面用；中途进来的人也看得到）
                w.U8(sim.Ended && sim.Winner >= 0 ? sim.Winner : 255); w.U8((int)sim.WonBy);
                // v46：看的人那一方的出生点在哪、他自己选的是第几个（SQD-11）；观战的没有
                var pts = vf >= 0 && vf < sim.SquadSpawns.Length ? sim.SquadSpawns[vf] : null;
                w.U8(pts != null ? pts.Length : 0);
                if (pts != null) { for (int k = 0; k < pts.Length; k++) { w.U16(QPos(pts[k].X, rules.ArenaSize)); w.U16(QPos(pts[k].Z, rules.ArenaSize)); } w.U8(vq >= 0 ? sim.SpawnChoice[vq] : 0); }
            }
        }

        /// <summary>读局内成长段（紧跟在带内容的 PvE 对局状态段后面，只有开了成长的规则集有）。</summary>
        public static void ReadGrowth(ref R r, float arenaSize, ref GrowthView v)
        {
            v.Own = r.U8() != 0;
            if (v.Main == null) { v.Main = new int[Rog.Dims]; v.Sec = new int[Rog.Dims]; v.Carry = new bool[Rog.Dims]; }
            if (v.Own)
            {
                int kind = r.U8();
                v.SecKind = kind == 255 ? -1 : kind; v.Charges = r.U8(); v.ReadyTicks = r.U16();
                for (int d = 0; d < Rog.Dims; d++) v.Main[d] = r.U8();
                for (int d = 0; d < Rog.Dims; d++) v.Sec[d] = r.U8();
                int carry = r.U8();
                for (int d = 0; d < Rog.Dims; d++) v.Carry[d] = (carry & (1 << d)) != 0;
                v.BuffTicks = r.U16();
                if (v.Attrs == null) { v.Attrs = new int[Attr.Count]; v.StatusTicks = new int[(int)StatusKind.Count]; }
                for (int a = 0; a < Attr.Count; a++) v.Attrs[a] = r.U8();
                v.CanSwitch = r.U8() != 0; v.SwitchTicks = r.U16();
                for (int k = 0; k < (int)StatusKind.Count; k++) v.StatusTicks[k] = r.U16();
            }
            v.Pickups = r.U8();
            if (v.PickupPos == null || v.PickupPos.Length < v.Pickups) { v.PickupPos = new Vec2[Math.Max(16, v.Pickups)]; v.PickupRoom = new byte[v.PickupPos.Length]; v.PickupDim = new byte[v.PickupPos.Length]; v.PickupExtra = new ushort[v.PickupPos.Length]; }
            for (int k = 0; k < v.Pickups; k++)
            {
                v.PickupRoom[k] = (byte)r.U8(); v.PickupPos[k] = new Vec2(DPos(r.U16(), arenaSize), DPos(r.U16(), arenaSize)); v.PickupDim[k] = (byte)r.U8();
                int extra = Pickup.ExtraBytes(v.PickupDim[k]);
                v.PickupExtra[k] = extra == 2 ? (ushort)r.U16() : extra == 1 ? (ushort)r.U8() : (ushort)1;
            }
            v.Objects = r.U8();
            if (v.Obj == null || v.Obj.Length < v.Objects) v.Obj = new ObjectView[Math.Max(16, v.Objects)];
            for (int k = 0; k < v.Objects; k++)
            {
                var o = new ObjectView();
                int kind = r.U8();
                // 场上实体的种类：五种副武器，加上不是副武器的那些（残影）。在 Unity 里试玩时发现原来只认到能量站，残影一出现客户端就报协议错误
                if (!Enum.IsDefined(typeof(SecondaryKind), (byte)kind)) throw new ProtocolException("growth state names field object kind " + kind + ", which this client does not know");
                o.Kind = (SecondaryKind)kind; o.Flags = (ObjFlags)r.U16(); o.Faction = r.U8(); o.Room = r.U8();
                o.Pos = new Vec2(DPos(r.U16(), arenaSize), DPos(r.U16(), arenaSize));
                o.Facing = r.U8() * (6.28318548f / 256f); o.Radius = r.U16() * 0.01f; o.Hp01 = r.U8() / 255f;
                o.Width = r.U16() * 0.01f; o.Arc = r.U8() * (6.28318548f / 255f); o.TicksLeft = r.U16();
                o.Body = r.U8() * 0.1f; o.Gravity = r.U8() * 0.1f; o.Lift = r.U8() * 0.1f;
                o.OwnerUnit = r.U8();
                o.Y = (short)r.U16() * 0.01f;
                v.Obj[k] = o;
            }
            int mats = r.U8();
            if (v.Materials == null || v.Materials.Length != mats) v.Materials = new int[mats];
            for (int k = 0; k < mats; k++) v.Materials[k] = r.U16();
            v.Coins = (int)r.U32();
            if (v.Stored == null || v.Stored.Length != mats) v.Stored = new int[mats];
            for (int k = 0; k < mats; k++) v.Stored[k] = r.U16();
            v.UpgradeItems = r.U8();
            int tail = r.U8();
            v.Squad = tail == 1;
            if (tail == 2)
            {
                int pn = r.U8();
                if (v.SpawnPoints == null || v.SpawnPoints.Length != pn) v.SpawnPoints = new Vec2[pn];
                for (int k = 0; k < pn; k++) v.SpawnPoints[k] = new Vec2(DPos(r.U16(), arenaSize), DPos(r.U16(), arenaSize));
                int pc = pn > 0 ? r.U8() : Simulation.AutoSpawn; v.SpawnChoice = pc == Simulation.AutoSpawn ? -1 : pc;
            }
            if (v.Squad)
            {
                int factions = r.U8();
                if (v.Ship == null || v.Ship.Length != factions) { v.Ship = new int[factions]; v.Ship01 = new float[factions]; v.FlagHeldSec = new int[factions]; }
                for (int f = 0; f < factions; f++) { int ship = r.U16(); v.Ship[f] = ship == NoEntity ? -1 : ship; v.Ship01[f] = r.U8() / 255f; v.FlagHeldSec[f] = r.U16(); }
                int holder = r.U8(); v.FlagHolder = holder == 255 ? -1 : holder;
                v.FlagPos = new Vec2(DPos(r.U16(), arenaSize), DPos(r.U16(), arenaSize));
                v.Showdown = r.U8() != 0; v.ShowdownInSec = r.U16();
                int winner = r.U8(); v.SquadWinner = winner == 255 ? -1 : winner; v.SquadWonBy = (WinReason)r.U8();
                int spawns = r.U8();
                if (v.SpawnPoints == null || v.SpawnPoints.Length != spawns) v.SpawnPoints = new Vec2[spawns];
                for (int k = 0; k < spawns; k++) v.SpawnPoints[k] = new Vec2(DPos(r.U16(), arenaSize), DPos(r.U16(), arenaSize));
                v.SpawnChoice = spawns > 0 ? r.U8() : 0;
            }
            v.Seen = true;
        }

        /// <summary>读 PvE 对局状态段。这一次没带内容时 v 原样不动，返回 false。</summary>
        public static bool ReadPve(ref R r, float arenaSize, int tick, ref PveView v)
        {
            int bosses = r.U8();
            if (v.BossId == null || v.BossId.Length < bosses) { v.BossId = new int[bosses]; v.BossPose = new BossPose[bosses]; v.BossStages = new int[bosses]; }
            v.Bosses = bosses; v.BossTick = tick;
            for (int k = 0; k < bosses; k++) { v.BossId[k] = r.U16(); v.BossPose[k] = new BossPose { Kind = (byte)r.U8(), Ticks = r.U8() }; v.BossStages[k] = r.U16(); }
            int grows = r.U8();
            if (v.GrowId == null || v.GrowId.Length < grows) { v.GrowId = new int[grows]; v.Grow01 = new float[grows]; v.GrowHits = new int[grows]; v.GrowNeed = new int[grows]; }
            v.Grows = grows;
            for (int k = 0; k < grows; k++) { v.GrowId[k] = r.U16(); v.Grow01[k] = r.U8() / 255f; v.GrowHits[k] = r.U8(); v.GrowNeed[k] = r.U8(); }
            if (r.U8() == 0) return false;
            v.Phase = (PvePhase)r.U8(); v.TicksLeft = r.U16(); v.Monsters = r.U16(); v.Kills = r.U16();
            v.Elites = r.U8(); v.Captured = r.U8(); v.Robots = r.U8(); v.PodWaiting = r.U8();
            int walls = r.U8();
            if (v.FortBuilding01 == null || v.FortBuilding01.Length != walls) { v.FortBuilding01 = new float[walls]; v.FortDown = new BuildingDown[walls]; v.FortArmDeploy01 = new float[walls]; }
            for (int k = 0; k < walls; k++) { v.FortBuilding01[k] = r.U8() / 255f; v.FortDown[k] = (BuildingDown)r.U8(); v.FortArmDeploy01[k] = r.U8() / 255f; }
            v.FortRepairing = r.Buildings();
            v.Portals = r.U16();
            v.PowerSupply = r.U16(); v.PowerDemand = r.U16();
            v.Beacon = new Vec2(DPos(r.U16(), arenaSize), DPos(r.U16(), arenaSize));
            int flags = r.U8();
            v.Hurricane = (flags & ZoneHurricane) != 0; v.Flooded = (flags & ZoneFlooded) != 0; v.RoofBroken = (flags & ZoneRoofBroken) != 0; v.LandBridges = (flags & ZoneLandBridges) != 0;
            v.Worm = (ZoneStage)r.U8();
            v.ZonePos = new Vec2(DPos(r.U16(), arenaSize), DPos(r.U16(), arenaSize));
            int boss = r.U16();
            v.Boss = boss == NoEntity ? -1 : boss; v.Boss01 = r.U16() / 65535f;
            int parts = r.U8();
            if (v.PartStage == null || v.PartStage.Length != parts) v.PartStage = new byte[parts];
            for (int k = 0; k < parts; k += 4) { int b = r.U8(); for (int j = 0; j < 4 && k + j < parts; j++) v.PartStage[k + j] = (byte)((b >> (j * 2)) & 3); }
            int bars = r.U8();
            if (v.BarId == null || v.BarId.Length < bars) { v.BarIndex = new int[bars]; v.BarId = new int[bars]; v.Bar01 = new float[bars]; }
            v.Bars = bars;
            for (int k = 0; k < bars; k++) { v.BarIndex[k] = r.U8(); v.BarId[k] = r.U16(); v.Bar01[k] = r.U16() / 65535f; }
            v.Animals = r.U8();
            if (v.AnimalId == null || v.AnimalId.Length < v.Animals) { v.AnimalId = new int[v.Animals]; v.Animal01 = new float[v.Animals]; }
            for (int k = 0; k < v.Animals; k++) { v.AnimalId[k] = r.U16(); v.Animal01[k] = r.U8() / 255f; }
            v.Seen = true;
            return true;
        }

        static readonly int[] NoInfiltration = new int[0]; static readonly float[] NoProgress = new float[0];
        /// <summary>inner：这一局是不是内部关卡；infiltration：这一局能不能从外面闯进内部世界（都是规则集说了算，写的一边按同一条件多写）。</summary>
        public static SnapshotHeader ReadSnapshotHeader(ref R r, bool inner = false, bool infiltration = false, bool fortress = false)
        {
            var h = new SnapshotHeader();
            h.Tick = (int)r.U32(); h.Ack = r.U32(); h.AckTime = r.U32(); h.Own = r.U8() != 0;
            if (h.Own)
            {
                h.Motor = ReadMotor(ref r);
                h.Focus01 = r.U8() / 255f;
                h.Shield = r.F32();
                h.Alive = r.U8() != 0;
                h.RespawnTicks = r.U16();
                h.Faction = r.U8();
            }
            h.RoundIndex = r.U16(); h.RoundTicksLeft = r.U16();
            uint tt = r.U32(); h.TerrainTicksLeft = tt == 0xFFFFFFFFu ? -1 : (int)tt;
            h.TerrainIndex = r.U8();
            h.InnerCheckpoint = -1; h.InnerClearedBy = -1; h.InnerCoverUp = false;
            if (inner) { h.InnerCheckpoint = r.U8() - 1; h.InnerClearedBy = r.U16() - 1; h.InnerCoverUp = r.U8() != 0; }
            if (fortress) h.FortDoors = (int)r.U32();
            if (fortress) { int groups = r.U8(); h.FortLift = new float[groups]; for (int g = 0; g < groups; g++) h.FortLift[g] = r.U16() / 100f; h.FortFloatsGone = (int)r.U32(); int floats = r.U8(); h.FortFloat01 = new float[floats]; for (int k = 0; k < floats; k++) h.FortFloat01[k] = r.U8() / 255f;
                int riders = r.U8(); h.ColEntity = new int[riders]; h.ColProgress = new float[riders]; h.ColAt = new int[riders]; h.ColFromTop = new bool[riders]; h.ColAsk = new bool[riders];
                for (int k = 0; k < riders; k++) { h.ColEntity[k] = r.U16(); h.ColProgress[k] = r.U8() / 255f; int c = r.U8(); h.ColAt[k] = c & 31; h.ColAsk[k] = (c & 64) != 0; h.ColFromTop[k] = (c & 128) != 0; } }
            h.InfEntity = NoInfiltration; h.InfProgress = NoProgress; h.InfBuilding = NoInfiltration;
            if (infiltration)
            {
                int n = r.U8();
                h.InfEntity = new int[n]; h.InfProgress = new float[n]; h.InfBuilding = new int[n];
                for (int k = 0; k < n; k++) { h.InfEntity[k] = r.U16(); h.InfProgress[k] = r.U8() / 255f; h.InfBuilding[k] = r.U8() - 1; }
            }
            return h;
        }
    }
}
