// 四 产区数据（对局模版第四步，TPL-R01）：这一局用哪块地、上面立着什么——服务器这边的来源收在这一处。
//   产区 PvP（mode=pvp）也走 zone=：守方的堡垒就是地主存着的那一座，带着上一局留下的损伤。
//   内置的那一座（什么都不给）；自己存的一座堡垒（fort=编号）；有主人的产区（zone=星球名:编号，或 zone=mine 自己最早的那一个：地貌、种子、立着的那一座、上一局留下的损伤都是存着的，TPL-R37）。
//   星球上没有主人的产区（mode=colony、claim 的 planet=、number=）和测试场景由模版自己带（MatchTemplates.cs、Battlefield.cs 的 ZoneStep），不经过这里。
// 能不能换产区数据看入口的模版（MatchEntry.ZoneSwappable：产区数据是“内置的那一座”的才能换）。
using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Http;
using StarStaker.Sim;
using StarStaker.Telemetry;

static partial class Program
{
    sealed class ZonePick
    {
        /// <summary>地貌（null 用规则集默认的）、地形种子（-1 用默认的）。</summary>
        public string Landform; public int Seed = -1;
        /// <summary>地主（自己的产区才有）、立着的那一座的蓝图文字。</summary>
        public string Landlord, Layout;
        /// <summary>有主人的产区是哪一号（zone=；别的是 None）。</summary>
        public ZoneId Slot = ZoneId.None;
        /// <summary>选堡垒的那一条调参（放在所有调参的最后）、别的调参（损伤、带进去的素材）。</summary>
        public string FortSet; public List<string> Sets = new List<string>();
        /// <summary>有主人的产区里还在建的（STN-R72.2）：立着的那一座、每块零件的耐久、每块零件还要多少秒建成（都建好了是 null）。游历的房间一开就按它摆成在建的。</summary>
        public ZoneState Building;
    }

