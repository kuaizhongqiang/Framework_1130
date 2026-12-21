using System;
using NUnit.Framework;
using WireGeometry;
using WireGeometry.Routing;

namespace CircuitMin2D.Tests
{
    public class LayeredGridRouter3DTests
    {
        [Test]
        public void Route_GoesUpAcrossDown_EndpointsExact()
        {
            LayeredGridRouter3D router = new LayeredGridRouter3D { LayerY = 2f, CellSize = 0.25f };
            LinePathResult r = router.Plan(new LinePathRequest
            {
                Start = new Vec3(-2f, 0f, 0f),
                End = new Vec3(2f, 0f, 0f),
            });
            Assert.IsTrue(r.Success, r.FailureReason);
            Assert.AreEqual(-2f, r.Path.Points[0].X, 0.01f);
            Assert.AreEqual(2f, r.Path.Points[r.Path.Points.Length - 1].X, 0.01f);
            Assert.AreEqual(0f, r.Path.Points[0].Y, 1e-4f);
            Assert.AreEqual(0f, r.Path.Points[r.Path.Points.Length - 1].Y, 1e-4f);
            bool layer = false;
            for (int i = 0; i < r.Path.Points.Length; i++)
                if (Math.Abs(r.Path.Points[i].Y - 2f) < 0.01f) layer = true;
            Assert.IsTrue(layer, "route must reach the LayerY plane");
        }

        [Test]
        public void Obstacle_IsAvoided_AndOrthogonal()
        {
            LinePathRequest req = new LinePathRequest
            {
                Start = new Vec3(-3f, 0f, 0f),
                End = new Vec3(3f, 0f, 0f),
                Obstacles = new[] { new Rect2D(-0.5f, -0.5f, 0.5f, 0.5f) },
                Clearance = 1,
                CellSize = 0.25f,
            };
            LinePathResult r = new LayeredGridRouter3D { LayerY = 2f }.Plan(req);
            Assert.IsTrue(r.Success, r.FailureReason);
            Vec3[] pts = r.Path.Points;
            for (int i = 1; i < pts.Length; i++)
            {
                Vec3 a = pts[i - 1];
                Vec3 b = pts[i];
                bool axis = Math.Abs(a.X - b.X) < 1e-4f
                            || Math.Abs(a.Z - b.Z) < 1e-4f
                            || Math.Abs(a.Y - b.Y) < 1e-4f;
                Assert.IsTrue(axis, "segment not axis-aligned at " + i);
                bool inside = b.X > -0.5f && b.X < 0.5f && b.Z > -0.5f && b.Z < 0.5f
                              && Math.Abs(b.Y - 2f) < 0.01f;
                Assert.IsFalse(inside, "path crosses obstacle at point " + i + ": " + b);
            }
        }

        [Test]
        public void Waypoints_AreOrdered()
        {
            LinePathRequest req = new LinePathRequest
            {
                Start = new Vec3(-3f, 0f, 0f),
                End = new Vec3(3f, 0f, 0f),
                Waypoints = new[] { new Vec3(0f, 0f, 2f) },
            };
            LinePathResult r = new LayeredGridRouter3D { LayerY = 2f }.Plan(req);
            Assert.IsTrue(r.Success, r.FailureReason);
            bool hit = false;
            for (int i = 0; i < r.Path.Points.Length; i++)
            {
                Vec3 p = r.Path.Points[i];
                if (Math.Abs(p.X) < 0.3f && Math.Abs(p.Z - 2f) < 0.3f) hit = true;
            }
            Assert.IsTrue(hit, "waypoint not visited");
        }

        [Test]
        public void NoRoute_ReturnsFailureWithFallback()
        {
            LinePathRequest req = new LinePathRequest
            {
                Start = new Vec3(-3f, 0f, 0f),
                End = new Vec3(3f, 0f, 0f),
                MaxExpansions = 1,
            };
            LinePathResult r = new LayeredGridRouter3D { LayerY = 2f }.Plan(req);
            Assert.IsFalse(r.Success);
            Assert.IsNotEmpty(r.FailureReason);
            Assert.AreEqual(2, r.Fallback.Length);
            Assert.AreEqual(req.Start.X, r.Fallback[0].X, 1e-6f);
            Assert.AreEqual(req.End.X, r.Fallback[1].X, 1e-6f);
        }
    }
}
