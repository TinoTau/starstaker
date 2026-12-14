// 工坊单机原型：每帧（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：Update、BuildStep、SpawnBots、TestStep
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace StarStaker.P0c
{
    public sealed partial class WorkshopApp
    {
        // ------------------------------------------------------------------ 每帧
        void Update()
        {
            float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
            var kb = Keyboard.current; var mouse = Mouse.current;
            if (kb == null || mouse == null) return;
            bool locked = Cursor.lockState == CursorLockMode.Locked;
            bool clickedToLock = false;
            if (!locked && mouse.leftButton.wasPressedThisFrame) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; clickedToLock = true; }
            if (kb.escapeKey.wasPressedThisFrame) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            if (locked)
            {
                Vector2 d = mouse.delta.ReadValue();
                yaw += d.x * 0.12f; pitch = Mathf.Clamp(pitch - d.y * 0.12f, -85f, 85f);
            }
            var rot = Quaternion.Euler(pitch, yaw, 0f);
            float sp = kb.leftShiftKey.isPressed ? 30f : 10f;
            Vector3 mv = new Vector3((kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f), 0f, (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f));
            camPos += Quaternion.Euler(0f, yaw, 0f) * mv * (sp * dt);
            camPos.y += ((kb.eKey.isPressed ? 1f : 0f) - (kb.qKey.isPressed ? 1f : 0f)) * sp * dt;
            camPos.y = Mathf.Max(0.5f, camPos.y);
            cam.transform.SetPositionAndRotation(camPos, rot);

            if (kb.tabKey.wasPressedThisFrame && !physicsOn) { testMode = !testMode; Say(testMode ? "TEST mode" : "BUILD mode"); }
            if (kb.pKey.wasPressedThisFrame) SetPhysics(!physicsOn);
            if (kb.hKey.wasPressedThisFrame) { showOct = !showOct; for (int i = 0; i < parts.Count; i++) Look(parts[i]); }
            if (dirty && !physicsOn) Rebuild();

            // 对准的零件
            aimed = null;
            RaycastHit hit; bool hasHit = Physics.Raycast(new Ray(camPos, rot * Vector3.forward), out hit, 80f);
            if (hasHit) byCollider.TryGetValue(hit.collider, out aimed);

            ghost.SetActive(!testMode && !physicsOn);
            if (physicsOn) { Draw(); return; }
            if (!testMode) BuildStep(kb, mouse, rot, hasHit, hit, locked && !clickedToLock);
            else TestStep(kb, mouse, rot, hasHit, hit, locked && !clickedToLock, dt);
            Draw();
        }

        void BuildStep(Keyboard kb, Mouse mouse, Quaternion rot, bool hasHit, RaycastHit hit, bool canClick)
        {
            int pick = -1;
            if (kb.digit1Key.wasPressedThisFrame) pick = 0; if (kb.digit2Key.wasPressedThisFrame) pick = 1; if (kb.digit3Key.wasPressedThisFrame) pick = 2;
            if (kb.digit4Key.wasPressedThisFrame) pick = 3; if (kb.digit5Key.wasPressedThisFrame) pick = 4; if (kb.digit6Key.wasPressedThisFrame) pick = 5;
            if (kb.digit7Key.wasPressedThisFrame) pick = 6; if (kb.digit8Key.wasPressedThisFrame) pick = 7; if (kb.digit9Key.wasPressedThisFrame) pick = 8;
            if (pick >= 0) { sel = pick; MakeGhost(); }
            float step = kb.leftCtrlKey.isPressed ? 5f : 45f;
            if (kb.rKey.wasPressedThisFrame) ghostRot = Quaternion.AngleAxis(step, Vector3.right) * ghostRot;
            if (kb.tKey.wasPressedThisFrame) ghostRot = Quaternion.AngleAxis(step, Vector3.up) * ghostRot;
            if (kb.yKey.wasPressedThisFrame) ghostRot = Quaternion.AngleAxis(step, Vector3.forward) * ghostRot;
            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f) ghostDist = Mathf.Clamp(ghostDist + Mathf.Sign(scroll) * 1f, 2f, 40f);

            // 悬在面前；对准了某个表面就贴上去
            var d = Defs[ghostType];
            Vector3 gp;
            if (hasHit && hit.distance < 45f) gp = hit.point + hit.normal * (Extent(d.Size, ghostRot, hit.normal) - 0.01f);
            else gp = camPos + rot * Vector3.forward * ghostDist;
            ghost.transform.SetPositionAndRotation(gp, ghostRot);
            ghostValid = Mathf.Abs(gp.x) < Arena && Mathf.Abs(gp.z) < Arena;

            if (canClick && mouse.leftButton.wasPressedThisFrame && ghostValid) AddPart(ghostType, gp, ghostRot, 0);
            if (kb.gKey.wasPressedThisFrame && aimed != null)
            {
                // 拿起来：从结构上拆下，变成手里的零件
                sel = aimed.Type; ghostRot = aimed.Go.transform.rotation;
                RemovePart(aimed); aimed = null; MakeGhost();
            }
            if (kb.xKey.wasPressedThisFrame && aimed != null) { RemovePart(aimed); aimed = null; }
            if (kb.zKey.wasPressedThisFrame && parts.Count > 0) RemovePart(parts[parts.Count - 1]);
            if (kb.vKey.wasPressedThisFrame && aimed != null && Defs[aimed.Type].Kind == Kind.Weapon) aimed.Weapon = (aimed.Weapon + 1) % WeaponNames.Length;
            if (kb.f5Key.wasPressedThisFrame) SaveBlueprint();
            if (kb.f9Key.wasPressedThisFrame) LoadBlueprint();
            if (kb.f6Key.wasPressedThisFrame) SampleFort();
            if (kb.f8Key.wasPressedThisFrame) { ClearAll(); Say("cleared"); }
        }

        void SpawnBots(int n, bool runner)
        {
            for (int i = 0; i < n; i++)
            {
                float a = (float)rng.NextDouble() * 6.2832f, r = runner ? 14f + (float)rng.NextDouble() * 8f : Arena - 6f;
                bots.Add(new Bot { Pos = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r), Hp = BotHp, Runner = runner });
            }
            spawned += n;
            if (!testRunning) { testRunning = true; testTime = 0f; destroyedAt = -1f; clearedAt = -1f; kills = 0; }
        }

        void TestStep(Keyboard kb, Mouse mouse, Quaternion rot, bool hasHit, RaycastHit hit, bool canClick, float dt)
        {
            if (kb.uKey.wasPressedThisFrame) SpawnBots(10, false);
            if (kb.iKey.wasPressedThisFrame) SpawnBots(10, true);
            if (kb.oKey.wasPressedThisFrame) { RestoreDamage(); Rebuild(); Say("restored"); }
            if (canClick && mouse.leftButton.wasPressedThisFrame)
            {
                Vector3 end = hasHit ? hit.point : camPos + rot * Vector3.forward * 80f;
                tracers.Add(new Tracer { A = camPos + rot * new Vector3(0.3f, -0.3f, 0.5f), B = end, Until = Time.unscaledTime + 0.12f });
                Vector3 sp; Part shot = ShotHit(camPos, rot * Vector3.forward, 80f, out sp);
                if (shot != null) Damage(shot, PlayerShot);
                else if (aimed != null && aimed.Building >= 0 && buildings[aimed.Building].Cores.Count == 0) Damage(aimed, PlayerShot);
            }
            if (testRunning) testTime += dt;

            // 武器座：所在建筑还没被完全摧毁就继续开火（BLD-14）
            for (int i = 0; i < parts.Count; i++)
            {
                var p = parts[i];
                if (Defs[p.Type].Kind != Kind.Weapon || p.Building < 0) continue;
                var b = buildings[p.Building];
                if (b.Dead || b.Cores.Count == 0) continue;
                p.Cool -= dt;
                if (p.Cool > 0f) continue;
                int best = -1; float bd = TurretRange * TurretRange;
                Vector3 from = p.Go.transform.position;
                for (int k = 0; k < bots.Count; k++)
                {
                    float dd = (bots[k].Pos - from).sqrMagnitude;
                    if (dd < bd) { bd = dd; best = k; }
                }
                if (best < 0) continue;
                p.Cool = TurretInterval;
                var bot = bots[best];
                bot.Hp -= TurretDamage;
                tracers.Add(new Tracer { A = from, B = bot.Pos + Vector3.up, Until = Time.unscaledTime + 0.08f });
                if (bot.Hp <= 0f) { bots.RemoveAt(best); kills++; } else bots[best] = bot;
            }
            if (testRunning && clearedAt < 0f && spawned > 0 && bots.Count == 0) clearedAt = testTime;

            // 机器人
            for (int k = 0; k < bots.Count; k++)
            {
                var bot = bots[k];
                if (bot.Runner)
                {
                    // 逃跑：远离最近的、还在工作的武器座
                    Vector3 away = Vector3.zero; float bd = 1e9f;
                    for (int i = 0; i < parts.Count; i++)
                    {
                        var p = parts[i];
                        if (Defs[p.Type].Kind != Kind.Weapon || p.Building < 0 || buildings[p.Building].Dead) continue;
                        Vector3 dv = bot.Pos - p.Go.transform.position; dv.y = 0f;
                        if (dv.sqrMagnitude < bd) { bd = dv.sqrMagnitude; away = dv; }
                    }
                    if (away.sqrMagnitude > 1e-4f) bot.Pos += away.normalized * (RunnerSpeed * dt);
                    bot.Pos.x = Mathf.Clamp(bot.Pos.x, -Arena + 1f, Arena - 1f); bot.Pos.z = Mathf.Clamp(bot.Pos.z, -Arena + 1f, Arena - 1f);
                }
                else
                {
                    // 进攻：走向最近的、所在象限还没被毁的零件，进了射程就打它
                    Part target = null; float bd = 1e9f;
                    for (int i = 0; i < parts.Count; i++)
                    {
                        if (!Live(parts[i])) continue;
                        float dd = (parts[i].Go.transform.position - bot.Pos).sqrMagnitude;
                        if (dd < bd) { bd = dd; target = parts[i]; }
                    }
                    if (target != null)
                    {
                        Vector3 to = target.Go.transform.position - bot.Pos; to.y = 0f;
                        if (to.magnitude > BotRange) bot.Pos += to.normalized * (BotSpeed * dt);
                        else
                        {
                            bot.Cool -= dt;
                            if (bot.Cool <= 0f)
                            {
                                bot.Cool = BotInterval;
                                Vector3 from = bot.Pos + Vector3.up * 1.2f, bp;
                                // 打中的是挡在最外面的那个零件，所以伤害落在朝向机器人的那几个象限上
                                Part hp = ShotHit(from, (target.Go.transform.position - from).normalized, BotRange + 30f, out bp);
                                if (hp != null)
                                {
                                    tracers.Add(new Tracer { A = from, B = bp, Until = Time.unscaledTime + 0.08f, Col = 1 });
                                    Damage(hp, BotDamage);
                                }
                            }
                        }
                    }
                }
                bots[k] = bot;
            }
        }
    }
}
