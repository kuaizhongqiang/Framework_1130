using System;
using System.Collections.Generic;
using CircuitCore.Model;

namespace CircuitCore.Io
{
    // Reads/writes operation sequences (schema circuit.ops.v1):
    // {
    //   "schema": "circuit.ops.v1",
    //   "events": [
    //     { "time": 0.5, "seq": 1, "kind": "SwitchClose", "element": "QS",
    //       "pole": -1, "key": "", "value": 0, "text": "" }
    //   ]
    // }
    // "element" may be a numeric id or an element name (resolved through the netlist).
    public static class OpsJson
    {
        public const string SchemaId = "circuit.ops.v1";

        private static readonly string[] AllowedEventFields =
        {
            "time", "seq", "kind", "element", "elementId", "pole", "key", "value", "text",
        };

        public static List<OperationEvent> LoadFile(string path, Netlist net = null)
        {
            return FromJson(JsonReader.ParseFile(path), net);
        }

        public static List<OperationEvent> Parse(string json, Netlist net = null)
        {
            return FromJson(JsonReader.Parse(json), net);
        }

        public static List<OperationEvent> FromJson(JsonValue root, Netlist net = null)
        {
            if (root == null) throw new ArgumentNullException("root");
            const string path = "ops";
            if (root.Kind != JsonKind.Object) throw new JsonSchemaException(path, "expected object, got " + root.Kind);
            RequireOnlyFields(root, path, new[] { "schema", "events" });
            string schema = root.RequireString("schema", path);
            if (schema != SchemaId)
                throw new JsonSchemaException("ops.schema", "unsupported schema '" + schema + "', expected '" + SchemaId + "'");
            JsonValue eventsVal = root.Require("events", path);
            if (eventsVal.Kind != JsonKind.Array) throw new JsonSchemaException("ops.events", "expected array");

            List<OperationEvent> result = new List<OperationEvent>(eventsVal.Count);
            for (int i = 0; i < eventsVal.Count; i++)
            {
                string ep = JsonValue.Index("ops.events", i);
                JsonValue ev = eventsVal[i];
                if (ev.Kind != JsonKind.Object) throw new JsonSchemaException(ep, "expected object");
                RequireOnlyFields(ev, ep, AllowedEventFields);

                OperationEvent op = new OperationEvent();
                op.Time = ev.RequireNumber("time", ep);
                if (op.Time < 0) throw new JsonSchemaException(JsonValue.Child(ep, "time"), "time must be >= 0");
                string kindText = ev.RequireString("kind", ep);
                op.Kind = ParseKind(kindText, JsonValue.Child(ep, "kind"));

                int seq = i;
                JsonValue v;
                if (ev.TryGet("seq", out v)) seq = v.AsInt(JsonValue.Child(ep, "seq"));
                op.Sequence = seq;

                op.ElementId = -1;
                if (ev.TryGet("element", out v))
                {
                    if (v.Kind == JsonKind.Number) op.ElementId = v.AsInt(JsonValue.Child(ep, "element"));
                    else if (v.Kind == JsonKind.String) op.ElementId = ResolveElement(v.AsString(JsonValue.Child(ep, "element")), JsonValue.Child(ep, "element"), net);
                    else throw new JsonSchemaException(JsonValue.Child(ep, "element"), "expected number or string");
                }
                else if (ev.TryGet("elementId", out v))
                {
                    op.ElementId = v.AsInt(JsonValue.Child(ep, "elementId"));
                }
                else if (TargetsElement(op.Kind))
                {
                    // Missing element on an element-targeting op used to broadcast to all
                    // elements (ElementId=-1). Require it explicitly instead.
                    throw new JsonSchemaException(ep, "operation '" + kindText + "' requires 'element' or 'elementId'");
                }

                op.Pole = -1;
                if (ev.TryGet("pole", out v)) op.Pole = v.AsInt(JsonValue.Child(ep, "pole"));
                op.Key = "";
                if (ev.TryGet("key", out v)) op.Key = v.AsString(JsonValue.Child(ep, "key"));
                op.Value = 0;
                if (ev.TryGet("value", out v)) op.Value = v.AsNumber(JsonValue.Child(ep, "value"));
                op.Text = "";
                if (ev.TryGet("text", out v)) op.Text = v.AsString(JsonValue.Child(ep, "text"));

                result.Add(op);
            }
            return result;
        }

