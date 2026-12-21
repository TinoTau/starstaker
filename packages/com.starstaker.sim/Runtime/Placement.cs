// 摆位：把每一方放在哪——只在这一处（对局模版第三步，TPL-R01：“把对应的玩家或者土著放在对应的进攻或者防御位置上”；设计文档 V0.27.6 第三节第 5 栏）。
//
//   这一方是                         放在哪                                                   定在哪
//   防守，堡垒有指挥室               指挥室里（ARC-R350）                                     SidePlace.CommandRoom
//   防守，没有指挥室或没有堡垒       堡垒中心；没有堡垒是产区的出生点                         CommandRoom 退到出生点
//   访客（游历）                     各人自己的运输船旁边（STN-R51）                          SidePlace.OwnShip
//   带着运输船占领无主产区的守方     一队共用的那艘船旁边（STN-R56、TPL-R16）                 SidePlace.OwnShip
//   产区 PvP 的进攻方                 一队共用的那艘船旁边；船落在进攻方落点（WLD-52、57）       SidePlace.OwnShip（落点：Terrain.PlaceShip）
//   对等的两方、多方                 各自的出生点                                             SidePlace.Spawn
//   八角笼、壳中斗、迷你星球、圆筒   己方安全区（笼子是红门、蓝门）                           SidePlace.SafeZone
//   关卡                             起点、检查点、能量站                                     SidePlace.LevelMark
//   进攻的土著                       从荒野的边上涌进来（WLD-46）；群岛从别的岛上来            下面的 EdgePoint、GroundEntry、BigEntry
//
// 哪一方用哪一种由搭战场的流程定（Battlefield.cs 的 PlaceStep，按模版的地形和这一方的角色），记在规则集的 FactionSetup.Place 上；这里照着放。
using System;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        /// <summary>实体 i（玩家）出生、复活的地方；room 是那个地方所在的房间。</summary>
        Vec2 SpawnPoint(int i, out int room)
        {
            room = Terrain.MainRoom; // 阵营与小队的出生点、安全区以外的出生点都在主房间（单房间玩法）
            int f = E[i].Faction;
            switch (Rules.Factions[f].Place)
            {
                case SidePlace.LevelMark: { var mark = InnerMark(i); room = mark.Room; return mark.Pos; }   // 内部关卡：起点、检查点或能量站所在的房间
                case SidePlace.OwnShip:
                {
                    // 坐运输船来的：出现在自己那艘船旁边（STN-R51 各有各的船），不在指挥室里；船停在港口高台上时就在台面上、船的旁边（台面是空的，不用再找空位）
                    if (Rules.Pve.Pvp) return FixedSpawn(i, room);   // 产区 PvP 的进攻方：船边那几个固定复活点里的一个（TPL-R80）
                    var ship = ShipOf(i);
                    return ship.Kind == ShipLandingKind.Port ? ship.Doorstep : FindFree(room, ship.Doorstep, 1.5f);
                }
                case SidePlace.CommandRoom:
                    if (UsesCommandRoom(i) && Terrain.CommandRoomOpen) return CommandSpawn(i);   // 有指挥室的堡垒：守方在指挥室里出生、复活（ARC-R350、R351）
                    if (Rules.Pve.Pvp) return FixedSpawn(i, room);   // 产区 PvP：指挥室被打毁，守方在指挥室的废墟上复活，那块地是守方的安全区（TPL-R82）；没有指挥室的堡垒在堡垒中心
                    break;
                case SidePlace.SafeZone:
                    // 有安全区则在己方安全区内（ARE-04）
                    for (int z = 0; z < Rules.Zones.Count; z++)
                    {
                        var zv = Rules.Zones[z];
                        if ((zv.Flags & ZoneFlags.SafeZone) == 0 || zv.Owner != f) continue;
                        for (int k = 0; k < 32; k++)
                        {
                            Vec2 p;
                            if (zv.Radius > 0f)
                            {
                                // 圆形安全区：在圆内随机取一点
                                float q = (zv.Radius - Rules.SafeSpawnMargin) * Rules.SafeSpawnRadiusFraction, py;
                                Terrain.ShapeOf(zv.Room).FromLocal(zv.Center, 0f, new Vec2(rng.Range(-q, q), rng.Range(-q, q)), 0f, out p, out py);
                            }
                            else { float m = Rules.SafeSpawnMargin; p = new Vec2(rng.Range(zv.Min.X + m, zv.Max.X - m), rng.Range(zv.Min.Z + m, zv.Max.Z - m)); }
                            if (!Terrain.CircleBlocked(zv.Room, p.X, p.Z, Rules.SafeSpawnClearRadius)) { room = zv.Room; return p; }
                        }
                    }
                    break;
            }
            if (TrialFirst >= 0 && f == StationLayout.Visitors && StationLayout.InTrial(E[i].M.Pos)) return FindFree(room, StationLayout.TrialExit, 1.5f);   // 在试验区里倒下的：在试验区外面紧挨着的地方起来
            Vec2 picked;   // 空间站：进站时指定了出现在哪一间（StationLayout.EntryOf；ArenaHost.SetArrival）
            if (Rules.StationCage && f == StationLayout.Visitors && arrivePick.TryGetValue(i, out picked)) return FindFree(room, picked, Rules.SpawnSpread);
            return FindFree(room, Rules.Factions[f].Spawn, Rules.SpawnSpread);   // 这一方的出生点附近
        }

        /// <summary>己方几个固定复活点里的一个：玩家自己选的，否则附近对方玩家最少的那一个（避免被堵，TPL-R80；和代打在小队里挑出生点是同一个 QuietestSpawn）。</summary>
        Vec2 FixedSpawn(int i, int room)
        {
            int f = E[i].Faction;
            int pick = SpawnChoiceOf(SlotOf[i]);   // 自己选的那一个（SubmitSpawnChoice）；没选过、选了自动、序号不在这一方的点里：附近对方玩家最少的
            if (pick < 0 || pick >= SquadSpawns[f].Length) pick = QuietestSpawn(f, Rules.Pve.PvpSpawnQuietRadius);
            return FindFree(room, SquadSpawns[f][pick], 1.5f);
        }

        // ---------------- 进攻的土著从哪里进来 ----------------
        /// <summary>产区边界上的一点（WLD-46：怪物从荒野边界涌入）。3 级文明起成队：一段时间内集中在同一条边的同一段（PVE-10）。</summary>
        Vec2 EdgePoint(float radius)
        {
            var p = Rules.Pve;
            int side; float u;
            float c = Rules.ArenaSize * 0.5f, half = c - p.SpawnEdgeInset - radius; // 身体整个在边界以内
            if (p.Behaviour.Squads) { side = squadSide; u = squadAt + rng.Range(-p.SquadSpreadM, p.SquadSpreadM) / half; }
            else { side = rng.Range(0, 4); u = rng.Range(-1f, 1f); }
            return side == 0 ? new Vec2(c + u * half, c - half) : side == 1 ? new Vec2(c + u * half, c + half) : side == 2 ? new Vec2(c - half, c + u * half) : new Vec2(c + half, c + u * half);
        }

        /// <summary>
        /// 地面怪物从哪里进来：边界上（EdgePoint）走得到堡垒的一点；有岛的地图（群岛）边界是海，改从别的岛上来（退潮时经沙脊连通，WLD-96）。
        /// 试 SpawnTries 次都不行返回 false。
        /// </summary>
        bool GroundEntry(float radius, out Vec2 at)
        {
            var p = Rules.Pve;
            at = new Vec2(0, 0);
            for (int k = 0; k < p.SpawnTries; k++)
            {
                Vec2 edge = EdgePoint(radius);
                if (p.SwarmEntryDist > 0f) { float ang = rng.Range(0f, 6.2831853f); edge = Terrain.FortCentre + new Vec2((float)Math.Cos(ang), (float)Math.Sin(ang)) * p.SwarmEntryDist; }   // 演示场景：在堡垒周围这么远的一圈上登场
                if (Terrain.Islands.Length > 1)
                {
                    int isle = 1 + (p.Behaviour.Squads ? squadSide : rng.Range(0, Terrain.Islands.Length - 1)) % (Terrain.Islands.Length - 1);
                    float r = Terrain.IslandRadius[isle] * 0.5f;
                    edge = new Vec2(Terrain.Islands[isle].X + rng.Range(-r, r), Terrain.Islands[isle].Z + rng.Range(-r, r));
                }
                if (Terrain.CircleBlocked(Terrain.MainRoom, edge.X, edge.Z, radius) || !fortField.Reached(edge)) continue;
                at = edge;
                return true;
            }
            return false;
        }

        /// <summary>精英与首领从哪里登场：能走陆路就从边界来；没有陆路（群岛涨潮时）就在离堡垒 LandingDist、走得到的地方上岸；都不行落在堡垒旁。</summary>
        Vec2 BigEntry(float radius, float near)
        {
            var p = Rules.Pve;
            Vec2 at;
            if (p.HeavyEntryDist > 0f) near = p.HeavyEntryDist; // 测试用的旋钮：给了它，精英与首领都在这么远处登场
            if (near <= 0f && GroundEntry(radius, out at)) return at;
            float dist = near > 0f ? near : p.LandingDist;
            for (int k = 0; k < p.SpawnTries; k++)
            {
                float a = rng.Range(0f, 6.2831853f);
                at = new Vec2(Terrain.FortCentre.X + (float)Math.Cos(a) * dist, Terrain.FortCentre.Z + (float)Math.Sin(a) * dist);
                if (at.X > radius && at.Z > radius && at.X < Rules.ArenaSize - radius && at.Z < Rules.ArenaSize - radius
                    && !Terrain.CircleBlocked(Terrain.MainRoom, at.X, at.Z, radius) && fortField.Reached(at)) return at;
            }
            return DefaultBeacon(p.Defenders);
        }
    }
}
