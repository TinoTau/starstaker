// 对局宿主：入场、欢迎消息、下发、代打队友（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：Join、SendGear、WriteBag、SendBagIfChanged、SendWelcome、SendTerrain、SendVehicleDef、SendTo、HasUnreliable、Pump……
using System;
using System.Text;
using System.Collections.Generic;
using System.Diagnostics;

namespace StarStaker.Sim.Net
{
    public sealed partial class ArenaHost
    {
        /// <summary>坐船来、自己挑了落点的（SetArrival，STN-R50、R51）带着落点入场；别的照常。</summary>
        int JoinSeat(Session s, int faction)
        {
            int e = s.Arrives ? Sim.JoinPlayer(faction, s.Unit, s.Arrive) : Sim.JoinPlayer(faction, s.Unit);
            BringWarehouse(s, e);   // 当场建造的对局：他的仓库带进来（TPL-R21）
            return e;
        }

        void Join(Session s, int faction)
        {
            if (Rules.Pve.Pvp && PvpHumanSide >= 0) faction = PvpHumanSide;   // 产区 PvP 的测试期入口：真人坐在开房间时选好的一方（ArenaHost.Pvp.cs）
            int e = JoinSeat(s, faction);
            if (e < 0)
            {
                // 席位被陪练机器人占着：让出一个（优先让出玩家想进的一方）
                int pick = -1;
                for (int i = 0; i < controllers.Count; i++) if (controllers[i].Seat >= 0 && (faction < 0 || controllers[i].View.Faction == faction)) { pick = i; break; }
                if (pick >= 0) { Sim.LeavePlayer(controllers[pick].Seat); controllers.RemoveAt(pick); e = JoinSeat(s, faction); }
            }
            if (e < 0) { var w = new W(buf); w.U8(Proto.SFull); SendTo(s, w.N, 0); return; }
            s.Entity = e; s.Faction = Sim.E[e].Faction; s.Epoch++; s.LastInSeq = 0;
            if (PlayerEntered != null) PlayerEntered(s.Id);
            if (!Sim.GrowthOn) return;
            Sim.SetOwned(e, s.Owned);   // 他的仓库（没交的是整张测试清单）
            Sim.Wear(e, s.Saved);       // 进场就穿上存着的那一身（没有成长线的规则集里只用得上它的主武器：Unit）
            if (s.Owned == null) return;   // 没交自己那份的（测试、代打）：仓库里是整张清单，没有“他有没有”这回事
            foreach (string text in Sim.FitWornToOwned(e)) GearMoved(s, text, 1);
            var worn = Sim.Worn[Sim.SlotOf[e]];
            if (worn.ToString() == s.Saved.ToString()) return;
            s.Saved = worn; s.Unit = Sim.E[e].Unit;   // 存着的那一身里有他已经没有的：照脱掉以后的存
            if (LoadoutChanged != null) LoadoutChanged(s.Id, worn.ToString());
        }

        /// <summary>
        /// 装备的回执，走可靠通道：换装的结果与原因、此刻穿着的整身装备（没穿过为空）；withInventory 时带上仓库清单（入场时发一次）。
        /// </summary>
        void SendGear(Session s, WearResult result, string why, bool withInventory, double nowMs)
        {
            if (s.Entity < 0 || !Sim.GrowthOn) return;
            var w = new W(buf);
            w.U8(Proto.SGear); w.U8((int)result); w.Text(why ?? "");
            var worn = Sim.Worn[Sim.SlotOf[s.Entity]];
            w.Text(worn != null ? worn.ToString() : "");
            w.U8(withInventory ? 1 : 0);
            if (withInventory) { WriteBag(ref w, s); s.BagSerialSent = Sim.BagSerial[Sim.SlotOf[s.Entity]]; }
            SendTo(s, w.N, nowMs);
        }

        /// <summary>这名玩家背包里的装备：件数与各一段装备文本（有几件写几遍）。背包在模拟里（Simulation.Bag），这里只是把它写出去。</summary>
        void WriteBag(ref W w, Session s)
        {
            int q = Sim.SlotOf[s.Entity];
            GearCount bag = Sim.Bag[q], pack = Sim.Pack[q];
            string[] catalogue = Sim.Rules.Equip.Catalogue;
            w.U16(bag.Total + pack.Total);
            for (int k = 0; k < catalogue.Length; k++) for (int c = 0; c < bag[k] + pack[k]; c++) w.Str(catalogue[k]);
            // 背包用了几格、一共几格；背包里带着的装备（v130：按文本，有几件写几遍。它们也在上面那一串里；v132：每一件后面一个字节，1 是试验箱领的临时装备）
            w.U8(Sim.PackUsed(q)); w.U8(Sim.Rules.Equip.PackSlots);
            w.U8(pack.Total);
            for (int k = 0; k < pack.Length; k++) for (int c = 0; c < pack[k]; c++) { w.Str(catalogue[k]); w.U8(c < Sim.TrialTemp(q, k) ? 1 : 0); }
        }

