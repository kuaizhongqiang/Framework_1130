using UnityEngine;
using WireGeometry;

namespace WireMesh
{
    // Runtime view of one wire: owns its GameObject + Mesh, reuses buffers.
    public sealed class LineView
    {
        public GameObject GameObject;
        public MeshFilter Filter;
        public MeshRenderer Renderer;
        public Mesh SharedMesh;
        public int LineId;
        public bool InUse;

        public static LineView Create(string name, Material material)
        {
            LineView v = new LineView();
            v.GameObject = new GameObject(name);
            v.Filter = v.GameObject.AddComponent<MeshFilter>();
            v.Renderer = v.GameObject.AddComponent<MeshRenderer>();
            v.SharedMesh = new Mesh();
            v.SharedMesh.name = name + "Mesh";
            v.Filter.sharedMesh = v.SharedMesh;
            if (material != null) v.Renderer.sharedMaterial = material;
            v.InUse = true;
            return v;
        }

        public void SetActive(bool active) { if (GameObject != null) GameObject.SetActive(active); }
        public void Destroy() { if (GameObject != null) Object.Destroy(GameObject); }
    }
}
