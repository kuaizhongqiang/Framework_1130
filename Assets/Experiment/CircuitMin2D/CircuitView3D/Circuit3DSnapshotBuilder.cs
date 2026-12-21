using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using CircuitCore.Diagnose;
using CircuitCore.Elements;
using CircuitCore.Model;
using CircuitCore.Solver;
using CircuitCore.Topology;
using UnityEngine.Scripting;

namespace CircuitView3D
{
    // DTOs for the 3D circuit snapshot. Single projection shared by HUD and CLI.
    public sealed class Circuit3DSnapshotDto
    {
        public double time;
        public Circuit3DElementDto[] elements = new Circuit3DElementDto[0];
        public Circuit3DWireDto[] wires = new Circuit3DWireDto[0];
        public Circuit3DReadingsDto readings = new Circuit3DReadingsDto();
    }

    public sealed class Circuit3DElementDto
    {
        public int id;
        public string typeKey = string.Empty;
        public string stateText = string.Empty;
        public Circuit3DTerminalDto[] terminals = new Circuit3DTerminalDto[0];
    }

    public sealed class Circuit3DTerminalDto
    {
        public string pin = string.Empty;
        public bool connected;
    }

    public sealed class Circuit3DWireDto
    {
        public int id;
        public string label = string.Empty;
        public Circuit3DEndpointDto from = new Circuit3DEndpointDto();
        public Circuit3DEndpointDto to = new Circuit3DEndpointDto();
    }

    public sealed class Circuit3DEndpointDto
    {
        public int id;
        public string pin = string.Empty;
    }

    public sealed class Circuit3DReadingsDto
    {
        public Circuit3DNetVoltageDto[] netVoltages = new Circuit3DNetVoltageDto[0];
        public Circuit3DMotorCurrentDto[] motorLineCurrents = new Circuit3DMotorCurrentDto[0];
        public Circuit3DDiagnosisDto[] diagnoses = new Circuit3DDiagnosisDto[0];
    }

    public sealed class Circuit3DNetVoltageDto
    {
        public int net;
        public double magnitude;
        public double phaseDeg;
    }

    public sealed class Circuit3DMotorCurrentDto
    {
        public int motorId;
        public int phase;
        public double magnitude;
    }

    public sealed class Circuit3DDiagnosisDto
    {
        public string code = string.Empty;
        public string layer = string.Empty;
        public string level = string.Empty;
        public int[] relatedElements = new int[0];
        public int[] relatedPins = new int[0];
        public int[] relatedLines = new int[0];
        public int[] relatedNets = new int[0];
        public string messageKey = string.Empty;
        public object[] paramValues = new object[0];
    }

    // Projects CircuitSession snapshot to the 3D DTO. HUD and CLI must both read this
    // single projection; no second hand-written JSON path is allowed.
    [Preserve]
    public sealed class Circuit3DSnapshotBuilder
    {
        public Circuit3DSnapshotDto Build(CircuitSession session)
        {
            if (session == null) return new Circuit3DSnapshotDto();
            Netlist net = session.Netlist;
            CircuitSolution snap = session.Snapshot();
            return Build(net, snap, session);
        }