        /// <summary>背包变了（扔了一件、捡了一件）：把新的背包发给他，走可靠通道。</summary>
        void SendBagIfChanged(Session s, double nowMs)
        {
            if (s.Entity < 0 || !Sim.GrowthOn) return;
            int serial = Sim.BagSerial[Sim.SlotOf[s.Entity]];
            if (serial == s.BagSerialSent) return;
            s.BagSerialSent = serial;
            var w = new W(buf);
            w.U8(Proto.SBag); WriteBag(ref w, s);
            SendTo(s, w.N, nowMs);
        }

        /// <summary>
        /// 握手的回复：u8 协议版本、u8 入场序号、u16 自己的实体（NoEntity 为观战）、u8 阵营（255 为无）、u32 服务器 tick、
        /// u16 实体总数（客户端按它分配）、规则集的身份（Proto.WriteRuleSet）。随后发地形。
        /// </summary>
        void SendWelcome(Session s, double nowMs)
        {
            // 这一局的关卡不是内置的（玩家搭的）：先把蓝图发过去，客户端登记了才认得规则集的名字（STN-R149；建筑上挂的是哪一关，客户端事先不知道）
            var level = Rules.SolidLevel == null ? null : SolidLevels.Registered(Rules.SolidLevel);
            if (level != null) SendPieces(Proto.SLevel, Encoding.UTF8.GetBytes(level.ToText()), nowMs, s);
            var w = new W(buf);
            w.U8(Proto.SWelcome); w.U8(Proto.Version); w.U8(s.Epoch & 255);
            w.U16(s.Entity >= 0 ? s.Entity : Proto.NoEntity);
            w.U8(s.Faction >= 0 ? s.Faction : 255);
            w.U32((uint)Sim.Tick);
            w.U16(Sim.Count);
            Proto.WriteRuleSet(ref w, Rules);
            SendTo(s, w.N, nowMs);
            SendTerrain(s, nowMs);
            for (int u = baseUnits; u < Rules.Units.Length; u++) if (Rules.Units[u].Form == 0) SendVehicleDef(s, u, nowMs);   // 这一局里已经造过的载具单位（中途进来的人也要有，ARC-R250）；全开那一种形态由客户端跟着加
            if (Rules.Pve.Build.Enabled ? Sim.FortLayout != null : fortSwapped) { SendFortLayout(nowMs, s); SendBuildPace(nowMs, s); }   // 这一局里已经当场建了东西（中途进来的人也要有，TPL-R15）
            SendFortPower(nowMs, s);  // 游历里的供电（STN-R119.2）
            SendAllLoose(s, nowMs);   // 产区里还没粘在地上的建筑（STN-R126.2）
            SendGearDefs(s, nowMs);   // 此刻地上有的清单之外的装备（中途进来的人也要认得）
            SendNames(s, nowMs);      // 在场玩家的昵称
            SendGear(s, WearResult.Ok, "", true, nowMs); // 入场的玩家：仓库清单与此刻穿着的装备
        }

        /// <summary>
        /// 地形，走可靠通道。由地貌生成的地形只发“是哪一张”与当前水位（Proto.WriteLandform），客户端自己生成；
        /// 其余的发位图：按 Proto.WriteTerrainChunk 分片（大场地一条消息装不下）。
        /// </summary>
        void SendTerrain(Session s, double nowMs)
        {
            if (Rules.LandformTerrain)
            {
                var lw = new W(buf);
                Proto.WriteLandform(ref lw, Rules, Sim.Terrain);
                SendTo(s, lw.N, nowMs);
                return;
            }
            if (terrainBits == null || terrainVersionSent != Sim.Terrain.Version) { terrainBits = Sim.Terrain.PackBits(); terrainVersionSent = Sim.Terrain.Version; }
            for (int at = 0; at < terrainBits.Length; )
            {
                var w = new W(buf);
                at += Proto.WriteTerrainChunk(ref w, Sim.TerrainIndex, Sim.Terrain.N, terrainBits, at);
                SendTo(s, w.N, nowMs);
            }
        }

        /// <summary>一种载具单位的蓝图（SVehicleDef），走可靠通道。</summary>
        void SendVehicleDef(Session s, int unit, double nowMs)
        {
            var w = new W(buf);
            w.U8(Proto.SVehicleDef); w.U16(unit); w.Text(Rules.Units[unit].Vehicle.ToText());
            SendTo(s, w.N, nowMs);
        }

