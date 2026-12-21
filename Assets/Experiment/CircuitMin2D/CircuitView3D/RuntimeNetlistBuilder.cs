using System;
using System.Collections.Generic;
using System.IO;
using CircuitCore.Elements;
using CircuitCore.Io;
using CircuitCore.Model;
using UnityEngine;

namespace CircuitView3D
{
    // Runtime netlist builder for the 3D circuit view. It keeps a mutable list of elements
    // and wires, validates them, and projects them to CircuitCore's sparse Netlist.
    public sealed class RuntimeNetlistBuilder
    {
        private const int FirstWireId = 100000;

        private readonly List<ElementBase> _elements = new List<ElementBase>();
        private readonly List<LineElement> _lines = new List<LineElement>();
        private readonly List<string> _errors = new List<string>();
        private int _nextLineId = FirstWireId;

        public string LastError
        {
            get { return _errors.Count == 0 ? string.Empty : string.Join("; ", _errors.ToArray()); }
        }

        public int ElementCount { get { return _elements.Count; } }
        public int WireCount { get { return _lines.Count; } }
        public IList<ElementBase> Elements { get { return _elements; } }
        public IList<LineElement> Lines { get { return _lines; } }

        public void Clear()
        {
            _elements.Clear();
            _lines.Clear();
            _errors.Clear();
            _nextLineId = FirstWireId;
        }

        // ---- programmatic building ----

        public bool AddElement(string typeKey, int id)
        {
            return AddElement(typeKey, id, typeKey + "_" + id, null);
        }

        public bool AddElement(string typeKey, int id, string name, ElementParams parameters)
        {
            if (string.IsNullOrEmpty(typeKey)) { _errors.Add("typeKey is empty"); return false; }
            if (id < 0) { _errors.Add("element id must be >= 0: " + id); return false; }
            if (FindElement(id) != null) { _errors.Add("duplicate element id " + id); return false; }
            if (string.IsNullOrEmpty(name)) name = typeKey + "_" + id;
            for (int i = 0; i < _elements.Count; i++)
                if (string.Equals(_elements[i].Name, name, StringComparison.Ordinal)) { _errors.Add("duplicate element name " + name); return false; }

            try
            {
                ElementParams p = parameters != null ? parameters : CreateDefaultParams(typeKey);
                ElementSpec spec = new ElementSpec();
                spec.Id = id;
                spec.Name = name;
                spec.TypeKey = typeKey;
                spec.Params = p;
                ElementBase element = NetlistJson.CreateBuiltIn(spec);
                element.Id = id;
                element.Name = name;
                element.TypeKey = typeKey;
                element.Params = ElementParams.Merge(p, element.Params);
                ParamTable.ApplyParamsToFields(element);
                _elements.Add(element);
                return true;
            }
            catch (Exception ex)
            {
                _errors.Add(ex.Message);
                return false;
            }
        }

        private static ElementParams CreateDefaultParams(string typeKey)
        {
            ElementParams p = new ElementParams();
            switch (typeKey)
            {
                case "VoltageSource1P":
                    p.SetNumber("Amplitude", 380);
                    p.SetNumber("Rs", 0.1);
                    break;
                case "VoltageSource3P":
                    p.SetNumber("LineVoltage", 380);
                    p.SetNumber("Rs", 0.1);
                    break;
                case "Resistor":
                    p.SetNumber("R", 1000);
                    break;
                case "Impedance":
                    p.SetNumber("R", 100);
                    p.SetNumber("X", 0);
                    break;
            }
            return p;
        }

        public bool AddWire(int fromId, int fromPin, int toId, int toPin, string wireLabel = "")
        {
            ElementBase a = FindElement(fromId);
            if (a == null) { _errors.Add("wire endpoint element not found: " + fromId); return false; }
            ElementBase b = FindElement(toId);
            if (b == null) { _errors.Add("wire endpoint element not found: " + toId); return false; }
            if (fromPin < 0 || fromPin >= a.PinCount)
            {
                _errors.Add("pin out of range: element " + fromId + " pin " + fromPin);
                return false;
            }
            if (toPin < 0 || toPin >= b.PinCount)
            {
                _errors.Add("pin out of range: element " + toId + " pin " + toPin);
                return false;
            }

            int lineId = _nextLineId++;
            LineElement line = new LineElement(lineId, "L" + lineId,
                new PinRef(fromId, fromPin), new PinRef(toId, toPin), wireLabel ?? string.Empty);
            _lines.Add(line);
            return true;
        }

