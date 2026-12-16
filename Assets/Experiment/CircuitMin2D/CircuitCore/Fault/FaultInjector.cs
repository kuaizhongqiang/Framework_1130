using System;
using System.Collections.Generic;
using CircuitCore.Elements;
using CircuitCore.Model;

namespace CircuitCore.Fault
{
    // Reversible fault injection on a netlist + runtime state array; the solver is untouched.
    //   Short circuit      : insert a zero-impedance ideal line between two terminals (tag "Short")
    //   Open / phase loss  : mark a line RemovedByFault (tag "Open" / "PhaseLoss")
    //   Contact stuck      : per-pole fault via ElementState.SetPoleFault + forced PoleStates
    //   Fuse blown         : per-pole PoleStates=0 (+ Fuse aggregate StateCode)
    //   Parameter drift    : mutate an existing parameter (or Impedance R/X field) and restore later
    //   Overload           : LoadTorqueChange writes Params "LoadTorque"
    //   Reset / clear      : EventClear (by tag/all) and FrReset
    // Fault tags are stored in LineElement.Params string "FaultTag" so L2 rules can relate
    // diagnostics back to the injected line.
    public sealed class FaultInjector
    {
        public const string TagShort = "Short";
        public const string TagOpen = "Open";
        public const string TagPhaseLoss = "PhaseLoss";
        public const string TagContact = "Contact";
        public const string TagFuse = "Fuse";
        public const string TagParam = "Param";
        public const string TagTorque = "LoadTorque";

        private sealed class FaultRecord
        {
            public string Kind;
            public string Tag;
            public int ElementId = -1;
            public int Pole = -1;
            public int LineId = -1;
            public string ParamKey;
            public double OldNumber;
            public bool OldExisted;
            public double OldNumber2;
            public bool OldExisted2;
            public bool OldFlag;
            public double OldFieldValue;
            public bool FieldDrift;
            public int OldPoleFault;
            public bool OldPoleClosed;
            public int[] OldPoleStates;
            public int OldStateCode;
            public LineElement InjectedLine;
        }

        private Netlist _baseNet;
        private Netlist _net;
        private readonly List<LineElement> _injectedLines = new List<LineElement>();
        private readonly List<FaultRecord> _records = new List<FaultRecord>();
        private int _nextInjectedLineId = -1;
        private string _lastError = string.Empty;

        public FaultInjector() { }

        public FaultInjector(Netlist baseNet)
        {
            Bind(baseNet);
        }

        public Netlist BaseNet { get { return _baseNet; } }
        public string LastError { get { return _lastError; } }
        public int FaultCount { get { return _records.Count; } }
        public IReadOnlyList<LineElement> InjectedLines { get { return _injectedLines; } }

        // Netlist including injected short lines. Rebuilt whenever injected lines change.
        public Netlist Net
        {
            get
            {
                if (_net == null) _net = _baseNet;
                return _net;
            }
        }

        public void Bind(Netlist baseNet)
        {
            if (baseNet == null) throw new ArgumentNullException("baseNet");
            if (_baseNet != null && !ReferenceEquals(_baseNet, baseNet))
                throw new InvalidOperationException("FaultInjector is already bound to another netlist");
            _baseNet = baseNet;
            if (_net == null) _net = baseNet;
        }

        // ------------------------------------------------------------------ event dispatch
        public bool Apply(Netlist net, SimState[] states, OperationEvent op)
        {
            Bind(net);
            return Apply(op, states);
        }

        public bool Apply(OperationEvent op, SimState[] states)
        {
            _lastError = string.Empty;
            switch (op.Kind)
            {
                case OpKind.EventInject:
                    return ApplyInject(op, states);
                case OpKind.EventClear:
                    return ApplyClear(op, states);
                case OpKind.LoadTorqueChange:
                    if (op.ElementId < 0) { _lastError = "LoadTorqueChange needs ElementId"; return false; }
                    SetLoadTorque(op.ElementId, op.Value);
                    return true;
                case OpKind.FrReset:
                    return ResetThermalRelay(op.ElementId, states);
                default:
                    return false; // not a fault event; handled by the session
            }
        }

