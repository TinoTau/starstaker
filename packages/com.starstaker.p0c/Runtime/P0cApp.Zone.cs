// 大厅里的“我的产区”（ARC-R314 至 R318）：地主仓库里的素材、测试用的素材，
// 以及用 zone=星球名:编号 进自己的产区打 PvE 或闲逛、进别人的产区游历（TPL-R37）。界面是占位的（美术以后再定）。
// 落蓝图到产区原来也在这里（占位界面）：搬进游戏了——空间站银行的产区管理柜台里摆（P0cApp.ZonePlace.cs、P0cApp.ZoneDesk.cs，STN-R67 第 2 步）。
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using UnityEngine;
using UnityEngine.Networking;
using Terrain = StarStaker.Sim.Terrain;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        bool pveZone;                      // 建房时选“我的产区”：地貌、种子、堡垒都按服务器存着的（zone=星球名:编号）
        ZoneState zone; MatchRuleSet zoneRules; string zoneMsg = "";

        /// <summary>FortList 下面：选了“我的产区”时显示仓库；建造、修理到空间站银行的产区管理柜台。</summary>
        void ZonePanel()
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(zone == null ? "load my zone" : "refresh", GUILayout.Width(110))) { zoneWant = ZoneId.None; StartCoroutine(LoadZone()); }
            GUILayout.Label(zoneMsg, small);
            GUILayout.EndHorizontal();
            if (zone == null) return;
            // 哪一号（TPL-R37）：有几个产区时在它们之间换
            GUILayout.BeginHorizontal();
            GUILayout.Label(!zone.Slot.Valid ? T("you have no zone yet: fly to a planet, land on an unowned zone and claim it", "你还没有产区：飞到星球上，落在一个无主产区，登记占领")
                : zone.Mine ? T("zone: ", "产区：") + SlotZh(zone.Slot) : T("someone else's zone: ", "别人的产区：") + SlotZh(zone.Slot), small);
            if (myZones.Count > 1 && GUILayout.Button(T("next of my zones", "换一个我的产区"), GUILayout.Width(140)))
            {
                int at = myZones.IndexOf(zone.Slot);
                homeSlot = myZones[(at + 1) % myZones.Count]; zoneWant = ZoneId.None;
                StartCoroutine(LoadZone());
            }
            GUILayout.EndHorizontal();
            var mats = new List<string>();
            for (int m = 0; m < zone.Materials.Length; m++) mats.Add(ShortMaterial(m) + " " + zone.Materials[m]);
            GUILayout.Label(T("warehouse: ", "仓库：") + string.Join(", ", mats.ToArray()), small);
            GUILayout.Label(T("coins: ", "货币：") + zone.Coins, small);
            if (!zone.Slot.Valid || !zone.Mine) return;   // 没有产区、别人的产区：下面的用不上
            ZoneTestRow();
            if (zone.Layout.Parts.Length == 0) GUILayout.Label("no fortress yet: fight in your zone to collect materials (a match without a fortress is lost at time up; killing the boss still wins), then place your first one", small);
            GUILayout.Label(T("to build or repair: the zone desk in the station bank", "建造、修理：到空间站银行的产区管理柜台"), small);
        }

        /// <summary>测试用的素材（ARC-R331）、交易所的测试数据（ARC-R342）。修理和自动维修在空间站银行的产区管理柜台（P0cApp.ZoneDesk.cs，STN-R139.8）。</summary>
        void ZoneTestRow()
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("test: +50 of each material", GUILayout.Width(190))) ZonePost("/zone/test-materials", "");
            if (GUILayout.Button("test: coins + sell orders", GUILayout.Width(190))) ZonePost("/exchange/test-data", "");
            GUILayout.EndHorizontal();
        }

        /// <summary>改产区的请求（测试素材）：服务器回新的产区。</summary>
        void ZonePost(string path, string query) { StartCoroutine(Http("POST", path + "?" + SlotQuery(zone.Slot) + query, SetZone, why => zoneMsg = why)); }

        static readonly string[] MaterialNames = MatchRuleSet.AllMaterials;
        /// <summary>素材的叫法，所有界面都用这一个（TPL-R19：普通、高级、稀有；首领部位材料照 TPL-R152 确认过的叫法：冠、壳、爪、胫甲、尾鳞、尾）。</summary>
        string ShortMaterial(int m)
        {
            if (m == MatchRuleSet.MatHide) return T("common", "普通素材");
            if (m == MatchRuleSet.MatCore) return T("advanced", "高级素材");
            if (m == MatchRuleSet.MatHeart) return T("rare", "稀有素材");
            string n = MaterialNames[m].Replace("native-", ""); int k = Array.IndexOf(BossPartEn, n);
            return Cn && k >= 0 ? BossPartZh[k] : n;
        }
        static readonly string[] BossPartEn = { "crest", "shell", "claw", "greave", "tail-scale", "tail" }, BossPartZh = { "冠", "壳", "爪", "胫甲", "尾鳞", "尾" };

        /// <summary>
        /// 要看的是哪一号产区（TPL-R37：产区按星球 + 编号存，一个人可以有几个）。None：自己的那一个——homeSlot 选的，没选过就是服务器说的最早得到的那一个。
        /// 在轨道上落到一个有主人的产区时是那一号（可能是别人的：只能游历）。
        /// </summary>
        ZoneId zoneWant = ZoneId.None, homeSlot = ZoneId.None;
        /// <summary>连接地址里“自己的产区”怎么写：选过的那一号；没选过是 mine（服务器给最早得到的那一个）。</summary>
        string HomeZone { get { return homeSlot.Valid ? homeSlot.ToString() : "mine"; } }
        /// <summary>自己的产区，按得到的先后（GET /colony 的顺序）。</summary>
        readonly List<ZoneId> myZones = new List<ZoneId>();
        /// <summary>局外的产区操作（取、落地、维修）指的是哪一号：planet= 和 number=；不带就是服务器说的最早的那一个。</summary>
        static string SlotQuery(ZoneId slot) { return slot.Valid ? "&planet=" + slot.PlanetName + "&number=" + slot.Number : ""; }
        /// <summary>产区的标准名字（STN-R70：某某星系某某星球几号产区；ColonyWorld.NameOf）。</summary>
        string SlotZh(ZoneId slot) { return ColonyWorld.NameOf(slot, cjkFont != null); }

        System.Collections.IEnumerator LoadZone()
        {
            zoneMsg = "loading...";
            var want = zoneWant.Valid ? zoneWant : homeSlot;
            yield return Http("GET", "/zone?" + SlotQuery(want), SetZone, why => { zoneMsg = "could not get the zone: " + why; zone = null; });
            if (pveForts == null) yield return LoadFortList();
        }

        void SetZone(string text)
        {
            try
            {
                var z = ZoneState.Parse(text);
                bool sameGround = zone != null && zone.Landform == z.Landform && zone.Seed == z.Seed;
                zone = z;
                if (!sameGround) zoneRules = ZoneState.Rules(z.Landform, z.Seed);
                zoneMsg = "";
            }
            catch (Exception e) { zoneMsg = "your zone could not be read: " + e.Message; zone = null; }
        }

        /// <summary>进一个有主人的产区（zone=星球名:编号）：先取回立着的那一座、本机登记同一份（规则集用 Pve.Fort.Layout = zone:编号 选它，两边要一样），再连。</summary>
        System.Collections.IEnumerator JoinMyZone()
        {
            yield return LoadZone();
            if (zone == null) { joinMsg = zoneMsg; yield break; }
            if (!zone.Slot.Valid) { joinMsg = T("you have no zone yet: fly to a planet, land on an unowned zone and claim it", "你还没有产区：飞到星球上，落在一个无主产区，登记占领"); yield break; }
            if (!zone.Mine && !summonGoing && ModeKeys[mode] != "visit" && !(ModeKeys[mode] == "pvp" && pvpSide == "att")) { joinMsg = T("that zone is not yours: you can only visit it", "这不是你的产区：只能游历"); yield break; }
            landedSlot = zone.Slot;
            if (zone.Slot.Valid && !colonyMine.Contains(zone.Slot)) (zone.Mine ? colonyMine : colonyOther).Add(zone.Slot);   // 从空间站直接飞来时没取过这颗星球的归属名单：落的就是自己的这一号，船边不该有“占领这个无主产区”（CanClaimHere）
            try { if (zone.Layout.Parts.Length > 0) Forts.RegisterZone(zone.Layout, zoneRules, ModeKeys[mode] == "visit"); }   // 还没建堡垒的不用登记（服务器用 Pve.Fort.Layout=none）；游历时还缺能源、指挥室的也看得到（服务器同样，ZonePick）
            catch (Exception e) { joinMsg = "your zone's fortress could not be used: " + e.Message; yield break; }
            Connect();
        }
    }
}
