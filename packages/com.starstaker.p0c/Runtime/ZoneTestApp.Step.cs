// 产区单机原型：每帧（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：Update、Keys、SetSize、Look、Move、StepRobots、AddRobots
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Landform = StarStaker.Sim.Landform; // 地貌的种类定义在模拟核心里
using UnityEngine.Rendering;

namespace StarStaker.P0c
{
    public sealed partial class ZoneTestApp
    {
        // ------------------------------------------------------------------ 每帧
        void Update()
        {
            float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb != null) Keys(kb);
            if (mouse != null && kb != null) Look(mouse, kb);
            StepEvents(dt);
            UpdateFloats();
            if (carried) CarryStep(dt);
            else if (kb != null) Move(kb, dt);
            StepRobots(dt);
            PveStep(dt, mouse);
            visualTimer += dt;
            if (Mathf.Abs(land.Water - shownWater) > 0.01f && visualTimer > 0.25f) { visualTimer = 0f; RefreshTerrainVisual(); }
            PlaceCamera();
            UpdateAim(mouse);
            if (mouse != null && aimValid && !pveOn && (overview || Cursor.lockState == CursorLockMode.Locked))
            {
                if (mouse.leftButton.wasPressedThisFrame) PlaceAt(aimPoint, presetIdx);
                if (mouse.rightButton.wasPressedThisFrame) RemoveAt(aimPoint);
            }
            if (timing) timeSec += dt;
            Draw();
        }

        void Keys(Keyboard kb)
        {
            PveKeys(kb);
            if (kb.digit1Key.wasPressedThisFrame) SetSize(0);
            if (kb.digit2Key.wasPressedThisFrame) SetSize(1);
            if (kb.digit3Key.wasPressedThisFrame) SetSize(2);
            if (kb.digit4Key.wasPressedThisFrame) SetSize(3);
            if (kb.leftBracketKey.wasPressedThisFrame) presetIdx = (presetIdx + Presets.Length - 1) % Presets.Length;
            if (kb.rightBracketKey.wasPressedThisFrame) presetIdx = (presetIdx + 1) % Presets.Length;
            if (kb.tabKey.wasPressedThisFrame) speedIdx = (speedIdx + 1) % Speeds.Length;
            if (kb.fKey.wasPressedThisFrame) { flying = !flying; velY = 0f; }
            if (kb.mKey.wasPressedThisFrame)
            {
                overview = !overview;
                if (overview) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
                staticDirty = true;
            }
            if (kb.gKey.wasPressedThisFrame) FillCity();
            if (kb.cKey.wasPressedThisFrame) { blocks.RemoveAll(blk => !blk.Natural); staticDirty = true; }
            if (kb.lKey.wasPressedThisFrame) { landIdx = (landIdx + 1) % LandNames.Length; Regenerate(); }
            if (kb.rKey.wasPressedThisFrame) { seed++; Regenerate(); }
            if (kb.kKey.wasPressedThisFrame) clockOn = !clockOn;
            if (kb.xKey.wasPressedThisFrame) clockMul = clockMul == 1 ? 10 : 1;
            if (kb.jKey.wasPressedThisFrame)
            {
                float next = NextEventAt();
                if (next > 0f && next - 5f > clock) { clock = next - 5f; clockOn = true; }
            }
            if (kb.nKey.wasPressedThisFrame) AddRobots(50);
            if (kb.bKey.wasPressedThisFrame) robots.Clear();
            if (kb.tKey.wasPressedThisFrame)
            {
                timing = !timing;
                if (timing) { timeSec = 0f; timeDist = 0f; }
            }
            if (kb.escapeKey.wasPressedThisFrame) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            if (kb.backspaceKey.wasPressedThisFrame && OnLeave != null) Leave();
        }

        void SetSize(int i)
        {
            if (i == sizeIdx) return;
            sizeIdx = i;
            Regenerate();
        }

