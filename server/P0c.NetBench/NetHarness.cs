// 虚拟时间里的联网测试台：一个 ArenaHost 加若干个客户端，全部在同一个线程里按毫秒推进。
// 客户端用的是真实的 ClientCore（预测、插值、统计），网络条件由服务器端的 LinkEmulator 施加。
// 因为时间是虚拟的，结果完全可重复，也不受运行机器快慢的影响。
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using StarStaker.Sim.Net;

namespace StarStaker.NetBench
{
    /// <summary>只根据“屏幕上看到的东西”操作的模拟玩家。</summary>
    public sealed class ScreenBot
    {
        public static float JumpChance = 0.02f; // 每 tick 起跳的概率；0 为不跳
        public float RoamSpread = 10f;          // 没有目标时在场地中心周围这么大的范围里游走（米）。产区里调大，让模拟玩家翻山、涉水、跌下悬崖
        static readonly BotDifficulty ComboTuning = new BotDifficulty(); // 连招的打法参数与服务器上的机器人玩家相同
        public readonly ClientCore Core = new ClientCore();
        readonly Rng rng;
        readonly List<RemoteProjectile> projs = new List<RemoteProjectile>();
        Vec2 roam; int strafe = 1; double nextStrafe;
        public double NextTickAt;
        public bool DodgeOnSight = true;

        public ScreenBot(int seed) { rng = new Rng(seed); }

        /// <summary>没有目标时绕着哪里游走：场地中心；PvE 对局里是己方的信标（堡垒旁，机器人落在那里）。</summary>
        static Vec2 RoamCentre(ClientCore c) { return c.Pve.Seen ? c.Pve.Beacon : new Vec2(c.Rules.ArenaSize * 0.5f, c.Rules.ArenaSize * 0.5f); }

        public void Think(double now, out Vec2 move, out float aim, out byte buttons)
        {
            var c = Core;
            move = new Vec2(0, 0); aim = c.Predicted.Facing; buttons = 0;
            if (!c.Alive || c.Entity < 0) return;
            var def = c.Rules.Units[c.Unit];
            var w = c.Rules.Weapons[def.Weapon];
            Vec2 me = c.Predicted.Pos;
            // 在指挥室里（刚出生、刚复活，ARC-R350）：先从大门走出去
            int indoors = c.Terrain != null ? c.Terrain.FortRoomAt(c.Predicted.Room, me) : -1;   // 在哪一间设施的室内（刚出生、刚复活是指挥室）
            if (indoors >= 0) { move = (c.Terrain.FortRooms[indoors].DoorOut - me).Normalized; return; }
            int best = -1; float bd = float.MaxValue; RemoteEntity be = default(RemoteEntity);
            for (int id = 0; id < c.EntityCount; id++)
            {
                RemoteEntity e;
                if (id == c.Entity || !c.GetRemote(id, now, out e) || !e.Alive || e.Hidden || e.Room != c.Predicted.Room || !c.Rules.IsHostile(c.Faction, e.Faction)) continue;
                float d = c.OwnShape.Delta(me, e.Pos).LenSq;
                if (d < bd) { bd = d; best = id; be = e; }
            }
            if (now >= nextStrafe) { strafe = -strafe; nextStrafe = now + rng.Range(600f, 1800f); }
            if (best >= 0)
            {
                Vec2 to = c.OwnShape.Delta(me, be.Pos); float d = to.Len; Vec2 dir = to.Normalized;
                aim = (float)Math.Atan2(to.Z, to.X);
                bool los = c.Terrain.Los(c.Predicted.Room, me, be.Pos);
                Vec2 side = new Vec2(-dir.Z, dir.X) * strafe;
                if (d > w.Range * 0.7f || !los) move = dir + side * 0.3f;
                else if (w.ProjectileSpeed > 0f && d < w.Range * 0.35f) move = dir * -1f + side * 0.6f;
                else move = side;
                if (w.Momentum)
                    buttons |= ComboAi.Pick(ComboTuning, w, c.Predicted.LastAct, c.Predicted.Momentum, c.Predicted.DodgeCd, c.Predicted.ChargeTicks, d,
                                            w.Range + (w.LungeMax > 0f && c.Predicted.LungeCd == 0 ? w.LungeMax : 0f), los, c.Rules.TickHz, rng.Next01());
                else if (d <= w.Range + (w.LungeMax > 0f && c.Predicted.LungeCd == 0 ? w.LungeMax : 0.5f) && los)
                    buttons |= (w.HeatMax > 0 && c.Predicted.Heat >= w.HeatMax) || (w.HeatMax == 0 && rng.Next01() < 0.25f) ? InputCmd.Heavy : InputCmd.Light;
            }
            else
            {
                if (roam.LenSq == 0 || c.OwnShape.Delta(me, roam).LenSq < 9f || rng.Next01() < 0.004f)
                    roam = c.OwnShape.Sphere ? new Vec2(rng.Range(0f, c.OwnShape.Chart), rng.Range(0f, c.OwnShape.Chart))
                         : c.OwnShape.Shell ? new Vec2(rng.Range(0f, c.OwnShape.Circ), 2f + rng.Range(0f, c.OwnShape.Width - 4f))
                                         : RoamCentre(c) + new Vec2(rng.Range(-RoamSpread, RoamSpread), rng.Range(-RoamSpread, RoamSpread));
                move = c.OwnShape.Delta(me, roam).Normalized;
                aim = (float)Math.Atan2(move.Z, move.X);
            }
            // 时不时跳一下（包括跳上掩体）：检验纵向移动的预测
            if (JumpChance > 0f && rng.Next01() < JumpChance) buttons |= InputCmd.Jump;
            // 看到敌方弹道逼近就闪避：这正是玩家的做法，也是闪避判定最容易出现分歧的地方
            if (DodgeOnSight && c.Predicted.DodgeCd == 0)
            {
                c.GetProjectiles(now, projs);
                for (int i = 0; i < projs.Count; i++)
                {
                    RemoteEntity owner;
                    if (projs[i].Owner == c.Entity || !c.GetRemote(projs[i].Owner, now, out owner) || owner.Faction == c.Faction) continue;
                    Vec2 rel = me - projs[i].Pos;
                    var pd = new Vec2((float)Math.Cos(projs[i].Angle), (float)Math.Sin(projs[i].Angle));
                    float along = Vec2.Dot(rel, pd);
                    if (along < 0f || along > 5f) continue;
                    Vec2 perp = rel - pd * along;
                    if (perp.LenSq < 0.8f * 0.8f) { buttons |= InputCmd.Dodge; break; }
                }
            }
        }
    }

