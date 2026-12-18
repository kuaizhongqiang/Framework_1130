using System;
using System.Collections.Generic;
using CircuitCore.Elements;
using CircuitCore.Model;

namespace CircuitCore.Io
{
    // Parsed element description handed to the element factory.
    public sealed class ElementSpec
    {
        public int Id;
        public string Name;
        public string TypeKey;
        public ElementParams Params = new ElementParams(); // merged: table defaults + instance overrides
        public ElementParams Overrides;                    // raw instance params from the netlist JSON
        public PinSpec[] Pins;                             // optional JSON pins (for custom factories)
        public string Path = "";
    }

    public delegate ElementBase ElementFactory(ElementSpec spec);

    // Adapter matching CircuitCore.Elements.ElementRegistry.Create(string typeKey, int id, string name).
    public delegate ElementBase ElementRegistryFactory(string typeKey, int id, string name);

    // Loads a Netlist from JSON (schema circuit.netlist.v1). Instance params override the
    // parameter table; unknown fields, wrong types and missing required fields raise
    // JsonSchemaException with the field path. Built-in types are constructed directly;
    // other types require a factory delegate (e.g. wrapping T3 ElementRegistry).
    public static class NetlistJson
    {
        public const string SchemaId = "circuit.netlist.v1";

        public static Netlist LoadFile(string path, ParamTable table = null, ElementFactory factory = null)
        {
            return FromJson(JsonReader.ParseFile(path), table, factory);
        }

        public static Netlist Parse(string json, ParamTable table = null, ElementFactory factory = null)
        {
            return FromJson(JsonReader.Parse(json), table, factory);
        }

        public static Netlist LoadFile(string path, ParamTable table, ElementRegistryFactory factory)
        {
            return FromJson(JsonReader.ParseFile(path), table, factory);
        }

        public static Netlist Parse(string json, ParamTable table, ElementRegistryFactory factory)
        {
            return FromJson(JsonReader.Parse(json), table, factory);
        }

        public static Netlist FromJson(JsonValue root, ParamTable table, ElementRegistryFactory factory)
        {
            if (factory == null) throw new ArgumentNullException("factory");
            return FromJson(root, table, (ElementFactory)(spec => factory(spec.TypeKey, spec.Id, spec.Name)));
        }

