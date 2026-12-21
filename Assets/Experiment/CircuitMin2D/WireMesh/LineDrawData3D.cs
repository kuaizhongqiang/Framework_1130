using System;

namespace WireMesh
{
    // Parameters for the 3D tube mesh. Engine-independent data (WireGeometry.Vec3) so
    // tests and callers can build it without a scene.
    [Serializable]
    public struct LineDrawData3D
    {
        public float width;
        public int sectionSegments;
        public int radialSegments;
        public bool useBezier;
        public float bezierHandleScale;
        public WireGeometry.Vec3 bulgeDirection;
        public float bulgeDistance;

        public static LineDrawData3D Default()
        {
            LineDrawData3D d = new LineDrawData3D();
            d.width = 0.08f;
            d.sectionSegments = 16;
            d.radialSegments = 8;
            d.useBezier = false;
            d.bezierHandleScale = 1f;
            d.bulgeDirection = WireGeometry.Vec3.Zero;
            d.bulgeDistance = 0f;
            return d;
        }
    }
}
