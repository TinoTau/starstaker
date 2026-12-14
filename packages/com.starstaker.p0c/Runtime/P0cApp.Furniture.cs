// 编辑器堡垒模式：给设施屋里摆家具（ARC-R445、R446，用户 2026-12-14 23:35：“具体放什么东西可以在蓝图编辑时让玩家自己设计……
// 蓝图编辑里准备一些占位家具”）。选中一座设施（指挥室除外）按 “furnish inside”：镜头凑到这座设施上面往下看，设施画成一块地板，
// 左边换成家具目录；点一种家具再点地板就摆下一件，点已有的选中它、按住能拖，可以转、可以拿掉。模拟那一半在 VehicleEditor.Furniture.cs。
using System;
using System.Collections.Generic;
using UnityEngine;
using StarStaker.Sim;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        bool furnOn; int furnPart = -1, furnHold = -1, furnSel = -1, furnTurns; bool furnDragging;
        Vector3 furnKeepFocus; float furnKeepDist, furnKeepPitch; Vector2 furnScroll;

        float FurnWall { get { return FortRules.Pve.Fort.Command.WallThick; } }
        float FurnScale { get { return FortRules.Pve.Fort.Command.Scale; } }

        /// <summary>进、出摆家具的样子。进去时镜头凑到那座设施上面；出来时放回原处。</summary>
        void FurnishToggle(bool on, int part)
        {
            if (on == furnOn) return;
            if (on)
            {
                furnPart = part; furnHold = -1; furnSel = -1; furnTurns = 0; furnDragging = false;
                furnKeepFocus = vedFocus; furnKeepDist = vedDist; furnKeepPitch = vedPitch;
                var p = ved.Parts[part];
                vedFocus = new Vector3(p.Pos.X, p.Pos.Y - p.Half.Y, p.Pos.Z); vedDist = 11f; vedPitch = 75f;
            }
            else { vedFocus = furnKeepFocus; vedDist = furnKeepDist; vedPitch = furnKeepPitch; furnPart = -1; }
            furnOn = on;
        }

        /// <summary>右边面板里的那一个按钮：选中的是能摆家具的设施时可以按。</summary>
        void FurnishButton(bool sel)
        {
            bool can = sel && ved.CanFurnish(vedSel) && !vedMechOn && !vedLiftOn && !vedHeightDrag;
            if (furnOn && (!ved.Fortress || furnPart >= ved.Parts.Count || !ved.CanFurnish(furnPart))) FurnishToggle(false, -1);
            GUI.enabled = can || furnOn;
            string label = furnOn ? "furnishing: done" : can ? "furnish inside (" + ved.FurnitureIn(vedSel) + " pieces)" : "furnish inside";
            if (GUILayout.Button(label)) FurnishToggle(!furnOn, vedSel);
            GUI.enabled = true;
        }

        /// <summary>摆家具时的画面：别的零件照常画，这座设施画成一块地板，上面是它的家具；拿在手上的那一件跟着鼠标（在 FurnishEvents 里定位置）。</summary>
        void FurnishDraw(float plot)
        {
            var parts = new List<BlueprintPart>(ved.Parts);
            var p = parts[furnPart];
            var floor = p; floor.Pos = new Vec3(p.Pos.X, p.Pos.Y - p.Half.Y + 0.03f, p.Pos.Z); floor.Half = new Vec3(p.Half.X, 0.03f, p.Half.Z);
            parts[furnPart] = floor;
            view.DrawVehicleEditor(parts, -1, false, vedGhost, plot);
            var box = Solid.Turned(p.Pos, p.Half, p.Yaw, p.Pitch, p.Roll);
            for (int k = 0; k < ved.Furniture.Count; k++) if (ved.Furniture[k].Part == furnPart) view.DrawFurnishing(box, ved.Furniture[k], FurnScale, k == furnSel ? 1 : 0);
            if (furnHold >= 0 && furnGhostOn) view.DrawFurnishing(box, furnGhost, FurnScale, 2);
        }

        Furnishing furnGhost; bool furnGhostOn;

        /// <summary>左边：家具目录（盖在零件目录上面）和转、拿掉两个按钮。</summary>
        void FurnishGui(float w, float h)
        {
            var area = new Rect(6f, EdTopH + 10f, EdPaletteW, h - EdTopH - 16f);   // 和零件目录同一块地方
            var keep = GUI.color; GUI.color = new Color(0.08f, 0.09f, 0.11f, 1f); GUI.DrawTexture(area, Texture2D.whiteTexture); GUI.color = keep;   // 实心的底：把底下的零件目录盖严（r321：原来透出底下的字）
            GUILayout.BeginArea(area, boxStyle);
            GUILayout.Label("furniture (placeholders) for the " + Facilities.Of(ved.Parts[furnPart].Kind).Name);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("turn [R]")) FurnishTurn();
            GUI.enabled = furnSel >= 0;
            if (GUILayout.Button("remove [X]")) FurnishRemove();
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            furnScroll = GUILayout.BeginScrollView(furnScroll);
            for (int k = 0; k < Furnishings.All.Length; k++)
                if (GUILayout.Toggle(furnHold == k, Furnishings.All[k].Name, GUI.skin.button) != (furnHold == k)) { furnHold = furnHold == k ? -1 : k; furnSel = -1; }
            GUILayout.EndScrollView();
            GUILayout.Label(ved.FurnitureIn(furnPart) + " / " + Furnishings.MaxPerFacility + " pieces");
            GUILayout.EndArea();
        }

        void FurnishTurn()
        {
            if (furnSel >= 0) { var f = ved.Furniture[furnSel]; ved.MoveFurniture(furnSel, f.X, f.Z, f.Turns + 1, FurnWall, FurnScale); VehicleChanged(); }
            else furnTurns = (furnTurns + 1) & 3;
        }

        void FurnishRemove() { if (furnSel >= 0) { ved.RemoveFurniture(furnSel); furnSel = -1; VehicleChanged(); } }

        /// <summary>鼠标底下是屋里的哪一点（这间屋自己的坐标）。鼠标没指在地板那一层上返回 false。</summary>
        bool FurnishPoint(Vector2 screen, out float lx, out float lz)
        {
            lx = 0f; lz = 0f;
            var p = ved.Parts[furnPart];
            var box = Solid.Turned(p.Pos, p.Half, p.Yaw, p.Pitch, p.Roll);
            var ray = cam.ScreenPointToRay(screen);
            float floorY = p.Pos.Y - p.Half.Y;
            if (Mathf.Abs(ray.direction.y) < 1e-4f) return false;
            float t = (floorY - ray.origin.y) / ray.direction.y;
            if (t <= 0f) return false;
            Vector3 hit = ray.origin + ray.direction * t;
            float dx = hit.x - box.Centre.X, dz = hit.z - box.Centre.Z;
            lx = dx * box.AxisX.X + dz * box.AxisX.Z; lz = dx * box.AxisZ.X + dz * box.AxisZ.Z;
            return Mathf.Abs(lx) <= p.Half.X && Mathf.Abs(lz) <= p.Half.Z;
        }

        /// <summary>摆家具时的鼠标、键盘：点目录里的一种再点地板是摆下；点已有的是选中，按住拖是挪；R 转，X 拿掉。</summary>
        void FurnishEvents(Event e, Vector2 m, bool overUi, float scale)
        {
            float lx = 0f, lz = 0f;
            bool on = !overUi && FurnishPoint(new Vector2(m.x * scale, Screen.height - m.y * scale), out lx, out lz);
            furnGhostOn = on && furnHold >= 0;
            if (furnGhostOn) furnGhost = ved.Fit(new Furnishing { Part = furnPart, Kind = furnHold, X = lx, Z = lz, Turns = furnTurns }, FurnWall, FurnScale);
            switch (e.type)
            {
                case EventType.MouseDown:
                    if (e.button != 0 || !on) break;
                    GUIUtility.keyboardControl = 0;
                    if (furnHold >= 0)
                    {
                        int k = ved.AddFurniture(furnPart, furnHold, lx, lz, furnTurns, FurnWall, FurnScale);
                        if (k >= 0) { furnSel = k; if (!e.shift) furnHold = -1; VehicleChanged(); }   // 按着 Shift 摆：手上还拿着同一种，接着摆
                    }
                    else { furnSel = ved.FurnitureAt(furnPart, lx, lz, FurnScale); furnDragging = furnSel >= 0; }
                    e.Use();
                    break;
                case EventType.MouseDrag:
                    if (!furnDragging || furnSel < 0 || !on) break;
                    ved.MoveFurniture(furnSel, lx, lz, ved.Furniture[furnSel].Turns, FurnWall, FurnScale);
                    e.Use();
                    break;
                case EventType.MouseUp:
                    if (furnDragging) { furnDragging = false; VehicleChanged(); }
                    break;
                case EventType.KeyDown:
                    if (GUIUtility.keyboardControl != 0) break;
                    if (e.keyCode == KeyCode.R) { FurnishTurn(); e.Use(); }
                    else if (e.keyCode == KeyCode.X || e.keyCode == KeyCode.Delete) { FurnishRemove(); e.Use(); }
                    else if (e.keyCode == KeyCode.Escape) { if (furnHold >= 0) furnHold = -1; else FurnishToggle(false, -1); e.Use(); }
                    break;
            }
        }
    }
}
