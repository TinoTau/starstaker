// 往产区里落建筑（ARC-R314 至 R318）：摆一份存好的蓝图（POST /zone/place，素材从落的人的仓库扣），把现场拼好的一座粘到地上（STN-R126.2，素材拼的时候就付过了）。
// 两条路是同一段：谁能建（BuildProblem）、落完什么样、合不合规（ZoneFort.Place）、存进产区、20 秒建成、正在游历的房间当场换（PutInZone）。
// 还有现场拼的房间要的几个回调（HookLoose）：记账在 EstateStore（LooseBuildings.cs），房间那一半在 ArenaHost.Loose.cs。
using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.AspNetCore.Http;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using StarStaker.Telemetry;

static partial class Program
{
    /// <summary>
    /// who 此刻能不能在这一号产区里建：地主和地主的好友能（STN-R72.1；访客不能，STN-R75）；产区正在打的时候都不能（ARC-R336；PvE、产区 PvP 一样）。能返回 null，不能返回原因。
    /// </summary>
    static string BuildProblem(ZoneId slot, string landlord, string who)
    {
        if (landlord != who && !accounts.AreFriends(landlord, who)) return "only the landlord and the landlord's friends can build in this zone";
        // 对局进行中不能落地（ARC-R336，用户 2026-12-14）：打完或都退出以后才能
        lock (gate) if (ZoneInMatch(slot)) return "a match is being fought in " + (landlord == who ? "your" : "this") + " zone: place after it ends";
        return null;
    }

    /// <summary>
    /// 摆一份存好的蓝图（ARC-R314 至 R318）：选的那一座、位置与转角从查询串来，规矩和扣素材见 PutInZone。
    /// 不合规矩抛 ArgumentException；素材不够抛 InvalidOperationException（说清每种差多少）。成功返回新的产区（ZoneState 的写法）。
    /// </summary>
    static string PlaceInZone(string who, IQueryCollection q)
    {
        foreach (string k in q.Keys) if (k != "fort" && k != "x" && k != "z" && k != "turn" && k != "mode" && k != "planet" && k != "number") throw new ArgumentException("unknown option '" + k + "'");
        foreach (string k in new[] { "fort", "x", "z", "turn", "mode" }) if (!q.ContainsKey(k)) throw new ArgumentException("missing " + k + "=");
        string mode = q["mode"].ToString();
        if (mode != "replace" && mode != "add") throw new ArgumentException("mode= is replace (the whole fortress) or add (build inside it)");
        var zone = ZoneOf(who, SlotIn(q));
        if (!zone.Slot.Valid) throw new InvalidOperationException("you have no zone yet: claim an unowned zone on a planet first");
        string landlord = zone.Mine ? who : estates.Zone(zone.Slot).Owner, why = BuildProblem(zone.Slot, landlord, who);
        if (why != null) throw new InvalidOperationException(why);
        if (!zone.Mine)
        {
            // 好友也能建（STN-R72.1“好友也能建”：花自己的仓库，建的归地主）。先定第 3、4 条（STN-R73.3 确认）：只许加建；人要在这个产区的现场，不能从柜台远程
            if (mode != "add") throw new ArgumentException("in a friend's zone you can only build inside the fortress (mode=add), not replace it");
            bool here;
            lock (gate) here = RoomsIn(zone.Slot).Exists(r => r.Host.Rules.Pve.Build.Swap && r.Players.ContainsValue(who));
            if (!here) throw new InvalidOperationException("you have to be in your friend's zone to build there");
        }
        string text = forts.Usable(q["fort"].ToString(), who);   // 自己存的不合规的也能拿来加建（落完的那一座照样要合规，TPL-R53）
        if (text == null) throw new ArgumentException("there is no saved fortress '" + q["fort"] + "'");
        float x = FloatText.Parse(q["x"].ToString(), "x"), z = FloatText.Parse(q["z"].ToString(), "z");
        int turn;
        if (!int.TryParse(q["turn"].ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out turn)) throw new ArgumentException("turn= is a whole number of quarter turns");
        return PutInZone(who, zone, landlord, Blueprint.Parse(text), x, z, turn, mode == "replace", false, null, "placed '" + q["fort"] + "' (" + mode + ")").ToText();
    }

