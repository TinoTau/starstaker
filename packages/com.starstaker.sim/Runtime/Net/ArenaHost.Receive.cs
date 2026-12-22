// 对局宿主：收客户端的消息（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：Receive、Handle、Reject、ValidSeat、Dispatch
using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace StarStaker.Sim.Net
{
    public sealed partial class ArenaHost
    {
        /// <summary>传输层收到客户端数据时调用。先进上行模拟器，到时间才交给模拟。</summary>
        public void Receive(int id, byte[] data, int len, double nowMs) { Receive(id, data, len, nowMs, false); }

        /// <summary>unreliable：这条数据是从不可靠通道来的（模拟网络条件时按丢包而不是卡顿处理）。</summary>
        public void Receive(int id, byte[] data, int len, double nowMs, bool unreliable)
        {
            var s = GetSession(id);
            if (s == null) return; // 连接刚断开，它的数据还在路上
            s.BytesUp += len;
            // 握手不经过模拟器：网络档位就是握手里指定的
            var em = unreliable ? s.UpD : s.Up;
            if ((len > 0 && data[0] == Proto.CHello) || !em.Enabled) Handle(s, data, len, nowMs);
            else em.Enqueue(data, len, nowMs);
        }

        /// <summary>
        /// 处理一条客户端消息。客户端发来的东西不可信：不合协议的消息记一笔（BadMessages、LastBadMessage）后丢弃，
        /// 握手与入场请求另外回一条 SReject 说明原因，这样对方不会一直空等。别的异常是服务器自己的错，照常往上抛。
        /// </summary>
        readonly int[] orderIds = new int[256];

        void Handle(Session s, byte[] data, int len, double nowMs)
        {
            try { Dispatch(s, data, len, nowMs); }
            catch (ProtocolException e)
            {
                BadMessages++;
                LastBadMessage = "session " + s.Id + " (" + s.Name + "): " + e.Message;
                if (len > 0 && (data[0] == Proto.CHello || data[0] == Proto.CJoin)) Reject(s, Proto.RejectMalformed, nowMs);
            }
        }

        void Reject(Session s, int reason, double nowMs)
        {
            var w = new W(buf); w.U8(Proto.SReject); w.U8(reason); w.U8(Proto.Version);
            SendTo(s, w.N, nowMs);
        }

        /// <summary>入场请求里的阵营与单位是否有效；无效时回 SReject 并返回 false。不替客户端改成别的值。</summary>
        bool ValidSeat(Session s, int side, bool spectatorAllowed, double nowMs)
        {
            bool sideOk = side == Proto.SideAuto || side < Rules.Factions.Length || (spectatorAllowed && side == Proto.SideSpectator);
            if (!sideOk) { Reject(s, Proto.RejectSide, nowMs); return false; }
            return true;
        }

        void Dispatch(Session s, byte[] data, int len, double nowMs)
        {
            var r = new R(data, 0, len);
            int type = r.U8();
            switch (type)
            {
                case Proto.CHello:
                {
                    // 开头两个字节（类型、版本）的位置不随版本变：版本不符时不往下读，直接告诉对方
                    int ver = r.U8();
                    if (ver != Proto.Version) { Reject(s, Proto.RejectVersion, nowMs); return; }
                    // v42：消息里不带机体与副武器——身上的装备是服务器按玩家存着的那一身（SetSavedLoadout）
                    int side = r.U8(), tier = r.U8();
                    string name = r.Str();
                    r.Done();
                    if (s.Hello) throw new ProtocolException("second hello on one connection");
                    if (tier != Proto.TierNone && tier >= NetTier.All.Length) throw new ProtocolException("hello names network tier " + tier + "; there are " + NetTier.All.Length);
                    if (!ValidSeat(s, side, true, nowMs)) return;
                    bool resume = side != Proto.SideSpectator && s.Key != null && parked.ContainsKey(s.Key);   // 从建筑的内部世界回来：接回停放着的身体，不算新进场
                    if (side != Proto.SideSpectator && !resume && Sim.JoinClosed) { Reject(s, Proto.RejectInProgress, nowMs); return; }
                    s.Name = name;
                    if (tier != Proto.TierNone) { s.Up.Configure(NetTier.All[tier]); s.Down.Configure(NetTier.All[tier]); s.UpD.Configure(NetTier.All[tier]); s.DownD.Configure(NetTier.All[tier]); }
                    s.Hello = true;
                    if (resume) Resume(s);
                    else if (side != Proto.SideSpectator) Join(s, side == Proto.SideAuto ? -1 : side);
                    SendWelcome(s, nowMs);
                    break;
                }
                case Proto.CInput:
                {
                    // 一个包里带最近的若干条输入（旧的在前）。可靠通道上只带一条；不可靠通道上带多条，丢了的包由后面的包补上
                    int epoch = r.U8();
                    uint ct = r.U32(), lastSeq = r.U32();
                    int count = r.U8();
                    if (count < 1 || count > 16) throw new ProtocolException("input message carries " + count + " inputs; allowed 1 to 16");
                    // 不在场，或者是上一次入场时还在路上的输入：正常情况，丢弃
                    if (s.Entity < 0 || epoch != (s.Epoch & 255)) return;
                    int tickMs = 1000 / Rules.TickHz;
                    for (int k = 0; k < count; k++)
                    {
                        float view = r.F32();
                        if (float.IsNaN(view)) throw new ProtocolException("input message carries a NaN view tick");
                        var c = new InputCmd { MoveX = (sbyte)r.U8(), MoveZ = (sbyte)r.U8(), Aim = (ushort)r.U16(), Buttons = (byte)r.U8() };
                        c.Lunge = (byte)r.U8(); c.MoveY = (sbyte)r.U8(); c.Pitch = (sbyte)r.U8(); c.LungePitch = (sbyte)r.U8();
                        uint seq = lastSeq - (uint)(count - 1 - k);
                        if (seq <= s.LastInSeq || seq > lastSeq) continue; // 已经收过
                        s.LastInSeq = seq;
                        Sim.SubmitInput(s.Entity, c, seq, ct - (uint)((count - 1 - k) * tickMs), view);
                    }
                    r.Done();
                    break;
                }
                case Proto.CPing:
                {
                    uint t = r.U32();
                    r.Done();
                    var w = new W(buf); w.U8(Proto.SPong); w.U32(t); w.U32((uint)Sim.Tick);
                    SendTo(s, w.N, nowMs);
                    break;
                }
                case Proto.CLeave:
                    r.Done();
                    if (s.Entity >= 0) { LeaveMatch(s.Key, s.Entity); s.Entity = -1; s.Faction = -1; }   // 和断开同一条离开的路：带走背包、记下这一局花的（审查 S1）
                    break;
                case Proto.CJoin:
                {
                    int side = r.U8();
                    r.Done();
                    if (!s.Hello) throw new ProtocolException("join before hello");
                    if (s.Entity >= 0) return; // 已经在场（例如连点了两次）
                    if (!ValidSeat(s, side, false, nowMs)) return;
                    if (Sim.JoinClosed) { Reject(s, Proto.RejectInProgress, nowMs); return; }
                    Join(s, side == Proto.SideAuto ? -1 : side);
                    SendWelcome(s, nowMs);
                    break;
                }
                case Proto.CBeacon:
                {
                    float x = r.F32(), z = r.F32();
                    r.Done();
                    if (float.IsNaN(x) || float.IsNaN(z)) throw new ProtocolException("beacon message carries a NaN position");
                    if (s.Entity < 0) return; // 不在场：正常情况（刚被移出），丢弃
                    var at = new Vec2(x, z);
                    Sim.SubmitDeployPod(s.Faction, at, at); // PvE 里这条指令是放信标；位置合不合法由模拟判，不合法时发 PodRefused 事件
                    break;
                }
                case Proto.CRobotOrder:
                {
                    // 机器人的五种指令（GDD-06-R012.1）和四种阵型（STN-R97.2，Formations.cs：目标是队长）。己方参战玩家都能下（R012.2），以服务器最后收到的为准；机器人是不是己方的由模拟判
                    int kind = r.U8(), count = r.U8();
                    for (int k = 0; k < count; k++) orderIds[k] = r.U16();
                    float x = r.F32(), z = r.F32(); int target = r.U16() - 1;
                    r.Done();
                    if (kind > (int)RobotOrderKind.Ring) throw new ProtocolException("robot order kind " + kind + " does not exist");
                    if (float.IsNaN(x) || float.IsNaN(z)) throw new ProtocolException("robot order carries a NaN position");
                    if (s.Entity < 0) return;
                    var at = new Vec2(x, z);
                    if (count == 0) Sim.SubmitPlayerRobotOrder(s.Faction, -1, (RobotOrderKind)kind, at, target);
                    else for (int k = 0; k < count; k++) Sim.SubmitPlayerRobotOrder(s.Faction, orderIds[k], (RobotOrderKind)kind, at, target);
                    break;
                }
                case Proto.CBuild: ReceiveBuild(s, ref r, nowMs); break;
                case Proto.CTrade: ReceiveTrade(s, ref r, nowMs); break;
                case Proto.CAssembly: ReceiveAssembly(s, ref r, nowMs); break;
                case Proto.CBuildVehicle:
                {
                    // 对局里造载具（ARC-R250）：按编号向宿主要蓝图（服务器存的，VehicleSource），加成这一局的一个单位（新的就把蓝图发给所有人），再让模拟去造；
                    string id = r.Text();
                    r.Done();
                    if (s.Entity < 0) return;
                    string text = VehicleSource != null ? VehicleSource(id) : null;
                    int unit = -1;
                    // 能造的人才往这一局里加单位、发给所有人；一局里蓝图的种数也有上限（代码审查 2026-12-14 A3）
                    if (text != null && Sim.MayBuildVehicles(s.Entity)) unit = VehicleUnitFor(Blueprint.Parse(text), nowMs);   // 种数到上限是 -1（ArenaHost.Assembly.cs）
                    Sim.SubmitBuildVehicle(s.Entity, unit);   // 没有这辆（unit -1）也交给模拟：它发“造不了”的事件
                    break;
                }
                case Proto.CWear:
                {
                    // 换装（GDD-05-R008）：客户端发来想穿成的整身装备。每一件都得在这名玩家的仓库里；位置、冷却、合不合规由模拟判。结果用 SGear 回给他
                    string text = r.Text();
                    r.Done();
                    if (s.Entity < 0) return;
                    if (!Sim.GrowthOn) { SendGear(s, WearResult.NotInMatch, "this match has no equipment", false, nowMs); return; }
                    Loadout lo;
                    try { lo = Loadout.Parse(text); }
                    catch (ArgumentException ex) { SendGear(s, WearResult.Invalid, ex.Message, false, nowMs); return; }
                    string missing = null;
                    foreach (string item in lo.ItemTexts()) if (!Sim.Owns(s.Entity, item)) { missing = item; break; }
                    if (missing != null) { SendGear(s, WearResult.NotOwned, "you do not own " + missing, false, nowMs); return; }
                    string why;
                    var result = Sim.TryWear(s.Entity, lo, out why);
                    if (result == WearResult.Ok)
                    {
                        // 换成了：这一身就是他存着的那一身，下一次对局直接用（EQP-69）。身上有试验箱领的临时装备时不存：那不是他的（TPL-R156）
                        if (!Sim.WearsTrialGear(s.Entity))
                        {
                            s.Saved = Sim.Worn[Sim.SlotOf[s.Entity]]; s.Unit = Sim.E[s.Entity].Unit;
                            if (LoadoutChanged != null) LoadoutChanged(s.Id, s.Saved.ToString());
                        }
                    }
                    SendGear(s, result, why, false, nowMs);
                    break;
                }
                case Proto.CDropElement:
                {
                    int dim = r.U8();
                    r.Done();
                    if (dim >= Rog.Dims) throw new ProtocolException("drop-element message names dimension " + dim + "; allowed 0 to " + (Rog.Dims - 1));
                    if (s.Entity < 0) return;
                    Sim.SubmitDropElement(s.Entity, dim);
                    break;
                }
                case Proto.CSpawn:
                {
                    int point = r.U8();
                    r.Done();
                    if (s.Entity < 0) return;
                    Sim.SubmitSpawnChoice(s.Entity, point);   // 序号合不合法由模拟判（不是己方有的就不理）
                    break;
                }
                case Proto.CInteract:
                {
                    r.Done();
                    if (s.Entity >= 0) Sim.SubmitInteract(s.Entity);
                    break;
                }
                case Proto.CColumnChoice:
                {
                    int choice = r.U8();
                    r.Done();
                    if (s.Entity >= 0) Sim.SubmitColumnChoice(s.Entity, choice);   // 算不算数由模拟判（没在等他选就不理）
                    break;
                }
                case Proto.CBag:
                {
                    int what = r.U8();
                    if (what > 3) throw new ProtocolException("bag message names kind " + what + "; allowed 0 (drop gear), 1 (drop material), 2 (take into the pack), 3 (put back in the storage)");
                    if (what == 1)
                    {
                        int material = r.U16();
                        r.Done();
                        if (s.Entity < 0 || !Sim.GrowthOn) return;
                        if (material >= Sim.Rules.Materials.Length) throw new ProtocolException("drop message names material " + material + "; there are " + Sim.Rules.Materials.Length);
                        Sim.SubmitDropMaterial(s.Entity, material);
                        break;
                    }
                    string gear = r.Str();
                    r.Done();
                    if (s.Entity < 0 || !Sim.GrowthOn) return;
                    int item = Sim.Rules.Equip.CatalogueIndex(gear);   // 不在这一局的装备表里：他没有这一件，不理（有没有、扔不扔得了由模拟判）
                    if (item < 0) return;
                    if (what == 0) Sim.SubmitDropGear(s.Entity, item); else Sim.SubmitMoveGear(s.Entity, item, what == 2);
                    break;
                }
                case Proto.CUseElement:
                {
                    int dim = r.U8(), on = r.U8();
                    r.Done();
                    if (dim >= Rog.Dims || on > 1) throw new ProtocolException("use-element message names dimension " + dim + " and target " + on + "; allowed 0 to " + (Rog.Dims - 1) + " and 0 or 1");
                    if (s.Entity < 0) return; // 不在场：正常情况，丢弃
                    Sim.SubmitUseElement(s.Entity, dim, on == 1); // 带没带着、满没满级由模拟判
                    break;
                }
                default:
                    throw new ProtocolException("unknown message type " + type + " (" + len + " bytes)");
            }
        }
    }
}