        public bool AddWire(string fromElement, string fromPinName, string toElement, string toPinName, string wireLabel = "")
        {
            ElementBase a = FindElementByName(fromElement);
            if (a == null) { _errors.Add("wire endpoint element not found: " + fromElement); return false; }
            ElementBase b = FindElementByName(toElement);
            if (b == null) { _errors.Add("wire endpoint element not found: " + toElement); return false; }
            return AddWire(a.Id, a.FindPin(fromPinName), b.Id, b.FindPin(toPinName), wireLabel);
        }

        public bool RemoveElement(int id)
        {
            ElementBase element = FindElement(id);
            if (element == null) { _errors.Add("remove: element not found " + id); return false; }
            _elements.Remove(element);
            for (int i = _lines.Count - 1; i >= 0; i--)
                if (_lines[i].A.ElementId == id || _lines[i].B.ElementId == id) _lines.RemoveAt(i);
            return true;
        }

        public bool RemoveWire(int lineId)
        {
            for (int i = 0; i < _lines.Count; i++)
                if (_lines[i].Id == lineId)
                {
                    _lines.RemoveAt(i);
                    return true;
                }
            _errors.Add("remove: wire not found " + lineId);
            return false;
        }

        public ElementBase FindElement(int id)
        {
            for (int i = 0; i < _elements.Count; i++)
                if (_elements[i].Id == id) return _elements[i];
            return null;
        }

        public ElementBase FindElementByName(string name)
        {
            for (int i = 0; i < _elements.Count; i++)
                if (string.Equals(_elements[i].Name, name, StringComparison.Ordinal)) return _elements[i];
            return null;
        }

        public LineElement FindWire(int lineId)
        {
            for (int i = 0; i < _lines.Count; i++)
                if (_lines[i].Id == lineId) return _lines[i];
            return null;
        }

        // ---- fixed demo data ----

        public static string ResolveDataDir()
        {
            string underAssets = Path.Combine(Application.dataPath, "Experiment", "CircuitMin2D", "Data");
            if (Directory.Exists(underAssets)) return underAssets;
            DirectoryInfo parent = Directory.GetParent(Application.dataPath);
            string root = parent != null ? parent.FullName : Directory.GetCurrentDirectory();
            string alt = Path.Combine(root, "Assets", "Experiment", "CircuitMin2D", "Data");
            if (Directory.Exists(alt)) return alt;
            return underAssets;
        }

        public bool LoadFixedDemo()
        {
            return LoadDemoCircuit("circuit3d_demo.json");
        }

        public bool LoadFixedDemoWithQf()
        {
            return LoadDemoCircuit("circuit3d_demo_qf.json");
        }

        public bool LoadDemoCircuit(string circuitFileName)
        {
            string dir = ResolveDataDir();
            try
            {
                string paramsPath = Path.Combine(dir, "params.json");
                string netPath = Path.Combine(dir, "circuits", circuitFileName);
                ParamTable table = ParamTable.LoadFromFile(paramsPath);
                Netlist net = NetlistJson.LoadFile(netPath, table);
                AdoptNetlist(net);
                ScaleMotorForDeltaDemo(net);
                return true;
            }
            catch (Exception ex)
            {
                _errors.Add("load " + circuitFileName + " failed: " + ex.Message);
                return false;
            }
        }

        // WebGL-safe entry: JSON supplied from a serialized TextAsset (no File IO).
        public bool LoadFromJson(string netlistJson, string paramsJson)
        {
            try
            {
                ParamTable table = string.IsNullOrEmpty(paramsJson) ? null : ParamTable.Parse(paramsJson);
                Netlist net = NetlistJson.Parse(netlistJson, table);
                AdoptNetlist(net);
                ScaleMotorForDeltaDemo(net);
                return true;
            }
            catch (Exception ex)
            {
                _errors.Add("load json failed: " + ex.Message);
                return false;
            }
        }

        private void AdoptNetlist(Netlist net)
        {
            Clear();
            for (int i = 0; i < net.Elements.Length; i++)
                if (net.Elements[i] != null) _elements.Add(net.Elements[i]);
            for (int i = 0; i < net.Lines.Length; i++)
                if (net.Lines[i] != null) _lines.Add(net.Lines[i]);
        }

