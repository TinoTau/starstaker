// 卡肉的画面（ARC-R456、R458、R489、R496，用户 2026-12-15：“画面上的卡肉特效按怪物猎人联机效果来”）。
// 什么时候卡、卡多久由服务器定（事件 BossHit：谁打的、打在哪个部位、出手的人停几个 tick）；攻击动作的停顿在模拟里（PlayerMotor 的 StopLeft）。
// 这里只管画面，照怪物猎人联机时的样子：
// - 自己打中的：自己的挥砍停住、被打中的那个部位抖一下并闪白、镜头震一下、打中的地方迸出碎屑（护甲还在是火花，已经破坏是血肉色），开车时车身跟着抖；
// - 别人打中的：只在打中的地方迸出碎屑——自己的镜头不震、自己的动作不停、首领不停。
using StarStaker.Sim;
using StarStaker.Sim.Net;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        // 全部是占位数字
        const float HitShakePart = 0.16f, HitShakeCam = 0.1f, HitShakeCar = 0.07f;   // 抖多大（米）：被打中的部位、镜头、自己的车
        const float HitChipSec = 0.3f;              // 碎屑飞多久

        float hitStopLeft, hitStopTotal;            // 还要停多久、这一次一共停多久
        int hitStopBoss = -1, hitStopPart = -1;
        Vector3 hitChipAt, hitChipOut; float hitChipAge = 99f; bool hitChipArmour;        // 自己打出来的碎屑
        Vector3 otherChipAt, otherChipOut; float otherChipAge = 99f; bool otherChipArmour;  // 别人打出来的（只留最近的一次）

        /// <summary>正在卡肉：自己的挥砍动画这一帧不往下走。</summary>
        bool HitStopped { get { return hitStopLeft > 0f; } }

        /// <summary>服务器说有人的近战打中了巨大化的首领（事件 BossHit）。</summary>
        void BossHitSeen(int attacker, int boss, int part, int stopTicks, Vector3 at)
        {
            bool mine = attacker == core.Entity;
            Vector3 from;
            RemoteEntity a;
            if (mine) { var me = core.Predicted; from = new Vector3(me.Pos.X, me.Y + core.Rules.SightHeight, me.Pos.Z); }
            else if (core.GetRemote(attacker, clockMs, out a)) from = new Vector3(a.Pos.X, a.Y + core.Rules.SightHeight, a.Pos.Z);
            else from = at + Vector3.up;
            Vector3 dir = from - at; dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.up;
            bool armour = part >= 0 && core.BossStage(boss, part) == PartState.Intact;
            if (!mine) { otherChipAt = at + dir * 0.5f; otherChipOut = dir; otherChipAge = 0f; otherChipArmour = armour; return; }
            hitStopLeft = hitStopTotal = Mathf.Max(1, stopTicks) / (float)core.Rules.TickHz; hitStopBoss = boss; hitStopPart = part;
            hitChipAt = at + dir * 0.5f; hitChipOut = dir; hitChipAge = 0f; hitChipArmour = armour;
        }

        /// <summary>每帧走一次（在画单位之前）。</summary>
        void HitStopStep(float dt)
        {
            hitStopLeft = Mathf.Max(0f, hitStopLeft - dt);
            hitChipAge += dt; otherChipAge += dt;
        }

        /// <summary>这一帧的抖动：三个方向各一个 -1 到 1 的数，卡肉快结束时变小。seed 让部位、镜头、车抖得不一样。</summary>
        Vector3 HitJitter(float seed)
        {
            if (hitStopLeft <= 0f) return Vector3.zero;
            float k = hitStopLeft / Mathf.Max(1e-4f, hitStopTotal), t = Time.unscaledTime * 90f + seed;
            return new Vector3(Mathf.Sin(t * 1.7f), Mathf.Sin(t * 2.3f + 1f), Mathf.Sin(t * 1.3f + 2f)) * k;
        }

        /// <summary>首领 id 的部位 part 这一帧要挪多少（身体坐标里）、闪白几成：不是正在被卡的那个部位是零。</summary>
        Vector3 HitPartShake(int id, int part, out float flash)
        {
            flash = 0f;
            if (hitStopLeft <= 0f || id != hitStopBoss || part != hitStopPart) return Vector3.zero;
            flash = hitStopLeft / Mathf.Max(1e-4f, hitStopTotal);
            return HitJitter(part * 7.1f) * HitShakePart;
        }

        Vector3 HitCamShake() { return HitJitter(31f) * HitShakeCam; }
        Vector3 HitCarShake() { return HitJitter(53f) * HitShakeCar; }

        /// <summary>打中的地方迸出的碎屑（护甲：亮黄的火花；已经破坏的部位：血肉色）。</summary>
        void DrawHitChips()
        {
            if (hitChipAge < HitChipSec) view.DrawHitChips(hitChipAt, hitChipOut, hitChipAge / HitChipSec, hitChipArmour);
            if (otherChipAge < HitChipSec) view.DrawHitChips(otherChipAt, otherChipOut, otherChipAge / HitChipSec, otherChipArmour);
        }
    }
}
