// 工坊单机原型：绘制与界面（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：Draw、Batch、OnGUI、Line
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace StarStaker.P0c
{
    public sealed partial class WorkshopApp
    {
        // ------------------------------------------------------------------ 绘制与界面
        void Draw()
        {
            botM.Clear(); runnerM.Clear(); tracerM.Clear();
            for (int k = 0; k < bots.Count; k++)
                (bots[k].Runner ? runnerM : botM).Add(Matrix4x4.TRS(bots[k].Pos + new Vector3(0f, 0.8f, 0f), Quaternion.identity, new Vector3(1.2f, 1.6f, 1.2f)));
            for (int i = tracers.Count - 1; i >= 0; i--)
            {
                if (Time.unscaledTime > tracers[i].Until) { tracers.RemoveAt(i); continue; }
                Vector3 a = tracers[i].A, b = tracers[i].B, dir = b - a;
                if (dir.sqrMagnitude < 1e-4f) continue;
                tracerM.Add(Matrix4x4.TRS((a + b) * 0.5f, Quaternion.LookRotation(dir), new Vector3(0.08f, 0.08f, dir.magnitude)));
            }
            Batch(botM, botMat); Batch(runnerM, runnerMat); Batch(tracerM, tracerMat);
        }

        void Batch(List<Matrix4x4> list, Material mat)
        {
            for (int at = 0; at < list.Count; at += chunk.Length)
            {
                int n = Mathf.Min(chunk.Length, list.Count - at);
                list.CopyTo(at, chunk, 0, n);
                Graphics.DrawMeshInstanced(cube, 0, mat, chunk, n, null, UnityEngine.Rendering.ShadowCastingMode.Off, false);
            }
        }

        void OnGUI()
        {
            float s = Mathf.Max(1f, Screen.height / 720f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            float w = Screen.width / s, h = Screen.height / s;
            if (label == null) label = new GUIStyle(GUI.skin.label) { fontSize = 14, richText = true };
            GUI.Box(new Rect(8f, 8f, 500f, testMode ? 172f : 212f), "");
            float y = 12f;
            Line(ref y, "<b>WORKSHOP</b>   mode (Tab): " + (physicsOn ? "REAL PHYSICS (P to stop)" : testMode ? "TEST" : "BUILD") + "   parts: " + parts.Count + "   buildings: " + buildings.Count);
            if (!testMode)
            {
                Line(ref y, "part (1-9): <b>" + Defs[sel].Name + "</b>   rotate R/T/Y (Ctrl = 5 deg)   wheel = distance");
                Line(ref y, "LMB glue   G grab   X remove   Z undo   V weapon type   H octant colours");
                Line(ref y, "F5 save blueprint   F9 load   F6 sample fort   F8 clear   P real physics");
            }
            else
            {
                Line(ref y, "LMB shoot (" + PlayerShot.ToString("0") + ")   U +10 attackers   I +10 runners   O restore   H octant colours   P real physics");
                Line(ref y, "robots: " + bots.Count + "   kills: " + kills + "   time: " + testTime.ToString("0.0") + " s"
                    + (destroyedAt >= 0f ? "   <b>building destroyed at " + destroyedAt.ToString("0.0") + " s</b>" : "")
                    + (clearedAt >= 0f ? "   <b>all robots down at " + clearedAt.ToString("0.0") + " s</b>" : ""));
            }
            Line(ref y, "WASD move, E/Q up/down, Shift fast, mouse look (click to lock, Esc to release)");
            // 对准的建筑：验证信息与各象限耐久
            if (aimed != null && aimed.Building >= 0 && aimed.Building < buildings.Count && !physicsOn)
            {
                var b = buildings[aimed.Building];
                string kind = Defs[aimed.Type].Kind == Kind.Weapon ? "  weapon: " + WeaponNames[aimed.Weapon] : "";
                Line(ref y, "<b>aimed:</b> " + Defs[aimed.Type].Name + kind + "   octant " + (aimed.Oct % 8 + 1) + " of core " + (aimed.Oct / 8 + 1));
                Line(ref y, "this structure: " + b.Parts.Count + " parts, cores " + b.Cores.Count + ", weapons " + b.Weapons + ", power " + b.Powers + ", wheels " + b.Wheels + ", seats " + b.Seats);
                string verdict = b.Cores.Count == 0 ? "no core: not a building yet" : b.Dead ? "DESTROYED" : "building OK";
                if (!b.Grounded) verdict += "; NOT TOUCHING THE GROUND (no support)";
                if (b.Wheels > 0 || b.Seats > 0) verdict += b.Wheels > 0 && b.Seats > 0 ? "; counts as a vehicle (has seat and wheels)" : "; vehicle needs both a seat and wheels";
                Line(ref y, "check: " + verdict);
                if (b.Cores.Count > 0)
                {
                    Line(ref y, "octant durability (each " + b.HpMax.ToString("0") + "):");
                    for (int k = 0; k < b.Hp.Length; k++)
                    {
                        float bx = 14f + (k % 8) * 60f, by = y + (k / 8) * 16f;
                        GUI.color = new Color(0f, 0f, 0f, 0.6f); GUI.DrawTexture(new Rect(bx, by, 54f, 12f), Texture2D.whiteTexture);
                        GUI.color = b.Hp[k] <= 0f ? new Color(0.3f, 0.3f, 0.3f) : OctColors[k % 8];
                        GUI.DrawTexture(new Rect(bx + 1f, by + 1f, 52f * Mathf.Clamp01(b.Hp[k] / Mathf.Max(1f, b.HpMax)), 10f), Texture2D.whiteTexture);
                        GUI.color = Color.white;
                    }
                }
            }
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                GUI.DrawTexture(new Rect(w * 0.5f - 1f, h * 0.5f - 7f, 2f, 14f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(w * 0.5f - 7f, h * 0.5f - 1f, 14f, 2f), Texture2D.whiteTexture);
            }
            if (msg.Length > 0 && Time.unscaledTime < msgUntil)
            {
                GUI.color = new Color(1f, 0.9f, 0.3f);
                GUI.Label(new Rect(14f, h - 52f, w - 28f, 24f), "<b>" + msg + "</b>", label);
                GUI.color = Color.white;
            }
            GUI.Label(new Rect(8f, h - 26f, w - 16f, 22f), "parts, durability, weapon and robot numbers here are placeholders, not rules", label);
        }

        void Line(ref float y, string text)
        {
            GUI.Label(new Rect(14f, y, 900f, 20f), text, label);
            y += 20f;
        }
    }
}
