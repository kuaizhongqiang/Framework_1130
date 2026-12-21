using System;
using CircuitCore.Model;
using UnityEngine.Scripting;

namespace CircuitView3D
{
    public sealed class ElementOpResult
    {
        public bool Ok;
        public string Code = string.Empty;
        public string Message = string.Empty;
        public string EventType = string.Empty;
        public string EventPayloadJson = string.Empty;
        public int ElementId = -1;
        public OpKind Kind;
    }

    // Maps UI/CLI interaction kinds to core OpKind and guards manual-only semantics
    // (K2: QF supports manual open/close only, never trip/reset).
    [Preserve]
    public sealed class ElementOpService
    {
        public const string EventElementOperated = "circuit3d.element.operated";

        public ElementOpResult TryOperate(CircuitSessionHost host, int elementId, string opKind)
        {
            ElementOpResult result = new ElementOpResult();
            result.ElementId = elementId;
            if (host == null || !host.Ready)
            {
                result.Code = "not_ready";
                result.Message = "session is not loaded";
                return result;
            }
            Netlist net = host.Netlist;
            ElementBase element = net != null ? net.Get(elementId) : null;
            if (element == null)
            {
                result.Code = "unknown_element";
                result.Message = "element not found: " + elementId;
                return result;
            }
            OpKind kind;
            if (!TryParseOpKind(opKind, out kind))
            {
                result.Code = "bad_param";
                result.Message = "unknown opKind: " + (opKind ?? string.Empty);
                return result;
            }
            if (!IsAllowed(element, kind))
            {
                result.Code = "unsupported_operation";
                result.Message = element.TypeKey + " does not support " + kind;
                return result;
            }
            if (!host.Operate(elementId, kind))
            {
                result.Code = "exception";
                result.Message = host.LastError;
                return result;
            }
            result.Ok = true;
            result.Code = "ok";
            result.Kind = kind;
            result.EventType = EventElementOperated;
            result.EventPayloadJson = "{\"id\":" + elementId + ",\"opKind\":" + Circuit3DSnapshotBuilder.Quote(opKind) + "}";
            return result;
        }

        public static bool TryParseOpKind(string opKind, out OpKind kind)
        {
            if (string.IsNullOrEmpty(opKind)) { kind = default(OpKind); return false; }
            switch (opKind)
            {
                case "SwitchClose": kind = OpKind.SwitchClose; return true;
                case "SwitchOpen": kind = OpKind.SwitchOpen; return true;
                case "ButtonPress": kind = OpKind.ButtonPress; return true;
                case "ButtonRelease": kind = OpKind.ButtonRelease; return true;
                case "FrReset": kind = OpKind.FrReset; return true;
                default: kind = default(OpKind); return false;
            }
        }

        public static bool IsAllowed(ElementBase element, OpKind kind)
        {
            if (element == null) return false;
            switch (element.TypeKey)
            {
                case "KnifeSwitch":
                case "Breaker":
                    return kind == OpKind.SwitchClose || kind == OpKind.SwitchOpen;
                case "PushButton":
                    return kind == OpKind.ButtonPress || kind == OpKind.ButtonRelease;
                case "ThermalRelay":
                    return kind == OpKind.FrReset;
                default:
                    return false;
            }
        }
    }
}
