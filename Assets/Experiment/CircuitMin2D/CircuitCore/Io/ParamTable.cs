using System;
using System.Collections.Generic;
using CircuitCore.Elements;
using CircuitCore.Model;

namespace CircuitCore.Io
{
    // One parameter-table entry (value + unit + provenance, e.g. "placeholder").
    public sealed class ParamEntry
    {
        public string TypeKey;
        public string Key;
        public double Value;
        public string Unit;
        public string Source;

        public bool IsPlaceholder { get { return string.Equals(Source, "placeholder", StringComparison.OrdinalIgnoreCase); } }
    }

    // Parameter table loaded from Data/params.json. Structure only + placeholder values in this
    // phase; instance overrides in the netlist always win (Resolve merges defaults + overrides).
    // Schema (circuit.params.v1):
    // {
    //   "schema": "circuit.params.v1",
    //   "parameterSets": {
    //     "Contactor": { "CoilR": { "value": 1000, "unit": "ohm", "source": "placeholder" } }
    //   }
    // }
    public sealed class ParamTable
    {
        public const string SchemaId = "circuit.params.v1";

        private readonly Dictionary<string, Dictionary<string, ParamEntry>> _sets =
            new Dictionary<string, Dictionary<string, ParamEntry>>(StringComparer.Ordinal);
        private readonly List<ParamEntry> _entries = new List<ParamEntry>();

        public int TypeCount { get { return _sets.Count; } }
        public int EntryCount { get { return _entries.Count; } }
        public IReadOnlyList<ParamEntry> Entries { get { return _entries; } }

        public static ParamTable LoadFromFile(string path)
        {
            return FromJson(JsonReader.ParseFile(path));
        }

        public static ParamTable Parse(string json)
        {
            return FromJson(JsonReader.Parse(json));
        }

        public static ParamTable FromJson(JsonValue root)
        {
            if (root == null) throw new ArgumentNullException("root");
            string path = "params";
            if (root.Kind != JsonKind.Object) throw new JsonSchemaException(path, "expected object, got " + root.Kind);
            RequireOnlyFields(root, path, new[] { "schema", "parameterSets" });
            string schema = root.RequireString("schema", path);
            if (schema != SchemaId)
                throw new JsonSchemaException("params.schema", "unsupported schema '" + schema + "', expected '" + SchemaId + "'");
            JsonValue sets = root.Require("parameterSets", path);
            string setsPath = "params.parameterSets";
            if (sets.Kind != JsonKind.Object) throw new JsonSchemaException(setsPath, "expected object");

            ParamTable table = new ParamTable();
            for (int i = 0; i < sets.Keys.Count; i++)
            {
                string typeKey = sets.Keys[i];
                string typePath = JsonValue.Child(setsPath, typeKey);
                if (string.IsNullOrEmpty(typeKey))
                    throw new JsonSchemaException(setsPath, "empty element type key");
                JsonValue map = sets[typeKey];
                if (map.Kind != JsonKind.Object)
                    throw new JsonSchemaException(typePath, "expected object of parameters");
                Dictionary<string, ParamEntry> entries = new Dictionary<string, ParamEntry>(StringComparer.Ordinal);
                for (int k = 0; k < map.Keys.Count; k++)
                {
                    string key = map.Keys[k];
                    string keyPath = JsonValue.Child(typePath, key);
                    if (string.IsNullOrEmpty(key))
                        throw new JsonSchemaException(typePath, "empty parameter key");
                    JsonValue entryVal = map[key];
                    if (entryVal.Kind != JsonKind.Object)
                        throw new JsonSchemaException(keyPath, "expected object with value/unit/source");
                    RequireOnlyFields(entryVal, keyPath, new[] { "value", "unit", "source", "note" });
                    double value = entryVal.RequireNumber("value", keyPath);
                    string source = entryVal.RequireString("source", keyPath);
                    if (string.IsNullOrEmpty(source))
                        throw new JsonSchemaException(JsonValue.Child(keyPath, "source"), "source must not be empty");
                    string unit = "";
                    JsonValue unitVal;
                    if (entryVal.TryGet("unit", out unitVal)) unit = unitVal.AsString(JsonValue.Child(keyPath, "unit"));
                    JsonValue noteVal;
                    if (entryVal.TryGet("note", out noteVal)) noteVal.AsString(JsonValue.Child(keyPath, "note"));

                    ParamEntry pe = new ParamEntry();
                    pe.TypeKey = typeKey;
                    pe.Key = key;
                    pe.Value = value;
                    pe.Unit = unit;
                    pe.Source = source;
                    entries.Add(key, pe);
                    table._entries.Add(pe);
                }
                table._sets.Add(typeKey, entries);
            }
            return table;
        }

        private static void RequireOnlyFields(JsonValue obj, string path, string[] allowed)
        {
            for (int i = 0; i < obj.Keys.Count; i++)
            {
                string key = obj.Keys[i];
                bool ok = false;
                for (int a = 0; a < allowed.Length; a++)
                    if (allowed[a] == key) { ok = true; break; }
                if (!ok) throw new JsonSchemaException(JsonValue.Child(path, key), "unknown field");
            }
        }