        /// <summary>按编号取一辆玩家存过的载具的蓝图文本（服务器从它的存储里取；没有返回 null）。没设的宿主造不了载具。</summary>
        public Func<string, string> VehicleSource;
        int baseUnits;   // 开局时规则集里有几种单位；之后加的都是对局里造的载具

        void SendTo(Session s, int len, double nowMs) { SendTo(s, len, nowMs, false); }

        /// <summary>buf 里写好的这一条发给在场的每个人；only 不是 null 时只发给他（刚进来的人补发用同一段）。</summary>
        void SendAll(int len, double nowMs, Session only = null)
        {
            if (only != null) SendTo(only, len, nowMs);
            else for (int k = 0; k < sessionList.Count; k++) if (sessionList[k].Hello) SendTo(sessionList[k], len, nowMs);
        }

        void SendTo(Session s, int len, double nowMs, bool unreliable)
        {
            s.BytesDown += len;
            if (unreliable)
            {
                if (s.DownD.Enabled) s.DownD.Enqueue(buf, len, nowMs);
                else ((IUnreliableOutbox)s.Out).SendUnreliable(buf, len);
            }
            else if (s.Down.Enabled) s.Down.Enqueue(buf, len, nowMs);
            else s.Out.Send(buf, len);
        }

        static bool HasUnreliable(Session s) { var u = s.Out as IUnreliableOutbox; return u != null && u.UnreliableReady; }

        /// <summary>把到了时间的上行、下行数据放行。可以比 Tick 调得更密，放行时间更准。</summary>
        public void Pump(double nowMs)
        {
            byte[] d;
            for (int i = 0; i < sessionList.Count; i++)
            {
                var s = sessionList[i];
                while (s.Up.TryDequeue(nowMs, out d)) Handle(s, d, d.Length, nowMs);
                while (s.UpD.TryDequeue(nowMs, out d)) Handle(s, d, d.Length, nowMs);
                while (s.Down.TryDequeue(nowMs, out d)) s.Out.Send(d, d.Length);
                while (s.DownD.TryDequeue(nowMs, out d)) { var u = s.Out as IUnreliableOutbox; if (u != null && u.UnreliableReady) u.SendUnreliable(d, d.Length); }
            }
        }

        public void Tick(double nowMs)
        {
            long t0 = Stopwatch.GetTimestamp();
            ExpireParked(nowMs);
            Pump(nowMs);
            if (Rules.RematchAfterSec > 0f && Sim.Ended)
            {
                if (endedAtMs < 0) endedAtMs = nowMs;
                else if (nowMs - endedAtMs >= Rules.RematchAfterSec * 1000.0) Rematch(nowMs);
            }
            MaintainBots();
            long t1 = Stopwatch.GetTimestamp();
            for (int i = 0; i < controllers.Count; i++) controllers[i].Brain.Think(controllers[i].View, Sim);
            long t2 = Stopwatch.GetTimestamp();
            Sim.Step();   // tickEvents 里还有上一 tick 发完以后、这一步之前发生的（局外改供电计划 RestartPower、处理上行时发的）：跟这一步的一起发
            TrackGear(nowMs);
            TrackTrialKit(nowMs);
            SendBuildPace(nowMs);   // 在建的进度变了快慢（STN-R72）
            SendFortPower(nowMs);   // 游历里的供电变了（STN-R119.2）
            StepTrades(nowMs);      // 面对面交易：走远了、对方不在了就关掉
            StepAssembly(nowMs);    // 拼装台：拼着的人走开了就不拼了；蓝图试验场里的人挑一个看
            SendNamesIfChanged(nowMs); SendNotices(nowMs);   // 在场的人或昵称变了：整张昵称表重发（ArenaHost.Names.cs）
            CheckLandlordDrove();
            long t3 = Stopwatch.GetTimestamp();

            // 被移出的玩家（ARE-21）：通知并转为场边观战；可以立刻再进（ARE-32）
            for (int k = 0; k < tickEvents.Count; k++)
            {
                if (tickEvents[k].Type != MatchEventType.Removed || tickEvents[k].B == Simulation.RemovedToHall) continue;   // 空间站里被移出笼子的人还在站里，不断开
                int ent = tickEvents[k].A;
                for (int i = 0; i < sessionList.Count; i++)
                {
                    var s = sessionList[i];
                    if (s.Entity != ent) continue;
                    s.Entity = -1; s.Faction = -1;
                    var w = new W(buf); w.U8(Proto.SRemoved); w.U8(tickEvents[k].B);
                    SendTo(s, w.N, nowMs);
                }
                for (int i = controllers.Count - 1; i >= 0; i--) if (controllers[i].Seat == ent) controllers.RemoveAt(i);
            }

            bool terrainChanged = Sim.Terrain.Version != terrainVersion;
            terrainVersion = Sim.Terrain.Version;
            for (int i = 0; i < sessionList.Count; i++)
            {
                var s = sessionList[i];
                if (!s.Hello) continue;
                if (s.Entity >= 0) s.Faction = Sim.E[s.Entity].Faction;   // 空间站里进出八角笼会换阵营（STN-R15）：这名玩家看得见谁、指挥谁，都按他此刻的阵营
                if (terrainChanged) SendTerrain(s, nowMs);
                SendBagIfChanged(s, nowMs);
                SendFundsIfChanged(s, nowMs);
                SendGarageIfChanged(s, nowMs);
                if (Sim.Tick % Rules.SnapshotEveryTicks == 0)
                {
                    if (HasUnreliable(s))
                    {
                        // 状态走不可靠通道；事件不能丢，单独走可靠通道
                        var w = new W(buf); Proto.WriteSnapshot(ref w, Sim, s.Entity, s.Faction, null);
                        SendTo(s, w.N, nowMs, true);
                        w = new W(buf); w.U8(Proto.SEvents); w.U32((uint)Sim.Tick);
                        if (Proto.WriteEvents(ref w, tickEvents, s.Entity, Rules.ArenaSize) > 0) SendTo(s, w.N, nowMs, false);
                    }
                    else { var w = new W(buf); Proto.WriteSnapshot(ref w, Sim, s.Entity, s.Faction, tickEvents); SendTo(s, w.N, nowMs); }
                    s.Snapshots++;
                }
            }
            tickEvents.Clear();   // 发完了才清（Unity 第二十一次查看：局外改供电计划发的 PowerRestart 在下一步开头就被清掉，游历里看不到“重启中”）
            Pump(nowMs);
            TicksAi += t2 - t1; TicksSim += t3 - t2; TicksNet += (t1 - t0) + (Stopwatch.GetTimestamp() - t3);
        }

