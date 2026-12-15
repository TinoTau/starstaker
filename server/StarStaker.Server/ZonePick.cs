// 四 产区数据（对局模版第四步，TPL-R01）：这一局用哪块地、上面立着什么——服务器这边的来源收在这一处。
//   内置的那一座（什么都不给）；自己存的一座堡垒（fort=编号）；自己的产区（zone=mine：地貌、种子、立着的那一座、上一局留下的损伤、带进对局的素材）。
//   星球上的某个产区（planet=、number=）和测试场景由模版自己带（MatchTemplates.cs、Battlefield.cs 的 ZoneStep），不经过这里。
// 能不能换产区数据看入口的模版（MatchEntry.ZoneSwappable：产区数据是“内置的那一座”的才能换）。
// 自己的产区和星球上的产区以后是同一种（产区内容按星球和编号存，STN-R56 稍后做）；到那时这里和 ColonyWorld 合成一处。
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
        /// <summary>选堡垒的那一条调参（放在所有调参的最后）、别的调参（损伤、带进去的素材）。</summary>
        public string FortSet; public List<string> Sets = new List<string>();
    }

    static ZonePick PickZone(IQueryCollection q, MatchEntry entry)
    {
        var zp = new ZonePick();
        bool pve = entry.ZonePve && entry.Key == "pve", visit = entry.Key == "visit";
        // 玩家搭的堡垒（ARC-R303 建房时选）：按编号取出蓝图、登记（与客户端同一个 Forts.Register），规则集用 Pve.Fort.Layout 选它
        zp.FortSet = null;
        if (q.ContainsKey("fort"))
        {
            if (!entry.ZoneSwappable) throw new ArgumentException("fort= goes with mode=pve, visit or infiltration");   // 产区闲逛（安保测试）、渗透测试也能用玩家的堡垒：进它挂的内部关卡
            string id = q["fort"].ToString();
            string text = forts.Blueprint(id);
            if (text == null) throw new ArgumentException("there is no saved fortress '" + id + "'");
            zp.FortSet = "Pve.Fort.Layout=" + Forts.Register(Blueprint.Parse(text), MatchRuleSet.Create("pve-zone"));
        }
        zp.Landform = q.ContainsKey("landform") ? q["landform"].ToString() : null;
        // 进自己的产区（ARC-R314 至 R318）：地貌、种子、立着的那一座都按存着的；与 fort=、landform= 不同时用

        if (q.ContainsKey("zone"))
        {
            if (q["zone"].ToString() != "mine") throw new ArgumentException("zone= takes 'mine' (your own zone)");
            if (!entry.ZoneSwappable) throw new ArgumentException("zone= goes with mode=pve, visit or infiltration");
            if (zp.FortSet != null || zp.Landform != null) throw new ArgumentException("zone=mine brings its own fortress and landform: leave out fort= and landform=");
            zp.Landlord = IdentityOf(q);
            if (zp.Landlord == null) throw new ArgumentException("zone=mine needs who you are: player=... or token=...");
            var z = ZoneOf(zp.Landlord);
            if (z.Layout.Parts.Length == 0 && !pve) throw new ArgumentException("your zone has no fortress yet: there is nothing to visit (place one first)");
            zp.Landform = z.Landform.ToString().ToLowerInvariant(); zp.Seed = z.Seed; zp.Layout = z.Layout.ToText();
            // 上一局留下的损伤开局就在（ARC-R324）；游历也按存着的损伤显示（STN-R43：废墟就是废墟，港口是废墟船就落空地）
            if ((pve || visit) && z.Layout.Parts.Length > 0)
            {
                var per = ZoneRepair.PerBuilding(z.Layout, z.Health);
                if (per != null) zp.Sets.Add("Pve.Fort.StartHealth=" + ZoneRepair.ListText(per));
            }
            // PvE：仓库里的素材带进对局给局内维修花（ARC-R329）
            if (pve && z.Layout.Parts.Length > 0)
            {
                // 带进去的是仓库里有的减去还欠着的零头（ARC-R333）
                var stock = new float[z.Materials.Length];
                for (int m = 0; m < stock.Length; m++) stock[m] = Math.Max(0f, z.Materials[m] - z.RepairOwed[m]);
                zp.Sets.Add("Pve.Fort.RepairStock=" + ZoneRepair.ListText(stock));
                // 一局打完回大厅再开下一局：房间的规则集是开房时按产区定的（损伤、带进去的素材），自动再开一局会用过时的（Claude 先定）
                zp.Sets.Add("Pve.RematchAfterSec=0");
            }
            // 还没建堡垒的产区（ARC-R320 新产区没有初始堡垒）：没有堡垒地打，时间到算失败（ARC-R322）
            zp.FortSet = "Pve.Fort.Layout=" + (z.Layout.Parts.Length == 0 ? Forts.None : Forts.RegisterZone(z.Layout, ZoneState.Rules(z.Landform, z.Seed)));
        }
        return zp;
    }
}
