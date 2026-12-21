using System;
using System.Collections.Generic;
using UnityEngine;
using WireGeometry;

namespace WireMesh
{
    // Port of the VRF LineDraw tube mesh core (Catmull-Rom / cubic Bezier path,
    // sin^2 lateral bulge, rotation-minimizing frame parallel transport).
    // The mesh is filled through a caller-owned UnityEngine.Mesh, matching LineMesh2D.
    public sealed class LineMesh3D
    {
        // Workspace buffers are reused only by the outermost call on the main thread;
        // nested rebuilds reallocate because mesh.vertices/triangles assign whole arrays.
        static Vector3[] s_ScratchVertices;
        static Vector3[] s_ScratchNormals;
        static Vector2[] s_ScratchUv;
        static int[] s_ScratchTriangles;
        static float[] s_ScratchArcLengths;
        static Vector3[] s_ScratchTangents;
        static int s_ScratchDepth;

        private readonly Mesh _mesh;

        public LineMesh3D(Mesh mesh)
        {
            if (mesh == null) throw new ArgumentNullException("mesh");
            _mesh = mesh;
        }

        public Mesh Mesh { get { return _mesh; } }

        public void Clear()
        {
            _mesh.Clear();
        }

        public void UpdateMesh(Vec3[] controlPoints, LineDrawData3D data)
        {
            if (controlPoints == null || controlPoints.Length < 2)
            {
                _mesh.Clear();
                return;
            }
            Vec3[] path = GeneratePath(controlPoints, data);
            UpdateMeshFromPath(path, data);
        }

        public void UpdateMeshFromPath(Vec3[] path, LineDrawData3D data)
        {
            if (path == null || path.Length < 2)
            {
                _mesh.Clear();
                return;
            }
            int pathLen = path.Length;
            int radial = Math.Max(3, data.radialSegments);
            float radius = data.width * 0.5f;
            int vertexCount = pathLen * radial;
            int triCount = (pathLen - 1) * radial * 6;

            bool canReuse = s_ScratchDepth == 0;
            s_ScratchDepth++;
            try
            {
                Vector3[] vertices = GetScratch(canReuse, ref s_ScratchVertices, vertexCount);
                Vector3[] normals = GetScratch(canReuse, ref s_ScratchNormals, vertexCount);
                Vector2[] uv = GetScratch(canReuse, ref s_ScratchUv, vertexCount);
                int[] triangles = GetScratch(canReuse, ref s_ScratchTriangles, triCount);
                float[] arcLengths = GetScratch(canReuse, ref s_ScratchArcLengths, pathLen);
                Vector3[] tangents = GetScratch(canReuse, ref s_ScratchTangents, pathLen);

                arcLengths[0] = 0f;
                for (int i = 1; i < pathLen; i++)
                    arcLengths[i] = arcLengths[i - 1] + Distance(path[i], path[i - 1]);
                float totalLength = arcLengths[pathLen - 1];

                for (int i = 0; i < pathLen; i++)
                {
                    Vector3 tangent = ComputeTangent(path, i);
                    if (Finite(tangent) && SqrMagnitude(tangent) > 1e-12f)
                        tangents[i] = Normalize(tangent);
                    else if (i > 0)
                        tangents[i] = tangents[i - 1];
                    else
                        tangents[i] = Vector3.forward;
                }

                Vector3 frameNormal = ComputeInitialNormal(tangents[0]);
                for (int i = 0; i < pathLen; i++)
                {
                    Vector3 tangent = tangents[i];
                    if (i > 0)
                    {
                        Vector3 prev = tangents[i - 1];
                        float dot = Math.Max(-1f, Math.Min(1f, Dot(prev, tangent)));
                        if (dot < 0.99999f && dot > -0.99999f)
                        {
                            Quaternion q = Quaternion.FromToRotation(prev, tangent);
                            frameNormal = q * frameNormal;
                        }
                    }
                    frameNormal = Orthogonalize(frameNormal, tangent);
                    Vector3 frameBinormal = Cross(tangent, frameNormal);
                    float v = totalLength > 1e-8f
                        ? arcLengths[i] / totalLength
                        : (pathLen > 1 ? (float)i / (pathLen - 1) : 0f);
                    Vector3 p = ToUnity(path[i]);

                    for (int j = 0; j < radial; j++)
                    {
                        float angle = 2f * (float)Math.PI * j / radial;
                        Vector3 radialDir = frameNormal * (float)Math.Cos(angle) + frameBinormal * (float)Math.Sin(angle);
                        if (!Finite(radialDir)) radialDir = frameNormal;
                        radialDir = Normalize(radialDir);
                        int idx = i * radial + j;
                        vertices[idx] = p + radialDir * radius;
                        normals[idx] = radialDir;
                        uv[idx] = new Vector2((float)j / radial, v);
                    }
                }

                int t = 0;
                for (int i = 0; i < pathLen - 1; i++)
                {
                    for (int j = 0; j < radial; j++)
                    {
                        int bl = i * radial + j;
                        int br = i * radial + (j + 1) % radial;
                        int tl = (i + 1) * radial + j;
                        int tr = (i + 1) * radial + (j + 1) % radial;
                        triangles[t++] = bl;
                        triangles[t++] = br;
                        triangles[t++] = tl;
                        triangles[t++] = br;
                        triangles[t++] = tr;
                        triangles[t++] = tl;
                    }
                }

                _mesh.Clear();
                _mesh.vertices = vertices;
                _mesh.normals = normals;
                _mesh.uv = uv;
                _mesh.triangles = triangles;
                _mesh.RecalculateBounds();
            }
            finally
            {
                s_ScratchDepth--;
            }
        }

