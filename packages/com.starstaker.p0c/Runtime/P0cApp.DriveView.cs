// 开车时的视线（STN-R99.1，用户 2026-12-21 11:45：“如果玩家在驾驶舱里，那么驾驶舱视角就是受车头方向影响的，玩家可以在座位上摇摆视线，但车窗外的景象肯定是车头方向”；
// 取代 ARC-R239“驾驶舱跟着镜头转”）。第一人称：窗框、窗外始终朝车头，鼠标在座位上左右、上下摇头看，有范围；
// 第三人称：镜头跟在车后面慢慢转过去（细节设计第一节第 2 条）。俯视视角不受影响。
using StarStaker.Sim;
using UnityEngine;

namespace StarStaker.P0c
{
    public partial class P0cApp
    {
        // 摇头的范围（占位，STN-R99.1）：左右各 100 度、上下各 60 度
        const float CarLookYawMax = 100f, CarLookPitchMax = 60f;
        // 镜头跟车头的快慢（每秒）：第一人称几乎贴着车头（只抹平 30Hz 的台阶），第三人称慢慢转过去（占位）
        const float CarHeadingFollowCockpit = 25f, CarHeadingFollowChase = 3f;
        float carLookYaw, carLookPitch, carHeading; bool carLookOn;

        /// <summary>
        /// 开着蓝图搭的载具、在第一或第三人称时：视线按车头加上摇头的角度定（返回真，调用方不再按鼠标自由转视线）。md 是这一帧鼠标挪了多少，locked 为假时不摇头。
        /// 刚坐进去时视线摆正（朝车头、平视）。
        /// </summary>
        bool CarLook(Vector2 md, bool locked)
        {
            if (!AsmDriving || SideView || BoxView) { carLookOn = false; return false; }
            float heading = core.Predicted.Facing * Mathf.Rad2Deg;
            if (!carLookOn) { carLookOn = true; carLookYaw = 0f; carLookPitch = 0f; carHeading = heading; }
            if (locked)
            {
                carLookYaw = Mathf.Clamp(carLookYaw - md.x * LookSens, -CarLookYawMax, CarLookYawMax);   // 鼠标往右，往右看（角度往左为正，和车头同一个方向）
                carLookPitch = Mathf.Clamp(carLookPitch + md.y * LookSens, -CarLookPitchMax, CarLookPitchMax);
            }
            float rate = viewMode == 2 ? CarHeadingFollowCockpit : CarHeadingFollowChase;
            carHeading += Mathf.DeltaAngle(carHeading, heading) * Mathf.Clamp01(Time.unscaledDeltaTime * rate);
            float yaw = carLookYaw * Mathf.Deg2Rad, pitch = carLookPitch * Mathf.Deg2Rad;
            // 车身坐标里朝哪看（座位上摇头），跟着车身歪（翻倒了看出去是歪的，STN-R96 细节设计第二节第 7 条），再转到车头
            lookW = (CarFrame() * new Vector3(Mathf.Cos(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Sin(yaw) * Mathf.Cos(pitch))).normalized;
            return true;
        }

        /// <summary>车身坐标到真实空间：脚下的坐标系 × 车头（跟得慢一点的那个角度）× 车身歪着的样子。车身的 +x 是车头、+z 是左边（同模拟）。</summary>
        Quaternion CarFrame() { return view.FrameRot(SelfRenderPos()) * Quaternion.Euler(0f, -carHeading, 0f) * OwnCarTilt(); }
        /// <summary>开车时镜头的“上”：车身的上（翻倒了跟着歪）。</summary>
        Vector3 CarUpW() { return CarFrame() * Vector3.up; }

        /// <summary>驾驶舱的窗框摆在哪、朝哪：眼睛的位置，朝车头（不跟着摇头转，STN-R99.1）。内部世界的占位小车照旧跟着镜头。</summary>
        Matrix4x4 CockpitPose()
        {
            if (!carLookOn) return cam.transform.localToWorldMatrix;   // 内部世界的占位小车（没有蓝图、车头不转）：照旧跟着镜头
            Quaternion car = CarFrame();
            return Matrix4x4.TRS(cam.transform.position, Quaternion.LookRotation(car * Vector3.right, car * Vector3.up), Vector3.one);   // 窗框朝车头、跟着车身歪
        }
    }
}