    public sealed class TierResult
    {
        public string Tier; public float RttMs, Loss; public int Clients; public double Seconds;
        public double CorrectionsPerMin, LargeCorrectionsPerMin, CorrectionMeanCm, CorrectionMaxCm;
        public double RttP50, RttP95, RttMax;
        public double SnapGapP95, SnapGapP99, SnapGapMax;
        public double StarvedPct;
        public double ShotDodgedPct, ShotBlockedPct, ShotGonePct;
        public int Shots; public double ShotDisputePct, ShotClientOnlyPct, ShotServerOnlyPct;
        public int Incoming; public double DodgeAgreePct, DodgeDisagreePct, IncomingUnseenPct, IncomingPhantomPct;
        public double KbpsDown, KbpsUp;
        public int Kills, Underruns, Catchups, Stalls, Dropped;
        public int KillsRifle, KillsSword, DeathsRifle, DeathsSword; // 按持有武器统计
        public int KillsLaser, KillsGrenade, DeathsLaser, DeathsGrenade;
        // 产区：模拟玩家实际走过了什么地形（确认这一档真的检验了坡、水、坠落的预测，而不是在平地上站着）
        public float MinY = float.MaxValue, MaxY = float.MinValue; // 各客户端预测的脚底高度的范围
        public PvePhase Outcome; public double MatchSeconds; public int NativeKills, FortBuildingsLost, PartsBroken, PartsSevered; // PvE 对局（开了的话）到测试结束时的状态
        public int WadeTicks, AirTicks, Deaths;                    // 涉水、离地的客户端 tick 数；死亡次数（产区里没有怪物时就是摔死）
    }

    public static class NetHarness
    {
        sealed class Pipe : IUnreliableOutbox
        {
            public ClientCore Core; public double Now; public bool Datagram;
            public void Send(byte[] data, int len) { Core.OnMessage(data, len, Now); }
            public bool UnreliableReady { get { return Datagram; } }
            public void SendUnreliable(byte[] data, int len) { Core.OnMessage(data, len, Now); }
        }

