// 召集的人进同一局（STN-R160；规矩在 StarStaker.Telemetry/Parties.Summons.cs，接口在 PartyApi.cs）：
//   开局的人把自己要连的那一局的地址交上来（POST /party/summon 的 query=），这里先照那种玩法自己的规矩查一遍：
//   守自己产区的 PvE（mode=pve&zone=）得是地主，占领（mode=claim）得是登记的人；
//   挑战关卡（mode=level）谁都行；产区 PvP（mode=pvp）守的得是地主，进攻的得是队长，双船、战术小队（mode=dualship、squad）也得是队长（PartyRules.OnlyLeaderOpens）。
//   出发时由服务器照那个地址、以开局的人的名义把房间开好（RoomFor，和他自己连过来是同一段），记下请了谁；
//   每次召集各开一间（房间的 key 后面带召集的编号）：两队挑战同一关也不会撞进同一间。挑战关卡没有人一起去：不开房间，他在自己电脑上玩（STN-R157）。
//   去的人（开局的也一样）都连 mode=summoned：进“请了我的那一局”，不看地址里的别的，所以别人的产区、登记那两处的规矩都不用开例外。
using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using StarStaker.Telemetry;

static partial class Program
{
    static IQueryCollection QueryOf(string text) { return new QueryCollection(QueryHelpers.ParseQuery(text)); }

    /// <summary>开局的人交上来的地址能不能召集：玩法接了没有、是不是他能开的。返回给队友看的那几样；不行就抛（400、409，写着原因）。调用方拿着 gate。</summary>
    static SummonPlace SummonPlaceOf(string text, string who)
    {
        if (string.IsNullOrEmpty(text) || text.Length > 4000) throw new ArgumentException("query= is the address of the match you want to open, like ?mode=pve&zone=...");
        var q = QueryOf(text);
        string mode = q["mode"].ToString();
        var entry = MatchEntries.Find(mode);
        bool shipPvp = entry != null && entry.ShipPvp;
        if (q.ContainsKey("humans") || (q.ContainsKey("party") && !shipPvp)) throw new ArgumentException("humans= (and party= in PvE) is counted by the server: leave it out");
        if (mode == "level")
        {
            string id = q["level"].ToString(), level = levels.Blueprint(id);
            if (level == null) throw new ArgumentException("there is no uploaded level '" + id + "'");
            return new SummonPlace { Query = text, Mode = mode, Level = id, Title = LevelBlueprint.Parse(level).Name };
        }
        if (shipPvp) return PvpPlaceOf(text, mode, q, entry, who);
        ZoneId slot; int civ;
        if (mode == "claim") { slot = ColonyZoneOf(q); CheckClaim(slot, who); civ = ColonyWorld.CivLevelOf(slot); }
        else if (mode == "pve" && q.ContainsKey("zone"))
        {
            var mine = estates.ZonesOf(who);
            if (mine.Count == 0) throw new ArgumentException("you have no zone yet: claim an unowned zone on a planet first");
            slot = q["zone"].ToString() == "mine" ? mine[0].Slot : ColonyWorld.Parse(q["zone"].ToString());
            if (!mine.Exists(z => z.Slot == slot)) throw new ArgumentException("zone " + slot + " is not yours: only its landlord opens a PvE match there");
            if (!q.ContainsKey("civ") || !int.TryParse(q["civ"].ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out civ)) civ = 1;
        }
        else throw new ArgumentException("a party can be summoned to a PvE match in your own zone (mode=pve&zone=), to claiming a zone (mode=claim), to a level (mode=level), to zone PvP (mode=pvp&zone=), dual ship or tactical squad (mode=dualship, squad)");
        NoOtherMatch(mode, slot);
        return new SummonPlace { Query = text, Mode = mode, Zone = slot.ToString(), Civ = civ };
    }

    /// <summary>坐船来打的 PvP：谁能开（队长；守自己产区的是地主）、那个产区此刻能不能打。外墙还有没有立着的，出发开房间时才查得到（RoomFor）。</summary>
    static SummonPlace PvpPlaceOf(string text, string mode, IQueryCollection q, MatchEntry entry, string who)
    {
        string side = mode != "pvp" ? "" : q["side"].ToString() == "def" ? "def" : "att", leader = parties.LeaderOf(who);
        if (leader != null && leader != who && PartyRules.OnlyLeaderOpens(mode, side)) throw new ArgumentException("only the party leader can open this match");
        PerSideOf(q);
        var place = new SummonPlace { Query = text, Mode = mode, Side = side };
        if (mode != "pvp") return place;
        if (!q.ContainsKey("zone")) throw new ArgumentException("mode=pvp summons a party to a zone: zone= is missing");
        var zp = PickZone(q, entry, who);   // 守的是自己的、攻的是别人的（TPL-R87）
        var party = parties.MembersOf(who);
        if (side == "att" && party != null) foreach (string m in party) if (m == zp.Landlord) throw new ArgumentException("that zone belongs to someone in your party: a party does not attack its own zones");
        CheckPvpOpen(zp.Slot); NoOtherMatch(mode, zp.Slot);
        place.Zone = zp.Slot.ToString();
        return place;
    }

