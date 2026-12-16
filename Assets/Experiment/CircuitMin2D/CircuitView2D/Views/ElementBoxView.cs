using UnityEngine;
using TMPro;

namespace CircuitView2D
{
    // An element drawn as an ortho box + TMP text showing name/type/live state.
    public sealed class ElementBoxView
    {
        public GameObject GameObject;
        public TextMeshPro Label;
        public int ElementId;

        public static ElementBoxView Create(int id, string name, Vector2 position, Vector2 size,
                                             Material boxMaterial, TMP_FontAsset font, Transform parent)
        {
            ElementBoxView v = new ElementBoxView();
            v.ElementId = id;
            v.GameObject = new GameObject("Elem_" + name);
            v.GameObject.transform.SetParent(parent, false);
            v.GameObject.transform.position = new Vector3(position.x, position.y, 0);

            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Quad);
            box.name = "Box";
            box.transform.SetParent(v.GameObject.transform, false);
            box.transform.localScale = new Vector3(size.x, size.y, 1);
            BoxCollider col = box.GetComponent<BoxCollider>();
            if (col != null) Object.Destroy(col);
            MeshRenderer mr = box.GetComponent<MeshRenderer>();
            if (mr != null && boxMaterial != null) mr.sharedMaterial = boxMaterial;

            GameObject txt = new GameObject("Label");
            txt.transform.SetParent(v.GameObject.transform, false);
            txt.transform.localPosition = new Vector3(0, 0, -0.01f);
            v.Label = txt.AddComponent<TextMeshPro>();
            if (font != null) v.Label.font = font;
            v.Label.fontSize = 2;
            v.Label.alignment = TextAlignmentOptions.Center;
            v.Label.text = name;
            return v;
        }

        public void UpdateText(string name, string typeKey, string state, double voltage, double current)
        {
            if (Label == null) return;
            Label.text = name + " [" + typeKey + "]\n" + state +
                         "\nV=" + voltage.ToString("F1") + " I=" + current.ToString("F2");
        }
    }
}