        /// <summary>只计字节的出口：字节数由宿主记在 Session.BytesDown 里，这里什么都不用做。</summary>
        sealed class Sink : IOutbox { public void Send(byte[] data, int len) { } }

        /// <summary>
        /// 给一场对局的每个玩家席位接一个连接，再接 spectators 个观战连接，全部经真实的握手入场，然后给入场的角色配上机器人玩家。
        /// 压测工具量带宽、测试检查整场对局，用的都是它：连接收到的就是真实客户端会收到的字节。返回各连接（玩家在前，观战在后）。
        /// 规则集必须是“席位开局为空、玩家随时加入”的（DynamicJoin）。
        /// </summary>
        public static List<Session> SeatEveryone(ArenaHost host, int spectators)
        {
            var rules = host.Rules;
            if (!rules.DynamicJoin) throw new InvalidOperationException("SeatEveryone needs a rule set with DynamicJoin: in '" + rules.Name + "' every seat is already taken at start, so nobody can join");
            var sessions = new List<Session>();
            var hello = new ClientCore(); var buf = new byte[64]; var sink = new Sink();
            for (int f = 0; f < rules.Factions.Length; f++)
                for (int p = 0; p < rules.Factions[f].Players; p++)
                {
                    int id = host.Connect(sink);
                    host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(rules.InitialPlayerUnits[p % rules.InitialPlayerUnits.Length]));
                    host.Receive(id, buf, hello.WriteHello(buf, f, Proto.TierNone, "seat" + sessions.Count), 0);
                    var s = host.GetSession(id);
                    if (s.Entity < 0) throw new InvalidOperationException("seat " + p + " of faction " + f + " could not join '" + rules.Name + "'");
                    sessions.Add(s);
                }
            for (int k = 0; k < spectators; k++)
            {
                int id = host.Connect(sink);
                host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(rules.InitialPlayerUnits[0]));
                host.Receive(id, buf, hello.WriteHello(buf, Proto.SideSpectator, Proto.TierNone, "watch" + k), 0);
                sessions.Add(host.GetSession(id));
            }
            host.FillWithBots(new BotDifficulty());
            return sessions;
        }

        /// <summary>tier 为 -1 表示不加任何网络条件。</summary>
        public static bool Shell; // 在壳中斗场地里跑
        public static bool Planet; // 在迷你星球上跑
        public static int[] Units = (int[])MatchRuleSet.PlayerUnits.Clone();

        public static TierResult Run(int tier, int clients, double seconds, int seed, int interpDelayMs = 66, float lagCompMs = -1f, bool datagram = false, bool projLead = true)
        {
            // 默认：空间站公共大厅的八角笼，基线条件——不穿装备、肉鸽 0 级（STN-R27；开关走 MatchParams 的 Tuning，客户端照样重建得出这份规则）
            var rules = Planet ? MatchRuleSet.PlanetArena() : Shell ? MatchRuleSet.SphereArena()
                : MatchRuleSet.Create(StationLayout.Name, new MatchParams { Seed = seed, DynamicJoin = true, LagCompMaxMs = MatchRuleSet.Station().LagCompMaxMs, Tuning = new[] { "StationCageBare=true" } });
            // 只改因局而变的量（MatchParams）：客户端按名字和这些量重建规则集。lagCompMs < 0：用规则集的默认值
            rules.Seed = seed;
            if (lagCompMs >= 0f) rules.LagCompMaxMs = lagCompMs;
            return Run(rules, tier, clients, seconds, seed, interpDelayMs, datagram, projLead);
        }

        /// <summary>在给定的规则集上跑（产区用它：规则集由 MatchRuleSet.Create 带着地貌与种子造出）。客户端轮流进各个阵营。</summary>
        public static TierResult Run(MatchRuleSet rules, int tier, int clients, double seconds, int seed, int interpDelayMs = 66, bool datagram = false, bool projLead = true, float roamSpread = 10f)
        {
            var host = new ArenaHost(rules, 0);
            var bots = new ScreenBot[clients];
            var pipes = new Pipe[clients];
            var ids = new int[clients];
            var buf = new byte[256];
            double dt = 1000.0 / rules.TickHz;
            var rng = new Rng(seed * 977 + 13);
            for (int i = 0; i < clients; i++)
            {
                bots[i] = new ScreenBot(seed * 131 + i) { RoamSpread = roamSpread };
                bots[i].Core.InterpDelayMs = interpDelayMs;
                bots[i].Core.ProjectileLead = projLead;
                pipes[i] = new Pipe { Core = bots[i].Core, Datagram = datagram };
                bots[i].Core.Unreliable = datagram;
                ids[i] = host.Connect(pipes[i]);
                host.SetSavedLoadout(ids[i], rules.Equip.WeaponItem(Units[i % Units.Length]));
                // 空间站：进站都是访客（不选边），再把它直接放进公共大厅的八角笼里，红蓝轮着来——压测量的是笼子里的对打
                bool cage = rules.StationCage;
                int n = bots[i].Core.WriteHello(buf, cage ? Proto.SideAuto : i % rules.Factions.Length, tier < 0 ? Proto.TierNone : tier, "bot" + i);
                host.Receive(ids[i], buf, n, 0);
                if (cage && host.GetSession(ids[i]).Entity >= 0) host.Sim.EnterCage(host.GetSession(ids[i]).Entity, StationLayout.Red + i % 2);
                bots[i].NextTickAt = rng.Range(0f, (float)dt); // 各客户端的 tick 相位互不相同
            }

            var r = new TierResult { Clients = clients, Seconds = seconds };
            double nextServer = dt;
            double end = seconds * 1000.0;
            for (double now = 0; now < end; now += 1.0)
            {
                for (int i = 0; i < clients; i++) pipes[i].Now = now;
                host.Pump(now);
                if (now >= nextServer) { host.Tick(now); nextServer += dt; }
                for (int i = 0; i < clients; i++)
                {
                    var b = bots[i];
                    if (now < b.NextTickAt) continue;
                    b.NextTickAt += dt;
                    var c = b.Core;
                    if (c.Entity < 0 && c.Welcomed && c.RemovedReason != 0)
                    {
                        // 被移出后立刻再进（ARE-32）
                        int jn = c.WriteJoin(buf, i % rules.Factions.Length);
                        host.Receive(ids[i], buf, jn, now);
                        continue;
                    }
                    Vec2 mv; float aim; byte btn;
                    b.Think(now, out mv, out aim, out btn);
                    // 空间站：走出了笼子、被移出了笼子的，自己朝自己那一方的门走回去（ARE-32 可以立刻再进）。不把它瞬移回去：瞬移会被记成一次大校正，那不是网络的问题
                    if (rules.StationCage && c.Entity >= 0 && c.Alive && c.Faction == StationLayout.Visitors)
                    {
                        Vec2 home = rules.Factions[StationLayout.Red + i % 2].Spawn, d = home - c.Predicted.Pos;
                        float len = d.Len; mv = len > 0.01f ? d * (1f / len) : new Vec2(0f, 0f); btn = 0;
                    }
                    int n = c.Tick(now, mv, aim, btn, buf);
                    if (n > 0) host.Receive(ids[i], buf, n, now, datagram);
                    c.SampleRender(now, dt);
                    c.Events.Clear();
                    if (c.Entity >= 0 && c.Alive && c.Terrain != null)
                    {
                        float y = c.Predicted.Y;
                        if (y < r.MinY) r.MinY = y;
                        if (y > r.MaxY) r.MaxY = y;
                        if (c.Terrain.WaterLevel - y > c.Rules.ShallowWaterDepth) r.WadeTicks++;
                        if (y > c.Terrain.Ground(c.Predicted.Room, c.Predicted.Pos.X, c.Predicted.Pos.Z, c.Rules.Units[c.Unit].Radius, y) + PlayerMotor.GroundEps) r.AirTicks++;
                    }
                }
            }

            r.Tier = tier < 0 ? "T0-none" : NetTier.All[tier].Name;
            if (tier >= 0) { r.RttMs = NetTier.All[tier].RttMs; r.Loss = NetTier.All[tier].Loss; }
            var rtt = new List<float>(); var gap = new List<float>();
            double corr = 0, large = 0, csum = 0, cmax = 0, samples = 0, starved = 0;
            int dodged = 0, blocked = 0, gone = 0; int agree = 0, conly = 0, sonly = 0, ia = 0, idis = 0, iun = 0, iph = 0;
            long down = 0, up = 0;
            for (int i = 0; i < clients; i++)
            {
                var m = bots[i].Core.M;
                corr += m.Corrections; large += m.LargeCorrections; csum += m.CorrectionSum; cmax = Math.Max(cmax, m.CorrectionMax);
                rtt.AddRange(m.RttMs); gap.AddRange(m.SnapGapMs);
                samples += m.RenderSamples; starved += m.RenderStarved;
                dodged += m.ShotDodged; blocked += m.ShotBlocked; gone += m.ShotGone;
                r.Shots += m.Shots; agree += m.ShotAgree; conly += m.ShotClientOnly; sonly += m.ShotServerOnly;
                ia += m.IncomingAgree; idis += m.IncomingDisagree; iun += m.IncomingUnseen; iph += m.IncomingPhantom;
                r.Kills += m.Kills; r.Deaths += m.Deaths;
                if (bots[i].Core.Unit == MatchRuleSet.UnitRifle) { r.KillsRifle += m.Kills; r.DeathsRifle += m.Deaths; }
                else if (bots[i].Core.Unit == MatchRuleSet.UnitLaser) { r.KillsLaser += m.Kills; r.DeathsLaser += m.Deaths; }
                else if (bots[i].Core.Unit == MatchRuleSet.UnitGrenade) { r.KillsGrenade += m.Kills; r.DeathsGrenade += m.Deaths; }
                else { r.KillsSword += m.Kills; r.DeathsSword += m.Deaths; }
                var s = host.GetSession(ids[i]);
                down += s.BytesDown; up += s.BytesUp; r.Stalls += s.Up.Stalls + s.Down.Stalls; r.Dropped += s.UpD.Dropped + s.DownD.Dropped;
            }
            for (int q = 0; q < host.Sim.SlotEntity.Length; q++) { r.Underruns += host.Sim.InputUnderruns[q]; r.Catchups += host.Sim.InputCatchups[q]; }
            double minutes = seconds / 60.0 * clients;
            r.CorrectionsPerMin = corr / minutes; r.LargeCorrectionsPerMin = large / minutes;
            r.CorrectionMeanCm = corr > 0 ? csum / corr * 100.0 : 0; r.CorrectionMaxCm = cmax * 100.0;
            r.RttP50 = NetMetrics.Pct(rtt, 0.5); r.RttP95 = NetMetrics.Pct(rtt, 0.95); r.RttMax = NetMetrics.Pct(rtt, 1.0);
            r.SnapGapP95 = NetMetrics.Pct(gap, 0.95); r.SnapGapP99 = NetMetrics.Pct(gap, 0.99); r.SnapGapMax = NetMetrics.Pct(gap, 1.0);
            r.StarvedPct = samples > 0 ? 100.0 * starved / samples : 0;
            int contact = agree + conly + sonly;
            r.ShotDisputePct = contact > 0 ? 100.0 * (conly + sonly) / contact : 0;
            r.ShotClientOnlyPct = contact > 0 ? 100.0 * conly / contact : 0;
            r.ShotServerOnlyPct = contact > 0 ? 100.0 * sonly / contact : 0;
            if (contact > 0) { r.ShotDodgedPct = 100.0 * dodged / contact; r.ShotBlockedPct = 100.0 * blocked / contact; r.ShotGonePct = 100.0 * gone / contact; }
            r.Incoming = ia + idis + iun + iph;
            if (r.Incoming > 0)
            {
                r.DodgeAgreePct = 100.0 * ia / r.Incoming; r.DodgeDisagreePct = 100.0 * idis / r.Incoming;
                r.IncomingUnseenPct = 100.0 * iun / r.Incoming; r.IncomingPhantomPct = 100.0 * iph / r.Incoming;
            }
            r.Outcome = host.Sim.Phase; r.MatchSeconds = host.Sim.MatchTick / (double)rules.TickHz;
            r.NativeKills = host.Sim.NativeKills; r.FortBuildingsLost = host.Sim.FortBuildingsLost; r.PartsBroken = host.Sim.PartsBroken; r.PartsSevered = host.Sim.PartsSevered;
            r.KbpsDown = down * 8.0 / seconds / 1000.0 / clients; r.KbpsUp = up * 8.0 / seconds / 1000.0 / clients;
            return r;
        }
    }
}