        public bool HasType(string typeKey)
        {
            return typeKey != null && _sets.ContainsKey(typeKey);
        }

        public bool TryGet(string typeKey, string key, out ParamEntry entry)
        {
            entry = null;
            if (typeKey == null || key == null) return false;
            Dictionary<string, ParamEntry> map;
            if (!_sets.TryGetValue(typeKey, out map)) return false;
            return map.TryGetValue(key, out entry);
        }

        // Defaults for a type key as a fresh ElementParams bag.
        public ElementParams DefaultsFor(string typeKey)
        {
            ElementParams defaults = new ElementParams();
            Dictionary<string, ParamEntry> map;
            if (typeKey != null && _sets.TryGetValue(typeKey, out map))
                foreach (KeyValuePair<string, ParamEntry> kv in map) defaults.SetNumber(kv.Key, kv.Value.Value);
            return defaults;
        }

        // Merge order: table defaults for the type, then instance overrides win.
        public ElementParams Resolve(string typeKey, ElementParams overrides)
        {
            return ElementParams.Merge(DefaultsFor(typeKey), overrides);
        }

        public ElementParams Resolve(ElementBase element)
        {
            if (element == null) throw new ArgumentNullException("element");
            return Resolve(element.TypeKey, element.Params);
        }

        // Replaces each element's Params with merged (defaults + instance overrides) and
        // mirrors numeric values into the library element public fields (T3 elements read fields).
        public void ApplyDefaults(Netlist net)
        {
            if (net == null) throw new ArgumentNullException("net");
            for (int i = 0; i < net.Elements.Length; i++)
            {
                ElementBase e = net.Elements[i];
                if (e == null) continue;
                e.Params = Resolve(e);
                ApplyParamsToFields(e);
            }
        }

