// 去好友的最佳产区（STN-R64、R65）：从机库起飞进宇宙，飞船自己亚光速飞过去、俯冲降落，落地后一段镜头从云层下来推到人身后——不直接传送，没有读条的画面。
//   读条藏在航行里（STN-R65“亚光速根据实际读条时间缩短，不是固定值”）：一起飞就在后台取那个产区的数据、连那一局；
//   连好了飞船才飞完最后一段（最短 CruiseMinSec，StarSystemApp.Cruise.cs），没连好就在星球跟前放慢等着。
//   连接的这段时间宇宙的画面照常放：Update 在宇宙里也收消息（spaceJoining），但不画这一局、不发操作，直到落地。
//   落地以后（STN-R65“改成动画，需要镜头调度”）：一闪白（穿出云层），镜头从人头顶高处绕着往下推，ArriveShotSec 后停在平常的位置，人这时才能动。
using StarStaker.Sim;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        bool spaceJoining;   // 人还在宇宙的画面里，后台已经在取产区、连那一局（Update 照样收消息）
        bool spaceLanded;    // 宇宙那边已经俯冲到云层：连好了就收掉宇宙、放落地的镜头
        float arriveStart = -100f;   // 落地镜头开始的时刻（Time.unscaledTime）
        const float ArriveShotSec = 2.6f, ArriveFlashSec = 0.35f;   // 占位：落地镜头多长、开头那一闪白多长
        bool Arriving { get { return Time.unscaledTime - arriveStart < ArriveShotSec; } }

        /// <summary>点好友那一行的五角星：离站进宇宙，飞船自己飞过去；同时在后台连那个产区。</summary>
        System.Collections.IEnumerator SpaceToFriend(ZoneId slot, string friend)
        {
            string zh = "好友 " + friend + " 的最佳产区（" + ColonyWorld.NameOf(slot, true) + "）";
            return SpaceToZone(slot, T("friend " + friend + "'s best zone (" + slot + ")", zh), T("arrived: friend " + friend + "'s best zone (" + slot + ")", "到了：" + zh));
        }

        /// <summary>从空间站自动飞去一个有主人的产区（好友的最佳产区；产区管理柜台的“飞过去”，STN-R67）。label：航行中写的去哪；arrived：落地以后写的那一句。</summary>
        System.Collections.IEnumerator SpaceToZone(ZoneId slot, string label, string arrived)
        {
            yield return SpaceFromStation();
            if (space == null) yield break;
            space.AutoTo = slot;
            space.AutoLabel = label;
            space.AutoReady = () => phase == Phase.Playing;   // 连好了才飞完最后一段
            space.HoldAfterLand = true;                        // 俯冲到云层就停在那，等这边收
            space.OnLand = s => spaceLanded = true;
            arriveNote = arrived;
            yield return JoinFromSpace(slot);
        }

        /// <summary>在宇宙的画面后面取那个产区、连那一局（和 FlyToZone 的游历一样，只是不放过场的字）。取不到就回空间站、在消息栏说原因。</summary>
        System.Collections.IEnumerator JoinFromSpace(ZoneId slot)
        {
            spaceJoining = true; spaceLanded = false;
            zoneWant = slot; pvpAbandoned = false; pvpAfterMsg = "";
            mode = System.Array.IndexOf(ModeKeys, "visit"); pveZone = true; pveFort = null; playingLevel = null; joinMsg = "";
            landedSlot = ZoneId.None; landAt = DevLandAt(); landNear = landAt.x >= 0f;   // 平时是“没挑落点”；测试开关 start-land.txt 写了坐标就落在那里
            yield return JoinMyZone();
            if (phase == Phase.Connecting || phase == Phase.Playing) yield break;
            string why = joinMsg; SpaceJoinFailed(); GoStation(); if (why.Length > 0) Feed(why);
        }

        void SpaceJoinFailed() { LeaveSpace(); spaceJoining = false; spaceLanded = false; arriveNote = ""; }

        /// <summary>
        /// Update 的开头：人在宇宙里时只有“后台在连”才往下走（收消息、握手）。返回 true 是这一帧到此为止。
        /// 连不上（服务器拒绝、断开）：收掉宇宙，照常显示原因。
        /// </summary>
        bool SpaceFrameOnly()
        {
            if (!InSpace) return false;
            if (!spaceJoining) return true;
            if (phase == Phase.Lost) { SpaceJoinFailed(); return false; }
            return phase != Phase.Connecting && phase != Phase.Playing;
        }

        /// <summary>连好了（Playing）而人还在宇宙里：没落地就接着等（不画这一局、不发操作）；落地了就收掉宇宙、开始落地的镜头。返回 true 是这一帧到此为止。</summary>
        bool SpaceHoldOrLand()
        {
            if (!InSpace) return false;
            if (!spaceLanded) return true;
            LeaveSpace(); spaceJoining = false; spaceLanded = false;
            arriveStart = Time.unscaledTime;
            return true;
        }

        /// <summary>
        /// 落地的镜头（每帧在平常的镜头摆好以后）：从人头顶高处、转开 120 度的地方，一边往下推一边绕回来，最后正好是平常的位置和朝向。
        /// </summary>
        void ArrivalShot()
        {
            if (!Arriving || core.Entity < 0) return;
            float k = Mathf.SmoothStep(0f, 1f, (Time.unscaledTime - arriveStart) / ArriveShotSec);
            Vector3 focus = view.ToWorld(SelfRenderPos()), endOff = cam.transform.position - focus;
            Quaternion endRot = cam.transform.rotation; float endFov = cam.fieldOfView;
            Vector3 up = view.ToWorld(SelfRenderPos() + Vector3.up) - focus; up = up.sqrMagnitude > 1e-6f ? up.normalized : Vector3.up;
            Vector3 startOff = Quaternion.AngleAxis(-120f, up) * endOff * 0.6f + up * 70f;   // 占位：从多高、转开多少开始
            Vector3 off = Vector3.Slerp(startOff.normalized, endOff.normalized, k) * Mathf.Lerp(startOff.magnitude, endOff.magnitude, k);
            cam.transform.position = focus + off;
            cam.transform.rotation = Quaternion.Slerp(Quaternion.LookRotation(-off, up), endRot, k * k);
            cam.fieldOfView = Mathf.Lerp(60f, endFov, k);
        }

        /// <summary>落地镜头开头的一闪白（穿出云层）：在界面最上面盖一层，很快褪掉。</summary>
        void ArrivalFlash(float w, float h)
        {
            float t = Time.unscaledTime - arriveStart;
            if (t < 0f || t >= ArriveFlashSec) return;
            var old = GUI.color; GUI.color = new Color(1f, 1f, 1f, 1f - t / ArriveFlashSec);
            GUI.DrawTexture(new Rect(0f, 0f, w, h), Texture2D.whiteTexture); GUI.color = old;
        }
    }
}
