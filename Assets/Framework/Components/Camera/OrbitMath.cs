using UnityEngine;

namespace Framework.Components.CameraControl
{
    /// <summary>环绕轨道数学：由相机位姿反推 (yaw, pitch, radius)，或由角度正算相机位置。</summary>
    /// <remarks>WHY 单独抽出来：参考实现在这里踩过坑——yaw 必须用 `atan2(-dir.x, -dir.z)` 与正向公式同源，
    /// 写成 `atan2(dir.x, dir.z)` 会差 180°，相机翻到目标另一侧。抽成纯函数才能用 EditMode 锁住这个符号。
    /// 约定：yaw 绕 Y、pitch 为俯仰（正为向下看目标）、distance 为球半径。</remarks>
    public static class OrbitMath
    {
        /// <summary>由相机世界位置反推轨道角与半径；相机与目标重合时返回 false。</summary>
        public static bool TryFromPosition(Vector3 cameraPosition, Vector3 targetPosition,
            out float yaw, out float pitch, out float radius)
        {
            yaw = 0f;
            pitch = 0f;

            Vector3 offset = cameraPosition - targetPosition;
            radius = offset.magnitude;

            if (radius < 1e-4f)
                return false;

            Vector3 direction = offset / radius;
            yaw = Mathf.Atan2(-direction.x, -direction.z) * Mathf.Rad2Deg;
            pitch = Mathf.Asin(Mathf.Clamp(direction.y, -1f, 1f)) * Mathf.Rad2Deg;
            return true;
        }

        /// <summary>由环绕角与半径正算相机世界位置（与 <see cref="TryFromPosition"/> 严格互逆）。</summary>
        public static Vector3 Position(Vector3 targetPosition, float yaw, float pitch, float distance)
        {
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            return targetPosition + rotation * (Vector3.back * distance);
        }

        /// <summary>朝向目标的旋转。</summary>
        public static Quaternion LookRotation(Vector3 cameraPosition, Vector3 targetPosition)
        {
            Vector3 forward = targetPosition - cameraPosition;
            return forward.sqrMagnitude < 1e-8f ? Quaternion.identity : Quaternion.LookRotation(forward);
        }
    }
}
