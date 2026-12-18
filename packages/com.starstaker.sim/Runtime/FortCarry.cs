// 当场建造放一栋、拆一栋以后，场地照新的一座重新定型（ApplyFortLayout），建筑重新编号、按栋按零件记的状态都重新开始。
// 这些对局状态要跟着零件对回去，不然：渗透标记丢、门全关、攻击组件的冷却和展开清零、土著正在拆的那一栋和玩家正在渗透的那一栋指到别的楼（审查第三节）。
// 对法和浮空组件一样（RestoreFloats，审查 D6）：新的每块零件原来是第几块（oldIndex），那一块原来属于哪一栋，就是这一栋原来的编号。
// 接到别的楼上合成一栋的：几栋原来的状态并到这一栋（渗透过的还算渗透过；冷却、展开取编号最小的那一栋）。拆掉的那一栋：指着它的都变成“没有”。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        /// <summary>重新定型之前按老编号记下的状态。</summary>
        sealed class FortCarry
        {
            public int[] UnitOfSolid;    // 老的每块零件属于第几栋
            public BuildingDown[] Down;
            public int[] ArmReady, Deploy, NearTick, TurnTick, HitTick;
            public int[] DoorPart; public int DoorOpen;
            // 浮空组件（按老的零件号）：剩多少血、打掉了没有、它那一组浮在多高（ARC-R410；审查 D6）
            public Dictionary<int, float> FloatHp = new Dictionary<int, float>(), Lift = new Dictionary<int, float>();
            public HashSet<int> FloatGone = new HashSet<int>();
        }

        FortCarry TakeFortCarry()
        {
            var t = Terrain;
            if (t.Fort == null) return null;
            var c = new FortCarry
            {
                UnitOfSolid = (int[])t.Fort.UnitOfSolid.Clone(), Down = (BuildingDown[])FortDown.Clone(),
                ArmReady = (int[])fortArmReady.Clone(), Deploy = (int[])fortDeploy.Clone(), NearTick = (int[])fortNearTick.Clone(), TurnTick = (int[])fortTurnTick.Clone(),
                HitTick = (int[])BuildingHitTick.Clone(), DoorPart = (int[])t.FortDoorPart.Clone(), DoorOpen = t.FortDoorOpen,
            };
            for (int k = 0; k < t.FortFloatPart.Length; k++)
            {
                int part = t.FortFloatPart[k];
                c.FloatHp[part] = k < FloatHealth.Length ? FloatHealth[k] : FloatHealthFull;
                if ((t.FortFloatsGone & (1 << k)) != 0) c.FloatGone.Add(part);
                int g = t.Fort.LiftGroup[part]; if (g >= 0 && g < t.FortLift.Length) c.Lift[part] = t.FortLift[g];
            }
            return c;
        }

        /// <summary>重新定型以后（供电已经按新的一座初始化过）：原来就在的浮空组件的血、打没打掉、它那一组浮在多高放回去（一组里取最低的那件原来的高度）。</summary>
        void RestoreFloats(FortCarry c, int[] oldIndex)
        {
            if (c == null) return;
            var t = Terrain; int gone = 0; var lift = (float[])t.FortLift.Clone(); var seen = new bool[lift.Length];
            for (int k = 0; k < t.FortFloatPart.Length; k++)
            {
                int part = t.FortFloatPart[k], was = part < oldIndex.Length ? oldIndex[part] : -1;
                if (was < 0 || !c.FloatHp.ContainsKey(was)) continue;
                FloatHealth[k] = c.FloatHp[was];
                if (c.FloatGone.Contains(was)) gone |= 1 << k;
                int g = t.Fort.LiftGroup[part]; float h;
                if (g >= 0 && c.Lift.TryGetValue(was, out h)) { lift[g] = seen[g] ? Math.Min(lift[g], h) : h; seen[g] = true; }
            }
            t.SetFortFloat(lift, gone);
        }

        /// <summary>重新定型以后（每栋的供电、攻击组件已经按新的一座初始化过）：把老的状态按零件对回新的编号。</summary>
        void PutFortCarry(FortCarry c, int[] oldIndex)
        {
            if (c == null || Terrain.Fort == null) return;
            var f = Terrain.Fort; int n = Terrain.FortBuildings;
            var from = new int[n]; for (int b = 0; b < n; b++) from[b] = -1;            // 新的第 b 栋原来是第几栋（合成的取编号最小的）
            var to = new int[c.Down.Length]; for (int b = 0; b < to.Length; b++) to[b] = -1;   // 老的第 b 栋现在是第几栋（拆掉的 -1）
            for (int i = 0; i < oldIndex.Length && i < f.UnitOfSolid.Length; i++)
            {
                int was = oldIndex[i];
                if (was < 0 || was >= c.UnitOfSolid.Length) continue;
                int ob = c.UnitOfSolid[was], nb = f.UnitOfSolid[i];
                if (from[nb] < 0 || ob < from[nb]) from[nb] = ob;
                to[ob] = nb;
                if (was < c.ArmReady.Length && i < fortArmReady.Length) fortArmReady[i] = c.ArmReady[was];
            }
            for (int ob = 0; ob < to.Length; ob++)
                if (to[ob] >= 0 && (c.Down[ob] & BuildingDown.Infiltrated) != 0) FortDown[to[ob]] |= BuildingDown.Infiltrated;   // 渗透过的这一局不恢复（ARC-R12）
            var hit = (int[])c.HitTick.Clone();
            for (int b = 0; b < BuildingHitTick.Length; b++) BuildingHitTick[b] = int.MinValue / 2;
            for (int b = 0; b < n; b++)
            {
                int ob = from[b];
                if (ob < 0) continue;   // 新放的：照初始化的
                if (ob < c.Deploy.Length && b < fortDeploy.Length) { fortDeploy[b] = c.Deploy[ob]; fortNearTick[b] = c.NearTick[ob]; fortTurnTick[b] = c.TurnTick[ob]; }
                if (ob < hit.Length && b < BuildingHitTick.Length) BuildingHitTick[b] = hit[ob];
            }
            for (int i = 0; i < Count; i++) if (E[i].SiegeBuilding >= 0) E[i].SiegeBuilding = E[i].SiegeBuilding < to.Length ? to[E[i].SiegeBuilding] : -1;
            Remap(InfiltrateAt, to); Remap(InnerAway, to); Remap(InnerLeftAt, to);
            int open = 0;
            for (int k = 0; k < Terrain.FortDoorPart.Length; k++)
            {
                int part = Terrain.FortDoorPart[k], was = part < oldIndex.Length ? oldIndex[part] : -1;
                int d = was < 0 ? -1 : Array.IndexOf(c.DoorPart, was);
                if (d >= 0 && (c.DoorOpen & (1 << d)) != 0) open |= 1 << k;
            }
            Terrain.SetFortDoors(open);
        }

        static void Remap(int[] buildings, int[] to)
        {
            for (int q = 0; q < buildings.Length; q++) if (buildings[q] >= 0) buildings[q] = buildings[q] < to.Length ? to[buildings[q]] : -1;
        }
    }
}
