using System;
using System.Collections.Generic;
using CircuitCore.Model;
using CircuitCore.Topology;

namespace CircuitCore.Diagnose
{
    // L1 structural rules: evaluated at load time or against the wiring-only topology
    // (lines + junctions; switch states are ignored, fault-removed lines are honored).
    // They describe wiring mistakes and do not disappear when the circuit state changes.
    public static class L1StructuralRules
    {
        public const string NoSource = "NO_SOURCE";
        public const string NoSourcePath = "NO_SOURCE_PATH";
        public const string ElementSelfShort = "ELEMENT_SELF_SHORT";
        public const string CoilNoReturn = "COIL_NO_RETURN";
        public const string DanglingPin = "DANGLING_PIN";
        public const string DuplicateWire = "DUPLICATE_WIRE";

        public static readonly string[] AllCodes = new string[]
        {
            NoSource, NoSourcePath, ElementSelfShort, CoilNoReturn, DanglingPin, DuplicateWire,
        };

        private static Diagnosis Make(string code, Severity level)
        {
            Diagnosis d = new Diagnosis();
            d.Code = code;
            d.Layer = DiagnosisLayer.L1;
            d.Level = level;
            d.MessageKey = Diagnosis.MessageKeyFor(code);
            return d;
        }

        internal static bool IsPureSwitchType(string typeKey)
        {
            return typeKey == "KnifeSwitch" || typeKey == "Breaker" ||
                   typeKey == "PushButton" || typeKey == "LimitSwitch";
        }

        // Pins that act as switch contacts (potentially closed ideal joins).
        internal static bool IsSwitchContactPin(ElementBase e, int pinIndex)
        {
            if (e == null || e.Pins == null || pinIndex < 0 || pinIndex >= e.Pins.Length) return false;
            string t = e.TypeKey;
            if (t == "Fuse" || t == "Line" || t == "Junction") return false;
            if (IsPureSwitchType(t)) return true;
            PinRole role = e.Pins[pinIndex].Role;
            return role == PinRole.MainContact || role == PinRole.AuxContact;
        }

        // Pairs all conductive pins of an element by their pin names:
        // odd n with n+1 (1-2, 3-4, 13-14, 21-22, 55-56, 67-68, 95-96), A1-A2, U1-U2 etc.
        // 2-pin elements pair (0,1); 3-phase source pins all tie to its internal star.
        public static List<int[]> AllElementPairs(ElementBase e)
        {
            List<int[]> pairs = new List<int[]>();
            if (e == null || e.PinCount < 2) return pairs;
            if (e.TypeKey == "VoltageSource3P")
            {
                int n = Math.Min(e.PinCount, 4);
                for (int i = 1; i < n; i++) pairs.Add(new int[] { 0, i });
                return pairs;
            }
            if (e.PinCount == 2)
            {
                pairs.Add(new int[] { 0, 1 });
                return pairs;
            }
            int[] partner = new int[e.PinCount];
            for (int i = 0; i < partner.Length; i++) partner[i] = -1;
            for (int i = 0; i < e.PinCount; i++)
            {
                if (partner[i] >= 0) continue;
                for (int j = i + 1; j < e.PinCount; j++)
                {
                    if (partner[j] >= 0) continue;
                    if (PinsFormPair(e.Pins[i].Name, e.Pins[j].Name))
                    {
                        partner[i] = j;
                        partner[j] = i;
                        pairs.Add(new int[] { i, j });
                        break;
                    }
                }
            }
            // Remaining pins: if exactly two are unpaired, they form the single port.
            int first = -1, second = -1, remaining = 0;
            for (int i = 0; i < partner.Length; i++)
            {
                if (partner[i] >= 0) continue;
                remaining++;
                if (first < 0) first = i;
                else if (second < 0) second = i;
            }
            if (remaining == 2) pairs.Add(new int[] { first, second });
            return pairs;
        }

        internal static List<int[]> SwitchContactPairs(ElementBase e)
        {
            List<int[]> all = AllElementPairs(e);
            List<int[]> result = new List<int[]>();
            for (int i = 0; i < all.Count; i++)
            {
                int a = all[i][0], b = all[i][1];
                if (IsSwitchContactPin(e, a) && IsSwitchContactPin(e, b)) result.Add(all[i]);
            }
            return result;
        }

