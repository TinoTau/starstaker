// 玩家头顶的昵称（TPL-R177“游戏里应该在玩家角色头顶显示昵称，三种视角都需要”）：俯视、第三人称、第一人称都画，
// 写在头顶护盾条再往上一点（ArenaView.Draw.cs 的护盾条在 2.25 倍身高处）；自己的在俯视、第三人称画，第一人称看不到自己的身体就不画。
// 颜色跟护盾条一样分己方（绿）、敌方（红），队友是蓝色、好友是金色（STN-R159、R63；队友优先，对面阵营的仍是红的）；昵称表由服务器发（ClientCore.Names，SNames）。没登录的（代打）不画。
// 己方装了机器人核心、没人开的车（无人车，STN-R111）头顶写它的蓝图名（停车场菜单里那个名字，比如 bot1），好认哪台是哪台（CarNames）。
// 别人头顶的名字什么时候都能点（STN-R162）：出小菜单（邀请组队、加好友、屏蔽；P0cApp.PartyGui.cs 的 NameClick）。这里画的时候记下每个名字的框。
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
            if (cam == null || view == null || cine != null) return;   // 昵称表空着也往下走：无人车的名字照画
            if (nameStyle == null) nameStyle = new GUIStyle(small) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            float up = 2.25f * view.BodySize + NameAboveBar, selfUp = SelfNameAt * view.BodySize;
            foreach (var kv in core.Names)
            {
                Vector3 at; int faction;
                if (kv.Key == core.Entity)
                {
                    if (!core.Alive || Assembling || (CloseView && viewMode == 2)) continue;   // 拼着的时候不写自己的名字（盖住零件库的按钮，Unity 第二十九次查看）；   // 第一人称：看不到自己
                    at = SelfRenderPos(); faction = core.Faction;
                    at = view.ToWorld(at + Vector3.up * selfUp);
                }
                else
                {
                    RemoteEntity e;
                    if (!core.GetRemote(kv.Key, clockMs, out e) || !e.Alive || e.Hidden || view.OtherRoom(e.Room)) continue;
                    at = view.ToWorld(e.Room, new Vector3(e.Pos.X, e.Y + up, e.Pos.Z)); faction = e.Faction;
                }
                Vector2 g;
                if (!GuiPointOf(at, out g)) continue;
                bool hostile = core.Rules != null && core.Rules.IsHostile(core.Faction, faction);
                bool other = kv.Key != core.Entity;
                NameLabel(g, kv.Value, hostile ? NameHostile : other && IsTeammate(kv.Value) ? NameOfTeammate : other && friendNames.Contains(kv.Value) ? NameOfFriend : NameFriendly);
                if (!other) continue;
                float wide = nameStyle.CalcSize(new GUIContent(kv.Value)).x + 12f;
                nameHits.Add(new NameHit { At = new Rect(g.x - wide * 0.5f, g.y - 13f, wide, 26f), Nickname = kv.Value });
            }
            CarNames();
        }

        /// <summary>己方装了核心、没人开的车：头顶写蓝图名（Unity 第十六次查看：分不清哪台是 bot1）。只画自己一边的。</summary>
        void CarNames()
        {
            if (core.Rules == null) return;
            for (int id = 0; id < core.EntityCount; id++)
            {
                RemoteEntity e;
                if (!core.GetRemote(id, clockMs, out e) || !e.Alive || e.Hidden || e.Faction != core.Faction || view.OtherRoom(e.Room)) continue;
                var def = core.Rules.UnitDefAt(e.Unit);
                if (!Simulation.Commandable(e.Kind, def) || def.Vehicle == null) continue;   // 机器人不写（它们没有名字）
                Vector2 g;
                if (GuiPointOf(view.ToWorld(e.Room, new Vector3(e.Pos.X, e.Y + core.Rules.HeightOf(def) + NameAboveBar, e.Pos.Z)), out g)) NameLabel(g, def.Vehicle.Name, NameFriendly);
            }
        }

        /// <summary>头顶写一行字：一圈暗影，地上什么颜色都看得清。g 是界面坐标（GuiPointOf）。</summary>
        void NameLabel(Vector2 g, string text, Color c)
        {
            var r = new Rect(g.x - 80f, g.y - 10f, 160f, 20f);
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.7f); GUI.Label(new Rect(r.x + 1f, r.y + 1f, r.width, r.height), text, nameStyle);
            GUI.color = c;
            GUI.Label(r, text, nameStyle);
            GUI.color = old;
        }
    }
}