        public Circuit3DSnapshotDto Build(Netlist net, CircuitSolution snap, CircuitSession sessionForCurrents = null)
        {
            Circuit3DSnapshotDto dto = new Circuit3DSnapshotDto();
            if (net == null || snap == null) return dto;
            dto.time = snap.Time;

            Dictionary<PinRef, int> termIndex = new NetBuilder(net).BuildTerminalIndex(out int _);
            NetBuildResult topo = snap.Topology;

            List<Circuit3DElementDto> elements = new List<Circuit3DElementDto>();
            for (int id = 0; id < net.Elements.Length; id++)
            {
                ElementBase e = net.Elements[id];
                if (e == null) continue;
                SimState st = id < snap.States.Length ? snap.States[id] : SimState.Default();
                Circuit3DElementDto ed = new Circuit3DElementDto();
                ed.id = e.Id;
                ed.typeKey = e.TypeKey;
                ed.stateText = StateTextOf(e, in st);
                Circuit3DTerminalDto[] terminals = new Circuit3DTerminalDto[e.PinCount];
                for (int p = 0; p < e.PinCount; p++)
                {
                    terminals[p] = new Circuit3DTerminalDto();
                    terminals[p].pin = e.Pins[p].Name;
                    terminals[p].connected = IsConnected(e.Id, p, termIndex, topo);
                }
                ed.terminals = terminals;
                elements.Add(ed);
            }
            dto.elements = elements.ToArray();

            List<Circuit3DWireDto> wires = new List<Circuit3DWireDto>();
            for (int i = 0; i < net.Lines.Length; i++)
            {
                LineElement line = net.Lines[i];
                if (line == null) continue;
                Circuit3DWireDto wd = new Circuit3DWireDto();
                wd.id = line.Id;
                wd.label = line.WireLabel ?? string.Empty;
                wd.from = EndpointOf(net, line.A);
                wd.to = EndpointOf(net, line.B);
                wires.Add(wd);
            }
            dto.wires = wires.ToArray();

            Circuit3DReadingsDto readings = new Circuit3DReadingsDto();
            Complex[] netVoltage = snap.NetVoltage ?? new Complex[0];
            Circuit3DNetVoltageDto[] nv = new Circuit3DNetVoltageDto[netVoltage.Length];
            for (int n = 0; n < netVoltage.Length; n++)
            {
                nv[n] = new Circuit3DNetVoltageDto();
                nv[n].net = n;
                nv[n].magnitude = netVoltage[n].Magnitude;
                nv[n].phaseDeg = netVoltage[n].Phase * 180.0 / Math.PI;
            }
            readings.netVoltages = nv;

            List<Circuit3DMotorCurrentDto> currents = new List<Circuit3DMotorCurrentDto>();
            if (sessionForCurrents != null)
            {
                for (int id = 0; id < net.Elements.Length; id++)
                {
                    if (!(net.Elements[id] is InductionMotor)) continue;
                    for (int phase = 0; phase < 3; phase++)
                    {
                        Complex current;
                        if (!sessionForCurrents.TryGetMotorLineCurrent(id, phase, out current)) continue;
                        Circuit3DMotorCurrentDto mc = new Circuit3DMotorCurrentDto();
                        mc.motorId = id;
                        mc.phase = phase;
                        mc.magnitude = current.Magnitude;
                        currents.Add(mc);
                    }
                }
            }
            readings.motorLineCurrents = currents.ToArray();

            Diagnosis[] diagnoses = snap.Diagnoses ?? new Diagnosis[0];
            List<Circuit3DDiagnosisDto> diagList = new List<Circuit3DDiagnosisDto>();
            for (int i = 0; i < diagnoses.Length; i++)
            {
                if (diagnoses[i] == null) continue;
                diagList.Add(ProjectDiagnosis(diagnoses[i]));
            }
            readings.diagnoses = diagList.ToArray();
            dto.readings = readings;
            return dto;
        }

        public static string StateTextOf(ElementBase element, in SimState state)
        {
            if (element == null) return string.Empty;
            IStatefulElement direct = element as IStatefulElement;
            if (direct != null) return direct.StateName(in state);
            return new T3StateAdapter(element).StateName(in state);
        }

        private static bool IsConnected(int elementId, int pinIndex, Dictionary<PinRef, int> termIndex, NetBuildResult topo)
        {
            if (topo == null || topo.TermToNet == null || topo.NetTerminals == null) return false;
            int terminal;
            if (!termIndex.TryGetValue(new PinRef(elementId, pinIndex), out terminal)) return false;
            if (terminal < 0 || terminal >= topo.TermToNet.Length) return false;
            int net = topo.TermToNet[terminal];
            if (net < 0 || net >= topo.NetTerminals.Length) return false;
            int[] members = topo.NetTerminals[net];
            return members != null && members.Length > 1;
        }

        private static Circuit3DEndpointDto EndpointOf(Netlist net, PinRef pin)
        {
            Circuit3DEndpointDto ep = new Circuit3DEndpointDto();
            ep.id = pin.ElementId;
            ElementBase e = net.Get(pin.ElementId);
            ep.pin = e != null && pin.PinIndex >= 0 && pin.PinIndex < e.PinCount
                ? e.Pins[pin.PinIndex].Name
                : pin.PinIndex.ToString(CultureInfo.InvariantCulture);
            return ep;
        }

        public static Circuit3DDiagnosisDto ProjectDiagnosis(Diagnosis d)
        {
            Circuit3DDiagnosisDto dto = new Circuit3DDiagnosisDto();
            dto.code = d.Code ?? string.Empty;
            dto.layer = d.Layer.ToString();
            dto.level = d.Level.ToString();
            dto.relatedElements = d.RelatedElements ?? new int[0];
            dto.relatedPins = d.RelatedPins ?? new int[0];
            dto.relatedLines = d.RelatedLines ?? new int[0];
            dto.relatedNets = d.RelatedNets ?? new int[0];
            dto.messageKey = d.MessageKey ?? string.Empty;
            dto.paramValues = WhitelistParams(d.Params);
            return dto;
        }