    /// <summary>坐船来打的 PvP 的地址里选的一方几个人（没写是 1）。</summary>
    static int PerSideOf(IQueryCollection q)
    {
        int per = 1;
        if (q.ContainsKey("party") && (!int.TryParse(q["party"].ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out per) || per < 1 || per > PartyRules.Max)) throw new ArgumentException("party= is how many players a side: 1 to " + PartyRules.Max);
        return per;
    }

    /// <summary>
    /// 这一号产区上已经有一局 PvE、占领、产区 PvP 正打着：不能再开第二局。一个人玩的时候开局的人走了房间就空了；有队友以后，他走了队友还在里面打，
    /// 这时再开一局，两局会各自改同一个产区。调用方拿着 gate。
    /// </summary>
    static void NoOtherMatch(string mode, ZoneId slot)
    {
        if (!slot.Valid || (mode != "pve" && mode != "pvp" && mode != "claim")) return;
        if (mode == "claim" ? rooms.Exists(r => r.Live && r.ClaimSlot == slot) : ZoneInMatch(slot))
            throw new InvalidOperationException("a match is still being fought on zone " + slot + ": wait until it is over");
    }

    /// <summary>该出发的召集：各开一间房（人数是真的去的人），记下请了谁；开不成的告诉开局的人为什么。调用方拿着 gate。</summary>
    static void OpenSummoned()
    {
        foreach (var d in parties.TakeDepartures())
        {
            try
            {
                int going = d.Going.Count + 1;
                if (d.Place.Mode == "level" && !LevelChallenge.InServerRoom(going)) { parties.Opened(d.By, true, DateTime.UtcNow); continue; }   // 没人一起去：他看到“出发了、就一个人”，在自己电脑上玩（PartyApi 告诉了他就算到了）
                var all = QueryHelpers.ParseQuery(d.Place.Query);
                if (d.Place.Mode != "level")
                {
                    // PvE、占领：party= 是等几个人、难度按几个人；坐船来打的 PvP：party= 是一方几个人，等几个真人是 humans=
                    bool pvp = MatchEntries.Find(d.Place.Mode).ShipPvp;
                    all["party"] = (pvp ? PartyRules.PerSide(PerSideOf(QueryOf(d.Place.Query)), going) : going).ToString(CultureInfo.InvariantCulture);
                    if (pvp) all["humans"] = going.ToString(CultureInfo.InvariantCulture);
                }
                var room = RoomFor(new QueryCollection(all), d.By, "|summon" + d.Id);
                room.Invited = new HashSet<string>(d.Going) { d.By };
                room.StartByMs = Now + Parties.ArriveLife.TotalMilliseconds;
                parties.Opened(d.By, true, DateTime.UtcNow);
            }
            catch (Exception e) when (e is ArgumentException || e is FormatException || e is InvalidOperationException)
            {
                Console.WriteLine("summoned match refused (" + d.Place.Query + "): " + e.Message);
                parties.Opened(d.By, false, DateTime.UtcNow);
                Tell(d.By, Proto.NoticeSummonFailed, e.Message.Length > 80 ? e.Message.Substring(0, 80) : e.Message);   // 提示最多 255 字节
            }
        }
    }

    /// <summary>mode=summoned：请了 who 的那一局（最近的一局）。从建筑的内部世界出来连回去也是它。已经开战的进不去（PVE-51）；关卡没有开战这回事，晚到的照样进得来。调用方拿着 gate。</summary>
    static Room SummonedRoom(IQueryCollection q, string who)
    {
        if (who == null) throw new ArgumentException("mode=summoned needs who you are: log in first");
        if (q.Count != 1) throw new ArgumentException("mode=summoned takes no other option: the match is the one you were summoned to");
        for (int i = rooms.Count - 1; i >= 0; i--)
        {
            var r = rooms[i];
            if (r.Invited == null || !r.Invited.Contains(who)) continue;
            if (r.Host.Sim.Phase != PvePhase.None && r.Host.ParkedBuilding(who) < 0) throw new InvalidOperationException("the match you were summoned to has already started");
            parties.Arrived(who);
            return r;
        }
        throw new ArgumentException("you are not summoned to any match, or it is over");
    }

    /// <summary>每一步问一次：召集来的人还没到齐时房间不关；到齐了就照常，满时限没到的不等了，照到了的人数开战。关卡不用等人（谁先到谁先玩），只是这段时间里没人也不关。返回 true：还在等。</summary>
    static bool AwaitingSummoned(Room room, double now)
    {
        if (room.StartByMs < 0) return false;
        if (room.Host.Sim.Phase == PvePhase.None && now < room.StartByMs) return true;
        room.StartByMs = -1; room.Host.StartWithThosePresent();
        return false;
    }
}