    /// <summary>
    /// 落地：按存着的产区、这一座、位置与转角算出落完的样子和价钱（与客户端预览同一个 ZoneFort.Place），按产区的规矩查，再扣素材（多退少补）、存、当场换给在场的人看。
    /// paid：素材拼的时候就付过了（现场拼的粘到地上）——从没粘地的账上出，压着别的建筑一律不行。ground：量地面用的地形（null 就现生成一份）。返回新的产区。
    /// </summary>
    static ZoneState PutInZone(string who, ZoneState zone, string landlord, Blueprint placing, float x, float z, int turn, bool replace, bool paid, Terrain ground, string what)
    {
        var rules = ZoneState.Rules(zone.Landform, zone.Seed);
        TidyFurniture(placing, who);   // 挡门的家具移除，别人的外观换回占位的（STN-R131、R128）
        var p = ZoneFort.Place(zone.Layout, placing, x, z, turn, replace, rules, ground ?? ZoneFort.Ground(rules), zone.Health);
        if (paid && p.Removed > 0) throw new ArgumentException(ZoneFort.OverlapsStanding);   // 先说冲突（STN-R126.2“空间上与其他建筑产生冲突就不允许粘在地上”）
        if (!p.Valid) throw new ArgumentException(string.Join("; ", p.Problems.ToArray()));
        if (!zone.Mine && p.Removed > 0) throw new ArgumentException(ZoneFort.OverlapsStanding + ": in a friend's zone you can only add");   // 好友不能靠压上去拆地主的建筑
        string before = zone.Layout.ToText(), after = p.Result.ToText();
        // 留下的旧零件带着存着的损伤，新放的是满的（ARC-R324）
        string health = "";
        if (zone.Health != null)
        {
            var hp = new float[p.Result.Parts.Length]; bool full = true;
            for (int i = 0; i < hp.Length; i++) { hp[i] = p.OldIndex[i] >= 0 ? zone.Health[p.OldIndex[i]] : 1f; if (hp[i] < 1f) full = false; }
            if (!full) health = ZoneRepair.ListText(hp);
        }
        // 新放的零件要建 20 秒（STN-R72.2“都要 20 秒，可加速”：柜台远程落下、现场拼的粘到地上也一样，STN-R126.4）；留下的旧零件里还在建的照原来的时间
        long unix = estates.UnixNow;
        string builtAt = BuildPace.BuiltAtText(BuildPace.AfterPlacing(p.OldIndex, zone.BuildLeft, unix, rules.Pve.Build), unix);
        int[] shortBy = estates.Spend(landlord, p.Pay, before, after, health, zone.Slot, builtAt, who, paid);   // 谁落的谁付（好友花自己的仓库），落下的归地主
        if (shortBy != null) throw new InvalidOperationException(PartCost.Shortage(shortBy, null, rules.Materials));
        Console.WriteLine("zone " + zone.Slot + " of " + landlord + (zone.Mine ? "" : " (built by friend " + who + ")") + ": " + what + ", +" + p.Added + " parts, -" + p.Removed + " parts");
        var placed = ZoneOf(who, zone.Slot);
        SwapLive(placed);
        return placed;
    }

    /// <summary>有主人的产区的游历房间：现场拼建筑要的回调（STN-R126.2）——谁能拼、每一步的账、收走时退给地主、粘到地上。都在对局线程上（gate 里）调。</summary>
    static void HookLoose(ArenaHost h, ZoneId slot)
    {
        h.LooseBuilder = who => { var z = estates.Zone(slot); return z == null ? "this zone has no landlord" : BuildProblem(slot, z.Owner, who); };
        h.LoosePay = (who, cost, back) => estates.PayLoose(slot, who, cost, back);
        h.LooseReturned = amounts => Console.WriteLine("zone " + slot + ": unfinished buildings are gone, their materials went to " + (estates.ReturnLoose(slot, amounts) ?? "nobody (the zone has no landlord)"));
        h.LooseGlue = (who, bp, at) =>
        {
            var zone = ZoneOf(who, slot);
            try { PutInZone(who, zone, zone.Mine ? who : estates.Zone(slot).Owner, bp, at.X, at.Z, 0, false, true, h.Sim.Terrain, "glued a building assembled on the spot"); return null; }
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException) { return e.Message; }   // 不合规矩：说给他听，那一座还没粘地
        };
    }

}
