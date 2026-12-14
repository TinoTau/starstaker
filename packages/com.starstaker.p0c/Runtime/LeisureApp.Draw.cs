// 休闲场所原型：绘制（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：PlaceCamera、Box、Draw、PartBox
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace StarStaker.P0c
{
    public sealed partial class LeisureApp
    {
        // ------------------------------------------------------------------ 绘制
        void PlaceCamera()
        {
            var rot = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 camPos; Quaternion camRot;
            if (view == 1) { camPos = pos + new Vector3(0f, 1.65f, 0f); camRot = rot; }
            else if (view == 2) { camRot = Quaternion.Euler(58f, 0f, 0f); camPos = pos + new Vector3(0f, 22f, -14f); }
            else { camPos = pos + new Vector3(0f, 2.8f, 0f) - rot * Vector3.forward * 8f; if (camPos.y < 0.5f) camPos.y = 0.5f; camRot = rot; }
            if (entering >= 0)
            {
                // 进门转场（NPC-62），三种视角各不相同
                float k = Mathf.SmoothStep(0f, 1f, enterT);
                Vector3 door = DoorPos(entering), inw = Inward(entering);
                if (view == 1)
                {
                    // 第一人称：转向门，自己走进去，门在眼前打开
                    Vector3 eye = Vector3.Lerp(camPos, door + inw * 2.5f + Vector3.up * 1.65f, k);
                    camRot = Quaternion.Slerp(camRot, Quaternion.LookRotation(inw), Mathf.Clamp01(enterT * 3f)); camPos = eye;
                }
                else if (view == 0)
                {
                    // 第三人称：镜头绕到角色正面，看着他走进门
                    Vector3 walker = Vector3.Lerp(pos, door + inw * 1.5f, k);
                    Vector3 front = walker - inw * 6f + Vector3.up * 2.2f + Vector3.Cross(Vector3.up, inw) * (3f * (1f - k));
                    camPos = Vector3.Lerp(camPos, front, Mathf.Clamp01(enterT * 2.2f)); camRot = Quaternion.Slerp(camRot, Quaternion.LookRotation(walker + Vector3.up * 1.2f - camPos), Mathf.Clamp01(enterT * 2.2f));
                }
                else
                {
                    // 俯视：屋顶掀开，镜头从门这一侧斜着扎进屋里。不转成垂直向下，保持从玩家这边看过去的方向
                    Vector3 over = VenuePos(entering) - inw * Mathf.Lerp(18f, 9f, k) + new Vector3(0f, Mathf.Lerp(22f, 8f, k), 0f);
                    camPos = Vector3.Lerp(camPos, over, k); camRot = Quaternion.Slerp(camRot, Quaternion.LookRotation(VenuePos(entering) + Vector3.up - over), k);
                }
            }
            if (inside == Cinema) CinemaCamera(out camPos, out camRot);
            cam.transform.SetPositionAndRotation(camPos, camRot);
        }

        void Box(Vector3 centre, Vector3 size, Color c, float yawDeg = 0f)
        {
            Graphics.DrawMesh(cube, Matrix4x4.TRS(centre, Quaternion.Euler(0f, yawDeg, 0f), size), Mat(c), 0, null, 0, null, ShadowCastingMode.Off, false);
        }

        void Draw()
        {
            if (inside == Cinema) { DrawCinema(); return; }
            Box(new Vector3(0f, -0.25f, 0f), new Vector3(140f, 0.5f, 60f), new Color(0.30f, 0.36f, 0.30f));
            Box(new Vector3(0f, 0.01f, 0f), new Vector3(96f, 0.05f, 14f), new Color(0.42f, 0.42f, 0.44f)); // 街道
            float ek = entering >= 0 ? Mathf.SmoothStep(0f, 1f, enterT) : 0f;
            for (int i = 0; i < Count; i++)
            {
                Vector3 v = VenuePos(i), d = DoorPos(i), size = VenueSize(i), inw = Inward(i), side = Vector3.Cross(Vector3.up, inw);
                bool me = i == entering;
                // 俯视进门时屋顶掀开，能看见屋里；其余时候屋顶盖着
                if (me && view == 2)
                {
                    Box(v + new Vector3(0f, 0.1f, 0f), new Vector3(size.x, 0.2f, size.z), VenueCol[i] * 0.6f);
                    Box(v + new Vector3(0f, 3f, size.z * 0.5f), new Vector3(size.x, 6f, 0.4f), VenueCol[i]); Box(v + new Vector3(0f, 3f, -size.z * 0.5f), new Vector3(size.x, 6f, 0.4f), VenueCol[i]);
                    Box(v + new Vector3(size.x * 0.5f, 3f, 0f), new Vector3(0.4f, 6f, size.z), VenueCol[i]); Box(v + new Vector3(-size.x * 0.5f, 3f, 0f), new Vector3(0.4f, 6f, size.z), VenueCol[i]);
                    Graphics.DrawMesh(cube, Matrix4x4.TRS(v + new Vector3(-size.x * 0.5f * ek, 6.2f + ek * 7f, 0f), Quaternion.Euler(0f, 0f, ek * 70f), new Vector3(size.x + 0.6f, 0.4f, size.z + 0.6f)), Mat(VenueCol[i] * 0.75f), 0, null, 0, null, ShadowCastingMode.Off, false);
                    Box(v + new Vector3(0f, 0.6f, 0f), new Vector3(3f, 1.2f, 1.4f), new Color(0.45f, 0.30f, 0.18f)); // 屋里的台子
                }
                else
                {
                    Box(v + new Vector3(0f, 3f, 0f), size, VenueCol[i]);
                    Box(v + new Vector3(0f, 6.2f, 0f), new Vector3(size.x + 0.6f, 0.4f, size.z + 0.6f), VenueCol[i] * 0.75f);
                }
                // 门：第一、第三人称进门时向一侧滑开
                float open = me && view != 2 ? Mathf.Clamp01(enterT * 2.5f) : 0f;
                Vector3 doorC = d + inw * 0.95f + Vector3.up * 1.3f + side * (open * 2.3f);
                Graphics.DrawMesh(cube, Matrix4x4.TRS(doorC, Quaternion.LookRotation(inw), new Vector3(2.4f, 2.6f, 0.3f)), Mat(new Color(0.15f, 0.15f, 0.17f)), 0, null, 0, null, ShadowCastingMode.Off, false);
                Box(d + side * 2.4f + Vector3.up * 0.9f, new Vector3(0.7f, 1.8f, 0.45f), new Color(0.90f, 0.85f, 0.75f)); // 工作人员
            }
            for (int i = 0; i < walkers.Count; i++)
                Box(new Vector3(walkers[i].X, 0.9f, walkers[i].Z), new Vector3(0.7f, 1.8f, 0.45f), new Color(0.55f, 0.70f, 0.85f), walkers[i].Dir > 0f ? 90f : -90f);

            // 玩家：第一人称不画自己；进门时走向门里
            Vector3 pp = pos; float pyaw = yaw;
            if (entering >= 0) { pp = Vector3.Lerp(pos, DoorPos(entering) + Inward(entering) * 1.5f, ek); pyaw = Quaternion.LookRotation(Inward(entering)).eulerAngles.y; }
            if (view == 2 && entering < 0) pyaw = 0f;
            var prot = Quaternion.Euler(0f, pyaw, 0f);
            bool drawBody = !(view == 1 && inside < 0);
            float sway = now < soreUntil ? Mathf.Sin(now * 9f) * 8f : 0f; // 两腿酸软：摇摇晃晃
            float lift = bikeUntil > 0f ? 0.45f * FxScale(Gym) : 0f;
            if (drawBody) Graphics.DrawMesh(cube, Matrix4x4.TRS(pp + new Vector3(0f, 0.9f + lift, 0f), prot * Quaternion.Euler(0f, 0f, sway), new Vector3(0.7f, 1.8f, 0.45f)), Mat(new Color(0.90f, 0.25f, 0.22f)), 0, null, 0, null, ShadowCastingMode.Off, false);
            if (bikeUntil > 0f)
            {
                // 单车：车架、车把、两个轮子
                Color dark = new Color(0.15f, 0.15f, 0.18f);
                float bs = FxScale(Gym); // 连赢越多，车越大
                PartBox(pp, prot, new Vector3(0f, 0.55f, 0f) * bs, new Vector3(0.12f, 0.12f, 1.5f) * bs, new Color(0.85f, 0.2f, 0.2f));
                PartBox(pp, prot, new Vector3(0f, 0.95f, 0.6f) * bs, new Vector3(0.7f, 0.08f, 0.08f) * bs, dark);
                PartBox(pp, prot, new Vector3(0f, 0.35f, 0.75f) * bs, new Vector3(0.1f, 0.7f, 0.7f) * bs, dark);
                PartBox(pp, prot, new Vector3(0f, 0.35f, -0.75f) * bs, new Vector3(0.1f, 0.7f, 0.7f) * bs, dark);
            }
            float top = 1.9f + lift;
            // 胜利特效（NPC-69）：同时带着几种时轮换展示，每种 10 秒；大小按连赢层数
            int headCount = 0, showG = -1;
            for (int g = 0; g < Count; g++) if (HeadFx(g) && now < winUntil[g]) headCount++;
            if (headCount > 0)
            {
                int turn = (int)(now / RotateEvery) % headCount;
                for (int g = 0; g < Count; g++) if (HeadFx(g) && now < winUntil[g]) { if (turn == 0) { showG = g; break; } turn--; }
            }
            aceShown = false;
            if (showG >= 0)
            {
                float sc = FxScale(showG);
                Vector3 b0 = pp + new Vector3(0f, top, 0f);
                if (showG == Bar)
                {
                    // 酒吧赢了：一枚不断被抛起来的硬币，在空中翻转
                    float ph = (now * 1.4f) % 1f, up = Mathf.Sin(ph * Mathf.PI) * 0.9f;
                    var flip = prot * Quaternion.Euler(ph * 1440f, 0f, 0f);
                    PartBox(b0 + new Vector3(0f, (0.25f + up) * sc, 0f), flip, Vector3.zero, new Vector3(0.42f, 0.05f, 0.42f) * sc, new Color(1f, 0.82f, 0.2f));
                    PartBox(b0 + new Vector3(0f, (0.25f + up) * sc, 0f), flip, Vector3.zero, new Vector3(0.26f, 0.07f, 0.26f) * sc, new Color(0.85f, 0.62f, 0.1f));
                    top += 1.3f * sc;
                }
                else if (showG == Casino)
                {
                    // 赌场赢了：头顶三张牌，牌面是三个 A
                    for (int k = 0; k < 3; k++)
                    {
                        var fan = prot * Quaternion.Euler(0f, 0f, (1 - k) * 16f);
                        Vector3 lp = new Vector3((k - 1) * 0.34f, 0.42f - Mathf.Abs(k - 1) * 0.05f, 0f) * sc;
                        PartBox(b0, fan, Quaternion.Inverse(fan) * (prot * lp), new Vector3(0.36f, 0.52f, 0.02f) * sc, Color.white);
                        PartBox(b0, fan, Quaternion.Inverse(fan) * (prot * (lp + new Vector3(0f, -0.08f * sc, 0f))), new Vector3(0.12f, 0.12f, 0.03f) * sc, k == 1 ? new Color(0.85f, 0.1f, 0.15f) : new Color(0.1f, 0.1f, 0.12f));
                        aceAt[k] = b0 + prot * (lp + new Vector3(0f, 0.12f * sc, 0f));
                    }
                    aceShown = true;
                    top += 0.8f * sc;
                }
                else if (showG == Garden)
                {
                    // 猫趴在头顶：身子、脑袋、两只耳朵、垂下来的尾巴
                    Color fur = new Color(0.95f, 0.65f, 0.25f);
                    PartBox(b0, prot, new Vector3(0f, 0.15f, -0.05f) * sc, new Vector3(0.5f, 0.28f, 0.7f) * sc, fur);
                    PartBox(b0, prot, new Vector3(0f, 0.28f, 0.38f) * sc, new Vector3(0.34f, 0.3f, 0.3f) * sc, fur);
                    PartBox(b0, prot, new Vector3(-0.11f, 0.48f, 0.38f) * sc, new Vector3(0.1f, 0.12f, 0.08f) * sc, fur); PartBox(b0, prot, new Vector3(0.11f, 0.48f, 0.38f) * sc, new Vector3(0.1f, 0.12f, 0.08f) * sc, fur);
                    PartBox(b0, prot, new Vector3(0.2f + Mathf.Sin(now * 3f) * 0.06f, -0.1f, -0.42f) * sc, new Vector3(0.07f, 0.45f, 0.07f) * sc, fur);
                    top += 0.5f * sc;
                }
                else if (showG == Market)
                {
                    // 一沓发光的钞票：忽明忽暗，外面一圈光
                    float glow = 0.75f + 0.25f * Mathf.Sin(now * 8f);
                    for (int k = 0; k < 5; k++) PartBox(b0, prot, new Vector3(0f, 0.06f + k * 0.07f, 0f) * sc, new Vector3(0.6f, 0.05f, 0.32f) * sc, new Color(0.35f * glow, 1f * glow, 0.45f * glow));
                    PartBox(b0, prot, new Vector3(0f, 0.2f, 0f) * sc, new Vector3(0.9f * glow, 0.02f, 0.6f * glow) * sc, new Color(1f, 1f, 0.6f));
                    top += 0.5f * sc;
                }
                else
                {
                    // 一把旋转发光的锤子，造型与电影院里用的那把一样（灰色锤头、木柄）
                    float hg = 0.8f + 0.2f * Mathf.Sin(now * 7f);
                    var spin = prot * Quaternion.Euler(0f, now * 200f, 0f);
                    PartBox(b0, spin, new Vector3(0f, 0.75f, 0f) * sc, new Vector3(0.62f, 0.34f, 0.34f) * sc, new Color(0.80f * hg, 0.82f * hg, 0.86f * hg));
                    PartBox(b0, spin, new Vector3(0f, 0.35f, 0f) * sc, new Vector3(0.1f, 0.6f, 0.1f) * sc, new Color(0.55f, 0.38f, 0.22f));
                    PartBox(b0, spin, new Vector3(0f, 0.75f, 0f) * sc, new Vector3(0.9f * hg, 0.03f, 0.6f * hg) * sc, new Color(1f, 1f, 0.6f));
                    top += 1.0f * sc;
                }
            }
            for (int i = 0; i < fx.Count; i++)
            {
                string n = fx[i].Name;
                if (n.Contains("想吐"))
                {
                    // 酒吧输了：一脸想吐的表情，脸发绿，鼓着腮帮子，嘴角往下滴
                    PartBox(pp, prot, new Vector3(0f, 1.55f + lift, 0.24f), new Vector3(0.5f, 0.5f, 0.04f), fx[i].Col);
                    PartBox(pp, prot, new Vector3(-0.12f, 1.65f + lift, 0.27f), new Vector3(0.12f, 0.03f, 0.02f), Color.black); PartBox(pp, prot, new Vector3(0.12f, 1.65f + lift, 0.27f), new Vector3(0.12f, 0.03f, 0.02f), Color.black);
                    float puff = 0.06f + 0.03f * Mathf.Sin(now * 5f);
                    PartBox(pp, prot, new Vector3(-0.2f, 1.47f + lift, 0.27f), new Vector3(0.14f, 0.14f, puff), fx[i].Col); PartBox(pp, prot, new Vector3(0.2f, 1.47f + lift, 0.27f), new Vector3(0.14f, 0.14f, puff), fx[i].Col);
                    PartBox(pp, prot, new Vector3(0f, 1.42f + lift, 0.27f), new Vector3(0.14f, 0.05f, 0.02f), new Color(0.35f, 0.5f, 0.15f));
                    float drip = (now * 0.8f) % 1f;
                    PartBox(pp, prot, new Vector3(0.05f, 1.38f + lift - drip * 0.5f, 0.28f), new Vector3(0.05f, 0.09f, 0.03f), new Color(0.45f, 0.65f, 0.2f));
                }
                else if (n.Contains("牌背"))
                {
                    // 赌场输了：头顶三张牌，全是牌背
                    for (int k = 0; k < 3; k++)
                    {
                        var fan = prot * Quaternion.Euler(0f, 0f, (1 - k) * 16f);
                        Vector3 lp = new Vector3((k - 1) * 0.34f, top + 0.42f - Mathf.Abs(k - 1) * 0.05f, 0f);
                        PartBox(pp, fan, Quaternion.Inverse(fan) * (prot * lp), new Vector3(0.36f, 0.52f, 0.02f), fx[i].Col);
                        PartBox(pp, fan, Quaternion.Inverse(fan) * (prot * lp), new Vector3(0.26f, 0.42f, 0.03f), new Color(0.45f, 0.55f, 0.85f));
                    }
                    top += 0.8f;
                }
                else if (n.Contains("锤子"))
                {
                    // 电影院输了（NPC-67）：同一把锤子悬在头后面，一下一下敲在头上
                    float beat = Mathf.Abs(Mathf.Sin(now * 6f)); // 0 是敲到头，1 是举到最高
                    var swing = prot * Quaternion.Euler(-80f * beat, 0f, 0f);
                    Vector3 pivot = pp + prot * new Vector3(0f, top + 0.15f, -0.75f);
                    Graphics.DrawMesh(cube, Matrix4x4.TRS(pivot + swing * new Vector3(0f, 0f, 0.35f), swing, new Vector3(0.1f, 0.1f, 0.7f)), Mat(new Color(0.55f, 0.38f, 0.22f)), 0, null, 0, null, ShadowCastingMode.Off, false);
                    Graphics.DrawMesh(cube, Matrix4x4.TRS(pivot + swing * new Vector3(0f, 0f, 0.75f), swing, new Vector3(0.62f, 0.34f, 0.34f)), Mat(fx[i].Col), 0, null, 0, null, ShadowCastingMode.Off, false);
                }
                else if (n.Contains("脸上"))
                {
                    // 猫像抱脸虫一样扒在脸上：身子贴脸，四条腿抱住头，尾巴甩来甩去
                    PartBox(pp, prot, new Vector3(0f, 1.55f + lift, 0.32f), new Vector3(0.5f, 0.45f, 0.3f), fx[i].Col);
                    for (int k = 0; k < 4; k++) PartBox(pp, prot, new Vector3(k % 2 == 0 ? -0.33f : 0.33f, (k < 2 ? 1.72f : 1.40f) + lift, 0.12f), new Vector3(0.12f, 0.12f, 0.45f), fx[i].Col);
                    PartBox(pp, prot, new Vector3(Mathf.Sin(now * 6f) * 0.15f, 1.2f + lift, 0.38f), new Vector3(0.08f, 0.4f, 0.08f), fx[i].Col);
                }
                else
                {
                    // 赝品：一只倒扣的瓶子，瓶口朝下罩住头
                    PartBox(pp, prot, new Vector3(0f, top - 0.05f, 0f), new Vector3(0.62f, 0.5f, 0.62f), fx[i].Col);
                    PartBox(pp, prot, new Vector3(0f, top + 0.35f, 0f), new Vector3(0.4f, 0.35f, 0.4f), fx[i].Col);
                    PartBox(pp, prot, new Vector3(0f, top + 0.6f, 0f), new Vector3(0.5f, 0.1f, 0.5f), fx[i].Col * 0.8f);
                    top += 0.75f;
                }
            }
            if (hasFortune)
            {
                // 签：一根竹签，顶上一块按吉凶上色的签牌
                Color fc = luck > 0 ? new Color(0.95f, 0.25f, 0.2f) : luck < 0 ? new Color(0.25f, 0.25f, 0.3f) : new Color(0.9f, 0.85f, 0.7f);
                PartBox(pp, prot, new Vector3(0.18f, top + 0.4f, 0f), new Vector3(0.05f, 0.8f, 0.05f), new Color(0.8f, 0.7f, 0.45f));
                PartBox(pp, prot, new Vector3(0.18f, top + 0.85f, 0f), new Vector3(0.22f, 0.3f, 0.04f), fc);
            }
        }

        void PartBox(Vector3 origin, Quaternion rot, Vector3 local, Vector3 size, Color c)
        {
            Graphics.DrawMesh(cube, Matrix4x4.TRS(origin + rot * local, rot, size), Mat(c), 0, null, 0, null, ShadowCastingMode.Off, false);
        }
    }
}
