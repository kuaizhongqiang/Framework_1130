using CircuitCore.Model;

namespace CircuitView3D
{
    public sealed class WireCommandResult
    {
        public bool Ok;
        public string Code = string.Empty;
        public string Message = string.Empty;
        public string EventType = string.Empty;
        public int WireId = -1;
        public int FromId = -1;
        public int FromPin = -1;
        public int ToId = -1;
        public int ToPin = -1;
        public string Label = string.Empty;
    }

    // Validates wire add/remove commands and produces the corresponding event facts.
    public sealed class WireCommandService
    {
        public const string EventWireAdded = "circuit3d.wire.added";
        public const string EventWireRemoved = "circuit3d.wire.removed";

        private readonly RuntimeNetlistBuilder _builder;

        public WireCommandService(RuntimeNetlistBuilder builder)
        {
            _builder = builder;
        }

        public WireCommandResult AddWire(int fromId, int fromPin, int toId, int toPin, string label)
        {
            WireCommandResult result = new WireCommandResult();
            result.FromId = fromId;
            result.FromPin = fromPin;
            result.ToId = toId;
            result.ToPin = toPin;
            result.Label = label ?? string.Empty;

            ElementBase a = _builder.FindElement(fromId);
            ElementBase b = _builder.FindElement(toId);
            if (a == null || b == null)
            {
                result.Code = "missing_terminal";
                result.Message = "wire endpoint element not found";
                return result;
            }
            if (fromPin < 0 || fromPin >= a.PinCount || toPin < 0 || toPin >= b.PinCount)
            {
                result.Code = "missing_terminal";
                result.Message = "pin index out of range";
                return result;
            }
            if (fromId == toId && fromPin == toPin)
            {
                result.Code = "same_terminal";
                result.Message = "a wire cannot join a terminal to itself";
                return result;
            }
            if (FindExisting(fromId, fromPin, toId, toPin) != null)
            {
                result.Code = "duplicate_wire";
                result.Message = "a wire already connects these terminals";
                return result;
            }
            int before = _builder.WireCount;
            if (!_builder.AddWire(fromId, fromPin, toId, toPin, result.Label))
            {
                result.Code = "builder_rejected";
                result.Message = _builder.LastError;
                return result;
            }
            if (_builder.WireCount > before)
            {
                LineElement wire = _builder.Lines[_builder.Lines.Count - 1];
                result.WireId = wire.Id;
            }
            result.Ok = true;
            result.Code = "ok";
            result.EventType = EventWireAdded;
            return result;
        }

        public WireCommandResult RemoveWire(int wireId)
        {
            WireCommandResult result = new WireCommandResult();
            result.WireId = wireId;
            LineElement wire = _builder.FindWire(wireId);
            if (wire == null)
            {
                result.Code = "unknown_wire";
                result.Message = "wire not found";
                return result;
            }
            result.FromId = wire.A.ElementId;
            result.FromPin = wire.A.PinIndex;
            result.ToId = wire.B.ElementId;
            result.ToPin = wire.B.PinIndex;
            result.Label = wire.WireLabel ?? string.Empty;
            if (!_builder.RemoveWire(wireId))
            {
                result.Code = "builder_rejected";
                result.Message = _builder.LastError;
                return result;
            }
            result.Ok = true;
            result.Code = "ok";
            result.EventType = EventWireRemoved;
            return result;
        }

        private LineElement FindExisting(int fromId, int fromPin, int toId, int toPin)
        {
            for (int i = 0; i < _builder.Lines.Count; i++)
            {
                LineElement line = _builder.Lines[i];
                if (line == null) continue;
                bool forward = line.A.ElementId == fromId && line.A.PinIndex == fromPin
                               && line.B.ElementId == toId && line.B.PinIndex == toPin;
                bool reverse = line.A.ElementId == toId && line.A.PinIndex == toPin
                               && line.B.ElementId == fromId && line.B.PinIndex == fromPin;
                if (forward || reverse) return line;
            }
            return null;
        }
    }
}