        internal static List<int[]> IsolationPairs(ElementBase e)
        {
            List<int[]> all = AllElementPairs(e);
            List<int[]> result = new List<int[]>();
            if (e == null) return result;
            if (IsPureSwitchType(e.TypeKey)) return result; // switch pins are meant to join
            if (e.TypeKey == "Contactor" || e.TypeKey == "Relay" || e.TypeKey == "TimeRelay")
            {
                // Only coil pins are non-switch terminals on these devices.
                for (int i = 0; i < all.Count; i++)
                {
                    int a = all[i][0], b = all[i][1];
                    if (!IsSwitchContactPin(e, a) && !IsSwitchContactPin(e, b)) result.Add(all[i]);
                }
                return result;
            }
            for (int i = 0; i < all.Count; i++)
            {
                int a = all[i][0], b = all[i][1];
                if (IsSwitchContactPin(e, a) || IsSwitchContactPin(e, b)) continue;
                if (e.TypeKey == "VoltageSource3P" && (a == 3 || b == 3)) continue; // N* is a free neutral node
                result.Add(all[i]);
            }
            return result;
        }

        private static bool PinsFormPair(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            if ((a == "A1" && b == "A2") || (a == "A2" && b == "A1")) return true;
            int ia, ib;
            if (int.TryParse(a, out ia) && int.TryParse(b, out ib))
            {
                if (ia > ib) { int t = ia; ia = ib; ib = t; }
                return (ia % 2 == 1) && (ib == ia + 1);
            }
            if (a.Length == 2 && b.Length == 2 && a[0] == b[0])
            {
                if (a[1] == '1' && b[1] == '2') return true;
                if (a[1] == '2' && b[1] == '1') return true;
            }
            return false;
        }

        private static int WireNetOf(DiagnoseContext ctx, int elementId, int pinIndex)
        {
            return ctx.NetOfWireOnly(new PinRef(elementId, pinIndex));
        }

        private static int WireNetSize(DiagnoseContext ctx, int net)
        {
            if (ctx.TopoWireOnly == null || net < 0 || net >= ctx.TopoWireOnly.NetTerminals.Length) return 0;
            return ctx.TopoWireOnly.NetTerminals[net].Length;
        }

        // ---------------------------------------------------------------- NO_SOURCE
        public sealed class NoSourceRule : IDiagnosisRule
        {
            public string Code { get { return NoSource; } }

            public void Evaluate(DiagnoseContext ctx, IDiagnosisSink sink)
            {
                if (ctx == null || ctx.Net == null) return;
                if (ctx.Net.HasSource()) return;
                Diagnosis d = Make(NoSource, Severity.Error);
                List<int> ids = new List<int>();
                for (int i = 0; i < ctx.Net.Elements.Length; i++)
                    if (ctx.Net.Elements[i] != null) ids.Add(ctx.Net.Elements[i].Id);
                d.RelatedElements = ids.ToArray();
                d.Params = new object[] { ids.Count };
                sink.Add(in d);
            }
        }

        // ---------------------------------------------------------------- NO_SOURCE_PATH
        // Connectivity: wiring-only nets + every element's internal port pairs (switches treated
        // as closable). Any group that contains a load/coil/terminal pin but no source pin is flagged.
        public sealed class NoSourcePathRule : IDiagnosisRule
        {
            public string Code { get { return NoSourcePath; } }

