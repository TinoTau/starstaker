// 玩家头顶的昵称（TPL-R177“游戏里应该在玩家角色头顶显示昵称，三种视角都需要”）：俯视、第三人称、第一人称都画，
// 写在头顶护盾条再往上一点（ArenaView.Draw.cs 的护盾条在 2.25 倍身高处）；自己的在俯视、第三人称画，第一人称看不到自己的身体就不画。
// 颜色跟护盾条一样分己方（绿）、敌方（红），好友是金色（STN-R63；对面阵营的好友仍是红的）；昵称表由服务器发（ClientCore.Names，SNames）。没登录的（代打）不画。
using UnityEngine;
using StarStaker.Sim;
using StarStaker.Sim.Net;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        const float NameAboveBar = 0.3f, SelfNameAt = 2.05f;   // 占位：别人的昵称比头顶的护盾条高多少（米）；自己没有护盾条，昵称贴着头顶（身高的倍数）——第三人称近看时原来飘得太高（Unity 查看 r541）
        static readonly Color NameFriendly = new Color(0.55f, 1f, 0.6f), NameHostile = new Color(1f, 0.55f, 0.5f), NameOfFriend = new Color(1f, 0.82f, 0.25f);
        GUIStyle nameStyle;

        void PlayerNames()
        {
            if (cam == null || view == null || core.Names.Count == 0 || cine != null) return;
            if (nameStyle == null) nameStyle = new GUIStyle(small) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            float scale = Mathf.Max(1f, Screen.height / 720f), up = 2.25f * view.BodySize + NameAboveBar, selfUp = SelfNameAt * view.BodySize;
            foreach (var kv in core.Names)
            {
                Vector3 at; int faction;
                if (kv.Key == core.Entity)
                {
                    if (!core.Alive || (CloseView && viewMode == 2)) continue;   // 第一人称：看不到自己
                    at = SelfRenderPos(); faction = core.Faction;
                    at = view.ToWorld(at + Vector3.up * selfUp);
                }
                else
                {
                    RemoteEntity e;
                    if (!core.GetRemote(kv.Key, clockMs, out e) || !e.Alive || e.Hidden || view.OtherRoom(e.Room)) continue;
                    at = view.ToWorld(e.Room, new Vector3(e.Pos.X, e.Y + up, e.Pos.Z)); faction = e.Faction;
                }
                Vector3 sp = cam.WorldToScreenPoint(at);
                if (sp.z <= 0f) continue;
                var r = new Rect(sp.x / scale - 80f, (Screen.height - sp.y) / scale - 10f, 160f, 20f);
                var old = GUI.color;
                GUI.color = new Color(0f, 0f, 0f, 0.7f); GUI.Label(new Rect(r.x + 1f, r.y + 1f, r.width, r.height), kv.Value, nameStyle);   // 一圈暗影，地上什么颜色都看得清
                bool hostile = core.Rules != null && core.Rules.IsHostile(core.Faction, faction);
                GUI.color = hostile ? NameHostile : kv.Key != core.Entity && friendNames.Contains(kv.Value) ? NameOfFriend : NameFriendly;   // 好友金色（STN-R63）；对面阵营的好友仍是红的
                GUI.Label(r, kv.Value, nameStyle);
                GUI.color = old;
            }
        }
    }
}