        public static Vec3[] GeneratePath(Vec3[] controlPoints, LineDrawData3D data)
        {
            if (controlPoints == null || controlPoints.Length < 2) return new Vec3[0];
            int segmentCount = controlPoints.Length - 1;
            int sectionSegments = Math.Max(1, data.sectionSegments);
            int samplesPerSegment = Math.Max(1, sectionSegments / segmentCount);
            int totalSamples = samplesPerSegment * segmentCount + 1;
            Vec3[] path = new Vec3[totalSamples];

            Vec3[] extended = new Vec3[controlPoints.Length + 2];
            extended[0] = Sub(controlPoints[0], Sub(controlPoints[1], controlPoints[0]));
            for (int i = 0; i < controlPoints.Length; i++) extended[i + 1] = controlPoints[i];
            int last = controlPoints.Length - 1;
            extended[extended.Length - 1] = Add(controlPoints[last], Sub(controlPoints[last], controlPoints[last - 1]));

            Vec3 offset = Vec3.Zero;
            float dirLen = Length(data.bulgeDirection);
            if (data.bulgeDistance != 0f && dirLen > 1e-8f)
            {
                float k = data.bulgeDistance / dirLen;
                offset = new Vec3(data.bulgeDirection.X * k, data.bulgeDirection.Y * k, data.bulgeDirection.Z * k);
            }
            bool useBulge = Length(offset) > 1e-12f;
            float handleScale = data.bezierHandleScale > 0f ? data.bezierHandleScale : 1f;

            int idx = 0;
            for (int i = 0; i < segmentCount; i++)
            {
                Vec3 p0 = extended[i];
                Vec3 p1 = extended[i + 1];
                Vec3 p2 = extended[i + 2];
                Vec3 p3 = extended[i + 3];
                Vec3 handle1 = p1;
                Vec3 handle2 = p2;
                if (data.useBezier)
                {
                    float chord = Length(Sub(p2, p1));
                    Vec3 t1 = Normalize(Sub(p2, p0));
                    Vec3 t2 = Normalize(Sub(p3, p1));
                    handle1 = Add(p1, Mul(t1, chord * handleScale / 3f));
                    handle2 = Sub(p2, Mul(t2, chord * handleScale / 3f));
                }
                for (int s = 0; s < samplesPerSegment; s++)
                {
                    float t = (float)s / samplesPerSegment;
                    Vec3 point = data.useBezier ? CubicBezier(p1, handle1, handle2, p2, t) : CatmullRom(p0, p1, p2, p3, t);
                    if (useBulge)
                    {
                        float blend = (float)Math.Sin(Math.PI * t);
                        point = Add(point, Mul(offset, blend * blend));
                    }
                    path[idx++] = point;
                }
            }
            path[idx] = controlPoints[last];
            return path;
        }

        private static Vec3 CubicBezier(Vec3 p0, Vec3 p1, Vec3 p2, Vec3 p3, float t)
        {
            float u = 1f - t;
            float u2 = u * u;
            float t2 = t * t;
            float w0 = u2 * u;
            float w1 = 3f * u2 * t;
            float w2 = 3f * u * t2;
            float w3 = t2 * t;
            return new Vec3(
                w0 * p0.X + w1 * p1.X + w2 * p2.X + w3 * p3.X,
                w0 * p0.Y + w1 * p1.Y + w2 * p2.Y + w3 * p3.Y,
                w0 * p0.Z + w1 * p1.Z + w2 * p2.Z + w3 * p3.Z);
        }

