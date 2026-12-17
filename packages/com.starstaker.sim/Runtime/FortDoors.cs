// 堡垒的门（ARC-R305、R307 至 R310，用户 2026-12-14）：
//   R305“门要开着，己方单位走近自动开”；R307 门是另做的一种零件；R308“敌人靠近就关闭，但是可以通过隐形潜入”；R309 己方单位是己方玩家和己方机器人；
//   R310 伸缩、来回摆这些别的机构先不动；R312“门口有敌人时，己方机器人和载具也可以让门打开并出门迎战”（步行的玩家不行）。
// 每个 tick 定一次每扇门开不开（Terrain.SetFortDoors）；开着的门不挡路、不挡弹道。客户端按快照里带的位掩码设，预测走同一份方块体。
// 敌人靠近就关；隐形的敌人不算（R308“可以通过隐形潜入”）：身上有隐身的状态（迷彩、烟里的隐身）、又没被己方的眼（反隐形）照着的，门不当它在，
// 门为己方开着的时候它就能跟着溜进去。不用各单位的视野（Vis）来数：门一关就挡住了里面的人的视线，外面的敌人随即“看不见”，门会来回开关。
// 门里正站着人（谁都算）时不关，等他走开（内部世界的门 ARC 同一条：关门时门框里有人就等他离开）。
// 门那一栋没电、被渗透（不工作）时门停在原样：开着的一直开着，关着的一直关着。
using System;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        void StepFortDoors()
        {
            var t = Terrain;
            if (t.FortDoorPart.Length == 0) return;
            var f = Rules.Pve.Fort;
            int room = Terrain.MainRoom, mask = t.FortDoorOpen;
            for (int k = 0; k < t.FortDoorPart.Length; k++)
            {
                int part = t.FortDoorPart[k], b = t.Fort.UnitOfSolid[part];
                if (!t.FortBuildingAlive(b)) continue;   // 那一栋成了废墟：门跟着没了（方块体已经不在）
                int own = FortBuildingFaction(b);        // 门归那一栋的阵营（TPL-R55：土著的门玩家开不了）
                bool working = FortDown.Length != t.FortBuildings || FortBuildingWorking(b);
                if (!working) continue;                    // 没电、被渗透：门停在原样
                var s = t.Fort.Solids.Items[part];
                var c = new Vec2(s.Centre.X, s.Centre.Z);
                bool open;
                if (DoorOccupied(s)) open = true;          // 门里有人：不关
                else if (EnemyNear(c, own, room, f.DoorEnemyReach)) open = FriendNear(c, own, room, f.DoorOpenReach, true);   // 敌人靠近：关（隐形的不算）；己方机器人、开着的车走到门口照样开，出门迎战（R312）
                else open = FriendNear(c, own, room, f.DoorOpenReach, false);
                mask = open ? mask | (1 << k) : mask & ~(1 << k);
            }
            t.SetFortDoors(mask);
        }

        /// <summary>
        /// 己方玩家或己方机器人（ARC-R309；开着的车算玩家）离 c 不超过 reach（量到身体边上）。
        /// fighters：只算己方机器人和开着的车（R312：门口有敌人时它们出门迎战；步行的玩家这时开不了门）。
        /// </summary>
        bool FriendNear(Vec2 c, int own, int room, float reach, bool fighters)
        {
            for (int j = 0; j < Count; j++)
            {
                if (!Present(j, room) || E[j].Faction != own) continue;
                if (E[j].Kind != EntityKind.Player && E[j].Kind != EntityKind.Robot) continue;
                if (fighters && E[j].Kind == EntityKind.Player && !IsDriving(j)) continue;
                float r = reach + Rules.Units[E[j].Unit].Radius;
                if (Vec2.DistSq(c, E[j].M.Pos) <= r * r) return true;
            }
            return false;
        }

        /// <summary>离 c 不超过 reach 的敌方单位（不算建筑；隐形的不算，R308）。</summary>
        bool EnemyNear(Vec2 c, int own, int room, float reach)
        {
            for (int j = 0; j < Count; j++)
            {
                if (!Present(j, room) || E[j].Kind == EntityKind.Structure || !Rules.IsHostile(own, E[j].Faction)) continue;
                if (Vec2.DistSq(c, E[j].M.Pos) > reach * reach || StealthedFrom(own, j)) continue;
                return true;
            }
            return false;
        }

        /// <summary>
        /// 实体 e 此刻对 f 一方是不是隐形的：身上有带隐身作用的状态（迷彩、烟里的隐身）、不在出手后的短暂显形里、又没被 f 一方的眼（反隐形）照着。
        /// 与视野里拿掉隐身单位（UpdateVisibility）同一条规则，只是不看谁在看。
        /// </summary>
        public bool StealthedFrom(int f, int e)
        {
            if (Status == null) return false;
            for (int k = 0; k < Status.Length; k++)
            {
                if ((Rules.Growth.Statuses[k].Effects & StatusEffect.Hidden) == 0) continue;
                if (Tick < Status[k][e].UntilTick && Status[k][e].RevealUntil <= Tick) return !EyeSees(f, E[e].M.Room, E[e].M.Pos);
            }
            return false;
        }

        /// <summary>有没有谁（哪一方都算）的身体此刻碰着这扇门：水平方向身体的圆与门的方块体相交。</summary>
        bool DoorOccupied(Solid s)
        {
            for (int j = 0; j < Count; j++)
            {
                if (!E[j].Alive || !E[j].Deployed || E[j].Kind == EntityKind.Structure || E[j].M.Room != Terrain.MainRoom) continue;
                if (E[j].M.Y > s.Max.Y || E[j].M.Y + Rules.HeightOf(Rules.Units[E[j].Unit]) < s.Min.Y) continue;   // 车按车的高度算（代码审查 C8）
                var p = E[j].M.Pos;
                Vec3 l = s.ToLocal(new Vec3(p.X, s.Centre.Y, p.Z));
                Vec3 q = s.Centre + s.AxisX * Math.Max(-s.Half.X, Math.Min(s.Half.X, l.X)) + s.AxisZ * Math.Max(-s.Half.Z, Math.Min(s.Half.Z, l.Z));
                float dx = q.X - p.X, dz = q.Z - p.Z, r = Rules.Units[E[j].Unit].Radius;
                if (dx * dx + dz * dz < r * r) return true;
            }
            return false;
        }
    }
}