        public static Netlist FromJson(JsonValue root, ParamTable table = null, ElementFactory factory = null)
        {
            if (root == null) throw new ArgumentNullException("root");
            const string path = "netlist";
            if (root.Kind != JsonKind.Object) throw new JsonSchemaException(path, "expected object, got " + root.Kind);
            RequireOnlyFields(root, path, new[] { "schema", "elements", "lines", "junctions" });
            string schema = root.RequireString("schema", path);
            if (schema != SchemaId)
                throw new JsonSchemaException("netlist.schema", "unsupported schema '" + schema + "', expected '" + SchemaId + "'");
            JsonValue elemsVal = root.Require("elements", path);
            if (elemsVal.Kind != JsonKind.Array) throw new JsonSchemaException("netlist.elements", "expected array");

            List<ElementBase> parsed = new List<ElementBase>();
            Dictionary<int, ElementBase> byId = new Dictionary<int, ElementBase>();
            Dictionary<string, int> nameToId = new Dictionary<string, int>(StringComparer.Ordinal);
            int maxId = -1;
            for (int i = 0; i < elemsVal.Count; i++)
            {
                string ep = JsonValue.Index("netlist.elements", i);
                JsonValue ev = elemsVal[i];
                if (ev.Kind != JsonKind.Object) throw new JsonSchemaException(ep, "expected object");
                RequireOnlyFields(ev, ep, new[] { "id", "name", "type", "params", "pins" });
                int id = ev.RequireInt("id", ep);
                if (id < 0) throw new JsonSchemaException(JsonValue.Child(ep, "id"), "id must be >= 0");
                if (id > 100000) throw new JsonSchemaException(JsonValue.Child(ep, "id"), "id too large");
                if (byId.ContainsKey(id)) throw new JsonSchemaException(JsonValue.Child(ep, "id"), "duplicate element id " + id);
                string name = ev.RequireString("name", ep);
                if (string.IsNullOrEmpty(name)) throw new JsonSchemaException(JsonValue.Child(ep, "name"), "name must not be empty");
                if (nameToId.ContainsKey(name)) throw new JsonSchemaException(JsonValue.Child(ep, "name"), "duplicate element name '" + name + "'");
                string type = ev.RequireString("type", ep);
                if (string.IsNullOrEmpty(type)) throw new JsonSchemaException(JsonValue.Child(ep, "type"), "type must not be empty");

                ElementParams overrides = new ElementParams();
                JsonValue pv;
                if (ev.TryGet("params", out pv))
                {
                    if (pv.Kind != JsonKind.Object) throw new JsonSchemaException(JsonValue.Child(ep, "params"), "expected object");
                    ParseParams(pv, JsonValue.Child(ep, "params"), overrides);
                }
                PinSpec[] pins = null;
                JsonValue pinsVal;
                if (ev.TryGet("pins", out pinsVal))
                    pins = ParsePins(pinsVal, JsonValue.Child(ep, "pins"));

                ElementSpec spec = new ElementSpec();
                spec.Id = id;
                spec.Name = name;
                spec.TypeKey = type;
                spec.Pins = pins;
                spec.Path = ep;
                spec.Overrides = overrides;
                spec.Params = table != null ? table.Resolve(type, overrides) : overrides;

                ElementBase element = factory != null ? factory(spec) : CreateBuiltIn(spec);
                if (element == null)
                    throw new JsonSchemaException(JsonValue.Child(ep, "type"), "element factory returned null for '" + type + "'");
                element.Id = id;
                element.Name = name;
                element.TypeKey = type;
                // Constructor-published params are defaults; merged table/instance params win.
                ElementParams ctorParams = element.Params;
                element.Params = ElementParams.Merge(ctorParams, spec.Params);
                if (pins != null) element.Pins = pins;
                // Mirror merged params into public fields of built-in element classes so both
                // registry-created and factory-created elements honor netlist overrides.
                ParamTable.ApplyParamsToFields(element);

                parsed.Add(element);
                byId[id] = element;
                nameToId[name] = id;
                if (id > maxId) maxId = id;
            }

            ElementBase[] elements = new ElementBase[maxId + 1];
            for (int i = 0; i < parsed.Count; i++) elements[parsed[i].Id] = parsed[i];

            Resolver res = new Resolver(byId, nameToId);

            List<LineElement> lines = new List<LineElement>();
            JsonValue linesVal;
            if (root.TryGet("lines", out linesVal))
            {
                if (linesVal.Kind != JsonKind.Array) throw new JsonSchemaException("netlist.lines", "expected array");
                HashSet<int> lineIds = new HashSet<int>();
                for (int i = 0; i < linesVal.Count; i++)
                {
                    string lp = JsonValue.Index("netlist.lines", i);
                    JsonValue lv = linesVal[i];
                    if (lv.Kind != JsonKind.Object) throw new JsonSchemaException(lp, "expected object");
                    RequireOnlyFields(lv, lp, new[] { "id", "a", "b", "wireLabel", "removedByFault" });
                    int id = lv.RequireInt("id", lp);
                    if (id < 0) throw new JsonSchemaException(JsonValue.Child(lp, "id"), "id must be >= 0");
                    if (!lineIds.Add(id)) throw new JsonSchemaException(JsonValue.Child(lp, "id"), "duplicate line id " + id);
                    PinRef a = res.ResolveEndpoint(lv.Require("a", lp), JsonValue.Child(lp, "a"));
                    PinRef b = res.ResolveEndpoint(lv.Require("b", lp), JsonValue.Child(lp, "b"));
                    string wireLabel = "";
                    JsonValue wl;
                    if (lv.TryGet("wireLabel", out wl)) wireLabel = wl.AsString(JsonValue.Child(lp, "wireLabel"));
                    bool removed = false;
                    JsonValue rv;
                    if (lv.TryGet("removedByFault", out rv)) removed = rv.AsBool(JsonValue.Child(lp, "removedByFault"));
                    LineElement line = new LineElement(id, "L" + id, a, b, wireLabel);
                    line.RemovedByFault = removed;
                    lines.Add(line);
                }
            }

            List<JunctionElement> junctions = new List<JunctionElement>();
            JsonValue junctionsVal;
            if (root.TryGet("junctions", out junctionsVal))
            {
                if (junctionsVal.Kind != JsonKind.Array) throw new JsonSchemaException("netlist.junctions", "expected array");
                HashSet<int> junctionIds = new HashSet<int>();
                for (int i = 0; i < junctionsVal.Count; i++)
                {
                    string jp = JsonValue.Index("netlist.junctions", i);
                    JsonValue jv = junctionsVal[i];
                    if (jv.Kind != JsonKind.Object) throw new JsonSchemaException(jp, "expected object");
                    RequireOnlyFields(jv, jp, new[] { "id", "name", "terminals" });
                    int id = jv.RequireInt("id", jp);
                    if (id < 0) throw new JsonSchemaException(JsonValue.Child(jp, "id"), "id must be >= 0");
                    if (!junctionIds.Add(id)) throw new JsonSchemaException(JsonValue.Child(jp, "id"), "duplicate junction id " + id);
                    string name = "J" + id;
                    JsonValue nv;
                    if (jv.TryGet("name", out nv)) name = nv.AsString(JsonValue.Child(jp, "name"));
                    JsonValue termsVal = jv.Require("terminals", jp);
                    if (termsVal.Kind != JsonKind.Array) throw new JsonSchemaException(JsonValue.Child(jp, "terminals"), "expected array");
                    if (termsVal.Count < 2) throw new JsonSchemaException(JsonValue.Child(jp, "terminals"), "junction needs at least 2 terminals");
                    PinRef[] terms = new PinRef[termsVal.Count];
                    for (int k = 0; k < termsVal.Count; k++)
                        terms[k] = res.ResolveEndpoint(termsVal[k], JsonValue.Index(JsonValue.Child(jp, "terminals"), k));
                    junctions.Add(new JunctionElement(id, name, terms));
                }
            }

            return new Netlist(elements, lines.ToArray(), junctions.ToArray());
        }