        public static string ToJson(IList<OperationEvent> events, bool pretty = true)
        {
            JsonWriter w = new JsonWriter(pretty);
            w.BeginObject();
            w.Prop("schema", SchemaId);
            w.Key("events");
            w.BeginArray();
            if (events != null)
            {
                for (int i = 0; i < events.Count; i++)
                {
                    OperationEvent op = events[i];
                    w.BeginObject();
                    w.Prop("time", op.Time);
                    w.Prop("seq", op.Sequence);
                    w.Prop("kind", KindName(op.Kind));
                    if (op.ElementId >= 0) w.Prop("element", op.ElementId);
                    else w.Prop("element", -1);
                    w.Prop("pole", op.Pole);
                    w.Prop("key", op.Key ?? string.Empty);
                    w.Prop("value", op.Value);
                    w.Prop("text", op.Text ?? string.Empty);
                    w.EndObject();
                }
            }
            w.EndArray();
            w.EndObject();
            return w.ToJson();
        }

        public static string KindName(OpKind kind)
        {
            switch (kind)
            {
                case OpKind.SwitchOpen: return "SwitchOpen";
                case OpKind.SwitchClose: return "SwitchClose";
                case OpKind.ButtonPress: return "ButtonPress";
                case OpKind.ButtonRelease: return "ButtonRelease";
                case OpKind.EventInject: return "EventInject";
                case OpKind.EventClear: return "EventClear";
                case OpKind.LoadTorqueChange: return "LoadTorqueChange";
                case OpKind.FrReset: return "FrReset";
                case OpKind.SetLux: return "SetLux";
                case OpKind.LimitSwitchSet: return "LimitSwitchSet";
                case OpKind.LineChange: return "LineChange";
                case OpKind.SetExpected: return "SetExpected";
                default: throw new ArgumentOutOfRangeException("kind", "unknown OpKind " + kind);
            }
        }

        // True for operations that address one element by id. Line/fault operations carry a
        // line id in the same field and are handled separately.
        private static bool TargetsElement(OpKind kind)
        {
            switch (kind)
            {
                case OpKind.SwitchOpen:
                case OpKind.SwitchClose:
                case OpKind.ButtonPress:
                case OpKind.ButtonRelease:
                case OpKind.LoadTorqueChange:
                case OpKind.FrReset:
                case OpKind.SetLux:
                case OpKind.LimitSwitchSet:
                case OpKind.SetExpected:
                    return true;
                default:
                    return false;
            }
        }

        public static OpKind ParseKind(string s, string path)
        {
            switch (s)
            {
                case "SwitchOpen": return OpKind.SwitchOpen;
                case "SwitchClose": return OpKind.SwitchClose;
                case "ButtonPress": return OpKind.ButtonPress;
                case "ButtonRelease": return OpKind.ButtonRelease;
                case "EventInject": return OpKind.EventInject;
                case "EventClear": return OpKind.EventClear;
                case "LoadTorqueChange": return OpKind.LoadTorqueChange;
                case "FrReset": return OpKind.FrReset;
                case "SetLux": return OpKind.SetLux;
                case "LimitSwitchSet": return OpKind.LimitSwitchSet;
                case "LineChange": return OpKind.LineChange;
                case "SetExpected": return OpKind.SetExpected;
                default:
                    throw new JsonSchemaException(path, "unknown op kind '" + s + "'");
            }
        }

        private static int ResolveElement(string token, string path, Netlist net)
        {
            int id;
            if (int.TryParse(token, out id)) return id;
            if (net == null)
                throw new JsonSchemaException(path, "element name '" + token + "' requires a netlist");
            for (int i = 0; i < net.Elements.Length; i++)
            {
                ElementBase e = net.Elements[i];
                if (e != null && e.Name == token) return e.Id;
            }
            throw new JsonSchemaException(path, "unknown element name '" + token + "'");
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
    }
}
