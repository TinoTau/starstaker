// 好友也能建（STN-R72.1“好友也能建”——地主和他的好友能建，花自己的仓库，建的归地主）：
// 人在好友的产区里游历时，屏幕上有一个“帮好友建造”的按钮（不靠快捷键，TPL-R53）；点开选一张自己存过的蓝图，就进入对着地面摆（和地主在自己产区里摆的是同一段，
// P0cApp.ZonePlace.cs）：地上虚影、转 90 度、钉住、确认落下。好友只能加建，不能整座换掉，也不能压着地主已有的建筑；素材从好友自己的仓库扣。
// 是不是好友问服务器（GET /zone/builder）；访客没有这个按钮——访客不能建，只能站定帮着建（STN-R75）。
using StarStaker.Sim;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        string builderRole = "";            // 我在这一号产区里是什么人：landlord、friend、visitor；空的是还没问到
        ZoneId builderRoleFor = ZoneId.None; bool friendBuildOpen;

        /// <summary>人在别人的产区里：问一次服务器我是不是地主的好友（换了产区再问）。</summary>
        void FriendBuildTick()
        {
            bool there = phase == Phase.Playing && CameByShip && landedSlot.Valid && zone != null && zone.Slot == landedSlot && !zone.Mine;
            if (!there) { friendBuildOpen = false; if (!CameByShip) { builderRoleFor = ZoneId.None; builderRole = ""; } return; }
            if (builderRoleFor == landedSlot) return;
            builderRoleFor = landedSlot; builderRole = "";
            var asked = landedSlot;
            StartCoroutine(Http("GET", "/zone/builder?" + SlotQuery(asked), text => { if (builderRoleFor == asked) builderRole = text.Trim(); }, why => { }));
        }

        /// <summary>屏幕上的“帮好友建造”按钮和选蓝图的小面板。</summary>
        void FriendBuildHud(float w, float h)
        {
            FriendBuildTick();
            if (builderRole != "friend" || groundPlacer != null || zone == null || zone.Mine) return;
            ClayStyles();
            if (DeskButton(new Rect(16f, h - 210f, 150f, 40f), T("BUILD FOR FRIEND", "帮好友建造"), friendBuildOpen ? ClayAmber : new Color(1f, 0.93f, 0.75f)))
            {
                friendBuildOpen = !friendBuildOpen; placeMsg = "";
                if (friendBuildOpen) StartCoroutine(LoadFortList());   // 自己存过的堡垒：每次打开重取
            }
            if (!friendBuildOpen) return;
            int rows = pveForts == null ? 1 : Mathf.Max(1, Mathf.Min(6, pveForts.Count));
            var box = new Rect(16f, h - 262f - rows * 34f - 56f, 360f, rows * 34f + 100f);
            Panel(box);
            bool wrap = ink.wordWrap; ink.wordWrap = true;
            GUI.Label(new Rect(box.x + 10f, box.y + 6f, box.width - 20f, 44f), T("build in your friend's zone: pick one of your blueprints. It is paid from your warehouse and belongs to the landlord.", "在好友的产区里加建：选一张自己的蓝图。素材从你的仓库扣，建的归地主。"), ink);
            float y = box.y + 54f;
            if (pveForts == null) GUI.Label(new Rect(box.x + 10f, y, box.width - 20f, 22f), pveFortMsg, ink);
            else if (pveForts.Count == 0) GUI.Label(new Rect(box.x + 10f, y, box.width - 20f, 40f), T("none saved yet: build one at the blueprint desk first", "还没存过：先到蓝图试验场的蓝图台搭一座存下来"), ink);
            else
                for (int k = 0; k < pveForts.Count && k < 6; k++)
                {
                    var row = pveForts[k];
                    if (!DeskButton(new Rect(box.x + 10f, y + k * 34f, box.width - 20f, 30f), row[1], Color.white)) continue;
                    var pl = new ZonePlacer(); pl.Set(zone);
                    friendBuildOpen = false;
                    GroundPlaceBegin(pl);
                    StartCoroutine(PlacerPick(pl, row[0], row[1]));
                }
            if (placeMsg.Length > 0) GUI.Label(new Rect(box.x + 10f, box.yMax - 24f, box.width - 20f, 22f), placeMsg, ink);
            ink.wordWrap = wrap;
        }
    }
}