        // Same delta-winding nameplate scaling the 2D demo applies after NetlistJson load.
        private static void ScaleMotorForDeltaDemo(Netlist net)
        {
            if (net == null) return;
            for (int i = 0; i < net.Elements.Length; i++)
            {
                InductionMotor motor = net.Elements[i] as InductionMotor;
                if (motor == null) continue;
                motor.R1 *= 3.0;
                motor.R2 *= 3.0;
                motor.X1 *= 3.0;
                motor.X2 *= 3.0;
                motor.Xm *= 3.0;
                motor.Params.SetNumber("R1", motor.R1);
                motor.Params.SetNumber("R2", motor.R2);
                motor.Params.SetNumber("X1", motor.X1);
                motor.Params.SetNumber("X2", motor.X2);
                motor.Params.SetNumber("Xm", motor.Xm);
            }
        }

        // ---- projection ----

        public bool TryBuild(out Netlist net, out SimState[] initialStates, out string error)
        {
            return TryBuild(out net, out initialStates, out error, null);
        }

        public bool TryBuild(out Netlist net, out SimState[] initialStates, out string error, SimState[] previousStates)
        {
            net = null;
            initialStates = null;
            error = string.Empty;

            if (_errors.Count > 0)
            {
                error = LastError;
                return false;
            }
            if (_elements.Count == 0)
            {
                error = "no elements";
                return false;
            }

            int maxId = -1;
            HashSet<int> ids = new HashSet<int>();
            for (int i = 0; i < _elements.Count; i++)
            {
                ElementBase e = _elements[i];
                if (e == null) { error = "null element"; return false; }
                if (!ids.Add(e.Id)) { error = "duplicate element id " + e.Id; return false; }
                if (e.Id > maxId) maxId = e.Id;
            }

            ElementBase[] elements = new ElementBase[maxId + 1];
            for (int i = 0; i < _elements.Count; i++)
            {
                ElementBase e = _elements[i];
                elements[e.Id] = e;
            }

            LineElement[] lines = new LineElement[_lines.Count];
            for (int i = 0; i < _lines.Count; i++)
            {
                LineElement l = _lines[i];
                if (l == null) { error = "null line"; return false; }
                ElementBase a = elements[l.A.ElementId];
                ElementBase b = elements[l.B.ElementId];
                if (a == null || b == null)
                {
                    error = "dangling wire " + l.Id + ": endpoint element not found";
                    return false;
                }
                if (l.A.PinIndex < 0 || l.A.PinIndex >= a.PinCount ||
                    l.B.PinIndex < 0 || l.B.PinIndex >= b.PinCount)
                {
                    error = "wire " + l.Id + " pin out of range";
                    return false;
                }
                lines[i] = l;
            }

            net = new Netlist(elements, lines, new JunctionElement[0]);
            initialStates = new SimState[maxId + 1];
            for (int id = 0; id <= maxId; id++)
            {
                ElementBase e = elements[id];
                if (e == null) { initialStates[id] = SimState.Default(); continue; }
                if (previousStates != null && id < previousStates.Length)
                    initialStates[id] = previousStates[id].Clone();
                else
                    initialStates[id] = InitialStateFor(e);
            }
            return true;
        }

        public static SimState InitialStateFor(ElementBase e)
        {
            if (e == null) return SimState.Default();
            switch (e.TypeKey)
            {
                case "KnifeSwitch": return ((KnifeSwitch)e).InitialState();
                case "Breaker": return ((Breaker)e).InitialState();
                case "Fuse": return ((Fuse)e).InitialState();
                case "PushButton": return ((PushButton)e).InitialState();
                case "Contactor":
                case "Relay": return ((Contactor)e).InitialState();
                case "TimeRelay": return ((TimeRelay)e).InitialState();
                case "Lamp": return ((Lamp)e).InitialState();
                case "LimitSwitch": return ((LimitSwitch)e).InitialState();
                case "PhotoResistor": return ((PhotoResistor)e).InitialState();
                case "ThermalRelay": return ThermalRelay.InitialState();
                case "InductionMotor": return InductionMotor.InitialState();
                case "PiecewiseLinearElement": return PiecewiseLinearElement.InitialState();
                default: return SimState.Default();
            }
        }
    }
}
