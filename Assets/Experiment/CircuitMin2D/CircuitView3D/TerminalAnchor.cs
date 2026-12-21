using UnityEngine;

namespace CircuitView3D
{
    // One terminal anchor under an element prefab. The prefab owns its local transform;
    // Controler raycasts against this component's collider to start/finish a wire.
    public sealed class TerminalAnchor : MonoBehaviour
    {
        public int PinIndex = -1;
        public string PinName = string.Empty;

        public Vector3 LocalPosition { get { return transform.localPosition; } }
        public Quaternion LocalRotation { get { return transform.localRotation; } }
        public Vector3 WorldPosition { get { return transform.position; } }

        public void Configure(int pinIndex, string pinName)
        {
            PinIndex = pinIndex;
            PinName = pinName ?? string.Empty;
        }
    }
}
