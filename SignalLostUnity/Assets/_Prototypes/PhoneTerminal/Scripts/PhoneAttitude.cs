// 把手机 motion 的原始读数换算到 Unity 坐标系。
//
// 手机发的是 expo-sensors DeviceMotion 在 Android 上的原始值：
//   r = [α, β, γ]：W3C DeviceOrientation 的欧拉角（弧度），设备坐标 → 地球坐标的旋转 R = Rz(α)·Rx(β)·Ry(γ)
//     （expo 取 SensorManager.getOrientation 的 [-方位, -俯仰, 横滚]）
//   g：含重力的加速度（m/s²），设备坐标；静止时就是重力本身，指向地面（平放屏幕朝上约为 [0, 0, -9.8]）
// 两个坐标系都是右手系：
//   设备：x 指向竖屏时的右边，y 指向竖屏时的顶端（前置摄像头那头），z 垂直屏幕指向看屏幕的人
//   地球：x 东，y 北，z 天
//
// Unity 是左手系，这里约定：
//   世界：x 东，y 天，z 北（交换 y、z）；校准后 z 改为「玩家面向显示器的方向」
//   手机模型的本地坐标：x、y 同设备，z 指向手机背面（屏幕是模型的 -z 面）
// 推导：Unity 里的旋转 = S·R·F（S 交换 y、z，F 翻转 z），把 Rz、Rx、Ry 逐个换到左手系后，
//   = Euler(-β, -α, -γ) · Euler(90, 0, 0)，后者就是 S·F。
// 自检：静止时 Attitude * DeviceToLocal(g) 应接近 (0, -9.8, 0)，即重力在 Unity 里竖直向下。

using UnityEngine;

namespace SignalLost.Prototypes.PhoneTerminal
{
    public static class PhoneAttitude
    {
        private static readonly Quaternion DeviceFrame = Quaternion.Euler(90f, 0f, 0f);

        /// <summary>手机模型在 Unity 世界里的朝向（未校准：世界 z 指向北）</summary>
        public static Quaternion Attitude(in MotionData m) =>
            Quaternion.Euler(-m.Beta * Mathf.Rad2Deg, -m.Alpha * Mathf.Rad2Deg, -m.Gamma * Mathf.Rad2Deg) * DeviceFrame;

        /// <summary>设备坐标里的向量 → 手机模型的本地坐标</summary>
        public static Vector3 DeviceToLocal(Vector3 v) => new(v.x, v.y, -v.z);

        /// <summary>g 换到手机模型的本地坐标</summary>
        public static Vector3 Gravity(in MotionData m) => DeviceToLocal(new Vector3(m.Gx, m.Gy, m.Gz));

        /// <summary>
        /// 水平朝向的校准：返回绕竖直轴的旋转，乘在 Attitude 左边后，玩家面向显示器的方向变成 Unity 的 +z。
        /// 只校准水平朝向，倾斜仍以重力为准。假设校准时玩家面向显示器、横屏拿着手机（App 固定横屏，
        /// 顶端朝左），屏幕朝向自己或平放都可以：
        ///   手机长轴（模型 +y）水平朝左 → 转 90° 得到前方；屏幕朝向玩家时手机背面（模型 +z）也指向前方。
        /// 两个方向按各自的水平分量加权合在一起，平放时只用长轴，竖着拿时只用背面。
        /// </summary>
        public static Quaternion YawCalibration(Quaternion attitude)
        {
            var fromTop = Quaternion.AngleAxis(90f, Vector3.up) * Flat(attitude * Vector3.up);
            var fromBack = Flat(attitude * Vector3.forward);
            var forward = fromTop + fromBack;
            if (forward.sqrMagnitude < 1e-4f) return Quaternion.identity;
            return Quaternion.AngleAxis(-Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg, Vector3.up);
        }

        private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
    }
}