        private static Vec3 CatmullRom(Vec3 p0, Vec3 p1, Vec3 p2, Vec3 p3, float t)
        {
            float t2 = t * t;
            float t3 = t2 * t;
            float s = 0.5f;
            return new Vec3(
                s * (2f * p1.X + (-p0.X + p2.X) * t + (2f * p0.X - 5f * p1.X + 4f * p2.X - p3.X) * t2 + (-p0.X + 3f * p1.X - 3f * p2.X + p3.X) * t3),
                s * (2f * p1.Y + (-p0.Y + p2.Y) * t + (2f * p0.Y - 5f * p1.Y + 4f * p2.Y - p3.Y) * t2 + (-p0.Y + 3f * p1.Y - 3f * p2.Y + p3.Y) * t3),
                s * (2f * p1.Z + (-p0.Z + p2.Z) * t + (2f * p0.Z - 5f * p1.Z + 4f * p2.Z - p3.Z) * t2 + (-p0.Z + 3f * p1.Z - 3f * p2.Z + p3.Z) * t3));
        }

        private static Vector3 ComputeTangent(Vec3[] path, int index)
        {
            if (path.Length == 1) return Vector3.forward;
            if (index == 0) return ToUnity(Sub(path[1], path[0]));
            if (index == path.Length - 1) return ToUnity(Sub(path[index], path[index - 1]));
            return ToUnity(Sub(path[index + 1], path[index - 1]));
        }

        private static Vector3 ComputeInitialNormal(Vector3 tangent)
        {
            Vector3 reference = Math.Abs(tangent.y) < 0.9f ? Vector3.up : Vector3.right;
            Vector3 normal = Vector3.Cross(reference, tangent);
            if (SqrMagnitude(normal) < 1e-8f) normal = Vector3.Cross(Vector3.forward, tangent);
            if (SqrMagnitude(normal) < 1e-8f) normal = Vector3.right;
            return Normalize(normal);
        }

        private static Vector3 Orthogonalize(Vector3 normal, Vector3 tangent)
        {
            normal -= Vector3.Dot(normal, tangent) * tangent;
            if (SqrMagnitude(normal) <= 1e-10f || !Finite(normal)) normal = ComputeInitialNormal(tangent);
            return Normalize(normal);
        }

        private static T[] GetScratch<T>(bool canReuse, ref T[] scratch, int size)
        {
            if (!canReuse || scratch == null || scratch.Length != size)
                scratch = new T[size];
            return scratch;
        }

        private static Vector3 ToUnity(Vec3 v) { return new Vector3(v.X, v.Y, v.Z); }
        private static float Length(Vec3 v) { return (float)Math.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z); }
        private static Vec3 Add(Vec3 a, Vec3 b) { return new Vec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z); }
        private static Vec3 Sub(Vec3 a, Vec3 b) { return new Vec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z); }
        private static Vec3 Mul(Vec3 a, float s) { return new Vec3(a.X * s, a.Y * s, a.Z * s); }
        private static Vec3 Normalize(Vec3 v)
        {
            float len = Length(v);
            return len > 1e-12f ? new Vec3(v.X / len, v.Y / len, v.Z / len) : Vec3.Zero;
        }
        private static float Distance(Vec3 a, Vec3 b) { return Length(Sub(a, b)); }
        private static float Dot(Vector3 a, Vector3 b) { return a.x * b.x + a.y * b.y + a.z * b.z; }
        private static Vector3 Cross(Vector3 a, Vector3 b)
        {
            return new Vector3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        }
        private static float SqrMagnitude(Vector3 v) { return v.x * v.x + v.y * v.y + v.z * v.z; }
        private static Vector3 Normalize(Vector3 v)
        {
            float m = (float)Math.Sqrt(SqrMagnitude(v));
            return m > 1e-12f ? new Vector3(v.x / m, v.y / m, v.z / m) : Vector3.forward;
        }
        private static bool Finite(float v) { return !float.IsNaN(v) && !float.IsInfinity(v); }
        private static bool Finite(Vector3 v) { return Finite(v.x) && Finite(v.y) && Finite(v.z); }
    }
}
