// PvE 对局顶部正中那一列的排法（Unity 查看 r564 看到的毛病）：
//   1. 这一列夹在左上的状态面板和右上的战果面板中间，Game 视图窄的时候跟着变窄，不再互相压着；“兑换建筑”“拆除建筑”和指挥室的提示接在它下面往下排。
//   2. 堡垒那一排格子：外墙合成一格（自己的一格、土著的一格），每座设施一格——原来每栋一格，加建过的堡垒三十多栋，一格十几个像素写不下字，看不出哪格是哪栋。
// 右边那一列功能键（账号、背包、好友）的左边沿也在这里算一次（按键提示框、“拖框、双击”那一行、产区管理面板都让开它）。
using System.Collections.Generic;
using StarStaker.Sim;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        /// <summary>顶部正中那一列多宽：左上（12 到 256）、右上（w-256 到 w-12）两块面板中间留 8 的缝，最宽 520、最窄 240。</summary>
        static float TopColumnW(float w) { return Mathf.Clamp(w - 2f * 264f, 240f, 520f); }
        /// <summary>顶部正中那一块（堡垒、首领血条）的下沿：每帧画的时候记下；下面的按钮、提示接着往下排。没画那一块时是 12。</summary>
        float topColumnBottom = 12f;

        /// <summary>右边那一列功能键的左边沿（界面坐标）；没有功能键是 w。</summary>
        float KeysLeft(float w) { return FriendsKeyShown || BagKeyDrawn || AccountKeyShown ? GearRect.x / GuiScale - 8f : w; }

        struct FortCell { public string Tag, State, Short; public float Fill; public Color Colour; public bool Urgent; public int Span; }   // State：设施的状态（建造中、被渗透……），格子够宽时写在下一行，不和种类挤一行压到右边那一格（Unity 第四十次查看）；Short：格子窄时下面写的一个字（种类）；Span：占几格宽（外墙那一格占 5 格，Unity 查看 r573：3 格时“外墙 20/20”压到右边的格子）
        sealed class WallGroup { public int Count, Standing, Building, Unpowered, Infiltrated, Off; public float Sum; }

        /// <summary>堡垒那一排的格子：先是外墙（自己的、土著的各合成一格），再是每座设施一格（按建筑的先后）。</summary>
        List<FortCell> FortCells(StarStaker.Sim.Net.PveView pv)
        {
            var cells = new List<FortCell>(); var facilities = new List<FortCell>();
            WallGroup own = new WallGroup(), native = new WallGroup();
            var t = core.Terrain;
            for (int k = 0; k < pv.FortBuilding01.Length; k++)
            {
                var unit = t != null && t.Fort != null && k < t.Fort.Units.Length ? t.Fort.Units[k] : null;
                bool nat = unit != null && t.FortBuildingIsNative(k);
                float fill = pv.FortBuilding01[k];
                var down = pv.FortDown != null && k < pv.FortDown.Length && fill > 0f ? pv.FortDown[k] : BuildingDown.None;
                if (unit != null && unit.Class != PartClass.Facility)
                {
                    var g = nat ? native : own;
                    g.Count++; g.Sum += Mathf.Clamp01(fill); if (fill > 0f) g.Standing++;
                    if ((down & BuildingDown.Infiltrated) != 0) g.Infiltrated++;
                    else if ((down & BuildingDown.Constructing) != 0) g.Building++;
                    else if ((down & BuildingDown.SwitchedOff) != 0) g.Off++;
                    else if ((down & BuildingDown.Unpowered) != 0) g.Unpowered++;
                    continue;
                }
                string tag = unit == null || unit.Kind == FacilityKind.None ? "" : T(Facilities.Of(unit.Kind).Short, Facilities.Of(unit.Kind).ShortZh);
                string first = tag.Length > 0 ? tag.Substring(0, 1).ToUpperInvariant() : "";
                string state = "";
                if ((down & BuildingDown.Infiltrated) != 0) state = T("taken", "被渗透");
                else if ((down & BuildingDown.Constructing) != 0) state = T("building", "建造中");
                else if ((down & BuildingDown.SwitchedOff) != 0) state = T("off", "关着");   // 地主在供电计划里关的（STN-R67 第 3 步）
                else if ((down & BuildingDown.Unpowered) != 0) state = T("no power", "断电");
                bool dark = (down & (BuildingDown.Unpowered | BuildingDown.Infiltrated)) != 0;
                facilities.Add(new FortCell { Tag = tag, State = state, Fill = fill, Colour = dark ? ClayGrey * 0.7f : nat ? ClayRed : fill > 0.5f ? ClayGreen : ClayAmber,
                    Urgent = (down & (BuildingDown.Infiltrated | BuildingDown.Constructing | BuildingDown.Unpowered)) != 0, Span = 1, Short = first + (dark || (down & BuildingDown.Constructing) != 0 ? "!" : "") });
            }
            if (own.Count > 0) cells.Add(WallCell(own, false));
            if (native.Count > 0) cells.Add(WallCell(native, true));
            cells.AddRange(facilities);
            return cells;
        }

        FortCell WallCell(WallGroup g, bool native)
        {
            float avg = g.Sum / g.Count;
            string tag = T(native ? "native walls " : "walls ", native ? "土著外墙 " : "外墙 ") + g.Standing + "/" + g.Count;
            if (g.Building > 0) tag += T(" building ", " 建造中 ") + g.Building;
            if (g.Unpowered > 0) tag += T(" no power ", " 断电 ") + g.Unpowered;
            if (g.Off > 0) tag += T(" off ", " 关着 ") + g.Off;
            if (g.Infiltrated > 0) tag += T(" infiltrated ", " 被渗透 ") + g.Infiltrated;
            return new FortCell { Tag = tag, State = "", Fill = avg, Colour = native ? ClayRed : avg > 0.5f ? ClayGreen : ClayAmber, Urgent = g.Building + g.Unpowered + g.Infiltrated > 0, Span = 5, Short = "" };
        }
    }
}