        void Look(Mouse mouse, Keyboard kb)
        {
            if (overview) return;
            if (Cursor.lockState != CursorLockMode.Locked)
            {
                // 点一下画面才锁定鼠标：这一下不算摆放
                if (mouse.leftButton.wasPressedThisFrame && GUIUtility.hotControl == 0) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; aimValid = false; }
                return;
            }
            Vector2 d = mouse.delta.ReadValue();
            yaw += d.x * 0.12f;
            pitch = Mathf.Clamp(pitch - d.y * 0.12f, -60f, 80f);
        }

        void Move(Keyboard kb, float dt)
        {
            float f = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
            float r = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
            var q = Quaternion.Euler(0f, yaw, 0f);
            Vector3 dir = q * new Vector3(r, 0f, f);
            if (dir.sqrMagnitude > 1f) dir.Normalize();
            Vector3 before = pos;
            float g0 = land.HeightAt(before.x, before.z);
            bool onTerrain = !flying && grounded && before.y <= g0 + 0.3f;
            float speed = Speeds[speedIdx];
            // 浅水可以涉水，但减速（WLD-87）。减一半是占位
            if (onTerrain && land.Water - g0 > ZoneLandform.ShallowDepth) speed *= 0.5f;
            pos += dir * (speed * dt);

            if (flying)
            {
                if (kb.eKey.isPressed) pos.y += FlyUp * dt;
                if (kb.qKey.isPressed) pos.y -= FlyDown * dt;
                velY = 0f;
            }
            else
            {
                velY -= 24f * dt;
                pos.y += velY * dt;
            }

            // 荒野进不去：限制在产区范围内
            float half = Size * 0.5f - BodyR;
            pos.x = Mathf.Clamp(pos.x, -half, half);
            pos.z = Mathf.Clamp(pos.z, -half, half);

            // 太陡的坡走不上去（崖壁）：坡度超过约 48 度
            float gNew = land.HeightAt(pos.x, pos.z);
            if (onTerrain)
            {
                float hd = new Vector2(pos.x - before.x, pos.z - before.z).magnitude;
                if (hd > 1e-4f && (gNew - g0) / hd > 1.1f) { pos.x = before.x; pos.z = before.z; gNew = g0; }
            }

            // 方块：能踩到顶上，侧面挡路
            float blockFloor = -1000f;
            for (int i = 0; i < blocks.Count; i++)
            {
                var b = blocks[i];
                if (pos.x < b.Min.x - BodyR || pos.x > b.Max.x + BodyR || pos.z < b.Min.z - BodyR || pos.z > b.Max.z + BodyR) continue;
                if (before.y >= b.Max.y - 0.6f)
                {
                    if (b.Max.y > blockFloor) blockFloor = b.Max.y;
                    continue;
                }
                if (pos.y + BodyH <= b.Min.y) continue;
                // 从最近的一侧推出去
                float dxMin = pos.x - (b.Min.x - BodyR), dxMax = (b.Max.x + BodyR) - pos.x;
                float dzMin = pos.z - (b.Min.z - BodyR), dzMax = (b.Max.z + BodyR) - pos.z;
                float m = Mathf.Min(Mathf.Min(dxMin, dxMax), Mathf.Min(dzMin, dzMax));
                if (m == dxMin) pos.x = b.Min.x - BodyR;
                else if (m == dxMax) pos.x = b.Max.x + BodyR;
                else if (m == dzMin) pos.z = b.Min.z - BodyR;
                else pos.z = b.Max.z + BodyR;
            }
            gNew = land.HeightAt(pos.x, pos.z);

            // 深水过不去（WLD-87、WLD-59）：脚下没有桥或浮桥时，走不进去；已经泡在里面（潮水涨上来了）就送回岸上
            if (!flying && land.Water - gNew > ZoneLandform.DeepDepth && blockFloor < land.Water - 0.3f && pos.y <= land.Water + 0.2f)
            {
                bool wasDry = land.Water - g0 <= ZoneLandform.DeepDepth || (grounded && before.y > land.Water + 0.2f);
                if (wasDry)
                {
                    pos.x = before.x; pos.z = before.z; gNew = g0;
                    if (grounded) blockFloor = before.y;
                }
                else
                {
                    Vector3 safe = lastSafe;
                    if (land.Water - land.HeightAt(safe.x, safe.z) > ZoneLandform.DeepDepth) safe = new Vector3(land.Spawn.x, 0f, land.Spawn.y);
                    pos = new Vector3(safe.x, land.HeightAt(safe.x, safe.z), safe.z); velY = 0f; gNew = pos.y; blockFloor = -1000f;
                    Say("deep water: moved back to shore");
                }
            }

            float floor = Mathf.Max(gNew, blockFloor);
            grounded = false;
            if (pos.y <= floor) { pos.y = floor; velY = 0f; grounded = true; }
            // 遗迹限高（WLD-23、WLD-121）
            if (land.Ceiling > 0f && pos.y > land.Ceiling - BodyH) pos.y = Mathf.Max(floor, land.Ceiling - BodyH);
            if (grounded && blockFloor < gNew + 0.01f && land.Water - gNew <= ZoneLandform.DeepDepth) lastSafe = pos;

            if (timing) timeDist += new Vector2(pos.x - before.x, pos.z - before.z).magnitude;
        }

        void StepRobots(float dt)
        {
            float half = Size * 0.5f - 2f;
            if (pveOn) return; // 对局中机器人由 PvE 逻辑控制
            if (flooded && clock < robotHoldUntil) return;
            for (int i = 0; i < robots.Count; i++)
            {
                var r = robots[i];
                Vector3 d = r.Target - r.Pos; d.y = 0f;
                if (d.sqrMagnitude < 1f)
                    r.Target = new Vector3((float)(rng.NextDouble() * 2.0 - 1.0) * half, 0f, (float)(rng.NextDouble() * 2.0 - 1.0) * half);
                else
                    r.Pos += d.normalized * (4.5f * dt);
                robots[i] = r;
            }
        }

        void AddRobots(int n)
        {
            float half = Size * 0.5f - 2f;
            for (int i = 0; i < n; i++)
            {
                var p = new Vector3((float)(rng.NextDouble() * 2.0 - 1.0) * half, 0f, (float)(rng.NextDouble() * 2.0 - 1.0) * half);
                robots.Add(new Robot { Pos = p, Target = p });
            }
        }
    }
}