        private bool ApplyInject(OperationEvent op, SimState[] states)
        {
            string key = (op.Key ?? string.Empty).Trim();
            string upper = key.ToUpperInvariant();
            switch (upper)
            {
                case "SHORT":
                    {
                        PinRef a, b;
                        if (!TryParseEndpointPair(op.Text, out a, out b))
                        {
                            _lastError = "Short requires Text='<elem>:<pin>-<elem>:<pin>'";
                            return false;
                        }
                        InjectShort(a, b, TagShort);
                        return true;
                    }
                case "OPENLINE":
                case "OPEN":
                    return OpenLine(op.ElementId, TagOpen);
                case "PHASELOSS":
                case "PHASE_LOSS":
                    return OpenLine(op.ElementId, TagPhaseLoss);
                case "STUCKCLOSED":
                    {
                        int pole = op.Pole >= 0 ? op.Pole : 0;
                        SetContactForce(states, op.ElementId, pole, true);
                        return true;
                    }
                case "STUCKOPEN":
                    {
                        int pole = op.Pole >= 0 ? op.Pole : 0;
                        SetContactForce(states, op.ElementId, pole, false);
                        return true;
                    }
                case "FUSEBLOW":
                    {
                        int pole = op.Pole >= 0 ? op.Pole : 0;
                        BlowFuse(states, op.ElementId, pole);
                        return true;
                    }
                case "PARAMDRIFT":
                    {
                        string k, v;
                        if (!SplitAssignment(op.Text, out k, out v))
                        {
                            _lastError = "ParamDrift requires Text='key=value'";
                            return false;
                        }
                        double parsed;
                        if (!double.TryParse(v, System.Globalization.NumberStyles.Float,
                                             System.Globalization.CultureInfo.InvariantCulture, out parsed))
                        {
                            _lastError = "ParamDrift value is not a number: '" + v + "'";
                            return false;
                        }
                        DriftParam(op.ElementId, k, parsed);
                        return true;
                    }
                case "LOADTORQUE":
                    SetLoadTorque(op.ElementId, op.Value);
                    return true;
                default:
                    throw new ArgumentException("unknown EventInject key: '" + op.Key + "'");
            }
        }

        private bool ApplyClear(OperationEvent op, SimState[] states)
        {
            string key = (op.Key ?? string.Empty).Trim();
            if (key.Length == 0 || string.Equals(key, "All", StringComparison.OrdinalIgnoreCase))
                return ClearAll(states) > 0;
            int cleared = ClearByTag(states, key, op.ElementId);
            if (cleared == 0) _lastError = "no active fault for tag '" + key + "'";
            return cleared > 0;
        }

        // ------------------------------------------------------------------ short circuit
        public LineElement InjectShort(PinRef a, PinRef b, string tag = TagShort)
        {
            if (_baseNet == null) throw new InvalidOperationException("FaultInjector not bound to a netlist");
            ValidatePinRef(a);
            ValidatePinRef(b);
            int id = NextInjectedLineId();
            LineElement line = new LineElement(id, "FaultShort_" + id, a, b, string.Empty);
            line.Params.SetString("FaultTag", string.IsNullOrEmpty(tag) ? TagShort : tag);
            _injectedLines.Add(line);
            FaultRecord rec = new FaultRecord();
            rec.Kind = "Short";
            rec.Tag = line.Params.GetString("FaultTag", TagShort);
            rec.LineId = id;
            rec.InjectedLine = line;
            rec.ElementId = a.ElementId;
            rec.OldFlag = false;
            _records.Add(rec);
            RebuildNet();
            return line;
        }

        public LineElement InjectShort(int elementA, int pinA, int elementB, int pinB, string tag = TagShort)
        {
            return InjectShort(new PinRef(elementA, pinA), new PinRef(elementB, pinB), tag);
        }

        public bool RemoveInjectedLine(int lineId)
        {
            for (int i = 0; i < _records.Count; i++)
            {
                FaultRecord r = _records[i];
                if (r.Kind == "Short" && r.LineId == lineId)
                {
                    _injectedLines.Remove(r.InjectedLine);
                    _records.RemoveAt(i);
                    RebuildNet();
                    return true;
                }
            }
            return false;
        }

