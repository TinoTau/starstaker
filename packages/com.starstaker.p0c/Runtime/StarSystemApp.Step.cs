// 星系原型：每帧（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：Update、TravelKeys、TravelList、Arrive、EnterOrbit、SpaceStep、OrbitStep、OrbitCamPos、EnterZone、LeaveZone……
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using StarStaker.Sim;

namespace StarStaker.P0c
{
    public sealed partial class StarSystemApp
    {
        // ------------------------------------------------------------------ 每帧
        void Update()
        {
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
                case Mode.Low: LowStep(kb, md, dt); if (this == null || mode != Mode.Low && mode != Mode.Orbit) return; break;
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
            PlaceCamera(); Draw();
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
                Say(L("entering subspace: ", "进入亚空间：") + NameOf(bodies[warpTarget]));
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
            else Say(L("arrived: ", "到达：") + NameOf(b) + (b.Kind == BodyKind.Station && Hosted ? L("  (O: dock)", "（按 O 靠站）") : ""));
        }

        void EnterOrbit(int i)
        {
            orbitBody = i; selZone = -1; mode = Mode.Orbit;
            Vector3 rel = shipPos - bodies[i].Pos;
            orbitYaw = Mathf.Atan2(rel.x, rel.z) * Mathf.Rad2Deg; orbitPitch = Mathf.Asin(Mathf.Clamp(rel.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
            Say(L("in orbit over " + bodies[i].Name + ": aim at a zone, Enter to land", "在" + NameOf(bodies[i]) + "的轨道上：准星对准一个产区，回车降落"));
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
            // 靠站：交回给游戏（飞进机库、传送到指挥室，STN-R38）。先看空间站——它旁边还有地球和月球，“最近的天体”不一定是它（r370：按 O 被当成了月球）
            if (kb.oKey.wasPressedThisFrame && CanDock && OnDock != null) { OnDock(); return; }
            if (kb.oKey.wasPressedThisFrame && near >= 0 && dist < bodies[near].R * 3f + 60f)
            {
                if (bodies[near].Colonizable) EnterOrbit(near);
                else Say(Why(bodies[near]));
            }
        }

        /// <summary>
        /// H 键：这颗星球上自己的产区里，下一个该对准的是第几号（下标；没有是 -1）。准星还没对着自己的产区时对准选中的那一个（不在这颗星球上就是第一个），
        /// 已经对着自己的某一个时换下一个（按编号，转一圈回来）。
        /// </summary>
        int NextOwnZone(Body b)
        {
            if (b.Zones == null || OwnerOf == null) return -1;
            var mine = new List<int>();
            for (int i = 0; i < b.Zones.Length; i++) if (OwnerOf(b.IdOf(i)) == 1) mine.Add(i);
            if (MyZone.Valid && b.Colony == MyZone.Planet && !mine.Contains(MyZone.Number - 1)) mine.Add(MyZone.Number - 1);   // 归属还没取到时，选中的那一个照样认
            if (mine.Count == 0) return -1;
            mine.Sort();
            int at = mine.IndexOf(selZone);
            if (at >= 0) return mine[(at + 1) % mine.Count];
            return MyZone.Valid && b.Colony == MyZone.Planet ? MyZone.Number - 1 : mine[0];
        }

        void OrbitStep(Keyboard kb, Vector2 md)
        {
            var b = bodies[orbitBody];
            orbitYaw += md.x * 0.15f; orbitPitch = Mathf.Clamp(orbitPitch + md.y * 0.15f, -80f, 80f);
            // 60 个产区里不好找：H 把镜头对准自己的产区，N 对准下一个有建筑的产区（Claude 先定的两个键）
            // 自己有几个产区时（STN-R53）：H 在这颗星球上自己的几个之间一个一个换（第一下是选中的那一个）
            if (kb.hKey.wasPressedThisFrame) { int mine = NextOwnZone(b); if (mine >= 0) AimAt(b, mine); }
            // 左右方向键：上一号、下一号产区（一号一号地看，不用拿鼠标找）
            int stepZone = (kb.rightArrowKey.wasPressedThisFrame ? 1 : 0) - (kb.leftArrowKey.wasPressedThisFrame ? 1 : 0);
            if (stepZone != 0) AimAt(b, ((selZone < 0 ? (stepZone > 0 ? -1 : 0) : selZone) + stepZone + b.Zones.Length) % b.Zones.Length);
            // L：降到低空，在准星对着的产区上空（STN-R40、R49）
            if (kb.lKey.wasPressedThisFrame && selZone >= 0) { EnterLow(orbitBody, selZone, ZoneSize * 0.5f, ZoneSize * 0.2f); return; }
            if (kb.nKey.wasPressedThisFrame)
                for (int k = 1; k <= b.Zones.Length; k++)
                {
                    int i = ((selZone < 0 ? -1 : selZone) + k) % b.Zones.Length;
                    if (!b.Zones[i].Empty) { AimAt(b, i); break; }
                }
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
            if ((kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) && selZone >= 0) { mode = Mode.TransitDown; phaseT = 0f; Say(L("crossing the wilderness (this flight is the loading screen)", "飞越荒野，降落……")); }
            if (kb.backspaceKey.wasPressedThisFrame) { shipPos = OrbitCamPos(b, 1f); Vector3 look = b.Pos - shipPos; yaw = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg; pitch = -Mathf.Asin(look.normalized.y) * Mathf.Rad2Deg; orbitBody = -1; mode = Mode.Space; return; }
            TravelKeys(kb);
        }

        /// <summary>离空间站够近、可以靠站（只在由游戏挂起来时）。</summary>
        bool CanDock { get { return Hosted && stationBody >= 0 && (bodies[stationBody].Pos - shipPos).magnitude < bodies[stationBody].R * 4f + 120f; } }

        /// <summary>轨道上把镜头转到正对着第 i 号产区。</summary>
        void AimAt(Body b, int i)
        {
            Vector3 zd = Spin(b) * b.Zones[i].Dir;
            orbitYaw = Mathf.Atan2(zd.x, zd.z) * Mathf.Rad2Deg; orbitPitch = Mathf.Asin(Mathf.Clamp(zd.y, -1f, 1f)) * Mathf.Rad2Deg;
        }

        Vector3 OrbitCamPos(Body b, float k)
        {
            return b.Pos + Quaternion.Euler(-orbitPitch, orbitYaw, 0f) * Vector3.forward * (b.R * Mathf.Lerp(1.12f, 3f, k));
        }

        /// <summary>降落到云层为止：地面上的产区在正式的对局里玩（PvE 对局、产区闲逛）。原来这里接的单机产区原型 ZoneTestApp 已删除（2026-12-15，代码规范“已知的违反项”）。</summary>
        void EnterZone()
        {
            if (Hosted && OnLand != null) { OnLand(bodies[orbitBody].IdOf(selZone)); return; }   // 由游戏接手：连到这一号产区（游戏随后把这个场景收掉）
            SetupSpaceCamera();
            mode = Mode.TransitUp; phaseT = 0f;
            Say("the zone itself is played in the game (PvE match / zone visit); back to orbit");
        }

        void PlaceCamera()
        {
            Vector3 lightFrom;
            if (mode == Mode.Low) { LowCamera(); lightFrom = bodies[orbitBody].Pos; }
            else if (mode == Mode.Space || mode == Mode.Warp)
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
                cam.fieldOfView = 55f; cam.nearClipPlane = 1f;
                lightFrom = b.Pos;
            }
            // 光从恒星照过来
            if (lightFrom.sqrMagnitude > 1f) sun.transform.rotation = Quaternion.LookRotation(lightFrom.normalized);
        }
    }
}
