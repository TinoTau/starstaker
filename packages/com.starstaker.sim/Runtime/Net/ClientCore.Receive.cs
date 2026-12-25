// 客户端核心：接收（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：OnMessage、ReadTerrain、ReadLandform、ReadWelcome、ReadSnapshot、ReadEvents、Forget
using System;
using System.Collections.Generic;

namespace StarStaker.Sim.Net
{
    public sealed partial class ClientCore
    {
        // ------------------------------------------------------------------ 接收
        /// <summary>
        /// 收到服务器的一条消息。消息不合协议（太短、多出字节、编号越界、不认识的类型）时抛 ProtocolException，
        /// 说明是哪种消息、多长、错在哪；不截断、不跳过、不猜。
        /// </summary>
        public void OnMessage(byte[] data, int len, double nowMs)
        {
            var r = new R(data, 0, len);
            int type = r.U8();
            switch (type)
            {
                case Proto.SWelcome: ReadWelcome(ref r); r.Done(); break;
                case Proto.STerrain: ReadTerrain(ref r); r.Done(); break;
                case Proto.SLandform: ReadLandform(ref r); r.Done(); break;
                case Proto.SSnapshot: if (Welcomed) ReadSnapshot(ref r, nowMs); break; // 不可靠通道上的快照可能比握手先到：握手之前的丢弃
                case Proto.SRemoved: RemovedReason = r.U8(); r.Done(); Entity = -1; Faction = -1; break;
                case Proto.SGear:
                {
                    GearResult = (WearResult)r.U8(); GearReason = r.Text(); Worn = r.Text();
                    if (r.U8() != 0) ReadBag(ref r);
                    r.Done(); GearSeq++;
                    break;
                }
                case Proto.SFortLayout: ReadFortLayout(ref r); break;
                case Proto.SLevel: ReadLevel(ref r); break;
                case Proto.SBuild: ReadBuild(ref r); break;
                case Proto.SBuildPace: ReadBuildPace(ref r); break;
                case Proto.SFortPower: ReadFortPower(ref r); break;
                case Proto.STrade: ReadTrade(ref r); break;
                case Proto.SAssembly: ReadAssembly(ref r); break;
                case Proto.SLoose: ReadLoose(ref r); break;
                case Proto.SAssemblyHeld: ReadAssemblyHeld(ref r); break;
                case Proto.SFunds: ReadFunds(ref r); break;
                case Proto.SGarage: ReadGarage(ref r); break;
                case Proto.SVehicleDef:
                {
                    // 这一局多了一种载具单位（ARC-R250）：用和服务器同一个函数加，编号必须一样
                    int unit = r.U16(); string text = r.Text();
                    r.Done();
                    if (Rules == null) throw new ProtocolException("a vehicle arrived before the welcome");
                    int got = Rules.AddVehicleUnit(Blueprint.Parse(text));
                    if (got != unit) throw new ProtocolException("server added vehicle unit " + unit + ", this client made it unit " + got);
                    break;
                }
                case Proto.SNames:
                {
                    Names.Clear();
                    int n = r.U8();
                    for (int k = 0; k < n; k++) { int e = r.U16(); Names[e] = r.Str(); }
                    r.Done();
                    break;
                }
                case Proto.SNotice:
                {
                    byte kind = (byte)r.U8(); string about = r.Str();
                    r.Done();
                    Notices.Add(new System.Collections.Generic.KeyValuePair<byte, string>(kind, about));
                    break;
                }
                case Proto.SChat:
                {
                    var said = new ChatWords { Id = r.U32(), Channel = r.Str(), Nickname = r.Str(), Text = r.Text() };
                    said.Items = new string[r.U8()]; for (int k = 0; k < said.Items.Length; k++) said.Items[k] = r.Str();
                    r.Done();
                    Chats.Add(said);
                    break;
                }
                case Proto.SGearDef:
                {
                    int item = r.U16(); string text = r.Str();
                    r.Done();
                    EquipRules.OneItem(text);   // 不是一件装备的文本：报错，不留着
                    gearDefs[item] = text;
                    break;
                }
                case Proto.SBag:
                {
                    ReadBag(ref r);
                    r.Done(); BagSeq++;
                    break;
                }
                case Proto.SFull: r.Done(); Full = true; break;
                case Proto.SEvents: if (Welcomed) { r.U32(); ReadEvents(ref r, nowMs); r.Done(); } break;
                case Proto.SPong: r.U32(); r.U32(); r.Done(); break;
                case Proto.SReject:
                {
                    Rejected = r.U8(); int serverVersion = r.U8();
                    RejectText = Rejected == Proto.RejectVersion ? "server speaks protocol " + serverVersion + ", this client speaks " + Proto.Version + ": update the client build"
                               : Rejected == Proto.RejectSide ? "the server refused the chosen side (no such team in this match)"
                               : Rejected == Proto.RejectInProgress ? "this PvE match has already started; nobody can join after the start"
                               : Rejected == Proto.RejectMalformed ? "the server could not read our request (protocol " + serverVersion + " on the server, " + Proto.Version + " here)"
                               : "the server refused the request (reason " + Rejected + ")";
                    break;
                }
                default: throw new ProtocolException("unknown message type " + type + " (" + len + " bytes)");
            }
        }