            public void Evaluate(DiagnoseContext ctx, IDiagnosisSink sink)
            {
                if (ctx == null || ctx.Net == null || !ctx.Net.HasSource()) return;
                ctx.EnsureTopology();
                NetBuildResult wire = ctx.TopoWireOnly;
                int count = ctx.TermIndex.Count;
                UnionFind uf = new UnionFind(count);
                for (int n = 0; n < wire.NetCount; n++)
                {
                    int[] terms = wire.NetTerminals[n];
                    for (int k = 1; k < terms.Length; k++) uf.Union(terms[0], terms[k]);
                }
                for (int id = 0; id < ctx.Net.Elements.Length; id++)
                {
                    ElementBase e = ctx.Net.Elements[id];
                    if (e == null || e.PinCount < 2) continue;
                    List<int[]> pairs = AllElementPairs(e);
                    for (int k = 0; k < pairs.Count; k++)
                    {
                        int ta, tb;
                        if (ctx.TermIndex.TryGetValue(new PinRef(e.Id, pairs[k][0]), out ta) &&
                            ctx.TermIndex.TryGetValue(new PinRef(e.Id, pairs[k][1]), out tb))
                            uf.Union(ta, tb);
                    }
                }

                // Gather group membership by root.
                Dictionary<int, int> rootToGroup = new Dictionary<int, int>();
                List<int> groupRoots = new List<int>();
                int[] termGroup = new int[count];
                for (int t = 0; t < count; t++)
                {
                    int r = uf.Find(t);
                    int g;
                    if (!rootToGroup.TryGetValue(r, out g))
                    {
                        g = groupRoots.Count;
                        rootToGroup[r] = g;
                        groupRoots.Add(r);
                    }
                    termGroup[t] = g;
                }
                int groupCount = groupRoots.Count;
                bool[] hasSource = new bool[groupCount];
                bool[] hasNeed = new bool[groupCount];
                List<int>[] groupElements = new List<int>[groupCount];
                List<int>[] groupPins = new List<int>[groupCount];
                for (int g = 0; g < groupCount; g++)
                {
                    groupElements[g] = new List<int>();
                    groupPins[g] = new List<int>();
                }
                for (int id = 0; id < ctx.Net.Elements.Length; id++)
                {
                    ElementBase e = ctx.Net.Elements[id];
                    if (e == null) continue;
                    bool isSource = DiagnoseContext.IsSourceElement(e);
                    for (int p = 0; p < e.PinCount; p++)
                    {
                        int t;
                        if (!ctx.TermIndex.TryGetValue(new PinRef(e.Id, p), out t)) continue;
                        int g = termGroup[t];
                        if (isSource) { hasSource[g] = true; continue; }
                        if (IsSwitchContactPin(e, p) && e.TypeKey != "Contactor" && e.TypeKey != "Relay" && e.TypeKey != "TimeRelay")
                            continue; // unused auxiliary contacts of a pure switch are not loads
                        PinRole role = e.Pins[p].Role;
                        if (role == PinRole.MainContact || role == PinRole.AuxContact) continue;
                        hasNeed[g] = true;
                        if (!groupElements[g].Contains(e.Id)) groupElements[g].Add(e.Id);
                        groupPins[g].Add(Diagnosis.PackPin(e.Id, p));
                    }
                }

                for (int g = 0; g < groupCount; g++)
                {
                    if (hasSource[g] || !hasNeed[g]) continue;
                    Diagnosis d = Make(NoSourcePath, Severity.Error);
                    d.RelatedElements = groupElements[g].ToArray();
                    d.RelatedPins = groupPins[g].ToArray();
                    // Wire nets touched by this group.
                    List<int> nets = new List<int>();
                    for (int n = 0; n < wire.NetCount; n++)
                    {
                        int[] terms = wire.NetTerminals[n];
                        if (terms.Length == 0) continue;
                        if (termGroup[terms[0]] == g) nets.Add(n);
                    }
                    d.RelatedNets = nets.ToArray();
                    d.Params = new object[] { g, groupPins[g].Count };
                    sink.Add(in d);
                }
            }
        }

        // ---------------------------------------------------------------- ELEMENT_SELF_SHORT
        // Uses wiring-only topology (lines + junctions, no contacts closed): two distinct
        // conductive ports of one element landing on the same net is a wiring error.
        public sealed class ElementSelfShortRule : IDiagnosisRule
        {
            public string Code { get { return ElementSelfShort; } }

            public void Evaluate(DiagnoseContext ctx, IDiagnosisSink sink)
            {
                if (ctx == null || ctx.Net == null) return;
                ctx.EnsureTopology();
                for (int id = 0; id < ctx.Net.Elements.Length; id++)
                {
                    ElementBase e = ctx.Net.Elements[id];
                    if (e == null) continue;
                    if (e.TypeKey == "Line" || e.TypeKey == "Junction") continue;
                    List<int[]> pairs = IsolationPairs(e);
                    for (int k = 0; k < pairs.Count; k++)
                    {
                        int a = pairs[k][0], b = pairs[k][1];
                        int na = WireNetOf(ctx, e.Id, a);
                        int nb = WireNetOf(ctx, e.Id, b);
                        if (na < 0 || nb < 0 || na != nb) continue;
                        Diagnosis d = Make(ElementSelfShort, Severity.Error);
                        d.RelatedElements = new int[] { e.Id };
                        d.RelatedPins = new int[] { Diagnosis.PackPin(e.Id, a), Diagnosis.PackPin(e.Id, b) };
                        d.RelatedNets = new int[] { na };
                        d.Params = new object[] { e.Id, a, b, e.Pins[a].Name, e.Pins[b].Name };
                        sink.Add(in d);
                        break; // one diagnosis per element
                    }
                }
            }
        }

