using System.Collections.Generic;
using UnityEngine;

namespace CircuitView3D
{
    // View component attached to every element prefab. It binds terminal anchors that the
    // prefab already owns; it never creates placeholder objects at runtime.
    public sealed class Element3DView : MonoBehaviour
    {
        [SerializeField] private string typeKey = string.Empty;
        [SerializeField] private int elementId = -1;
        [SerializeField] private TerminalAnchor[] terminals = new TerminalAnchor[0];

        public string TypeKey { get { return typeKey; } }
        public int ElementId { get { return elementId; } }
        public TerminalAnchor[] Terminals { get { return terminals ?? new TerminalAnchor[0]; } }

        public void Configure(string key, int id, string[] pins)
        {
            typeKey = key ?? string.Empty;
            elementId = id;

            List<TerminalAnchor> found = new List<TerminalAnchor>();
            GetComponentsInChildren(true, found);
            found.Sort((a, b) => a.PinIndex.CompareTo(b.PinIndex));

            if (pins != null && pins.Length > 0)
            {
                TerminalAnchor[] ordered = new TerminalAnchor[pins.Length];
                for (int i = 0; i < found.Count; i++)
                {
                    TerminalAnchor anchor = found[i];
                    int index = -1;
                    if (!string.IsNullOrEmpty(anchor.PinName))
                    {
                        for (int p = 0; p < pins.Length; p++)
                            if (pins[p] == anchor.PinName) { index = p; break; }
                    }
                    if (index < 0 && anchor.PinIndex >= 0 && anchor.PinIndex < pins.Length && ordered[anchor.PinIndex] == null)
                        index = anchor.PinIndex;
                    if (index < 0 && i < pins.Length && ordered[i] == null) index = i;
                    if (index < 0) continue;
                    anchor.PinIndex = index;
                    if (string.IsNullOrEmpty(anchor.PinName)) anchor.PinName = pins[index];
                    ordered[index] = anchor;
                }
                terminals = ordered;
            }
            else
            {
                terminals = found.ToArray();
            }
        }

        public TerminalAnchor FindTerminal(int pinIndex)
        {
            TerminalAnchor[] list = Terminals;
            if (pinIndex < 0) return null;
            for (int i = 0; i < list.Length; i++)
            {
                TerminalAnchor anchor = list[i];
                if (anchor != null && anchor.PinIndex == pinIndex) return anchor;
            }
            if (pinIndex < list.Length) return list[pinIndex];
            return null;
        }
    }
}
