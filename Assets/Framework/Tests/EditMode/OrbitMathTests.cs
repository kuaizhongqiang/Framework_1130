using Framework.Components.CameraControl;
using NUnit.Framework;
using UnityEngine;

namespace Framework.Tests
{
    /// <summary>聚焦环绕的轨道数学：反推与正算必须严格互逆，yaw 符号必须与位置公式同源。</summary>
    /// <remarks>参考实现在这里踩过 180° 翻转的坑（`atan2(dir.x, dir.z)` 与 `atan2(-dir.x, -dir.z)` 差半圈），
    /// 抽成纯函数后用 EditMode 锁住，避免以后改动再翻转一次。</remarks>
    public class OrbitMathTests
    {
        private const float Tolerance = 1e-3f;

        [Test]
        public void TryFromPosition_CameraBehindTarget_IsYawZero()
        {
            float yaw;
            float pitch;
            float radius;

            Assert.IsTrue(OrbitMath.TryFromPosition(new Vector3(0f, 0f, -5f), Vector3.zero, out yaw, out pitch, out radius));

            Assert.AreEqual(0f, yaw, Tolerance, "相机在目标 -Z 方向时 yaw 应为 0");
            Assert.AreEqual(0f, pitch, Tolerance);
            Assert.AreEqual(5f, radius, Tolerance);
        }

        [Test]
        public void TryFromPosition_CameraInFrontOfTarget_IsYaw180()
        {
            float yaw;
            float pitch;
            float radius;

            Assert.IsTrue(OrbitMath.TryFromPosition(new Vector3(0f, 0f, 5f), Vector3.zero, out yaw, out pitch, out radius));

            Assert.AreEqual(180f, Mathf.Abs(yaw), 0.05f, "相机在目标 +Z 方向时 yaw 应为 ±180");
        }

        [Test]
        public void TryFromPosition_CameraRightOfTarget_IsNegative90()
        {
            float yaw;
            float pitch;
            float radius;

            Assert.IsTrue(OrbitMath.TryFromPosition(new Vector3(5f, 0f, 0f), Vector3.zero, out yaw, out pitch, out radius));

            Assert.AreEqual(-90f, yaw, 0.05f, "相机在目标 +X 方向时 yaw 应为 -90（与位置公式同源）");
        }

        [Test]
        public void TryFromPosition_CameraAboveTarget_PitchIsPositive()
        {
            float yaw;
            float pitch;
            float radius;

            Assert.IsTrue(OrbitMath.TryFromPosition(new Vector3(0f, 5f, 0f), Vector3.zero, out yaw, out pitch, out radius));

            Assert.AreEqual(90f, pitch, 0.05f, "正上方看目标时 pitch 为 +90");
        }

        [Test]
        public void TryFromPosition_Coincident_ReturnsFalse()
        {
            float yaw;
            float pitch;
            float radius;

            Assert.IsFalse(OrbitMath.TryFromPosition(Vector3.zero, Vector3.zero, out yaw, out pitch, out radius));
        }

        [Test]
        public void Position_And_TryFromPosition_AreInverse()
        {
            Vector3 target = new Vector3(1.5f, 2f, -3f);
            float[] yaws = { 0f, 45f, 135f, -90f, 180f };
            float[] pitches = { -60f, -20f, 0f, 25f, 70f };
            float[] distances = { 1f, 4f, 12f };

            for (int y = 0; y < yaws.Length; y++)
            {
                for (int p = 0; p < pitches.Length; p++)
                {
                    for (int d = 0; d < distances.Length; d++)
                    {
                        Vector3 camera = OrbitMath.Position(target, yaws[y], pitches[p], distances[d]);

                        float backYaw;
                        float backPitch;
                        float backRadius;

                        Assert.IsTrue(OrbitMath.TryFromPosition(camera, target, out backYaw, out backPitch, out backRadius),
                            "应能反推 yaw=" + yaws[y] + " pitch=" + pitches[p] + " d=" + distances[d]);

                        Assert.AreEqual(distances[d], backRadius, Tolerance);
                        Assert.AreEqual(pitches[p], backPitch, 0.05f, "pitch 应还原");
                        Assert.AreEqual(Mathf.DeltaAngle(yaws[y], backYaw), 0f, 0.05f, "yaw 应还原（含符号）");
                    }
                }
            }
        }

        [Test]
        public void LookRotation_FacesTarget()
        {
            Vector3 target = new Vector3(0f, 0f, 3f);
            Vector3 camera = Vector3.zero;

            Quaternion rotation = OrbitMath.LookRotation(camera, target);

            Assert.AreEqual(0f, Quaternion.Angle(rotation, Quaternion.LookRotation(Vector3.forward)), 0.1f);
        }
    }
}