        void ReadTerrain(ref R r)
        {
            if (!Welcomed) throw new ProtocolException("terrain arrived before the welcome");
            var chunk = Proto.ReadTerrainChunk(ref r, ref terrainRx, ref terrainRxAt);
            if (!chunk.Complete) return; // 大场地的位图分几片到：收齐了再换
            int n = chunk.GridN;
            TerrainIndex = chunk.TemplateIndex;
            if (Terrain == null || Terrain.N != n) Terrain = new Terrain(n);
            Terrain.SetRooms(rooms); Terrain.ApplyRules(Rules);
            var main = rooms.Shape(Terrain.MainRoom); // 按模板生成的场地都在主房间
            if (main.Shell) Terrain.UseShellTemplate(Rules.TerrainTemplates[TerrainIndex]); // 壳体里的掩体有多高：和服务器生成场地时用同一处
            if (main.Sphere) Terrain.LoadSphere(Terrain.MainRoom, Rules.TerrainTemplates[TerrainIndex], Rules.Zones); // 球壳的掩体两边用同一段代码、同一个模板名生成，不靠传输
            else Terrain.LoadBits(terrainRx);
            terrainRx = null;
            TerrainVersionSeen++;
        }

        /// <summary>
        /// 由地貌生成的地形：服务器只说“是哪一张”和当前水位。高度场由这里用服务器的同一段代码生成（逐位相同）；之后再收到只改水位。
        /// 消息里的地貌、边长、种子必须与握手里的规则集一致，否则两边不是同一张图。
        /// </summary>
        void ReadLandform(ref R r)
        {
            if (!Welcomed) throw new ProtocolException("terrain arrived before the welcome");
            var h = Proto.ReadLandform(ref r);
            if (!Rules.LandformTerrain || h.Landform != (int)Rules.Landform || h.Size != Rules.ArenaSize || h.Seed != Rules.TerrainSeed)
                throw new ProtocolException("server terrain is landform " + h.Landform + ", " + h.Size + " m, seed " + h.Seed + "; the rule set '" + Rules.Name + "' from the welcome "
                    + (Rules.LandformTerrain ? "says landform " + (int)Rules.Landform + ", " + Rules.ArenaSize + " m, seed " + Rules.TerrainSeed : "has no generated terrain"));
            if (Terrain == null)
            {
                Terrain = new Terrain(Rules.ArenaSize);
                Terrain.SetRooms(rooms); Terrain.ApplyRules(Rules);
                Terrain.LoadZone(Rules);
            }
            Terrain.SetWaterLevel(h.WaterLevel);
            if (Terrain.HasFort) Terrain.SetFortBuildings(h.FortBuildings); // 被毁的象限：墙格清掉，不再挡自己的预测
            TerrainVersionSeen++;
        }

