// 产区管理面板上的“供电”一页（STN-R67 第 3 步“供电分配”：每座设施一行、能关、排断电先后；STN-R83 几间指挥室各是各的一行）。
// 行、先后、写法都是 ZonePower 算的（和对局里给电同一个先后）；这里只管画和点：点一下就把整份计划发给服务器（/zone/power），服务器规整以后回新的产区。
// 界面是占位的（美术以后再定）。
using System.Collections.Generic;
using StarStaker.Sim;
using UnityEngine;
using UnityEngine.Networking;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        bool deskPower;                 // 面板右边换成了“供电”一页
        PowerRow[] deskRows; ZoneState deskRowsFor; Vector2 deskPowerScroll;

        /// <summary>这一号产区的行（换了产区、服务器回了新的才重算：算一遍要把整座堡垒定型一次）。</summary>
        PowerRow[] DeskPowerRows(DeskZone dz)
        {
            if (!ReferenceEquals(deskRowsFor, dz.State)) { deskRowsFor = dz.State; deskRows = ZonePower.Rows(dz.State.Layout, dz.State.Power, ZoneState.Rules(dz.State.Landform, dz.State.Seed)); }
            return deskRows;
        }

        void DeskPowerPost(DeskZone dz, IList<PowerRow> rows) { DeskPost(dz, "/zone/power", "&plan=" + UnityWebRequest.EscapeURL(ZonePower.ToPlan(rows))); }

        string PowerRowName(PowerRow r)
        {
            string what = r.Class == PartClass.Facility && r.Kind != FacilityKind.None ? T(Facilities.Of(r.Kind).Name, Facilities.Of(r.Kind).NameZh) : T("wall", "外墙");
            return what + " (" + r.X.ToString("0") + ", " + r.Z.ToString("0") + ")";
        }

        static readonly string[] PowerLevelEn = { "portal", "hover", "move", "wall weapon", "workshop", "other", "vehicle" }, PowerLevelZh = { "传送门", "悬浮", "移动", "外墙武器", "车间", "其他", "载具" };

        /// <summary>
        /// “供电”一页：每座发电或用电的建筑一行，从上到下就是断电时保电的先后（上面的先保）。每行：上移、下移、名字和位置、发多少、用多少、开着还是关着。
        /// 第一次挪动时，整张表照眼前的先后记下来（以后就照这张表，不再按级别）；“恢复默认先后”把排的都清掉（关着的不动）。能源设施不用电，不参加排先后。
        /// </summary>
        void DeskPowerGui(DeskZone dz, Rect area)
        {
            var rows = DeskPowerRows(dz); var s = dz.Sum;
            bool wrap = ink.wordWrap; ink.wordWrap = true;
            GUI.Label(new Rect(area.x, area.y, area.width, 40f), T("power: makes ", "发电：") + Amount(s.Supply) + T(", needs ", "    用电：") + Amount(s.Demand)
                + T("   (top rows keep power first; a command room also draws power per portal bound to a vehicle, in a match)", "    上面的先保电；指挥室在对局里另按绑了载具的传送门扇数耗电"), ink);
            ink.wordWrap = wrap;
            bool planned = false; foreach (var r in rows) if (r.Rank > 0) planned = true;
            if (DeskButton(new Rect(area.xMax - 150f, area.y + 42f, 150f, 26f), T("default order", "恢复默认先后"), planned ? Color.white : new Color(0.8f, 0.8f, 0.8f)) && planned) { foreach (var r in rows) r.Rank = 0; DeskPowerPost(dz, rows); return; }
            GUI.Label(new Rect(area.x, area.y + 44f, area.width - 160f, 22f), planned ? T("order: yours", "先后：照你排的") : T("order: default (portal > hover > move > wall weapons > workshop > other)", "先后：默认（传送门 > 悬浮 > 移动 > 外墙武器 > 车间 > 其他）"), inkBold);
            var view = new Rect(area.x, area.y + 74f, area.width, area.height - 74f); const float rowH = 30f;
            deskPowerScroll = GUI.BeginScrollView(view, deskPowerScroll, new Rect(0f, 0f, view.width - 20f, rows.Length * rowH));
            int users = 0; for (int k = 0; k < rows.Length; k++) if (rows[k].Uses > 0f || rows[k].Portals) users++;
            for (int k = 0, user = 0; k < rows.Length; k++)
            {
                var r = rows[k]; float y = k * rowH; bool uses = r.Uses > 0f || r.Portals;
                Panel(new Rect(0f, y, view.width - 22f, rowH - 4f), r.Off ? new Color(0.8f, 0.8f, 0.8f) : Color.white);
                if (uses)
                {
                    int at = user++;   // 在用电的那几行里排第几
                    if (DeskButton(new Rect(4f, y + 1f, 28f, 24f), "^", at > 0 ? Color.white : new Color(0.8f, 0.8f, 0.8f)) && at > 0) { DeskPowerMove(dz, rows, k, -1); break; }
                    if (DeskButton(new Rect(36f, y + 1f, 28f, 24f), "v", at < users - 1 ? Color.white : new Color(0.8f, 0.8f, 0.8f)) && at < users - 1) { DeskPowerMove(dz, rows, k, 1); break; }
                }
                GUI.Label(new Rect(70f, y, 250f, rowH - 4f), PowerRowName(r), ink);
                GUI.Label(new Rect(322f, y, 190f, rowH - 4f), (r.Makes > 0f ? T("makes ", "发 ") + Amount(r.Makes) + "  " : "") + (uses ? T("needs ", "用 ") + Amount(r.Uses) + (r.Portals ? T("+portals", "＋传送门") : "") + "  " + T(PowerLevelEn[(int)r.Level], PowerLevelZh[(int)r.Level]) : ""), ink);
                if (DeskButton(new Rect(view.width - 22f - 84f, y + 1f, 80f, 24f), r.Off ? T("OFF", "关着") : T("on", "开着"), r.Off ? ClayAmber : new Color(0.75f, 0.95f, 0.78f))) { r.Off = !r.Off; DeskPowerPost(dz, rows); break; }
            }
            GUI.EndScrollView();
        }

        /// <summary>第 k 行在用电的行里上移或下移一位：整张表照眼前的先后编上号（第一次挪才编），再和相邻的那一行对调。</summary>
        void DeskPowerMove(DeskZone dz, PowerRow[] rows, int k, int dir)
        {
            var users = new List<PowerRow>();
            foreach (var r in rows) if (r.Uses > 0f || r.Portals) users.Add(r);
            int at = users.IndexOf(rows[k]), to = at + dir;
            if (at < 0 || to < 0 || to >= users.Count) return;
            var moved = users[at]; users[at] = users[to]; users[to] = moved;
            for (int i = 0; i < users.Count; i++) users[i].Rank = i + 1;
            DeskPowerPost(dz, rows);
        }
    }
}
