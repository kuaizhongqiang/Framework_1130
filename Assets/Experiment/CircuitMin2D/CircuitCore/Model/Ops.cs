using System;

namespace CircuitCore.Model
{
    public enum OpKind
    {
        SwitchOpen,
        SwitchClose,
        ButtonPress,
        ButtonRelease,
        EventInject,
        EventClear,
        LoadTorqueChange,
        FrReset,
        SetLux,
        LimitSwitchSet,
        LineChange,
        SetExpected,
    }

    // A deterministic, replayable operation/fault event.
    public struct OperationEvent
    {
        public double Time;
        public int Sequence;
        public OpKind Kind;
        public int ElementId;
        public int Pole;
        public string Key;
        public double Value;
        public string Text;

        public static OperationEvent Simple(double time, int seq, OpKind kind, int elementId)
        {
            OperationEvent e = new OperationEvent();
            e.Time = time;
            e.Sequence = seq;
            e.Kind = kind;
            e.ElementId = elementId;
            e.Pole = -1;
            e.Key = string.Empty;
            e.Value = 0;
            e.Text = string.Empty;
            return e;
        }
    }

    // Immutable netlist: elements + ideal-connection records (lines / junctions).
    public sealed class Netlist
    {
        public readonly ElementBase[] Elements;   // indexed by ElementId
        public readonly LineElement[] Lines;
        public readonly JunctionElement[] Junctions;
        // AC system frequency (Hz). Adjustable per the approved scope; AC only, no DC/0 Hz.
        public double Frequency = 50.0;

        public Netlist(ElementBase[] elements, LineElement[] lines, JunctionElement[] junctions)
        {
            Elements = elements ?? new ElementBase[0];
            Lines = lines ?? new LineElement[0];
            Junctions = junctions ?? new JunctionElement[0];
        }

        public ElementBase Get(int elementId)
        {
            if (elementId < 0 || elementId >= Elements.Length) return null;
            return Elements[elementId];
        }

        public bool HasSource()
        {
            for (int i = 0; i < Elements.Length; i++)
            {
                ElementBase e = Elements[i];
                if (e == null) continue;
                if (e.TypeKey == "VoltageSource1P" || e.TypeKey == "VoltageSource3P") return true;
            }
            return false;
        }
    }
}