        void ReadWelcome(ref R r)
        {
            int version = r.U8();
            if (version != Proto.Version) throw new ProtocolException("welcome is protocol " + version + ", this client speaks " + Proto.Version);
            gearDefs.Clear();   // 新的一局：装备表从清单重新开始
            Loose.Clear();      // 没粘地的建筑跟着再发一遍
            epoch = r.U8();
            int ent = r.U16(); int fac = r.U8();
            ServerTick = (int)r.U32();
            int entityCount = r.U16();
            // 规则集：握手里是名字加因局而变的量，这里用服务器开局时的同一个函数造出同一份（Proto.ReadRuleSet）
            Rules = Proto.ReadRuleSet(ref r);
            rooms = Rules.MakeRooms(); Terrain = null; terrainRx = null; Pve = default(PveView); Growth = default(GrowthView);
            if (entityCount != EntityCount)
            {
                // 样本表按服务器的实体总数分配：再多的实体也不会被丢掉
                EntityCount = entityCount;
                samples = new Sample[entityCount][]; sampleHead = new int[entityCount]; lastSeenTick = new int[entityCount];
                for (int i = 0; i < entityCount; i++) { samples[i] = new Sample[Buf]; lastSeenTick[i] = -1; }
            }
            dtMs = 1000f / Rules.TickHz;
            Entity = ent == Proto.NoEntity ? -1 : ent;
            Faction = fac == 255 ? -1 : fac;
            Welcomed = true;
            Alive = false; // 第一个快照到来之前不做预测
            lastAck = 0; nextSeq = 1;
            System.Array.Clear(hSeq, 0, hSeq.Length); System.Array.Clear(hLive, 0, hLive.Length); // 上一局的预测历史不带进这一局
            tickOffsetMs = double.MaxValue;
        }

        /// <summary>每件浮空组件剩几成耐久（最近一份快照里的；没有堡垒、对局没有供电这回事时是 null 或空的）。画面在它头上画耐久条（ARC-R416）。</summary>
        public float[] FortFloat01;

        void ReadSnapshot(ref R r, double nowMs)
        {
            var h = Proto.ReadSnapshotHeader(ref r, Rules != null && Rules.Inner.Enabled, Rules != null && Rules.Infiltration.Mode != InfiltrationMode.None, Rules != null && Rules.HasFortress);
            if (Terrain != null && Terrain.HasFort && h.FortLift != null && h.FortLift.Length == Terrain.FortLift.Length) Terrain.SetFortFloat(h.FortLift, h.FortFloatsGone);   // 空中堡垒的高度（ARC-R403）
            FortFloat01 = h.FortFloat01;
            if (Terrain != null && Terrain.HasFort) Terrain.SetFortDoors(h.FortDoors);   // 门开着就不挡自己的预测（ARC-R305）
            int tick = h.Tick;
            if (M.Snapshots > 0 && tick <= ServerTick) return; // 不可靠传输下可能乱序：旧快照丢弃
            M.Snapshots++;
            if (lastSnapAt >= 0) M.SnapGapMs.Add((float)(nowMs - lastSnapAt));
            lastSnapAt = nowMs;
            ServerTick = tick;
            // 服务器时间估计：取最小偏移，并缓慢回升以适应时钟漂移
            double off = nowMs - tick * (double)dtMs;
            if (off < tickOffsetMs) tickOffsetMs = off; else tickOffsetMs += 0.02;

            if (h.Own)
            {
                Focus01 = h.Focus01;
                Shield = h.Shield;
                RespawnTicks = h.RespawnTicks;
                Faction = h.Faction;   // 自己此刻的阵营跟着服务器走（空间站里进出八角笼会换，STN-R15）
                if (Entity >= 0) Reconcile(h.Motor, h.Ack, h.AckTime, h.Alive, nowMs);
            }
            RoundIndex = h.RoundIndex; RoundTicksLeft = h.RoundTicksLeft;
            TerrainTicksLeft = h.TerrainTicksLeft;
            TerrainIndex = h.TerrainIndex;
            if (h.InnerClearedBy < 0) { innerSawRunning = true; InnerClearedByMe = false; InnerClearedName = null; }
            else if (InnerClearedBy < 0 && innerSawRunning) { InnerClearedByMe = h.InnerClearedBy == Entity; InnerClearedName = NameOf(h.InnerClearedBy); }
            InnerCheckpoint = h.InnerCheckpoint; InnerClearedBy = h.InnerClearedBy; InnerCoverUp = h.InnerCoverUp;
            InfEntity = h.InfEntity; InfProgress = h.InfProgress; InfBuilding = h.InfBuilding;
            if (h.ColEntity != null) { ColEntity = h.ColEntity; ColProgress = h.ColProgress; ColAt = h.ColAt; ColFromTop = h.ColFromTop; ColAsk = h.ColAsk; }

            for (int kind = 0; kind < Proto.KindCount; kind++)
            {
                int n = r.U16();
                for (int k = 0; k < n; k++)
                {
                    int id;
                    var e = Proto.ReadEntity(ref r, Rules.ArenaSize, (EntityKind)kind, out id);
                    if (id >= EntityCount) throw new ProtocolException("snapshot names entity " + id + ", but the welcome said the match has " + EntityCount);
                    if (e.Unit >= Rules.Units.Length) throw new ProtocolException("snapshot gives entity " + id + " unit " + e.Unit + ", but the rule set has " + Rules.Units.Length + " units");
                    int sh = sampleHead[id] = (sampleHead[id] + 1) % Buf;
                    samples[id][sh] = new Sample { Tick = tick, E = e };
                    lastSeenTick[id] = tick;
                    if (id == Entity) Unit = e.Unit;
                }
            }

            int pn = r.U16();
            for (int k = 0; k < pn; k++)
            {
                var p = Proto.ReadProjectile(ref r, Rules.ArenaSize);
                int at = -1;
                for (int i = 0; i < projs.Count; i++) if (projs[i].Id == p.Id) { at = i; break; }
                if (at < 0) projs.Add(new ProjTrack { Id = p.Id, Room = p.Room, FirstTick = tick, LastTick = tick, FirstPos = p.Pos, LastPos = p.Pos, Y = p.Y, Angle = p.Angle, Weapon = p.Weapon, Owner = p.Owner, Lock = p.Lock });
                else { var t = projs[at]; t.Room = p.Room; t.LastTick = tick; t.LastPos = p.Pos; t.Y = p.Y; t.Angle = p.Angle; projs[at] = t; }
            }

            ReadEvents(ref r, nowMs);
            if (Rules.Inner.Enabled)
            {
                Proto.ReadMech(ref r, Terrain, tick, ref MechState, ref MechKeyAt);
                // 有箱子的关卡：上面刚把箱子放回服务器说的位置，把还没确认的输入重放一遍（重放里自己推的那几下又推回去），预测才与箱子对得上
                if (Terrain != null && Terrain.FreeCount > 0 && Entity >= 0 && Alive && haveReplay) Replay(replayFrom, replayAck);
            }
            if (Rules.Pve.Active) { if (Proto.ReadPve(ref r, Rules.ArenaSize, tick, ref Pve) && Rules.Growth.Enabled) Proto.ReadGrowth(ref r, Rules.ArenaSize, ref Growth); }
            else if (Rules.Growth.Enabled && r.U8() != 0) Proto.ReadGrowth(ref r, Rules.ArenaSize, ref Growth);   // 开了成长的 PvP 对局（协议 38）
            // 产区 PvP 进了决战（开战了、离决战的时间走完了）：自己这份地形上的安全区也失效，和服务器同一个函数（TPL-R99）
            if (Rules.Pve.Pvp && Terrain != null && !Terrain.SafeZonesEnded && Pve.Phase == PvePhase.Swarm && Pve.TicksLeft == 0) Terrain.EndSafeZones();
            r.Done();
        }