    static ZonePick PickZone(IQueryCollection q, MatchEntry entry, string who)
    {
        var zp = new ZonePick();
        bool pve = entry.ZonePve && entry.Key == "pve", visit = entry.Key == "visit", pvp = entry.Key == "pvp";
        // 玩家搭的堡垒（ARC-R303 建房时选）：按编号取出蓝图、登记（与客户端同一个 Forts.Register），规则集用 Pve.Fort.Layout 选它
        zp.FortSet = null;
        if (q.ContainsKey("fort"))
        {
            if (!entry.ZoneSwappable) throw new ArgumentException("fort= goes with mode=pve, visit or infiltration");   // 产区闲逛（安保测试）、渗透测试也能用玩家的堡垒：进它挂的内部关卡
            string id = q["fort"].ToString();
            string text = forts.Usable(id, who);   // 自己存的（不合规的开不了局：下面登记时报缺什么）或别人分享的（TPL-R53）
            if (text == null) throw new ArgumentException("there is no saved fortress '" + id + "'");
            zp.FortSet = "Pve.Fort.Layout=" + Forts.Register(Blueprint.Parse(text), MatchRuleSet.Create("pve-zone"));
        }
        zp.Landform = q.ContainsKey("landform") ? q["landform"].ToString() : null;
        // 进有主人的产区（ARC-R314 至 R318、TPL-R37）：地貌、种子、立着的那一座都按存着的；与 fort=、landform= 不同时用

        if (q.ContainsKey("zone"))
        {
            if (!entry.ZoneSwappable) throw new ArgumentException("zone= goes with mode=pve, visit or infiltration");
            if (zp.FortSet != null || zp.Landform != null) throw new ArgumentException("zone= brings its own fortress and landform: leave out fort= and landform=");
            if (who == null) throw new ArgumentException("zone= needs who you are: log in first");
            // 哪一号：写“星球名:编号”；mine 是这个人最早得到的那一个
            if (q["zone"].ToString() == "mine")
            {
                var mine = estates.ZonesOf(who);
                if (mine.Count == 0) throw new ArgumentException("you have no zone yet: claim an unowned zone on a planet first");
                zp.Slot = mine[0].Slot;
            }
            else zp.Slot = ColonyWorld.Parse(q["zone"].ToString());
            var stored = estates.Zone(zp.Slot);
            if (stored == null) throw new ArgumentException("zone " + zp.Slot + " has no owner: land there with mode=colony");
            // 别人的产区只能游历（ARC-R432：游历是让玩家互相参观产区）
            // 产区 PvP：进攻的是别人的产区，守的是自己的（TPL-R87：不让打自己的；测试期的对象用 /colony/test-rival 生成）
            if (pvp && (stored.Owner == who) != (q["side"].ToString() == "def")) throw new ArgumentException(stored.Owner == who ? "zone " + zp.Slot + " is yours: you defend it (side=def), you cannot attack it" : "zone " + zp.Slot + " is not yours: only its landlord defends it");
            if (stored.Owner != who && !visit && !pvp) throw new ArgumentException("zone " + zp.Slot + " is not yours: you can only visit it (mode=visit) or attack it (mode=pvp)");
            zp.Landlord = stored.Owner;
            var z = ZoneOf(stored.Owner, zp.Slot);
            zp.Landform = z.Landform.ToString().ToLowerInvariant(); zp.Seed = z.Seed; zp.Layout = z.Layout.ToText();
            // 上一局留下的损伤开局就在（ARC-R324）；游历也按存着的损伤显示（STN-R43：废墟就是废墟，港口是废墟船就落空地）
            if ((pve || visit || pvp) && z.Layout.Parts.Length > 0)
            {
                var per = ZoneRepair.PerBuilding(z.Layout, z.Health);
                if (per != null) zp.Sets.Add("Pve.Fort.StartHealth=" + ZoneRepair.ListText(per));
            }
            // 地主的供电计划带进对局和游历（STN-R67 第 3 步：哪几栋关着、断电的先后；STN-R119.2 游历也供电）
            if ((pve || pvp || visit) && z.Layout.Parts.Length > 0 && !string.IsNullOrEmpty(z.Power)) zp.Sets.Add("Pve.Fort.PowerPlan=" + z.Power);
            // 游历、守自己产区的 PvE：还在建的照存着的进度接着建（没人在场的时候时间也照走）。产区 PvP 开打时在建的按建成算（PvP 没有仓库、不能建造，TPL-R34）
            if ((visit || pve) && z.Building) zp.Building = z;
            // PvE：仓库带进对局是每个人进场时带自己的（ArenaHost.BringWarehouse，TPL-R34、R35），不再按产区另带一份维修素材
            if (pve)
            {
                // 一局打完回大厅再开下一局：房间的规则集是开房时按产区定的（损伤、带进去的素材），自动再开一局会用过时的（Claude 先定）。
                // 空地产区也一样（审查 D4：原来只在有堡垒时关掉，空地产区 20 秒后再开一局，不摆回留下的机器人和车，打完把它们冲掉）
                zp.Sets.Add("Pve.RematchAfterSec=0");
                // 守自己产区的主动 PvE 里也能当场建造（STN-R72“在pve对局中，多个玩家可以快速建造外墙和功能设施”）：占领局现成的那一套——一栋一栋、各花各的仓库（TPL-R21）
                zp.Sets.Add("Pve.Build.Enabled=true");
            }
            // 里面还没建堡垒的产区（ARC-R320）：没有堡垒地打，时间到算失败（ARC-R322）；游历就是一片空地
            if (visit && z.Layout.Parts.Length == 0) zp.Sets.Add("Infiltration.Mode=None");   // 空地：没有建筑，也就没有入口可进（和没有主人的空地一样，Battlefield.ZoneStep）
            zp.FortSet = "Pve.Fort.Layout=" + (z.Layout.Parts.Length == 0 ? Forts.None : Forts.RegisterZone(z.Layout, ZoneState.Rules(z.Landform, z.Seed), visit));   // 游历：占领时当场建的、还缺能源或指挥室的也照样看得到；开对局要先补齐（ARC-R360）
        }
        return zp;
    }
}