        // Mirrors ElementBase.Params numbers into public fields of built-in library elements.
        // Unknown/custom element types keep the merged Params bag only.
        public static void ApplyParamsToFields(ElementBase e)
        {
            if (e == null || e.Params == null) return;
            ElementParams p = e.Params;
            double v;
            Impedance imp = e as Impedance;
            if (imp != null)
            {
                if (p.TryGetNumber("R", out v)) imp.R = v;
                if (p.TryGetNumber("X", out v)) imp.X = v;
                if (p.TryGetNumber("L", out v)) imp.L = v;
                if (p.TryGetNumber("C", out v)) imp.C = v;
                return;
            }
            VoltageSource1P s1 = e as VoltageSource1P;
            if (s1 != null)
            {
                if (p.TryGetNumber("Amplitude", out v)) s1.Amplitude = v;
                if (p.TryGetNumber("Rs", out v)) s1.Rs = v;
                if (p.TryGetNumber("Frequency", out v) && v > 0) s1.Frequency = v;
                if (p.TryGetNumber("PhaseDeg", out v)) s1.PhaseRad = v * Math.PI / 180.0;
                else if (p.TryGetNumber("PhaseRad", out v)) s1.PhaseRad = v;
                return;
            }
            VoltageSource3P s3 = e as VoltageSource3P;
            if (s3 != null)
            {
                if (p.TryGetNumber("LineVoltage", out v)) s3.LineVoltage = v;
                if (p.TryGetNumber("Rs", out v)) s3.Rs = v;
                return;
            }
            Contactor km = e as Contactor;
            if (km != null)
            {
                if (p.TryGetNumber("CoilR", out v)) km.CoilR = v;
                else if (p.TryGetNumber("R", out v)) km.CoilR = v;
                if (p.TryGetNumber("CoilX", out v)) km.CoilX = v;
                else if (p.TryGetNumber("X", out v)) km.CoilX = v;
                if (p.TryGetNumber("Un", out v)) km.Un = v;
                if (p.TryGetNumber("PullRatio", out v)) km.PullRatio = v;
                if (p.TryGetNumber("DropRatio", out v)) km.DropRatio = v;
                if (p.TryGetNumber("PullTimeMs", out v)) km.PullTimeSec = v / 1000.0;
                if (p.TryGetNumber("ReleaseTimeMs", out v)) km.ReleaseTimeSec = v / 1000.0;
                if (p.TryGetNumber("AuxLeadMs", out v)) km.AuxLeadSec = v / 1000.0;
                return;
            }
            TimeRelay kt = e as TimeRelay;
            if (kt != null)
            {
                if (p.TryGetNumber("CoilR", out v)) kt.CoilR = v;
                else if (p.TryGetNumber("R", out v)) kt.CoilR = v;
                if (p.TryGetNumber("CoilX", out v)) kt.CoilX = v;
                else if (p.TryGetNumber("X", out v)) kt.CoilX = v;
                if (p.TryGetNumber("DelaySec", out v)) kt.DelaySec = v;
                if (p.TryGetNumber("ReleaseDelaySec", out v)) kt.ReleaseDelaySec = v;
                return;
            }
            Fuse fu = e as Fuse;
            if (fu != null)
            {
                if (p.TryGetNumber("R", out v)) fu.Resistance = v;
                else if (p.TryGetNumber("Resistance", out v)) fu.Resistance = v;
                if (p.TryGetNumber("I2tLimit", out v)) fu.I2tLimit = v;
                if (p.TryGetNumber("InstantTripCurrent", out v)) fu.InstantTripCurrent = v;
                return;
            }
            Breaker br = e as Breaker;
            if (br != null)
            {
                if (p.TryGetNumber("RatedCurrent", out v)) br.RatedCurrent = v;
                else if (p.TryGetNumber("In", out v)) br.RatedCurrent = v;
                if (p.TryGetNumber("InstantTripMultiple", out v)) br.InstantTripMultiple = v;
                return;
            }
            Lamp lamp = e as Lamp;
            if (lamp != null)
            {
                if (p.TryGetNumber("R", out v)) lamp.R = v;
                if (p.TryGetNumber("OnCurrent", out v)) lamp.OnCurrent = v;
                return;
            }
            PhotoResistor pr = e as PhotoResistor;
            if (pr != null)
            {
                if (p.TryGetNumber("R10", out v)) pr.R10 = v;
                if (p.TryGetNumber("Gamma", out v)) pr.Gamma = v;
                if (p.TryGetNumber("ReferenceLux", out v)) pr.ReferenceLux = v;
                if (p.TryGetNumber("MinR", out v)) pr.MinR = v;
                if (p.TryGetNumber("MaxR", out v)) pr.MaxR = v;
                return;
            }
            PushButton pb = e as PushButton;
            if (pb != null)
            {
                string s;
                if (p.TryGetString("normallyOpen", out s))
                    pb.NormallyClosed = !(string.Equals(s, "true", StringComparison.OrdinalIgnoreCase) || s == "1");
                else if (p.TryGetString("NormallyClosed", out s))
                    pb.NormallyClosed = string.Equals(s, "true", StringComparison.OrdinalIgnoreCase) || s == "1";
                return;
            }
            LimitSwitch ls = e as LimitSwitch;
            if (ls != null)
            {
                string s;
                if (p.TryGetString("normallyOpen", out s))
                    ls.NormallyClosed = !(string.Equals(s, "true", StringComparison.OrdinalIgnoreCase) || s == "1");
                else if (p.TryGetString("NormallyClosed", out s))
                    ls.NormallyClosed = string.Equals(s, "true", StringComparison.OrdinalIgnoreCase) || s == "1";
                return;
            }
            ThermalRelay fr = e as ThermalRelay;
            if (fr != null)
            {
                if (p.TryGetNumber("R", out v)) fr.R = v;
                if (p.TryGetNumber("RatedCurrent", out v) || p.TryGetNumber("In", out v)) fr.RatedCurrent = v;
                if (p.TryGetNumber("ThermalTrip", out v) || p.TryGetNumber("TripThreshold", out v)) fr.TripThreshold = v;
                if (p.TryGetNumber("ResetThreshold", out v) || p.TryGetNumber("ResetRatio", out v)) fr.ResetThreshold = v;
                if (p.TryGetNumber("TauCool", out v) || p.TryGetNumber("CoolTauSec", out v)) fr.TauCool = v;
                if (p.TryGetNumber("HeatRate", out v)) fr.HeatRate = v;
                if (p.TryGetNumber("SettingMultiplier", out v) && v > 0) fr.SettingMultiplier = v;
                return;
            }
            InductionMotor motor = e as InductionMotor;
            if (motor != null)
            {
                if (p.TryGetNumber("R1", out v)) motor.R1 = v;
                if (p.TryGetNumber("X1", out v)) motor.X1 = v;
                if (p.TryGetNumber("Xm", out v)) motor.Xm = v;
                if (p.TryGetNumber("R2", out v)) motor.R2 = v;
                if (p.TryGetNumber("X2", out v)) motor.X2 = v;
                if (p.TryGetNumber("PolePairs", out v)) motor.PolePairs = (int)v;
                if (p.TryGetNumber("Frequency", out v)) motor.Frequency = v;
                if (p.TryGetNumber("J", out v) || p.TryGetNumber("InertiaJ", out v)) motor.J = v;
                if (p.TryGetNumber("B", out v)) motor.B = v;
                if (p.TryGetNumber("TL", out v) || p.TryGetNumber("LoadTorque", out v)) motor.TL = v;
                if (p.TryGetNumber("RatedVoltage", out v) || p.TryGetNumber("Un", out v)) motor.RatedVoltage = v;
                return;
            }
        }

        // Explicit missing-parameter error (never silently uses 0).
        public double Require(ElementBase element, string key)
        {
            if (element == null) throw new ArgumentNullException("element");
            double v;
            if (element.Params != null && element.Params.TryGetNumber(key, out v)) return v;
            throw new InvalidOperationException("missing required parameter '" + key + "' for element " +
                                                element.Id + " (" + element.TypeKey + " '" + element.Name + "')");
        }
    }
}