        public static object[] WhitelistParams(object[] raw)
        {
            if (raw == null) return new object[0];
            object[] result = new object[raw.Length];
            for (int i = 0; i < raw.Length; i++) result[i] = WhitelistValue(raw[i]);
            return result;
        }

        private static object WhitelistValue(object value)
        {
            if (value == null) return null;
            if (value is string || value is bool) return value;
            if (value is int || value is long || value is short || value is byte ||
                value is float || value is double || value is decimal)
                return Convert.ToDouble(value, CultureInfo.InvariantCulture);
            object[] array = value as object[];
            if (array != null)
            {
                object[] result = new object[array.Length];
                for (int i = 0; i < array.Length; i++) result[i] = WhitelistValue(array[i]);
                return result;
            }
            IList list = value as IList;
            if (list != null)
            {
                object[] result = new object[list.Count];
                for (int i = 0; i < list.Count; i++) result[i] = WhitelistValue(list[i]);
                return result;
            }
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        // ---- diagnosis.changed diff (dedup by code + related identities) ----

        public static string DiagnosisKey(Circuit3DDiagnosisDto d)
        {
            if (d == null) return string.Empty;
            return (d.code ?? string.Empty)
                   + "|E" + JoinInts(d.relatedElements)
                   + "|P" + JoinInts(d.relatedPins)
                   + "|L" + JoinInts(d.relatedLines)
                   + "|N" + JoinInts(d.relatedNets);
        }