        /// <summary>陪练机器人轮流使用的单位：默认就是玩家可选的那几种（唯一的名单在 MatchRuleSet.PlayerUnits）。</summary>
        public int[] BotUnits = (int[])MatchRuleSet.PlayerUnits.Clone();

        void MaintainBots()
        {
            int humans = 0, sparring = 0;
            for (int i = 0; i < sessionList.Count; i++) if (sessionList[i].Entity >= 0) humans++;
            for (int i = 0; i < controllers.Count; i++) if (controllers[i].Seat >= 0) sparring++;
            if (Rules.Pve.Pvp) { MaintainPvpBots(); return; }   // 产区 PvP：双方按对手档案补齐，人数一样（ArenaHost.Pvp.cs）
            // 主动 PvE：陪练机器人是补位的，不算小队成员（PVE-63）。小队到齐、开战之后才补进来，否则它们先占了席位，对局在真人进场前就开战、真人反被拒之门外
            if (Rules.Pve.Active && Sim.Phase == PvePhase.None && humans < Rules.Pve.Party) return;
            // 空间站：陪练在公共大厅的八角笼里打（红蓝轮着进）；走出了笼子、被移出了，就回自己那一方再进（ARE-32）
            if (Rules.StationCage)
                for (int i = 0; i < controllers.Count; i++)
                {
                    int seat = controllers[i].Seat;
                    if (seat >= 0 && Sim.E[seat].Deployed && Sim.E[seat].Faction == StationLayout.Visitors) Sim.EnterCage(seat, controllers[i].View.Faction);
                }
            int want = Math.Min(WantedBots, Sim.SlotEntity.Length - humans);
            if (Rules.StationCage) want = Math.Min(want, StationLayout.CageSeats * 2);
            while (sparring < want)
            {
                int unit = BotUnits[sparring % BotUnits.Length];
                int e = Sim.JoinPlayer(-1, unit);
                if (e < 0) break;
                if (Sim.GrowthOn)
                {
                    // 代打队友：随机带一种副武器，防具穿它的一套（A 或 B 随机，4 件），项链是一条与主武器相符的特性项链（EQP-67、EQP-68）
                    var pick = new Rng(Rules.Seed * 31 + e * 7919 + 17);
                    int sec = pick.Range(0, (int)SecondaryKind.Station + 1);
                    Sim.Wear(e, Rules.Equip.BotOutfit(unit, sec, pick.Range(0, 2), pick.Range(0, 5), pick.Range(0, 20)));
                }
                Sim.MarkBot(e);
                int side = Sim.E[e].Faction;
                if (Rules.StationCage) { side = StationLayout.Red + sparring % 2; Sim.EnterCage(e, side); }
                controllers.Add(new Ctl { Seat = e, Brain = new BotIndividual(e, botDiff, 7919 * (e + 1) + Sim.Tick), View = new WorldView(Sim, side) });
                sparring++;
            }
        }
    }
}
