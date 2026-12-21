// 产区 PvP（TPL-R10 至 R12、R78、R79；设计文档 V0.27.6 第十五、九十一、九十二节）：地主一方守堡垒，别的玩家一方乘运输船落在进攻方落点来攻。
// 它和 PvE 是同一套产区对局（Pve.cs）：同一座按归属分的堡垒（全部归守方）、同一艘记着归谁的船、同一个结束出口（EndMatch）、同一个结算。
// 不同的只有“进攻的是谁”（PveRules.Attackers：进攻方玩家阵营，不是土著）和这里的几条：
//   胜负   外墙全毁，进攻方赢（可以打任何设施，但只看外墙，TPL-R12）；船被打掉，守方赢（PveDeath：船的主人输）；
//          20 分钟进决战，之后玩家不能复活，先被全灭的一方输（TPL-R11）；同一步里双方都够条件，守方赢（TPL-R11 第 4 条）。
//   复活   20 分钟以前：守方在指挥室，被打毁以后在指挥室的废墟上（那块地变成守方的安全区）；进攻方在船边的几个固定复活点，去对方人最少的那个。
//          都按安全区的规矩：30 秒无敌，走出去或按攻击就解除，对方玩家走不进来（TPL-R80 至 R83；Placement.cs、Terrain.PlaceSpawnRings）。
//   关掉   仓库（PveRules.Warehouse）、当场建造、渗透（模版）；局内维修不花素材、按固定时间（FortRepair.cs）；地主留下的 PvE 机器人和模特收着（ZoneKeep.cs）。
//   机器人 每方 100 台、10 个运兵舱（模版）；投在哪见 PvpPodRefuse；决战时报废（StepPvp）；对方的机器人被打掉时掉肉鸽元素（Growth.Loot.cs，TPL-R78、R79）。
// 入口、结算里的产权转移是后面几步。
using System;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        /// <summary>这一方此刻在场的玩家里还站着的有几个：活着的，加上被飓风卷走、洪水冲走还在路上的（那不是倒下，Displace）。</summary>
        public int PlayersStanding(int faction)
        {
            int n = 0;
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int e = SlotEntity[q];
                if (E[e].Deployed && E[e].Faction == faction && (E[e].Alive || (displaced != null && displaced[q]))) n++;
            }
            return n;
        }

        /// <summary>守方、进攻方各到齐 Pve.Party 个人（TPL-R80“双方人数必须一致，最多4v4”；没给人数当 1 对 1）：产区 PvP 开战的条件。</summary>
        bool BothSidesReady()
        {
            int need = Math.Max(1, Rules.Pve.Party), defenders = 0, attackers = 0;
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int e = SlotEntity[q];
                if (!E[e].Deployed) continue;
                if (E[e].Faction == Rules.Pve.Defenders) defenders++; else if (E[e].Faction == Rules.Pve.Attackers) attackers++;
            }
            return defenders >= need && attackers >= need;
        }

        /// <summary>守方还立着的外墙有几段（产区 PvP 的胜负只看它，TPL-R12；废墟不算）。</summary>
        public int OuterWallsStanding
        {
            get
            {
                var walls = Terrain.FortBuildingMask & Terrain.FortDefenderBits & Terrain.FortWallBits; int n = 0;
                for (int k = 0; k < Terrain.FortBuildings; k++) if (walls.Has(k)) n++;
                return n;
            }
        }

        /// <summary>守方投运兵舱时没有放光标：pos 给这个数，机器人从机器人车间走出来（TPL-R85“没有光标就从车间走出来”）。</summary>
        public static readonly Vec2 FromWorkshop = new Vec2(-1f, -1f);

        /// <summary>
        /// 产区 PvP 里一方想把运兵舱投在 pos，行不行（0 是行，否则是拒绝的原因）。pos 是玩家放的光标（TPL-R85“玩家放了光标就把运兵舱投放到光标位置”）。
        /// 双方同一条（TPL-R86“运兵光标只能投放在己方单位附近就是指玩家和机器人”；GDD-06-R031）：光标要在离己方某个活着的玩家或机器人 MaxDistFromFriendly 以内。
        /// 进攻方的人在进攻方落点下船，所以第一批自然落在落点（WLD-63）；堡垒围墙里面进攻方不能投（R031）。
        /// 守方没放光标（FromWorkshop）总是行：从车间走出来（落在哪见 WorkshopExit）。双船两边都没有堡垒、没有车间：都只有上面“己方单位附近”这一条。
        /// </summary>
        int PvpPodRefuse(int f, Vec2 pos)
        {
            if (f == Rules.Pve.Attackers && Terrain.HasFort && Math.Abs(pos.X - Terrain.FortCentre.X) <= Terrain.FortHalf && Math.Abs(pos.Z - Terrain.FortCentre.Z) <= Terrain.FortHalf) return RefusedZone;
            float r2 = Rules.Pods.MaxDistFromFriendly * Rules.Pods.MaxDistFromFriendly;
            for (int i = 0; i < Count; i++)
                if (E[i].Alive && E[i].Deployed && E[i].Faction == f && (E[i].Kind == EntityKind.Player || E[i].Kind == EntityKind.Robot) && E[i].M.Room == Terrain.MainRoom && !Untouchable(i) && Vec2.DistSq(E[i].M.Pos, pos) <= r2) return 0;
            return RefusedNoFriendly;
        }

        /// <summary>守方的机器人从车间走出来是在哪：机器人车间的门口；车间没了从指挥室算，再没有从堡垒的出生点算（和留在产区上的机器人回车间旁是同一个 KeepSpot）。</summary>
        Vec2 WorkshopExit() { return KeepSpot(FacilityKind.Workshop, Rules.SpawnClearRadius, new System.Collections.Generic.List<Vec3>()); }

        /// <summary>每一步：到 20 分钟（Pve.MatchSec）进决战——之后玩家不能复活（UpdateRespawns），机器人照归档报废（GDD-06-R011；和双船是同一段）。</summary>
        void StepPvp()
        {
            StepRoster();
            if (Rules.Pve.PvpFlag) StepFlag();   // 小队：中场的旗（Squad.cs）
            if (Showdown || MatchTick < MatchTotalTicks) return;
            Showdown = true; ShowdownRoster(); ShowdownRobots();
            // 决战开始后安全区失效（TPL-R99）：不然有人站在自己的圈里不出来，这一局永远分不出胜负
            Terrain.EndSafeZones();
            for (int q = 0; q < SlotEntity.Length; q++) E[SlotEntity[q]].M.SafeLeft = 0;
            Emit(MatchEventType.Showdown, 0, 0, Terrain.ShipLanding);
        }

        /// <summary>
        /// 胜负每一步判一次（StepPve 的末尾，判的是上一步打完以后的局面）。守方够条件的先判，所以同一步里双方都够条件是守方赢（TPL-R11 第 4 条）；
        /// 船被打掉在 PveDeath 里当场结束，比这里更早，同一步里外墙也全毁了仍是守方赢。
        /// </summary>
        /// <summary>决战还剩几个 tick（到点算守方赢、双船平局，TPL-R99、R125）；还没进决战、不是坐船来打的 PvP 是 0。下发给客户端（不再各自拿本机的钟估）。</summary>
        public int ShowdownTicksLeft { get { return Showdown && Rules.Pve.Pvp ? Math.Max(0, MatchTotalTicks + Ticks(Rules.Pve.PvpShowdownSec) - MatchTick) : 0; } }

        void PvpVerdict()
        {
            var p = Rules.Pve;
            // 决战有时限（TPL-R99“5 分钟内还没有一方被全灭，算守方赢”）：进攻方没拿下。放在最前面：同一步里别的条件也够了，还是守方赢
            // 分不出先后的（时限到了、同一步里双方都被全灭）：产区 PvP 守方赢；双船没有守方，平局（Pve.PvpTimeoutDraw，TPL-R125）
            var tie = p.PvpTimeoutDraw ? PvePhase.Draw : PvePhase.Won;
            // 小队的旗（SQD-04）：累计占满的一方直接赢。放在时限前面：同一步里占满了又到时，算占满的那一方赢。一步里只有一方在占，不会两边同时占满
            if (p.PvpFlag)
                foreach (int f in new[] { p.Defenders, p.Attackers })
                    if (FlagHeldTicks[f] >= Ticks(Rules.Squad.FlagHoldSec)) { WonBy = WinReason.FlagHeld; EndMatch(f == p.Defenders ? PvePhase.Won : PvePhase.Lost); return; }
            if (Showdown && ShowdownTicksLeft == 0) { WonBy = WinReason.TimeUp; EndMatch(tie); return; }
            bool attDown = Showdown && PlayersStanding(p.Attackers) == 0, defDown = Showdown && PlayersStanding(p.Defenders) == 0;
            if (attDown) { WonBy = WinReason.LastStanding; EndMatch(defDown ? tie : PvePhase.Won); return; }   // 决战里进攻方先被全灭（或和守方同一步）
            if (Terrain.HasFort && OuterWallsStanding == 0) { WonBy = WinReason.WallsDown; EndMatch(PvePhase.Lost); return; }      // 外墙全毁；没有堡垒的对局（双船，TPL-R124“排除堡垒建筑的条件”）不看这一条
            if (defDown) { WonBy = WinReason.LastStanding; EndMatch(PvePhase.Lost); }                 // 决战里守方被全灭
        }
    }
}
