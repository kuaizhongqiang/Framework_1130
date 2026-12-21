using CircuitCore.Model;

namespace CircuitView3D
{
    public enum InteractionMode
    {
        Select,
        Place,
        WireFrom,
        ElementOp,
    }

    // Pure interaction state machine. The controller delegates mode transitions here so
    // the same transitions are unit testable without a scene.
    public sealed class InteractionState
    {
        public InteractionMode Mode { get; private set; }
        public string PendingTypeKey { get; private set; }
        public int PendingElementId { get; private set; }
        public int PendingPin { get; private set; }
        public OpKind PendingOp { get; private set; }

        public InteractionState()
        {
            PendingTypeKey = string.Empty;
            PendingElementId = -1;
            PendingPin = -1;
        }

        public void BeginSelect()
        {
            Mode = InteractionMode.Select;
            PendingTypeKey = string.Empty;
            PendingElementId = -1;
            PendingPin = -1;
        }

        public void BeginPlace(string typeKey)
        {
            Mode = InteractionMode.Place;
            PendingTypeKey = typeKey ?? string.Empty;
            PendingElementId = -1;
            PendingPin = -1;
        }

        public bool BeginWire(int elementId, int pinIndex)
        {
            if (elementId < 0 || pinIndex < 0) return false;
            Mode = InteractionMode.WireFrom;
            PendingElementId = elementId;
            PendingPin = pinIndex;
            PendingTypeKey = string.Empty;
            return true;
        }

        public bool BeginElementOp(int elementId, OpKind kind)
        {
            if (elementId < 0) return false;
            Mode = InteractionMode.ElementOp;
            PendingElementId = elementId;
            PendingPin = -1;
            PendingOp = kind;
            PendingTypeKey = string.Empty;
            return true;
        }

        public void Cancel()
        {
            BeginSelect();
        }
    }
}