        private static void ParseParams(JsonValue obj, string path, ElementParams target)
        {
            for (int i = 0; i < obj.Keys.Count; i++)
            {
                string key = obj.Keys[i];
                string kp = JsonValue.Child(path, key);
                if (string.IsNullOrEmpty(key)) throw new JsonSchemaException(path, "empty parameter key");
                JsonValue v = obj[key];
                if (v.Kind == JsonKind.Number) target.SetNumber(key, v.AsNumber(kp));
                else if (v.Kind == JsonKind.String) target.SetString(key, v.AsString(kp));
                else if (v.Kind == JsonKind.Bool)
                {
                    target.SetString(key, v.BoolValue ? "true" : "false");
                    target.SetNumber(key, v.BoolValue ? 1 : 0);
                }
                else throw new JsonSchemaException(kp, "parameter value must be a number, string or bool, got " + v.Kind);
            }
        }

        private static PinSpec[] ParsePins(JsonValue arr, string path)
        {
            if (arr.Kind != JsonKind.Array) throw new JsonSchemaException(path, "expected array");
            PinSpec[] pins = new PinSpec[arr.Count];
            for (int i = 0; i < arr.Count; i++)
            {
                string ip = JsonValue.Index(path, i);
                JsonValue pv = arr[i];
                if (pv.Kind != JsonKind.Object) throw new JsonSchemaException(ip, "expected object");
                RequireOnlyFields(pv, ip, new[] { "name", "role", "polarity" });
                string name = pv.RequireString("name", ip);
                PinRole role = PinRole.Terminal;
                JsonValue rv;
                if (pv.TryGet("role", out rv)) role = ParseRole(rv.AsString(JsonValue.Child(ip, "role")), JsonValue.Child(ip, "role"));
                int polarity = 0;
                JsonValue pol;
                if (pv.TryGet("polarity", out pol)) polarity = pol.AsInt(JsonValue.Child(ip, "polarity"));
                pins[i] = new PinSpec(name, role, polarity);
            }
            return pins;
        }