        void ReadEvents(ref R r, double nowMs)
        {
            int en = r.U16();
            for (int k = 0; k < en; k++)
            {
                var e = Proto.ReadEvent(ref r, Rules.ArenaSize);
                e.TimeMs = nowMs;
                Events.Add(e);
                if (e.Type == MatchEventType.Hit) OnHitEvent(e, nowMs);
                else if (e.Type == MatchEventType.Kill)
                {
                    if (e.A == Entity) M.Kills++;
                    if (e.B == Entity) M.Deaths++;
                    Forget(e.B);
                }
            }
        }

        /// <summary>
        /// 机器人、怪物被摧毁后就不再出现在快照里（快照只写活着的）。远处的单位本来就隔几次才更新一次，
        /// 所以不能靠“这次没收到”来判断它没了：收到击杀事件时在这里把它从画面上拿掉。玩家不用：死了的玩家仍有计分牌那一行。
        /// </summary>
        void Forget(int id)
        {
            if ((uint)id >= (uint)EntityCount || lastSeenTick[id] < 0 || samples[id][sampleHead[id]].E.Kind == EntityKind.Player) return;
            int sh = sampleHead[id] = (sampleHead[id] + 1) % Buf;
            samples[id][sh] = new Sample { Tick = ServerTick }; // 一个“不在场”的样本：以后它再出现时不会从旧位置插值过来
            lastSeenTick[id] = -1;
        }
    }
}