        private static string JoinInts(int[] values)
        {
            if (values == null || values.Length == 0) return string.Empty;
            int[] copy = (int[])values.Clone();
            Array.Sort(copy);
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < copy.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(copy[i].ToString(CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        public static bool TryDiffDiagnoses(Circuit3DDiagnosisDto[] before, Circuit3DDiagnosisDto[] after,
            out Circuit3DDiagnosisDto[] added, out Circuit3DDiagnosisDto[] removed)
        {
            Dictionary<string, Circuit3DDiagnosisDto> oldMap = new Dictionary<string, Circuit3DDiagnosisDto>();
            if (before != null)
                for (int i = 0; i < before.Length; i++)
                    if (before[i] != null) oldMap[DiagnosisKey(before[i])] = before[i];
            Dictionary<string, Circuit3DDiagnosisDto> newMap = new Dictionary<string, Circuit3DDiagnosisDto>();
            if (after != null)
                for (int i = 0; i < after.Length; i++)
                    if (after[i] != null) newMap[DiagnosisKey(after[i])] = after[i];

            List<Circuit3DDiagnosisDto> add = new List<Circuit3DDiagnosisDto>();
            List<Circuit3DDiagnosisDto> rem = new List<Circuit3DDiagnosisDto>();
            foreach (KeyValuePair<string, Circuit3DDiagnosisDto> kv in newMap)
                if (!oldMap.ContainsKey(kv.Key)) add.Add(kv.Value);
            foreach (KeyValuePair<string, Circuit3DDiagnosisDto> kv in oldMap)
                if (!newMap.ContainsKey(kv.Key)) rem.Add(kv.Value);
            added = add.ToArray();
            removed = rem.ToArray();
            return added.Length > 0 || removed.Length > 0;
        }

        // ---- JSON projection (typed params, invariant numbers) ----

        public static string Serialize(Circuit3DSnapshotDto dto)
        {
            if (dto == null) return "null";
            StringBuilder sb = new StringBuilder(2048);
            sb.Append('{');
            sb.Append("\"time\":").Append(Num(dto.time));
            sb.Append(",\"elements\":[");
            for (int i = 0; i < dto.elements.Length; i++)
            {
                if (i > 0) sb.Append(',');
                WriteElement(sb, dto.elements[i]);
            }
            sb.Append("],\"wires\":[");
            for (int i = 0; i < dto.wires.Length; i++)
            {
                if (i > 0) sb.Append(',');
                WriteWire(sb, dto.wires[i]);
            }
            sb.Append("],\"readings\":");
            WriteReadings(sb, dto.readings);
            sb.Append('}');
            return sb.ToString();
        }

        private static void WriteElement(StringBuilder sb, Circuit3DElementDto e)
        {
            sb.Append("{\"id\":").Append(e.id);
            sb.Append(",\"typeKey\":").Append(Quote(e.typeKey));
            sb.Append(",\"stateText\":").Append(Quote(e.stateText));
            sb.Append(",\"terminals\":[");
            for (int i = 0; i < e.terminals.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append("{\"pin\":").Append(Quote(e.terminals[i].pin))
                  .Append(",\"connected\":").Append(e.terminals[i].connected ? "true" : "false").Append('}');
            }
            sb.Append("]}");
        }

        private static void WriteWire(StringBuilder sb, Circuit3DWireDto w)
        {
            sb.Append("{\"id\":").Append(w.id);
            sb.Append(",\"label\":").Append(Quote(w.label));
            sb.Append(",\"from\":{\"id\":").Append(w.from.id).Append(",\"pin\":").Append(Quote(w.from.pin)).Append('}');
            sb.Append(",\"to\":{\"id\":").Append(w.to.id).Append(",\"pin\":").Append(Quote(w.to.pin)).Append('}');
            sb.Append('}');
        }

        private static void WriteReadings(StringBuilder sb, Circuit3DReadingsDto r)
        {
            if (r == null) { sb.Append("null"); return; }
            sb.Append("{\"netVoltages\":[");
            for (int i = 0; i < r.netVoltages.Length; i++)
            {
                if (i > 0) sb.Append(',');
                Circuit3DNetVoltageDto n = r.netVoltages[i];
                sb.Append("{\"net\":").Append(n.net)
                  .Append(",\"magnitude\":").Append(Num(n.magnitude))
                  .Append(",\"phaseDeg\":").Append(Num(n.phaseDeg)).Append('}');
            }
            sb.Append("],\"motorLineCurrents\":[");
            for (int i = 0; i < r.motorLineCurrents.Length; i++)
            {
                if (i > 0) sb.Append(',');
                Circuit3DMotorCurrentDto m = r.motorLineCurrents[i];
                sb.Append("{\"motorId\":").Append(m.motorId)
                  .Append(",\"phase\":").Append(m.phase)
                  .Append(",\"magnitude\":").Append(Num(m.magnitude)).Append('}');
            }
            sb.Append("],\"diagnoses\":[");
            for (int i = 0; i < r.diagnoses.Length; i++)
            {
                if (i > 0) sb.Append(',');
                WriteDiagnosis(sb, r.diagnoses[i]);
            }
            sb.Append("]}");
        }

        public static void WriteDiagnosis(StringBuilder sb, Circuit3DDiagnosisDto d)
        {
            sb.Append("{\"code\":").Append(Quote(d.code));
            sb.Append(",\"layer\":").Append(Quote(d.layer));
            sb.Append(",\"level\":").Append(Quote(d.level));
            sb.Append(",\"relatedElements\":").Append(IntArray(d.relatedElements));
            sb.Append(",\"relatedPins\":").Append(IntArray(d.relatedPins));
            sb.Append(",\"relatedLines\":").Append(IntArray(d.relatedLines));
            sb.Append(",\"relatedNets\":").Append(IntArray(d.relatedNets));
            sb.Append(",\"messageKey\":").Append(Quote(d.messageKey));
            sb.Append(",\"params\":[");
            if (d.paramValues != null)
            {
                for (int i = 0; i < d.paramValues.Length; i++)
                {
                    if (i > 0) sb.Append(',');
                    WriteValue(sb, d.paramValues[i]);
                }
            }
            sb.Append("]}");
        }

        private static string IntArray(int[] values)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append('[');
            if (values != null)
                for (int i = 0; i < values.Length; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append(values[i].ToString(CultureInfo.InvariantCulture));
                }
            sb.Append(']');
            return sb.ToString();
        }

        private static void WriteValue(StringBuilder sb, object value)
        {
            if (value == null) { sb.Append("null"); return; }
            if (value is bool) { sb.Append(((bool)value) ? "true" : "false"); return; }
            if (value is string) { sb.Append(Quote((string)value)); return; }
            if (value is double || value is float || value is int || value is long || value is short || value is byte || value is decimal)
            {
                double d = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                if (double.IsNaN(d) || double.IsInfinity(d)) sb.Append("null");
                else sb.Append(Num(d));
                return;
            }
            object[] arr = value as object[];
            if (arr != null)
            {
                sb.Append('[');
                for (int i = 0; i < arr.Length; i++)
                {
                    if (i > 0) sb.Append(',');
                    WriteValue(sb, arr[i]);
                }
                sb.Append(']');
                return;
            }
            sb.Append(Quote(Convert.ToString(value, CultureInfo.InvariantCulture)));
        }

        private static string Num(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return "null";
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        public static string Quote(string value)
        {
            if (value == null) return "null";
            StringBuilder sb = new StringBuilder(value.Length + 2);
            sb.Append('"');
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }
    }
}