        // ---------------------------------------------------------------- COIL_NO_RETURN
        public sealed class CoilNoReturnRule : IDiagnosisRule
        {
            public string Code { get { return CoilNoReturn; } }

            public void Evaluate(DiagnoseContext ctx, IDiagnosisSink sink)
            {
                if (ctx == null || ctx.Net == null) return;
                ctx.EnsureTopology();
                for (int id = 0; id < ctx.Net.Elements.Length; id++)
                {
                    ElementBase e = ctx.Net.Elements[id];
                    if (e == null || e.PinCount == 0) continue;
                    List<int> isolatedPins = new List<int>();
                    List<int> isolatedNets = new List<int>();
                    for (int p = 0; p < e.PinCount; p++)
                    {
                        if (e.Pins[p].Role != PinRole.Coil) continue;
                        int net = WireNetOf(ctx, e.Id, p);
                        if (net < 0) continue;
                        if (WireNetSize(ctx, net) == 1)
                        {
                            isolatedPins.Add(Diagnosis.PackPin(e.Id, p));
                            if (!isolatedNets.Contains(net)) isolatedNets.Add(net);
                        }
                    }
                    if (isolatedPins.Count == 0) continue;
                    Diagnosis d = Make(CoilNoReturn, Severity.Error);
                    d.RelatedElements = new int[] { e.Id };
                    d.RelatedPins = isolatedPins.ToArray();
                    d.RelatedNets = isolatedNets.ToArray();
                    d.Params = new object[] { e.Id, isolatedPins.Count };
                    sink.Add(in d);
                }
            }
        }

        // ---------------------------------------------------------------- DANGLING_PIN
        // 1) A line/junction endpoint referencing a non-existent element or pin.
        // 2) A pin explicitly marked "must connect" (Params string "MustConnect") that sits alone.
        public sealed class DanglingPinRule : IDiagnosisRule
        {
            public string Code { get { return DanglingPin; } }

            public void Evaluate(DiagnoseContext ctx, IDiagnosisSink sink)
            {
                if (ctx == null || ctx.Net == null) return;
                ctx.EnsureTopology();
                Netlist net = ctx.Net;

                for (int i = 0; i < net.Lines.Length; i++)
                {
                    LineElement line = net.Lines[i];
                    if (line == null) continue;
                    if (!EndpointValid(net, line.A))
                        EmitLineEndpoint(ctx, sink, line, "a", line.A);
                    if (!EndpointValid(net, line.B))
                        EmitLineEndpoint(ctx, sink, line, "b", line.B);
                }
                for (int i = 0; i < net.Junctions.Length; i++)
                {
                    JunctionElement j = net.Junctions[i];
                    if (j == null) continue;
                    for (int k = 0; k < j.Terminals.Length; k++)
                    {
                        PinRef pin = j.Terminals[k];
                        if (EndpointValid(net, pin)) continue;
                        Diagnosis d = Make(DanglingPin, Severity.Warn);
                        d.RelatedElements = new int[] { j.Id };
                        d.RelatedPins = new int[] { SafePack(pin) };
                        d.Params = new object[] { "junction", j.Id, k, pin.ElementId, pin.PinIndex };
                        sink.Add(in d);
                    }
                }

                for (int id = 0; id < net.Elements.Length; id++)
                {
                    ElementBase e = net.Elements[id];
                    if (e == null || e.Params == null) continue;
                    string mark;
                    if (!e.Params.TryGetString("MustConnect", out mark)) continue;
                    if (string.IsNullOrEmpty(mark)) continue;
                    bool all = mark == "*";
                    string[] tokens = all ? null : mark.Split(',');
                    for (int p = 0; p < e.PinCount; p++)
                    {
                        bool marked = all;
                        if (!all)
                        {
                            string pn = e.Pins[p].Name;
                            for (int t = 0; t < tokens.Length; t++)
                            {
                                string tok = tokens[t].Trim();
                                if (tok.Length == 0) continue;
                                if (tok == pn || tok == p.ToString() ||
                                    (tok == "*" && e.Pins[p].Role == PinRole.Terminal))
                                { marked = true; break; }
                            }
                        }
                        if (!marked) continue;
                        int netIdx = WireNetOf(ctx, e.Id, p);
                        if (netIdx < 0 || WireNetSize(ctx, netIdx) != 1) continue;
                        Diagnosis d = Make(DanglingPin, Severity.Warn);
                        d.RelatedElements = new int[] { e.Id };
                        d.RelatedPins = new int[] { Diagnosis.PackPin(e.Id, p) };
                        d.RelatedNets = new int[] { netIdx };
                        d.Params = new object[] { "pin", e.Id, p, e.Pins[p].Name };
                        sink.Add(in d);
                    }
                }
            }