        // ------------------------------------------------------------------ open / phase loss
        public bool OpenLine(int lineId, string tag = TagPhaseLoss)
        {
            if (_baseNet == null) throw new InvalidOperationException("FaultInjector not bound to a netlist");
            LineElement line = FindLine(lineId);
            if (line == null) throw new InvalidOperationException("line not found: " + lineId);
            if (line.RemovedByFault)
            {
                _lastError = "line already removed: " + lineId;
                return false;
            }
            FaultRecord rec = new FaultRecord();
            rec.Kind = "Line";
            rec.Tag = string.IsNullOrEmpty(tag) ? TagPhaseLoss : tag;
            rec.LineId = lineId;
            rec.ElementId = line.A.ElementId;
            rec.OldFlag = line.RemovedByFault;
            _records.Add(rec);
            line.RemovedByFault = true;
            line.Params.SetString("FaultTag", rec.Tag);
            return true;
        }

        public bool RestoreLine(int lineId)
        {
            for (int i = 0; i < _records.Count; i++)
            {
                FaultRecord r = _records[i];
                if (r.Kind != "Line" || r.LineId != lineId) continue;
                LineElement line = FindLine(lineId);
                if (line != null)
                {
                    line.RemovedByFault = r.OldFlag;
                    line.Params.SetString("FaultTag", string.Empty);
                }
                _records.RemoveAt(i);
                return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ contact force
        public void SetContactForce(SimState[] states, int elementId, int pole, bool closed)
        {
            if (_baseNet == null) throw new InvalidOperationException("FaultInjector not bound to a netlist");
            if (states == null) throw new ArgumentNullException("states");
            ElementBase e = _baseNet.Get(elementId);
            if (e == null) throw new InvalidOperationException("element not found: " + elementId);
            if (elementId >= states.Length) throw new InvalidOperationException("states shorter than element id " + elementId);
            if (pole < 0) throw new ArgumentOutOfRangeException("pole");

            FaultRecord rec = new FaultRecord();
            rec.Kind = "Contact";
            rec.Tag = TagContact;
            rec.ElementId = elementId;
            rec.Pole = pole;
            rec.OldPoleFault = (int)ElementState.GetPoleFault(in states[elementId], pole);
            rec.OldPoleClosed = states[elementId].PoleClosed(pole);
            _records.Add(rec);

            if (SupportsPoleFault(e.TypeKey))
                ElementState.SetPoleFault(ref states[elementId], pole, closed ? PoleFault.StuckClosed : PoleFault.StuckOpen);
            EnsurePoleArray(ref states[elementId], PoleCountOf(e, pole + 1));
            states[elementId].PoleStates[pole] = closed ? 1 : 0;
        }

        public bool ClearContactForce(SimState[] states, int elementId, int pole)
        {
            bool any = false;
            for (int i = _records.Count - 1; i >= 0; i--)
            {
                FaultRecord r = _records[i];
                if (r.Kind != "Contact" || r.ElementId != elementId || r.Pole != pole) continue;
                if (states != null && elementId >= 0 && elementId < states.Length)
                {
                    ElementBase e = _baseNet == null ? null : _baseNet.Get(elementId);
                    if (e != null && SupportsPoleFault(e.TypeKey))
                        ElementState.SetPoleFault(ref states[elementId], pole, (PoleFault)r.OldPoleFault);
                    if (states[elementId].PoleStates != null && pole < states[elementId].PoleStates.Length)
                        states[elementId].PoleStates[pole] = r.OldPoleClosed ? 1 : 0;
                }
                _records.RemoveAt(i);
                any = true;
            }
            return any;
        }

        // ------------------------------------------------------------------ fuse per-pole blow
        public void BlowFuse(SimState[] states, int elementId, int pole)
        {
            if (_baseNet == null) throw new InvalidOperationException("FaultInjector not bound to a netlist");
            if (states == null) throw new ArgumentNullException("states");
            ElementBase e = _baseNet.Get(elementId);
            if (e == null) throw new InvalidOperationException("element not found: " + elementId);
            if (pole < 0) throw new ArgumentOutOfRangeException("pole");
            if (elementId >= states.Length) throw new InvalidOperationException("states shorter than element id " + elementId);

            FaultRecord rec = new FaultRecord();
            rec.Kind = "Fuse";
            rec.Tag = TagFuse;
            rec.ElementId = elementId;
            rec.Pole = pole;
            rec.OldStateCode = states[elementId].StateCode;
            rec.OldPoleStates = states[elementId].PoleStates != null
                ? (int[])states[elementId].PoleStates.Clone() : null;
            _records.Add(rec);

            EnsurePoleArray(ref states[elementId], PoleCountOf(e, pole + 1));
            states[elementId].PoleStates[pole] = 0;
            if (e.TypeKey == "Fuse")
            {
                int healthy = 0;
                for (int p = 0; p < states[elementId].PoleStates.Length; p++)
                    if (states[elementId].PoleStates[p] == 1) healthy++;
                int total = states[elementId].PoleStates.Length;
                if (healthy == total) states[elementId].StateCode = (int)FuseAggregateState.Intact;
                else if (healthy == 0) states[elementId].StateCode = (int)FuseAggregateState.Blown;
                else states[elementId].StateCode = (int)FuseAggregateState.PartiallyBlown;
            }
        }

        public bool ResetFuse(SimState[] states, int elementId)
        {
            bool any = false;
            for (int i = _records.Count - 1; i >= 0; i--)
            {
                FaultRecord r = _records[i];
                if (r.Kind != "Fuse" || r.ElementId != elementId) continue;
                if (states != null && elementId >= 0 && elementId < states.Length)
                {
                    states[elementId].PoleStates = r.OldPoleStates != null ? (int[])r.OldPoleStates.Clone() : null;
                    states[elementId].StateCode = r.OldStateCode;
                }
                _records.RemoveAt(i);
                any = true;
            }
            return any;
        }

        // ------------------------------------------------------------------ parameter drift
        public void DriftParam(int elementId, string key, double value)
        {
            if (_baseNet == null) throw new InvalidOperationException("FaultInjector not bound to a netlist");
            ElementBase e = _baseNet.Get(elementId);
            if (e == null) throw new InvalidOperationException("element not found: " + elementId);
            if (string.IsNullOrEmpty(key)) throw new ArgumentException("param key required");

            FaultRecord rec = new FaultRecord();
            rec.Kind = "Param";
            rec.Tag = TagParam;
            rec.ElementId = elementId;
            rec.ParamKey = key;

            Impedance imp = e as Impedance;
            if (imp != null && (key == "R" || key == "X"))
            {
                rec.FieldDrift = true;
                rec.OldFieldValue = key == "R" ? imp.R : imp.X;
                if (key == "R") imp.R = value; else imp.X = value;
                if (e.Params != null)
                {
                    double oldP;
                    if (e.Params.TryGetNumber(key, out oldP))
                    {
                        rec.OldExisted = true;
                        rec.OldNumber = oldP;
                        e.Params.SetNumber(key, value);
                    }
                }
                _records.Add(rec);
                return;
            }

            double old;
            if (e.Params == null || !e.Params.TryGetNumber(key, out old))
                throw new InvalidOperationException("parameter '" + key + "' not found on element " + elementId +
                                                    " (" + e.TypeKey + ")");
            rec.OldExisted = true;
            rec.OldNumber = old;
            _records.Add(rec);
            e.Params.SetNumber(key, value);
        }

        public bool ClearDrift(int elementId, string key)
        {
            bool any = false;
            for (int i = _records.Count - 1; i >= 0; i--)
            {
                FaultRecord r = _records[i];
                if (r.Kind != "Param" || r.ElementId != elementId || r.ParamKey != key) continue;
                ElementBase e = _baseNet == null ? null : _baseNet.Get(elementId);
                if (e != null)
                {
                    if (r.FieldDrift)
                    {
                        Impedance imp = e as Impedance;
                        if (imp != null) { if (key == "R") imp.R = r.OldFieldValue; else if (key == "X") imp.X = r.OldFieldValue; }
                    }
                    if (r.OldExisted && e.Params != null) e.Params.SetNumber(key, r.OldNumber);
                }
                _records.RemoveAt(i);
                any = true;
            }
            return any;
        }

        // ------------------------------------------------------------------ load torque (overload)
        public void SetLoadTorque(int motorId, double torqueNm)
        {
            if (_baseNet == null) throw new InvalidOperationException("FaultInjector not bound to a netlist");
            ElementBase e = _baseNet.Get(motorId);
            if (e == null) throw new InvalidOperationException("element not found: " + motorId);
            FaultRecord rec = new FaultRecord();
            rec.Kind = "Torque";
            rec.Tag = TagTorque;
            rec.ElementId = motorId;
            rec.ParamKey = "TL";
            double old;
            if (e.Params != null && e.Params.TryGetNumber("TL", out old))
            {
                rec.OldExisted = true;
                rec.OldNumber = old;
            }
            if (e.Params != null && e.Params.TryGetNumber("LoadTorque", out old))
            {
                rec.OldExisted2 = true;
                rec.OldNumber2 = old;
            }
            _records.Add(rec);
            if (e.Params == null) e.Params = new ElementParams();
            e.Params.SetNumber("TL", torqueNm);
            e.Params.SetNumber("LoadTorque", torqueNm);
            InductionMotor motor = e as InductionMotor;
            if (motor != null) motor.TL = torqueNm;
        }

        public bool ClearLoadTorque(int motorId)
        {
            bool any = false;
            for (int i = _records.Count - 1; i >= 0; i--)
            {
                FaultRecord r = _records[i];
                if (r.Kind != "Torque" || r.ElementId != motorId) continue;
                RestoreTorque(r);
                _records.RemoveAt(i);
                any = true;
            }
            return any;
        }

        private void RestoreTorque(FaultRecord r)
        {
            ElementBase e = _baseNet == null ? null : _baseNet.Get(r.ElementId);
            if (e == null || e.Params == null) return;
            double tl = r.OldExisted ? r.OldNumber : double.NaN;
            double lt = r.OldExisted2 ? r.OldNumber2 : double.NaN;
            e.Params.SetNumber("TL", tl);
            e.Params.SetNumber("LoadTorque", lt);
            InductionMotor motor = e as InductionMotor;
            if (motor != null && r.OldExisted) motor.TL = r.OldNumber;
        }

        // ------------------------------------------------------------------ FR reset
        public bool ResetThermalRelay(int elementId, SimState[] states)
        {
            if (_baseNet == null) return false;
            ElementBase e = _baseNet.Get(elementId);
            if (e == null) { _lastError = "element not found: " + elementId; return false; }
            if (states == null || elementId < 0 || elementId >= states.Length) return false;
            states[elementId].Thermal = 0;
            states[elementId].TimerSec = 0;
            states[elementId].StateCode = 0; // normal
            return true;
        }

        // ------------------------------------------------------------------ clear
        public int ClearAll(SimState[] states)
        {
            int count = _records.Count;
            for (int i = _records.Count - 1; i >= 0; i--)
                RestoreRecord(_records[i], states);
            _records.Clear();
            _injectedLines.Clear();
            RebuildNet();
            return count;
        }

        public int ClearByTag(SimState[] states, string tag, int elementFilter = -1)
        {
            int cleared = 0;
            bool netChanged = false;
            for (int i = _records.Count - 1; i >= 0; i--)
            {
                FaultRecord r = _records[i];
                if (!TagMatches(r, tag)) continue;
                if (elementFilter >= 0 && r.ElementId != elementFilter) continue;
                RestoreRecord(r, states);
                if (r.Kind == "Short") { _injectedLines.Remove(r.InjectedLine); netChanged = true; }
                _records.RemoveAt(i);
                cleared++;
            }
            if (netChanged) RebuildNet();
            return cleared;
        }

        private static bool TagMatches(FaultRecord r, string tag)
        {
            if (string.IsNullOrEmpty(tag)) return false;
            if (string.Equals(r.Tag, tag, StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(tag, "ContactForce", StringComparison.OrdinalIgnoreCase) && r.Kind == "Contact") return true;
            if (string.Equals(tag, "FuseBlow", StringComparison.OrdinalIgnoreCase) && r.Kind == "Fuse") return true;
            if (string.Equals(tag, "ParamDrift", StringComparison.OrdinalIgnoreCase) && r.Kind == "Param") return true;
            if (string.Equals(tag, "OpenLine", StringComparison.OrdinalIgnoreCase) && r.Kind == "Line") return true;
            if (string.Equals(tag, "ShortCircuit", StringComparison.OrdinalIgnoreCase) && r.Kind == "Short") return true;
            return false;
        }

        private void RestoreRecord(FaultRecord r, SimState[] states)
        {
            switch (r.Kind)
            {
                case "Short":
                    break; // caller removes from _injectedLines
                case "Line":
                    {
                        LineElement line = FindLine(r.LineId);
                        if (line != null)
                        {
                            line.RemovedByFault = r.OldFlag;
                            line.Params.SetString("FaultTag", string.Empty);
                        }
                        break;
                    }
                case "Contact":
                    if (states != null && r.ElementId >= 0 && r.ElementId < states.Length)
                    {
                        ElementBase e = _baseNet == null ? null : _baseNet.Get(r.ElementId);
                        if (e != null && SupportsPoleFault(e.TypeKey))
                            ElementState.SetPoleFault(ref states[r.ElementId], r.Pole, (PoleFault)r.OldPoleFault);
                        if (states[r.ElementId].PoleStates != null && r.Pole < states[r.ElementId].PoleStates.Length)
                            states[r.ElementId].PoleStates[r.Pole] = r.OldPoleClosed ? 1 : 0;
                    }
                    break;
                case "Fuse":
                    if (states != null && r.ElementId >= 0 && r.ElementId < states.Length)
                    {
                        states[r.ElementId].PoleStates = r.OldPoleStates != null ? (int[])r.OldPoleStates.Clone() : null;
                        states[r.ElementId].StateCode = r.OldStateCode;
                    }
                    break;
                case "Param":
                    {
                        ElementBase e = _baseNet == null ? null : _baseNet.Get(r.ElementId);
                        if (e != null)
                        {
                            if (r.FieldDrift)
                            {
                                Impedance imp = e as Impedance;
                                if (imp != null)
                                {
                                    if (r.ParamKey == "R") imp.R = r.OldFieldValue;
                                    else if (r.ParamKey == "X") imp.X = r.OldFieldValue;
                                }
                            }
                            if (r.OldExisted && e.Params != null) e.Params.SetNumber(r.ParamKey, r.OldNumber);
                        }
                        break;
                    }
                case "Torque":
                    RestoreTorque(r);
                    break;
            }
        }

        // ------------------------------------------------------------------ helpers
        private void RebuildNet()
        {
            if (_baseNet == null) return;
            if (_injectedLines.Count == 0) { _net = _baseNet; return; }
            LineElement[] all = new LineElement[_baseNet.Lines.Length + _injectedLines.Count];
            Array.Copy(_baseNet.Lines, all, _baseNet.Lines.Length);
            for (int i = 0; i < _injectedLines.Count; i++) all[_baseNet.Lines.Length + i] = _injectedLines[i];
            _net = new Netlist(_baseNet.Elements, all, _baseNet.Junctions);
        }

        private int NextInjectedLineId()
        {
            if (_nextInjectedLineId < 0)
            {
                int max = 0;
                if (_baseNet != null)
                {
                    for (int i = 0; i < _baseNet.Lines.Length; i++)
                        if (_baseNet.Lines[i] != null && _baseNet.Lines[i].Id > max) max = _baseNet.Lines[i].Id;
                }
                _nextInjectedLineId = max + 1;
            }
            return _nextInjectedLineId++;
        }

        private LineElement FindLine(int lineId)
        {
            if (_baseNet != null)
                for (int i = 0; i < _baseNet.Lines.Length; i++)
                    if (_baseNet.Lines[i] != null && _baseNet.Lines[i].Id == lineId) return _baseNet.Lines[i];
            for (int i = 0; i < _injectedLines.Count; i++)
                if (_injectedLines[i].Id == lineId) return _injectedLines[i];
            return null;
        }

        private void ValidatePinRef(PinRef pin)
        {
            if (pin.ElementId < 0) throw new ArgumentOutOfRangeException("pin.ElementId");
            ElementBase e = _baseNet.Get(pin.ElementId);
            if (e == null) throw new InvalidOperationException("element not found: " + pin.ElementId);
            if (pin.PinIndex < 0 || pin.PinIndex >= e.PinCount)
                throw new InvalidOperationException("pin index " + pin.PinIndex + " out of range on element " + pin.ElementId);
        }

        private static bool SupportsPoleFault(string typeKey)
        {
            return typeKey == "KnifeSwitch" || typeKey == "Breaker" || typeKey == "Contactor" ||
                   typeKey == "Relay" || typeKey == "TimeRelay" || typeKey == "LimitSwitch";
        }

        private static int PoleCountOf(ElementBase e, int minimum)
        {
            int n = minimum;
            Contactor km = e as Contactor;
            if (km != null && km.ContactCount > n) n = km.ContactCount;
            KnifeSwitch ks = e as KnifeSwitch;
            if (ks != null && ks.PoleCount > n) n = ks.PoleCount;
            Breaker br = e as Breaker;
            if (br != null && br.PoleCount > n) n = br.PoleCount;
            Fuse fu = e as Fuse;
            if (fu != null && fu.PoleCount > n) n = fu.PoleCount;
            if ((e.TypeKey == "LimitSwitch" || e.TypeKey == "PushButton") && n < 1) n = 1;
            return n;
        }

        private static void EnsurePoleArray(ref SimState s, int length)
        {
            if (s.PoleStates != null && s.PoleStates.Length >= length) return;
            int[] next = new int[length];
            if (s.PoleStates != null) Array.Copy(s.PoleStates, next, s.PoleStates.Length);
            s.PoleStates = next;
        }

        // Parses "<elem>:<pin>-<elem>:<pin>" where elem is id or name and pin is index or name.
        private bool TryParseEndpointPair(string text, out PinRef a, out PinRef b)
        {
            a = default(PinRef);
            b = default(PinRef);
            if (string.IsNullOrEmpty(text)) return false;
            int dash = text.IndexOf('-');
            if (dash <= 0 || dash >= text.Length - 1) return false;
            return TryParseEndpoint(text.Substring(0, dash).Trim(), out a) &&
                   TryParseEndpoint(text.Substring(dash + 1).Trim(), out b);
        }

        private bool TryParseEndpoint(string token, out PinRef pin)
        {
            pin = default(PinRef);
            int colon = token.IndexOf(':');
            if (colon <= 0 || colon >= token.Length - 1) return false;
            string elemTok = token.Substring(0, colon).Trim();
            string pinTok = token.Substring(colon + 1).Trim();
            int elemId;
            if (!int.TryParse(elemTok, out elemId))
            {
                elemId = -1;
                for (int i = 0; i < _baseNet.Elements.Length; i++)
                {
                    ElementBase e = _baseNet.Elements[i];
                    if (e != null && e.Name == elemTok) { elemId = e.Id; break; }
                }
            }
            ElementBase elem = _baseNet.Get(elemId);
            if (elem == null) return false;
            int pinIndex;
            if (!int.TryParse(pinTok, out pinIndex))
            {
                pinIndex = elem.FindPin(pinTok);
                if (pinIndex < 0) return false;
            }
            if (pinIndex < 0 || pinIndex >= elem.PinCount) return false;
            pin = new PinRef(elemId, pinIndex);
            return true;
        }

        private static bool SplitAssignment(string text, out string key, out string value)
        {
            key = string.Empty;
            value = string.Empty;
            if (string.IsNullOrEmpty(text)) return false;
            int eq = text.IndexOf('=');
            if (eq <= 0 || eq >= text.Length - 1) return false;
            key = text.Substring(0, eq).Trim();
            value = text.Substring(eq + 1).Trim();
            return key.Length > 0 && value.Length > 0;
        }
    }
}