        private static PinRole ParseRole(string s, string path)
        {
            switch (s)
            {
                case "Terminal": return PinRole.Terminal;
                case "Coil": return PinRole.Coil;
                case "MainContact": return PinRole.MainContact;
                case "AuxContact": return PinRole.AuxContact;
                case "ThermalElement": return PinRole.ThermalElement;
                case "Internal": return PinRole.Internal;
                default: throw new JsonSchemaException(path, "unknown pin role '" + s + "'");
            }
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

        private sealed class Resolver
        {
            private readonly Dictionary<int, ElementBase> _byId;
            private readonly Dictionary<string, int> _nameToId;

            public Resolver(Dictionary<int, ElementBase> byId, Dictionary<string, int> nameToId)
            {
                _byId = byId;
                _nameToId = nameToId;
            }

            public PinRef ResolveEndpoint(JsonValue v, string path)
            {
                if (v.Kind == JsonKind.String)
                {
                    string s = v.AsString(path);
                    int colon = s.IndexOf(':');
                    if (colon <= 0 || colon >= s.Length - 1)
                        throw new JsonSchemaException(path, "endpoint must be '<element>:<pin>', got '" + s + "'");
                    string elemTok = s.Substring(0, colon).Trim();
                    string pinTok = s.Substring(colon + 1).Trim();
                    return ResolveParts(elemTok, pinTok, path, false);
                }
                if (v.Kind == JsonKind.Object)
                {
                    RequireOnlyFields(v, path, new[] { "element", "elementId", "pin", "pinIndex" });
                    string elemTok;
                    JsonValue ev;
                    if (v.TryGet("element", out ev)) elemTok = ev.AsString(JsonValue.Child(path, "element"));
                    else if (v.TryGet("elementId", out ev)) elemTok = ev.AsInt(JsonValue.Child(path, "elementId")).ToString();
                    else throw new JsonSchemaException(path, "endpoint object needs 'element' or 'elementId'");
                    string pinTok;
                    JsonValue pv;
                    bool pinIsIndex;
                    if (v.TryGet("pin", out pv))
                    {
                        pinTok = pv.Kind == JsonKind.Number
                            ? pv.AsInt(JsonValue.Child(path, "pin")).ToString()
                            : pv.AsString(JsonValue.Child(path, "pin"));
                        // 'pin' with a number still follows the legacy pin-name-first rule
                        // (e.g. pin "1" names the first pin). Use 'pinIndex' for a true index.
                        pinIsIndex = false;
                    }
                    else if (v.TryGet("pinIndex", out pv))
                    {
                        pinTok = pv.AsInt(JsonValue.Child(path, "pinIndex")).ToString();
                        pinIsIndex = true; // integer index, never a pin name
                    }
                    else throw new JsonSchemaException(path, "endpoint object needs 'pin' or 'pinIndex'");
                    return ResolveParts(elemTok, pinTok, path, pinIsIndex);
                }
                throw new JsonSchemaException(path, "endpoint must be string or object, got " + v.Kind);
            }

            private PinRef ResolveParts(string elemTok, string pinTok, string path, bool pinIsIndex)
            {
                int elemId;
                ElementBase elem = null;
                if (int.TryParse(elemTok, out elemId))
                {
                    if (elemId < 0) throw new JsonSchemaException(path, "element id must be >= 0");
                    _byId.TryGetValue(elemId, out elem);
                }
                else
                {
                    if (!_nameToId.TryGetValue(elemTok, out elemId))
                        throw new JsonSchemaException(path, "unknown element '" + elemTok + "'");
                    _byId.TryGetValue(elemId, out elem);
                }
                if (elem == null)
                {
                    int rawIndex;
                    if (!int.TryParse(pinTok, out rawIndex))
                        throw new JsonSchemaException(path, "pin name '" + pinTok + "' requires an existing element (id " + elemId + ")");
                    if (rawIndex < 0) throw new JsonSchemaException(path, "pin index must be >= 0");
                    return new PinRef(elemId, rawIndex);
                }
                // Numeric pin tokens are pin names first (e.g. "1:2" = element 1 pin "2"),
                // EXCEPT when supplied via 'pinIndex', which is always an integer index.
                if (!pinIsIndex)
                {
                    int named = elem.FindPin(pinTok);
                    if (named >= 0) return new PinRef(elemId, named);
                }
                int pinIndex;
                if (int.TryParse(pinTok, out pinIndex))
                {
                    if (pinIndex < 0) throw new JsonSchemaException(path, "pin index must be >= 0");
                    return new PinRef(elemId, pinIndex);
                }
                throw new JsonSchemaException(path, "unknown pin '" + pinTok + "' on element " + elemId + " (" + elem.Name + ")");
            }
        }

        // ---------------------------------------------------------------- built-in factory
        public static ElementBase CreateBuiltIn(ElementSpec spec)
        {
            ElementParams p = spec.Params ?? new ElementParams();
            int id = spec.Id;
            string name = spec.Name;
            switch (spec.TypeKey)
            {
                case "VoltageSource1P":
                    {
                        double amp = Req(p, "Amplitude", spec);
                        double rs = Req(p, "Rs", spec);
                        double phase = 0;
                        double deg;
                        if (p.TryGetNumber("PhaseDeg", out deg)) phase = deg * Math.PI / 180.0;
                        else
                        {
                            double rad;
                            if (p.TryGetNumber("PhaseRad", out rad)) phase = rad;
                        }
                        return new VoltageSource1P(id, name, amp, phase, rs);
                    }
                case "VoltageSource3P":
                    {
                        double lv = Req(p, "LineVoltage", spec);
                        double rs = Req(p, "Rs", spec);
                        return new VoltageSource3P(id, name, lv, rs);
                    }
                case "Resistor":
                    return new Resistor(id, name, Req(p, "R", spec));
                case "Impedance":
                    return new Impedance(id, name, Req(p, "R", spec), Opt(p, "X", 0));
                case "KnifeSwitch":
                    return new KnifeSwitch(id, name, OptInt2(p, "poles", "Poles", 3));
                case "Breaker":
                    return new Breaker(id, name, OptInt2(p, "poles", "Poles", 3),
                                       Opt2(p, "RatedCurrent", "In", 16), Opt(p, "InstantTripMultiple", 10));
                case "Fuse":
                    return new Fuse(id, name, OptInt2(p, "poles", "Poles", 3),
                                    Opt2(p, "R", "Resistance", 1e-3),
                                    Opt(p, "I2tLimit", 1e5),
                                    Opt(p, "InstantTripCurrent", double.PositiveInfinity));
                case "PushButton":
                    return new PushButton(id, name, OptNormallyClosed(p, false));
                case "LimitSwitch":
                    return new LimitSwitch(id, name, OptNormallyClosed(p, false));
                case "Contactor":
                    return new Contactor(id, name,
                                         OptInt2(p, "mainPoles", "MainPoles", 3),
                                         OptInt2(p, "auxNo", "AuxNo", 1),
                                         OptInt2(p, "auxNc", "AuxNc", 0),
                                         Opt(p, "CoilR", 1000), Opt(p, "CoilX", 0),
                                         Opt(p, "PullTimeMs", 20), Opt(p, "ReleaseTimeMs", 20),
                                         Opt(p, "AuxLeadMs", 0), Opt(p, "Un", 380));
                case "Relay":
                    return new Relay(id, name,
                                     OptInt2(p, "auxNo", "AuxNo", 2),
                                     OptInt2(p, "auxNc", "AuxNc", 2),
                                     Opt(p, "CoilR", 1000), Opt(p, "CoilX", 0),
                                     Opt(p, "PullTimeMs", 20), Opt(p, "ReleaseTimeMs", 20),
                                     Opt(p, "AuxLeadMs", 0), Opt(p, "Un", 380));
                case "TimeRelay":
                    return new TimeRelay(id, name, Opt(p, "DelaySec", 5), Opt(p, "CoilR", 1000),
                                         Opt(p, "CoilX", 0), Opt(p, "ReleaseDelaySec", 0));
                case "Lamp":
                    return new Lamp(id, name, Opt(p, "R", 1000), Opt(p, "OnCurrent", 0.01));
                case "PhotoResistor":
                    return new PhotoResistor(id, name, Opt(p, "R10", 1000), Opt(p, "Gamma", 0.7),
                                             Opt(p, "ReferenceLux", 10), Opt(p, "MinR", 10), Opt(p, "MaxR", 1e7));
                case "ThermalRelay":
                    return new ThermalRelay(id, name,
                                            Opt2(p, "RatedCurrent", "In", Opt(p, "SettingCurrent", 10)),
                                            Opt(p, "R", 1e-3),
                                            Opt(p, "HeatRate", 0.05),
                                            Opt2(p, "TauCool", "CoolTauSec", 30),
                                            Opt2(p, "ThermalTrip", "TripThreshold", 1.0),
                                            Opt2(p, "ResetThreshold", "ResetRatio", 0.5),
                                            OptInt2(p, "poles", "PoleCount", 3));
                case "InductionMotor":
                    return CreateMotor(id, name, spec, p);
                default:
                    throw new JsonSchemaException(spec.Path + ".type",
                        "unsupported element type '" + spec.TypeKey + "'; provide an ElementFactory");
            }
        }

        private static double Req(ElementParams p, string key, ElementSpec spec)
        {
            double v;
            if (p != null && p.TryGetNumber(key, out v)) return v;
            throw new JsonSchemaException(JsonValue.Child(spec.Path + ".params", key),
                "missing required parameter '" + key + "' for type '" + spec.TypeKey + "'");
        }

        private static double ReqAny(ElementParams p, ElementSpec spec, params string[] keys)
        {
            if (p != null)
            {
                for (int i = 0; i < keys.Length; i++)
                {
                    double v;
                    if (p.TryGetNumber(keys[i], out v)) return v;
                }
            }
            throw new JsonSchemaException(JsonValue.Child(spec.Path + ".params", keys[0]),
                "missing required parameter '" + keys[0] + "' for type '" + spec.TypeKey + "'");
        }

        // Alias-aware lookup: instance overrides win over merged/table values, then first alias order.
        private static bool TryPick(ElementParams merged, ElementParams overrides, out double value, params string[] keys)
        {
            value = 0;
            if (overrides != null)
            {
                for (int i = 0; i < keys.Length; i++)
                    if (overrides.TryGetNumber(keys[i], out value)) return true;
            }
            if (merged != null)
            {
                for (int i = 0; i < keys.Length; i++)
                    if (merged.TryGetNumber(keys[i], out value)) return true;
            }
            return false;
        }

        private static double PickOr(ElementParams merged, ElementParams overrides, double fallback, params string[] keys)
        {
            double v;
            return TryPick(merged, overrides, out v, keys) ? v : fallback;
        }

        private static double PickReq(ElementParams merged, ElementParams overrides, ElementSpec spec, params string[] keys)
        {
            double v;
            if (TryPick(merged, overrides, out v, keys)) return v;
            throw new JsonSchemaException(JsonValue.Child(spec.Path + ".params", keys[0]),
                "missing required parameter '" + keys[0] + "' for type '" + spec.TypeKey + "'");
        }

        // InductionMotor: explicit equivalent-circuit params in the netlist (R1/X1/Xm/R2/X2)
        // win; otherwise the nameplate keys are converted through MotorNameplateConverter.
        private static ElementBase CreateMotor(int id, string name, ElementSpec spec, ElementParams p)
        {
            ElementParams ov = spec.Overrides ?? new ElementParams();
            double tmp;
            bool overrideEquivalent = ov.TryGetNumber("R1", out tmp) || ov.TryGetNumber("R2", out tmp) ||
                                      ov.TryGetNumber("Xm", out tmp) || ov.TryGetNumber("X1", out tmp) ||
                                      ov.TryGetNumber("X2", out tmp);
            double tl = PickOr(p, ov, 0, "TL", "LoadTorque");
            InductionMotor motor;
            if (overrideEquivalent)
            {
                double r1 = PickReq(p, ov, spec, "R1");
                double r2 = PickReq(p, ov, spec, "R2");
                double xm = PickReq(p, ov, spec, "Xm");
                double x1 = PickOr(p, ov, 0, "X1");
                double x2 = PickOr(p, ov, 0, "X2");
                int pp = (int)PickOr(p, ov, 2, "PolePairs", "polePairs");
                double j = PickOr(p, ov, 0.02, "J", "InertiaJ");
                double b = PickOr(p, ov, 0, "B");
                double freq = PickOr(p, ov, 50, "Frequency", "frequency");
                double un = PickOr(p, ov, 380, "RatedVoltage", "Un");
                motor = new InductionMotor(id, name, r1, x1, xm, r2, x2, pp, j, b, tl, freq, un);
            }
            else
            {
                MotorNameplate np = new MotorNameplate();
                np.PN = PickReq(p, ov, spec, "RatedPowerW", "RatedPower", "PN");
                np.UN = PickOr(p, ov, 380, "RatedVoltage", "UN");
                np.IN = PickReq(p, ov, spec, "RatedCurrent", "IN");
                np.CosPhi = PickReq(p, ov, spec, "PowerFactor", "CosPhi");
                np.Eta = PickReq(p, ov, spec, "Efficiency", "Eta");
                np.NN = PickReq(p, ov, spec, "RatedSpeedRpm", "RatedSpeed", "NN");
                np.Kist = PickOr(p, ov, 6.5, "Kist");
                np.KTst = PickOr(p, ov, 1.8, "KTst");
                np.KTmax = PickOr(p, ov, 2.2, "KTmax");
                np.J = PickOr(p, ov, 0.02, "InertiaJ", "J");
                np.PolePairs = (int)PickOr(p, ov, 2, "PolePairs", "polePairs");
                np.Frequency = PickOr(p, ov, 50, "Frequency", "frequency");
                motor = InductionMotor.FromNameplate(id, name, np, tl);
            }
            double rated = PickOr(p, ov, 0, "RatedCurrent", "In");
            if (rated > 0)
            {
                motor.Params.SetNumber("RatedCurrent", rated);
                motor.Params.SetNumber("In", rated);
            }
            double trip = PickOr(p, ov, 1.0, "ThermalTrip");
            motor.Params.SetNumber("ThermalTrip", trip);
            motor.Params.SetNumber("TL", tl);
            motor.Params.SetNumber("LoadTorque", tl);
            // Normalize resolved aliases into spec.Params so the later merge keeps them.
            if (spec.Params != null)
            {
                spec.Params.SetNumber("TL", tl);
                spec.Params.SetNumber("LoadTorque", tl);
                spec.Params.SetNumber("ThermalTrip", trip);
                if (rated > 0) { spec.Params.SetNumber("RatedCurrent", rated); spec.Params.SetNumber("In", rated); }
                spec.Params.SetNumber("J", motor.J);
                spec.Params.SetNumber("InertiaJ", motor.J);
                spec.Params.SetNumber("RatedVoltage", motor.RatedVoltage);
                spec.Params.SetNumber("Un", motor.RatedVoltage);
                spec.Params.SetNumber("R1", motor.R1);
                spec.Params.SetNumber("X1", motor.X1);
                spec.Params.SetNumber("Xm", motor.Xm);
                spec.Params.SetNumber("R2", motor.R2);
                spec.Params.SetNumber("X2", motor.X2);
                spec.Params.SetNumber("PolePairs", motor.PolePairs);
                spec.Params.SetNumber("Frequency", motor.Frequency);
            }
            return motor;
        }

        private static double Opt(ElementParams p, string key, double fallback)
        {
            double v;
            return p != null && p.TryGetNumber(key, out v) ? v : fallback;
        }

        private static double Opt2(ElementParams p, string keyA, string keyB, double fallback)
        {
            double v;
            if (p != null && p.TryGetNumber(keyA, out v)) return v;
            if (p != null && p.TryGetNumber(keyB, out v)) return v;
            return fallback;
        }

        private static int OptInt(ElementParams p, string key, int fallback)
        {
            double v;
            if (p != null && p.TryGetNumber(key, out v))
            {
                if (v != Math.Floor(v) || v < int.MinValue || v > int.MaxValue)
                    throw new JsonSchemaException("params." + key, "expected integer, got " + v);
                return (int)v;
            }
            return fallback;
        }

        private static int OptInt2(ElementParams p, string keyA, string keyB, int fallback)
        {
            double v;
            if (p != null && p.TryGetNumber(keyA, out v)) return (int)v;
            if (p != null && p.TryGetNumber(keyB, out v)) return (int)v;
            return fallback;
        }

        private static bool OptNormallyClosed(ElementParams p, bool fallback)
        {
            string s;
            if (p != null && p.TryGetString("normallyOpen", out s))
            {
                bool open = ParseBool(s, "normallyOpen");
                return !open;
            }
            if (p != null && p.TryGetString("NormallyClosed", out s))
                return ParseBool(s, "NormallyClosed");
            double n;
            if (p != null && p.TryGetNumber("normallyOpen", out n)) return n == 0;
            return fallback;
        }

        private static bool ParseBool(string s, string key)
        {
            if (string.Equals(s, "true", StringComparison.OrdinalIgnoreCase) || s == "1") return true;
            if (string.Equals(s, "false", StringComparison.OrdinalIgnoreCase) || s == "0") return false;
            throw new JsonSchemaException("params." + key, "expected boolean string, got '" + s + "'");
        }
    }
}
