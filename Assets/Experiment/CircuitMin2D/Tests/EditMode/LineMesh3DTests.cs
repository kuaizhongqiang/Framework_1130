using System;
using UnityEngine;
using WireGeometry;
using WireMesh;
using NUnit.Framework;

namespace CircuitMin2D.Tests
{
    public class LineMesh3DTests
    {
        private Mesh _m;
        private LineMesh3D _mesh;

        [SetUp]
        public void SetUp()
        {
            _m = new Mesh();
            _mesh = new LineMesh3D(_m);
        }

        [TearDown]
        public void TearDown()
        {
            if (_m != null) UnityEngine.Object.DestroyImmediate(_m);
        }

        [Test]
        public void StraightLine_VertexAndTriangleCounts()
        {
            LineDrawData3D data = LineDrawData3D.Default();
            data.width = 0.1f;
            data.sectionSegments = 4;
            data.radialSegments = 8;
            _mesh.UpdateMesh(new[] { new Vec3(0f, 0f, 0f), new Vec3(1f, 0f, 0f) }, data);
            Assert.AreEqual(5 * 8, _m.vertexCount);
            Assert.AreEqual(4 * 8 * 6, _m.triangles.Length);
            Vector3[] verts = _m.vertices;
            Assert.AreEqual(5 * 8, verts.Length);
            for (int i = 0; i < verts.Length; i++) AssertFinite(verts[i]);
            Assert.Greater(verts[0].x, -0.01f);
            float maxX = float.MinValue;
            for (int i = 0; i < verts.Length; i++) if (verts[i].x > maxX) maxX = verts[i].x;
            Assert.Greater(maxX, 0.99f);
        }

        [Test]
        public void VerticalLine_NormalsUnitAndFinite()
        {
            LineDrawData3D data = LineDrawData3D.Default();
            data.width = 0.08f;
            data.sectionSegments = 4;
            data.radialSegments = 8;
            _mesh.UpdateMesh(new[] { new Vec3(0f, 0f, 0f), new Vec3(0f, 1f, 0f) }, data);
            Vector3[] verts = _m.vertices;
            Vector3[] normals = _m.normals;
            Assert.Greater(verts.Length, 0);
            Assert.AreEqual(verts.Length, normals.Length);
            for (int i = 0; i < verts.Length; i++)
            {
                AssertFinite(verts[i]);
                AssertFinite(normals[i]);
                Assert.AreEqual(1f, normals[i].magnitude, 1e-3f, "normal must be unit length at " + i);
            }
            Vector2[] uv = _m.uv;
            for (int i = 0; i < uv.Length; i++)
            {
                Assert.IsFalse(float.IsNaN(uv[i].x) || float.IsNaN(uv[i].y));
                Assert.GreaterOrEqual(uv[i].y, -1e-4f);
                Assert.LessOrEqual(uv[i].y, 1.0001f);
            }
        }

        [Test]
        public void BezierAndBulge_ProducesGeometry()
        {
            LineDrawData3D data = LineDrawData3D.Default();
            data.width = 0.06f;
            data.sectionSegments = 8;
            data.radialSegments = 6;
            data.useBezier = true;
            data.bulgeDirection = new Vec3(0f, 0f, 1f);
            data.bulgeDistance = 0.5f;
            Vec3[] ctrl = { new Vec3(0f, 0f, 0f), new Vec3(1f, 0f, 0f), new Vec3(2f, 0f, 0f) };
            Vec3[] path = LineMesh3D.GeneratePath(ctrl, data);
            Assert.Greater(path.Length, 3);
            float maxZ = 0f;
            for (int i = 0; i < path.Length; i++) if (path[i].Z > maxZ) maxZ = path[i].Z;
            Assert.Greater(maxZ, 0.1f, "sin^2 bulge offset should appear in Z");
            Assert.AreEqual(0f, path[0].Z, 1e-4f);
            Assert.AreEqual(0f, path[path.Length - 1].Z, 1e-4f);

            _mesh.UpdateMesh(ctrl, data);
            Assert.Greater(_m.vertexCount, 0);
            Assert.Greater(_m.triangles.Length, 0);
            Vector3[] verts = _m.vertices;
            bool bulgeVisible = false;
            for (int i = 0; i < verts.Length; i++)
            {
                AssertFinite(verts[i]);
                if (verts[i].z > 0.1f) bulgeVisible = true;
            }
            Assert.IsTrue(bulgeVisible, "bulge must be present in generated tube vertices");
        }

        [Test]
        public void DuplicatePoints_AllComponentsFinite()
        {
            LineDrawData3D data = LineDrawData3D.Default();
            data.width = 0.05f;
            data.sectionSegments = 4;
            data.radialSegments = 6;
            Vec3[] ctrl = { new Vec3(0f, 0f, 0f), new Vec3(0f, 0f, 0f), new Vec3(0f, 0f, 0f) };
            _mesh.UpdateMesh(ctrl, data);
            Assert.Greater(_m.vertexCount, 0);
            Vector3[] verts = _m.vertices;
            Vector3[] normals = _m.normals;
            for (int i = 0; i < verts.Length; i++)
            {
                AssertFinite(verts[i]);
                AssertFinite(normals[i]);
                Assert.AreEqual(1f, normals[i].magnitude, 1e-3f);
            }
        }

        [Test]
        public void TooFewPoints_Clears()
        {
            LineDrawData3D data = LineDrawData3D.Default();
            _mesh.UpdateMesh(new[] { new Vec3(0f, 0f, 0f), new Vec3(1f, 0f, 0f) }, data);
            Assert.Greater(_m.vertexCount, 0);
            _mesh.UpdateMesh(new[] { new Vec3(0f, 0f, 0f) }, data);
            Assert.AreEqual(0, _m.vertexCount);
            _mesh.UpdateMesh(null, data);
            Assert.AreEqual(0, _m.vertexCount);
        }

        private static void AssertFinite(Vector3 v)
        {
            Assert.IsFalse(float.IsNaN(v.x) || float.IsInfinity(v.x), "x not finite");
            Assert.IsFalse(float.IsNaN(v.y) || float.IsInfinity(v.y), "y not finite");
            Assert.IsFalse(float.IsNaN(v.z) || float.IsInfinity(v.z), "z not finite");
        }
    }
}