            private static void EmitLineEndpoint(DiagnoseContext ctx, IDiagnosisSink sink,
                                                 LineElement line, string side, PinRef pin)
            {
                Diagnosis d = Make(DanglingPin, Severity.Warn);
                d.RelatedLines = new int[] { line.Id };
                d.RelatedPins = new int[] { SafePack(pin) };
                d.Params = new object[] { "line", line.Id, side, pin.ElementId, pin.PinIndex };
                sink.Add(in d);
            }

            private static bool EndpointValid(Netlist net, PinRef pin)
            {
                if (pin.ElementId < 0 || pin.PinIndex < 0) return false;
                ElementBase e = net.Get(pin.ElementId);
                if (e == null) return false;
                return pin.PinIndex < e.PinCount;
            }

            private static int SafePack(PinRef pin)
            {
                int eid = pin.ElementId < 0 ? 0 : (pin.ElementId & 0x7FFF);
                int pidx = pin.PinIndex < 0 ? 0 : (pin.PinIndex & 0xFFFF);
                return (eid << 16) | pidx;
            }
        }

        // ---------------------------------------------------------------- DUPLICATE_WIRE
        public sealed class DuplicateWireRule : IDiagnosisRule
        {
            public string Code { get { return DuplicateWire; } }

            public void Evaluate(DiagnoseContext ctx, IDiagnosisSink sink)
            {
                if (ctx == null || ctx.Net == null) return;
                Netlist net = ctx.Net;
                Dictionary<long, List<LineElement>> groups = new Dictionary<long, List<LineElement>>();
                List<long> order = new List<long>();
                for (int i = 0; i < net.Lines.Length; i++)
                {
                    LineElement line = net.Lines[i];
                    if (line == null || line.RemovedByFault) continue;
                    if (!IsValidEndpoint(net, line.A) || !IsValidEndpoint(net, line.B)) continue;
                    int pa = PackRef(line.A), pb = PackRef(line.B);
                    int lo = Math.Min(pa, pb), hi = Math.Max(pa, pb);
                    long key = ((long)lo << 32) | (uint)hi;
                    List<LineElement> list;
                    if (!groups.TryGetValue(key, out list))
                    {
                        list = new List<LineElement>();
                        groups[key] = list;
                        order.Add(key);
                    }
                    list.Add(line);
                }
                for (int g = 0; g < order.Count; g++)
                {
                    List<LineElement> list = groups[order[g]];
                    if (list.Count < 2) continue;
                    int[] lineIds = new int[list.Count];
                    for (int k = 0; k < list.Count; k++) lineIds[k] = list[k].Id;
                    LineElement first = list[0];
                    List<int> elems = new List<int>();
                    if (!elems.Contains(first.A.ElementId)) elems.Add(first.A.ElementId);
                    if (!elems.Contains(first.B.ElementId)) elems.Add(first.B.ElementId);
                    Diagnosis d = Make(DuplicateWire, Severity.Warn);
                    d.RelatedLines = lineIds;
                    d.RelatedElements = elems.ToArray();
                    d.RelatedPins = new int[] { PackRef(first.A), PackRef(first.B) };
                    d.Params = new object[] { list.Count, first.A.ElementId, first.A.PinIndex, first.B.ElementId, first.B.PinIndex };
                    sink.Add(in d);
                }
            }

            private static bool IsValidEndpoint(Netlist net, PinRef pin)
            {
                if (pin.ElementId < 0 || pin.PinIndex < 0) return false;
                ElementBase e = net.Get(pin.ElementId);
                return e != null && pin.PinIndex < e.PinCount;
            }

            private static int PackRef(PinRef p)
            {
                return (p.ElementId << 16) | (p.PinIndex & 0xFFFF);
            }
        }
    }
}
