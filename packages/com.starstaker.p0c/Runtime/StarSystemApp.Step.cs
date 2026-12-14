// 星系原型：每帧（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：Update、TravelKeys、TravelList、Arrive、EnterOrbit、SpaceStep、OrbitStep、OrbitCamPos、EnterZone、LeaveZone……
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace StarStaker.P0c
{
    public sealed partial class StarSystemApp
    {
        // ------------------------------------------------------------------ 每帧
        void Update()
        {
            if (mode == Mode.InZone) return;
            float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
            simTime += dt * TimeScales[timeIdx];
            UpdateBodies();
            var kb = Keyboard.current; var mouse = Mouse.current;
            if (kb == null || mouse == null) return;
            bool locked = Cursor.lockState == CursorLockMode.Locked;
            if (!locked && mouse.leftButton.wasPressedThisFrame && !showTravel) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
            if (kb.escapeKey.wasPressedThisFrame) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            if (kb.leftBracketKey.wasPressedThisFrame) timeIdx = Mathf.Max(0, timeIdx - 1);
            if (kb.rightBracketKey.wasPressedThisFrame) timeIdx = Mathf.Min(TimeScales.Length - 1, timeIdx + 1);
            if (kb.mKey.wasPressedThisFrame) showMap = !showMap;
            Vector2 md = locked ? mouse.delta.ReadValue() : Vector2.zero;

            switch (mode)
            {
                case Mode.Space: SpaceStep(kb, md, dt); break;
                case Mode.Orbit: OrbitStep(kb, md); break;
                case Mode.Warp:
                    phaseT += dt;
                    if (phaseT >= WarpTime) Arrive(warpTarget);
                    break;
                case Mode.TransitDown:
                    phaseT += dt;
                    if (phaseT >= TransitTime) EnterZone();
                    break;
                case Mode.TransitUp:
                    phaseT += dt;
                    if (phaseT >= TransitTime) mode = Mode.Orbit;
                    break;
            }
            if (mode != Mode.InZone) { PlaceCamera(); Draw(); }
        }

        void TravelKeys(Keyboard kb)
        {
            if (kb.tKey.wasPressedThisFrame) showTravel = !showTravel;
            if (!showTravel) return;
            int pick = -1;
            if (kb.digit1Key.wasPressedThisFrame) pick = 0; if (kb.digit2Key.wasPressedThisFrame) pick = 1; if (kb.digit3Key.wasPressedThisFrame) pick = 2;
            if (kb.digit4Key.wasPressedThisFrame) pick = 3; if (kb.digit5Key.wasPressedThisFrame) pick = 4; if (kb.digit6Key.wasPressedThisFrame) pick = 5;
            if (kb.digit7Key.wasPressedThisFrame) pick = 6; if (kb.digit8Key.wasPressedThisFrame) pick = 7; if (kb.digit9Key.wasPressedThisFrame) pick = 8;
            if (kb.digit0Key.wasPressedThisFrame) pick = 9;
            var list = TravelList();
            if (pick >= 0 && pick < list.Count)
            {
                // 快速旅行：进入亚空间，所以不会撞到沿途的星球（WLD-27、62）
                showTravel = false; warpTarget = list[pick]; mode = Mode.Warp; phaseT = 0f;
                if (orbitBody >= 0) { shipPos = cam.transform.position; orbitBody = -1; }
                Say("entering subspace: " + bodies[warpTarget].Name);
            }
        }

        List<int> TravelList()
        {
            var list = new List<int>();
            for (int i = 0; i < bodies.Count; i++) if (bodies[i].Colonizable || bodies[i].Kind == BodyKind.Station) list.Add(i);
            return list;
        }

        void Arrive(int target)
        {
            var b = bodies[target];
            Vector3 side = b.Pos.sqrMagnitude > 1f ? -b.Pos.normalized : Vector3.back; // 停在朝向恒星的一侧，星球是亮的
            shipPos = b.Pos + (side + Vector3.up * 0.25f).normalized * (b.R * 3.2f + 40f);
            Vector3 look = b.Pos - shipPos;
            yaw = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg; pitch = -Mathf.Asin(look.normalized.y) * Mathf.Rad2Deg;
            mode = Mode.Space;
            if (b.Colonizable) EnterOrbit(target);
            else Say("arrived: " + b.Name);
        }

        void EnterOrbit(int i)
        {
            orbitBody = i; selZone = -1; mode = Mode.Orbit;
            Vector3 rel = shipPos - bodies[i].Pos;
            orbitYaw = Mathf.Atan2(rel.x, rel.z) * Mathf.Rad2Deg; orbitPitch = Mathf.Asin(Mathf.Clamp(rel.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
            Say("in orbit over " + bodies[i].Name + ": aim at a zone, Enter to land");
        }

        void SpaceStep(Keyboard kb, Vector2 md, float dt)
        {
            yaw += md.x * 0.1f; pitch = Mathf.Clamp(pitch - md.y * 0.1f, -85f, 85f);
            var rot = Quaternion.Euler(pitch, yaw, 0f);
            float thr = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 0.5f : 0f);
            shipPos += rot * Vector3.forward * (thr * ShipSpeed * (kb.leftShiftKey.isPressed ? BoostMul : 1f) * dt);
            // 撞不进星球
            for (int i = 0; i < bodies.Count; i++)
            {
                Vector3 rel = shipPos - bodies[i].Pos; float min = bodies[i].R + 4f;
                if (rel.magnitude < min) shipPos = bodies[i].Pos + rel.normalized * min;
            }
            Vector3 srel = shipPos; if (srel.magnitude < StarR + 20f) shipPos = srel.normalized * (StarR + 20f);
            TravelKeys(kb);
            float dist; int near = Nearest(out dist);
            if (kb.oKey.wasPressedThisFrame && near >= 0 && dist < bodies[near].R * 3f + 60f)
            {
                if (bodies[near].Colonizable) EnterOrbit(near);
                else Say(Why(bodies[near]));
            }
        }

        void OrbitStep(Keyboard kb, Vector2 md)
        {
            var b = bodies[orbitBody];
            orbitYaw += md.x * 0.15f; orbitPitch = Mathf.Clamp(orbitPitch + md.y * 0.15f, -80f, 80f);
            // 准星对准的产区
            selZone = -1;
            Vector3 camP = OrbitCamPos(b, 1f), dir = (b.Pos - camP).normalized;
            Vector3 oc = camP - b.Pos; float bq = Vector3.Dot(oc, dir), cq = oc.sqrMagnitude - b.R * b.R, disc = bq * bq - cq;
            if (disc > 0f)
            {
                Vector3 hit = (camP + dir * (-bq - Mathf.Sqrt(disc)) - b.Pos).normalized;
                var spin = Spin(b); float best = Mathf.Cos(0.8f * Patch / b.R);
                for (int i = 0; i < b.Zones.Length; i++)
                {
                    float d = Vector3.Dot(spin * b.Zones[i].Dir, hit);
                    if (d > best) { best = d; selZone = i; }
                }
            }
            if ((kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) && selZone >= 0) { mode = Mode.TransitDown; phaseT = 0f; Say("crossing the wilderness (this flight is the loading screen)"); }
            if (kb.backspaceKey.wasPressedThisFrame) { shipPos = OrbitCamPos(b, 1f); Vector3 look = b.Pos - shipPos; yaw = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg; pitch = -Mathf.Asin(look.normalized.y) * Mathf.Rad2Deg; orbitBody = -1; mode = Mode.Space; return; }
            TravelKeys(kb);
        }

        Vector3 OrbitCamPos(Body b, float k)
        {
            return b.Pos + Quaternion.Euler(-orbitPitch, orbitYaw, 0f) * Vector3.forward * (b.R * Mathf.Lerp(1.12f, 3f, k));
        }

        void EnterZone()
        {
            var b = bodies[orbitBody]; var z = b.Zones[selZone];
            mode = Mode.InZone;
            // 地面上的太阳方向固定（昼夜变化本版未做）
            sun.transform.rotation = Quaternion.Euler(55f, 30f, 0f); sun.intensity = 1.2f;
            RenderSettings.ambientLight = new Color(0.50f, 0.52f, 0.55f);
            ZoneTestApp.OnLeave = LeaveZone;
            if (zoneApp == null) { ZoneTestApp.StartLandform = z.Landform; ZoneTestApp.StartSeed = z.Seed; ZoneTestApp.StartKey = z.Seed; zoneApp = gameObject.AddComponent<ZoneTestApp>(); }
            else { zoneApp.enabled = true; zoneApp.Enter(z.Landform, z.Seed, z.Seed); }
        }

        void LeaveZone()
        {
            SetupSpaceCamera();
            mode = Mode.TransitUp; phaseT = 0f;
            Say("back in orbit: the zone you just left shows your latest layout");
        }

        void PlaceCamera()
        {
            Vector3 lightFrom;
            if (mode == Mode.Space || mode == Mode.Warp)
            {
                var rot = Quaternion.Euler(pitch, yaw, 0f);
                cam.transform.SetPositionAndRotation(shipPos - rot * Vector3.forward * 16f + rot * Vector3.up * 4f, rot);
                cam.fieldOfView = mode == Mode.Warp ? Mathf.Lerp(55f, 110f, Mathf.Sin(phaseT / WarpTime * Mathf.PI)) : 55f;
                lightFrom = shipPos;
            }
            else
            {
                var b = bodies[orbitBody];
                float k = mode == Mode.TransitDown ? 1f - Mathf.SmoothStep(0f, 1f, phaseT / TransitTime) : mode == Mode.TransitUp ? Mathf.SmoothStep(0f, 1f, phaseT / TransitTime) : 1f;
                if ((mode == Mode.TransitDown || mode == Mode.TransitUp) && selZone >= 0)
                {
                    // 朝选中的产区俯冲下去 / 从它上空升起来
                    Vector3 zd = Spin(b) * b.Zones[selZone].Dir;
                    Vector3 from = OrbitCamPos(b, 1f), to = b.Pos + zd * (b.R * 1.12f);
                    Vector3 p = b.Pos + Vector3.Slerp((from - b.Pos).normalized, zd, 1f - k) * Mathf.Lerp((to - b.Pos).magnitude, (from - b.Pos).magnitude, k);
                    cam.transform.SetPositionAndRotation(p, Quaternion.LookRotation(b.Pos - p, Vector3.up));
                }
                else
                {
                    Vector3 p = OrbitCamPos(b, 1f);
                    cam.transform.SetPositionAndRotation(p, Quaternion.LookRotation(b.Pos - p, Vector3.up));
                }
                cam.fieldOfView = 55f;
                lightFrom = b.Pos;
            }
            // 光从恒星照过来
            if (lightFrom.sqrMagnitude > 1f) sun.transform.rotation = Quaternion.LookRotation(lightFrom.normalized);
        }
    }
}
