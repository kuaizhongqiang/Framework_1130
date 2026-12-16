using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using CircuitCore.Diagnose;
using CircuitCore.Elements;
using CircuitCore.Io;
using CircuitCore.Model;
using CircuitCore.Solver;
using CircuitCore.Topology;
using CircuitView2D.Driver;
using UnityEngine;
using WireGeometry;
using WireGeometry.Routing;

namespace CircuitView2D.Demo
{
    // Interactive 2D demo of the CircuitMin2D minimal experiment: the 12-element,
    // 47-wire star-delta (Y-delta) 380V circuit from Data/. Loads the preset netlist,
    // params, layout and operation sequence, drives CircuitSession in real time and
    // draws the circuit + live element states + HUD + manual controls in the Game view.
    //
    // The whole view is immediate-mode IMGUI on purpose: no TMP essentials, materials or
    // text assets are required, so the demo runs directly on a freshly opened editor.
    public sealed class CircuitDemoController : MonoBehaviour
    {
        private const string DataRel = "Experiment/CircuitMin2D/Data";
        // Layout declares 0.25; the denser 0.1 grid lets all 47 demo wires route without
        // lead-out conflicts between neighbouring control-circuit boxes.
        private const float GridCellSize = 0.1f;
        private const int GridClearance = 1;
        // The auto demo replays continuously after this sim time (manual mode never loops).
        private const double AutoLoopTime = 11.5;
        // Minimum simulated press duration for a mouse-held push button. Contactor pull-in
        // needs ~20 ms of simulated time while SB is still pressed so the aux self-hold
        // contact closes; a fast click or a paused sim would otherwise advance 0 ms.
        private const double MinManualButtonHold = 0.08;
        // When paused, a manual QS / FR / SB release operation still auto-advances this
        // much simulated time so transient settle completes: contactor release (20 ms),
        // aux self-hold drop-out, and motor coast-down to Stopped (~0.28 s from full speed).
        private const double ManualSettleSec = 0.5;

        private const float TopBarHeight = 38f;
        private const float LeftPanelWidth = 222f;
        private const float RightPanelWidth = 304f;

        private struct LayoutBox
        {
            public string Name;
            public float X, Y, W, H;
        }

        private sealed class ElementVisual
        {
            public int Id;
            public string Name;
            public string TypeKey;
            public float X, Y, W, H;
            public Color BoxColor;
            public string LabelText;
        }

        private sealed class WireInfo
        {
            public LineElement Line;
            public string AText;
            public string BText;
            public Vec3[] Points;
        }

        private static readonly Color ColIdle = new Color(0.20f, 0.25f, 0.30f, 1f);
        private static readonly Color ColClosed = new Color(0.13f, 0.46f, 0.23f, 1f);
        private static readonly Color ColPending = new Color(0.80f, 0.44f, 0.05f, 1f);
        private static readonly Color ColActive = new Color(0.11f, 0.48f, 0.20f, 1f);
        private static readonly Color ColAlert = new Color(0.68f, 0.12f, 0.12f, 1f);
        private static readonly Color ColSource = new Color(0.05f, 0.34f, 0.40f, 1f);
        private static readonly Color ColPressed = new Color(0.12f, 0.40f, 0.74f, 1f);
        private static readonly Color ColFuseOk = new Color(0.16f, 0.34f, 0.27f, 1f);
        private static readonly Color ColWire = new Color(0.56f, 0.67f, 0.78f, 0.95f);
        private static readonly Color ColPanel = new Color(0.05f, 0.07f, 0.10f, 0.94f);
        private static readonly Color ColBorder = new Color(0.75f, 0.85f, 0.95f, 0.35f);

        private Netlist _net;
        private ParamTable _table;
        private SimState[] _initStates;
        private List<OperationEvent> _presetOps = new List<OperationEvent>();
        private List<OperationEvent> _autoOps = new List<OperationEvent>();
        private int _autoCursor;

        private readonly List<LayoutBox> _boxes = new List<LayoutBox>();
        private readonly Dictionary<string, LayoutBox> _boxByName = new Dictionary<string, LayoutBox>();
        private readonly Dictionary<int, Vec3[]> _waypoints = new Dictionary<int, Vec3[]>();
        private readonly List<WireInfo> _wires = new List<WireInfo>();
        private readonly List<Vec2> _junctionDots = new List<Vec2>();
        private readonly List<ElementVisual> _visuals = new List<ElementVisual>();
        private Dictionary<PinRef, int> _termIndex;
        private int _termCount;

        private CircuitSession _session;
        private CircuitSolution _snapshot;
        private int _km2Id = -1, _km3Id = -1, _motorId = -1;
        private int _qsId = -1, _sb1Id = -1, _sb2Id = -1, _frId = -1;
        private int _nextSeq = 1000;
        private int _heldButtonId = -1;
        private double _holdStartTime = -1;
        private int _hoverElement = -1;
        private int _hoverWire = -1;
        private string _tooltipText = string.Empty;
        private Vector2 _mouseGui;
        private readonly StringBuilder _tipSb = new StringBuilder(1024);

        private double _simTime;
        private bool _playing = true;
        private float _speed = 1f;
        private bool _autoDemo = true;
        private bool _started;

        private float _lastSnapshotTime = -1f;
        private string _infoText = string.Empty;
        private string _loadError;
        private readonly StringBuilder _sb = new StringBuilder(4096);

        private Texture2D _white;
        private GUIStyle _boxLabel;
        private GUIStyle _panelLabel;
        private GUIStyle _panelTitle;
        private GUIStyle _topLabel;
        private GUIStyle _button;
        private GUIStyle _buttonLabel;
        private GUIStyle _tooltipLabel;
        private float _scale = 1f;
        private float _offX, _offY;
        private Rect _viewRect;

        private struct Vec2
        {
            public float X, Y;
            public Vec2(float x, float y) { X = x; Y = y; }
        }

        private void Awake()
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                GameObject camGo = new GameObject("CircuitDemoCamera");
                cam = camGo.AddComponent<Camera>();
                camGo.tag = "MainCamera";
            }
            cam.orthographic = true;
            cam.orthographicSize = 6f;
            cam.transform.position = new Vector3(0f, 2.3f, -10f);
            cam.transform.rotation = Quaternion.identity;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.06f, 0.08f, 0.11f, 1f);
        }

        private void Start()
        {
            try
            {
                _white = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                _white.SetPixel(0, 0, Color.white);
                _white.Apply();
                LoadData();
                BuildVisualState();
                ResetSimulation(true, true);
                _started = true;
                CircuitView2D.Log.Sink.Info("CIRCUIT-DEMO", "ready elements=" + _net.Elements.Length +
                    " lines=" + _net.Lines.Length + " wiresRouted=" + _wires.Count + " ops=" + _presetOps.Count);
            }
            catch (Exception ex)
            {
                _loadError = ex.GetType().Name + ": " + ex.Message;
                CircuitView2D.Log.Sink.Error("CIRCUIT-DEMO", "init failed: " + _loadError);
            }
        }

        private void OnDestroy()
        {
            if (_white != null) Destroy(_white);
        }

        // ---- data loading ----

        private string ResolveDataDir()
        {
            string p = Path.Combine(Application.dataPath, DataRel);
            if (Directory.Exists(p)) return p;
            string root = Directory.GetCurrentDirectory();
            string alt = Path.Combine(root, "Assets", DataRel);
            if (Directory.Exists(alt)) return alt;
            return p;
        }

        private void LoadData()
        {
            string data = ResolveDataDir();
            _table = ParamTable.LoadFromFile(Path.Combine(data, "params.json"));
            _net = NetlistJson.LoadFile(Path.Combine(data, "circuits", "stardelta_380.json"), _table);
            // NetlistJson converts the nameplate to a per-phase Y-equivalent circuit referred
            // to Uph = UN/sqrt(3) and Iph = IN. The star-delta demo motor is a delta-connected
            // 380 V machine: each delta-wired winding sees UN and carries IN/sqrt(3), so its
            // winding impedance is 3x the Y-equivalent. Scale by 3 so the delta operating
            // point matches the nameplate (12 Nm -> ~1473 rpm, ~5.1 A line current), while
            // the star stage gets 1/3 torque and about 3x slip (~1417 rpm), giving a clear
            // star-to-delta speed change during the demo.
            for (int i = 0; i < _net.Elements.Length; i++)
            {
                InductionMotor motor = _net.Elements[i] as InductionMotor;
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
            NetBuilder nb = new NetBuilder(_net);
            _termIndex = nb.BuildTerminalIndex(out _termCount);
            for (int i = 0; i < _net.Elements.Length; i++)
            {
                ElementBase e = _net.Elements[i];
                if (e == null) continue;
                switch (e.Name)
                {
                    case "KM2": _km2Id = e.Id; break;
                    case "KM3": _km3Id = e.Id; break;
                    case "M": _motorId = e.Id; break;
                    case "QS": _qsId = e.Id; break;
                    case "SB1": _sb1Id = e.Id; break;
                    case "SB2": _sb2Id = e.Id; break;
                    case "FR": _frId = e.Id; break;
                }
            }
            _presetOps = OpsJson.LoadFile(Path.Combine(data, "ops", "stardelta_380_ops.json"), _net);
            _presetOps.Sort(CompareOps);
            ParseLayout(Path.Combine(data, "layouts", "stardelta_380_layout.json"));
            _initStates = BuildInitialStates(_net);
        }

        private static int CompareOps(OperationEvent a, OperationEvent b)
        {
            int c = a.Time.CompareTo(b.Time);
            if (c != 0) return c;
            return a.Sequence.CompareTo(b.Sequence);
        }

        private void ParseLayout(string path)
        {
            JsonValue root = JsonReader.ParseFile(path);
            JsonValue boxes = root.Require("boxes", "layout");
            for (int i = 0; i < boxes.Count; i++)
            {
                JsonValue b = boxes[i];
                string p = "boxes[" + i + "]";
                LayoutBox box = new LayoutBox();
                box.Name = b.RequireString("name", p);
                box.X = (float)b.RequireNumber("x", p);
                box.Y = (float)b.RequireNumber("y", p);
                box.W = (float)b.RequireNumber("w", p);
                box.H = (float)b.RequireNumber("h", p);
                _boxes.Add(box);
                _boxByName[box.Name] = box;
            }
            JsonValue wps = root["waypoints"];
            if (wps != null && wps.Kind == JsonKind.Object)
            {
                IReadOnlyList<string> keys = wps.Keys;
                for (int k = 0; k < keys.Count; k++)
                {
                    int id;
                    if (!int.TryParse(keys[k], out id)) continue;
                    JsonValue arr = wps[keys[k]];
                    List<Vec3> list = new List<Vec3>();
                    for (int j = 0; j < arr.Count; j++)
                    {
                        string pp = "waypoints." + keys[k] + "[" + j + "]";
                        JsonValue pt = arr[j];
                        list.Add(new Vec3((float)pt.RequireNumber("x", pp), (float)pt.RequireNumber("y", pp), 0f));
                    }
                    _waypoints[id] = list.ToArray();
                }
            }
        }

        private static SimState[] BuildInitialStates(Netlist net)
        {
            SimState[] states = new SimState[net.Elements.Length];
            for (int i = 0; i < states.Length; i++)
            {
                ElementBase e = net.Elements[i];
                if (e == null) { states[i] = SimState.Default(); continue; }
                switch (e.TypeKey)
                {
                    case "KnifeSwitch": states[i] = ((KnifeSwitch)e).InitialState(); break;
                    case "Breaker": states[i] = ((Breaker)e).InitialState(); break;
                    case "Fuse": states[i] = ((Fuse)e).InitialState(); break;
                    case "PushButton": states[i] = ((PushButton)e).InitialState(); break;
                    case "Contactor":
                    case "Relay": states[i] = ((Contactor)e).InitialState(); break;
                    case "TimeRelay": states[i] = ((TimeRelay)e).InitialState(); break;
                    case "Lamp": states[i] = ((Lamp)e).InitialState(); break;
                    case "LimitSwitch": states[i] = ((LimitSwitch)e).InitialState(); break;
                    case "PhotoResistor": states[i] = ((PhotoResistor)e).InitialState(); break;
                    case "ThermalRelay": states[i] = ThermalRelay.InitialState(); break;
                    case "InductionMotor": states[i] = InductionMotor.InitialState(); break;
                    case "PiecewiseLinearElement": states[i] = PiecewiseLinearElement.InitialState(); break;
                    default: states[i] = SimState.Default(); break;
                }
            }
            return states;
        }

        // ---- layout geometry: element visuals + routed wires ----

        private void BuildVisualState()
        {
            for (int i = 0; i < _net.Elements.Length; i++)
            {
                ElementBase e = _net.Elements[i];
                if (e == null) continue;
                LayoutBox box;
                if (!_boxByName.TryGetValue(e.Name, out box)) continue;
                ElementVisual v = new ElementVisual();
                v.Id = e.Id;
                v.Name = e.Name;
                v.TypeKey = e.TypeKey;
                v.X = box.X;
                v.Y = box.Y;
                v.W = box.W;
                v.H = box.H;
                v.BoxColor = ColIdle;
                v.LabelText = e.Name;
                _visuals.Add(v);
            }

            Rect2D[] obstacles = new Rect2D[_boxes.Count];
            for (int i = 0; i < _boxes.Count; i++)
            {
                LayoutBox b = _boxes[i];
                obstacles[i] = Rect2D.FromCenterSize(b.X, b.Y, b.W, b.H);
            }

            OrthogonalGridRouter router = new OrthogonalGridRouter();
            List<Vec3[]> existing = new List<Vec3[]>();
            for (int i = 0; i < _net.Lines.Length; i++)
            {
                LineElement line = _net.Lines[i];
                if (line == null || line.RemovedByFault) continue;
                ElementBase ea = _net.Get(line.A.ElementId);
                ElementBase eb = _net.Get(line.B.ElementId);
                if (ea == null || eb == null) continue;
                Vec3 pa, na, pb, nb;
                if (!TryPinAnchor(ea, line.A.PinIndex, out pa, out na)) continue;
                if (!TryPinAnchor(eb, line.B.PinIndex, out pb, out nb)) continue;
                Vec3[] wps;
                _waypoints.TryGetValue(line.Id, out wps);
                LinePathRequest req = new LinePathRequest();
                req.Start = pa;
                req.End = pb;
                req.StartNormal = na;
                req.EndNormal = nb;
                req.Waypoints = wps ?? new Vec3[0];
                req.Obstacles = obstacles;
                req.ExistingPaths = existing.ToArray();
                req.CellSize = GridCellSize;
                req.Clearance = GridClearance;
                req.SnapRadius = 8;
                req.GridMarginCells = 4;
                LinePathResult res = router.Plan(req);
                WireInfo wi = new WireInfo();
                wi.Line = line;
                wi.AText = ea.Name + ":" + ea.Pins[line.A.PinIndex].Name;
                wi.BText = eb.Name + ":" + eb.Pins[line.B.PinIndex].Name;
                if (res.Success && res.Path != null && res.Path.Points != null && res.Path.Points.Length >= 2)
                {
                    wi.Points = res.Path.Points;
                    existing.Add(res.Path.Points);
                }
                else if (res.Fallback != null && res.Fallback.Length >= 2)
                {
                    wi.Points = res.Fallback;
                }
                if (wi.Points != null && wi.Points.Length >= 2) _wires.Add(wi);
            }

            for (int j = 0; j < _net.Junctions.Length; j++)
            {
                JunctionElement je = _net.Junctions[j];
                if (je == null || je.Terminals == null || je.Terminals.Length == 0) continue;
                float sx = 0f, sy = 0f;
                int n = 0;
                for (int t = 0; t < je.Terminals.Length; t++)
                {
                    PinRef pr = je.Terminals[t];
                    ElementBase e = _net.Get(pr.ElementId);
                    Vec3 p, nrm;
                    if (e != null && TryPinAnchor(e, pr.PinIndex, out p, out nrm))
                    {
                        sx += p.X;
                        sy += p.Y;
                        n++;
                    }
                }
                if (n > 0) _junctionDots.Add(new Vec2(sx / n, sy / n));
            }
        }

        private bool TryPinAnchor(ElementBase e, int pinIndex, out Vec3 pos, out Vec3 normal)
        {
            pos = new Vec3(0f, 0f, 0f);
            normal = new Vec3(1f, 0f, 0f);
            if (e == null || pinIndex < 0 || pinIndex >= e.PinCount) return false;
            LayoutBox b;
            if (!_boxByName.TryGetValue(e.Name, out b)) return false;
            float hw = b.W * 0.5f;
            float hh = b.H * 0.5f;
            string pinName = e.Pins[pinIndex].Name;

            switch (e.TypeKey)
            {
                case "VoltageSource3P":
                    if (pinName == "N*")
                    {
                        pos = new Vec3(b.X - hw, b.Y, 0f);
                        normal = new Vec3(-1f, 0f, 0f);
                    }
                    else
                    {
                        int k = pinIndex;
                        pos = new Vec3(b.X + hw, b.Y + (1 - k) * 0.5f, 0f);
                        normal = new Vec3(1f, 0f, 0f);
                    }
                    return true;

                case "InductionMotor":
                    if (pinName == "U1" || pinName == "V1" || pinName == "W1")
                    {
                        pos = new Vec3(b.X - hw, b.Y + (1 - pinIndex) * 0.9f, 0f);
                        normal = new Vec3(-1f, 0f, 0f);
                    }
                    else
                    {
                        pos = new Vec3(b.X + (pinIndex - 4) * 0.7f, b.Y - hh, 0f);
                        normal = new Vec3(0f, -1f, 0f);
                    }
                    return true;

                case "TimeRelay":
                    if (pinName == "A1" || pinName == "A2")
                    {
                        pos = new Vec3(b.X - hw, b.Y + (pinName == "A1" ? 0.3f : -0.3f), 0f);
                        normal = new Vec3(-1f, 0f, 0f);
                    }
                    else
                    {
                        int k = pinIndex - 2;
                        pos = new Vec3(b.X + (k - 1.5f) * 0.34f, b.Y + hh, 0f);
                        normal = new Vec3(0f, 1f, 0f);
                    }
                    return true;

                case "KnifeSwitch":
                case "Fuse":
                case "Contactor":
                case "Relay":
                case "ThermalRelay":
                {
                    int num;
                    if (int.TryParse(pinName, out num) && num >= 1 && num <= 6)
                    {
                        int pole = (num - 1) / 2;
                        bool even = (num % 2) == 0;
                        bool threePole = e.PinCount >= 6;
                        float off = threePole ? (1 - pole) * 0.5f : (pole == 0 ? 0.28f : -0.28f);
                        pos = new Vec3(b.X + (even ? hw : -hw), b.Y + off, 0f);
                        normal = new Vec3(even ? 1f : -1f, 0f, 0f);
                        return true;
                    }
                    int startIdx = 6;
                    int count = Math.Max(1, e.PinCount - startIdx);
                    int k2 = pinIndex - startIdx;
                    float span = (count - 1) * 0.28f;
                    pos = new Vec3(b.X - span * 0.5f + k2 * 0.28f, b.Y - hh, 0f);
                    normal = new Vec3(0f, -1f, 0f);
                    return true;
                }

                default:
                    if (e.PinCount <= 2)
                    {
                        pos = new Vec3(b.X + (pinIndex == 0 ? -hw : hw), b.Y, 0f);
                        normal = new Vec3(pinIndex == 0 ? -1f : 1f, 0f, 0f);
                        return true;
                    }
                    break;
            }
            return false;
        }

        // ---- simulation control ----

        private void ResetSimulation(bool autoDemo, bool playing)
        {
            _heldButtonId = -1;
            _holdStartTime = -1;
            _session = new CircuitSession();
            _session.Load(_net, _table, _initStates);
            _session.InterlockPairs = new int[][] { new int[] { _km2Id, _km3Id } };
            _nextSeq = 1000;
            _autoDemo = autoDemo;
            _autoCursor = 0;
            _autoOps = autoDemo ? new List<OperationEvent>(_presetOps) : new List<OperationEvent>();
            _playing = playing;
            _simTime = 0;
            _lastSnapshotTime = -1f;
            RefreshSnapshot();
        }

        private void TogglePlay()
        {
            _playing = !_playing;
        }

        private void AdvanceSessionTo(double target)
        {
            if (_session == null) return;
            if (target < _session.Time) target = _session.Time;
            if (_autoDemo)
            {
                while (_autoCursor < _autoOps.Count && _autoOps[_autoCursor].Time <= target + 1e-9)
                {
                    _session.Apply(_autoOps[_autoCursor]);
                    _autoCursor++;
                }
            }
            _session.AdvanceTo(target);
            _simTime = _session.Time;
        }

        private void StepSim(double dt)
        {
            if (_session == null) return;
            _playing = false;
            AdvanceSessionTo(_session.Time + dt);
            RefreshSnapshot();
        }

        private void ApplyManual(OpKind kind, int elementId)
        {
            if (_session == null || elementId < 0) return;
            _autoDemo = false;
            OperationEvent op = OperationEvent.Simple(_session.Time, _nextSeq++, kind, elementId);
            _session.Apply(op);
            _session.AdvanceTo(_session.Time);
            _simTime = _session.Time;
            _lastSnapshotTime = -1f;
            RefreshSnapshot();
            // While paused, manual operations (QS open/close, FR reset, SB release) still
            // need a short simulated window to resolve contactor release timers and the
            // motor coast-down; otherwise the circuit looks stuck in Releasing/Running.
            if (!_playing && _heldButtonId < 0)
            {
                AdvanceSessionTo(_session.Time + ManualSettleSec);
                RefreshSnapshot();
            }
        }

        // Releases the mouse-held SB button. If the simulated press was shorter than the
        // contactor pull-in time (e.g. fast click while paused), advance the sim with the
        // button still pressed first so the aux self-hold contact closes before release.
        private void ReleaseHeldButton()
        {
            if (_heldButtonId < 0) return;
            int elementId = _heldButtonId;
            _heldButtonId = -1;
            double minTime = _holdStartTime + MinManualButtonHold;
            if (_session.Time < minTime - 1e-9)
            {
                AdvanceSessionTo(minTime);
                _lastSnapshotTime = -1f;
            }
            _holdStartTime = -1;
            ApplyManual(OpKind.ButtonRelease, elementId);
        }

        private void Update()
        {
            if (!_started || _session == null) return;
            if (Time.frameCount <= 1) return; // skip the first frame's large editor delta
            // Safety net: if the mouse button is released outside the Game view, OnGUI may
            // never see MouseUp; release the held push button so it cannot stick pressed.
            if (_heldButtonId >= 0 && !Input.GetMouseButton(0)) ReleaseHeldButton();

            if (_autoDemo && _playing && _simTime >= AutoLoopTime)
            {
                ResetSimulation(true, true);
                return;
            }
            float dtReal = Mathf.Min(Time.deltaTime, 0.1f);
            // Holding an SB button advances the simulation even while PAUSED so the coil
            // pull-in / self-hold / release sequence can actually play out.
            if ((_playing || _heldButtonId >= 0) && dtReal > 0f)
            {
                AdvanceSessionTo(_simTime + dtReal * _speed);
            }
            if (_lastSnapshotTime < 0f || Time.unscaledTime - _lastSnapshotTime >= 0.05f)
                RefreshSnapshot();
        }

        private void RefreshSnapshot()
        {
            if (_session == null) return;
            _snapshot = _session.Snapshot();
            _lastSnapshotTime = Time.unscaledTime;
            ApplyVisuals();
            BuildInfoText();
        }

        // ---- state -> colors / text ----

        private void ApplyVisuals()
        {
            if (_snapshot == null || _snapshot.States == null) return;
            for (int i = 0; i < _visuals.Count; i++)
            {
                ElementVisual v = _visuals[i];
                ElementBase e = _net.Get(v.Id);
                if (e == null || v.Id >= _snapshot.States.Length) continue;
                SimState st = _snapshot.States[v.Id];
                v.BoxColor = ColorFor(e, in st);
                string state = StateText(e, in st);
                string detail = DetailText(e, in st);
                v.LabelText = "<b>" + v.Name + "</b>\n" + state + (string.IsNullOrEmpty(detail) ? string.Empty : "\n" + detail);
            }
        }

        private static string PolesText(in SimState st)
        {
            if (st.PoleStates == null || st.PoleStates.Length == 0) return string.Empty;
            char[] d = new char[st.PoleStates.Length];
            for (int i = 0; i < d.Length; i++) d[i] = st.PoleStates[i] == 1 ? '1' : '0';
            return new string(d);
        }

        private Color ColorFor(ElementBase e, in SimState st)
        {
            switch (e.TypeKey)
            {
                case "VoltageSource3P":
                case "VoltageSource1P":
                    return ColSource;
                case "KnifeSwitch":
                case "Breaker":
                    return st.StateCode == 0 ? ColIdle : ColClosed;
                case "Fuse":
                    if (st.StateCode == (int)FuseAggregateState.Intact) return ColFuseOk;
                    return st.StateCode == (int)FuseAggregateState.PartiallyBlown ? ColPending : ColAlert;
                case "PushButton":
                    return st.StateCode == (int)PushButtonState.Pressed ? ColPressed : ColIdle;
                case "LimitSwitch":
                    return st.StateCode == (int)LimitSwitchState.Triggered ? ColPressed : ColIdle;
                case "Lamp":
                    return st.StateCode == (int)LampState.On ? ColPending : ColIdle;
                case "Contactor":
                case "Relay":
                    return CoilColor(st.StateCode);
                case "TimeRelay":
                    return TimeRelayColor(st.StateCode);
                case "ThermalRelay":
                    return st.StateCode == ThermalRelay.StateTripped ? ColAlert : ColIdle;
                case "InductionMotor":
                    return MotorColor(st.StateCode);
                default:
                    return ColIdle;
            }
        }

        private static Color CoilColor(int stateCode)
        {
            switch (stateCode)
            {
                case (int)CoilState.Energized: return ColActive;
                case (int)CoilState.Pulling: return ColPending;
                case (int)CoilState.Releasing: return ColPending;
                default: return ColIdle;
            }
        }

        private static Color TimeRelayColor(int stateCode)
        {
            switch (stateCode)
            {
                case (int)TimeRelayState.Timing: return ColPending;
                case (int)TimeRelayState.Acted: return ColActive;
                case (int)TimeRelayState.Reset: return ColPending;
                default: return ColIdle;
            }
        }

        private static Color MotorColor(int stateCode)
        {
            switch (stateCode)
            {
                case InductionMotor.StateRunning: return ColActive;
                case InductionMotor.StateStarting: return ColPressed;
                case InductionMotor.StateJammed: return ColAlert;
                default: return ColIdle;
            }
        }

        private static string MotorStateName(int stateCode)
        {
            switch (stateCode)
            {
                case InductionMotor.StateStarting: return "Starting";
                case InductionMotor.StateRunning: return "Running";
                case InductionMotor.StateJammed: return "Jammed";
                default: return "Stopped";
            }
        }

        private static string StateText(ElementBase e, in SimState st)
        {
            switch (e.TypeKey)
            {
                case "KnifeSwitch": return ((SwitchMechanismState)st.StateCode).ToString();
                case "Breaker": return ((BreakerState)st.StateCode).ToString();
                case "Fuse": return ((FuseAggregateState)st.StateCode).ToString();
                case "PushButton": return ((PushButtonState)st.StateCode).ToString();
                case "LimitSwitch": return ((LimitSwitchState)st.StateCode).ToString();
                case "Lamp": return ((LampState)st.StateCode).ToString();
                case "Contactor":
                case "Relay": return ((CoilState)st.StateCode).ToString();
                case "TimeRelay": return ((TimeRelayState)st.StateCode).ToString();
                case "ThermalRelay": return st.StateCode == ThermalRelay.StateTripped ? "Tripped" : "Normal";
                case "InductionMotor": return MotorStateName(st.StateCode);
                case "VoltageSource3P": return "380V 3P";
                case "VoltageSource1P": return "AC source";
                default: return "State" + st.StateCode;
            }
        }

        private string DetailText(ElementBase e, in SimState st)
        {
            switch (e.TypeKey)
            {
                case "Contactor":
                case "Relay":
                {
                    Contactor c = e as Contactor;
                    if (c != null)
                    {
                        double v = _session.VoltageBetween(e.Id, c.CoilPinA, c.CoilPinB).Magnitude;
                        string poles = PolesText(in st);
                        return "V=" + v.ToString("F0") + (poles.Length > 0 ? " " + poles : string.Empty);
                    }
                    return string.Empty;
                }
                case "TimeRelay":
                {
                    double v = _session.VoltageBetween(e.Id, TimeRelay.PinCoilA1, TimeRelay.PinCoilA2).Magnitude;
                    return "V=" + v.ToString("F0");
                }
                case "InductionMotor":
                {
                    double rpm = st.Speed * 60.0 / (2.0 * Math.PI);
                    return rpm.ToString("F0") + " rpm";
                }
                case "ThermalRelay":
                    return "Q=" + st.Thermal.ToString("F2");
                default:
                    return string.Empty;
            }
        }

        // Drops the "[1110]" pole suffix so long timeline rows stay inside the panel.
        private static string ShortState(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            int bracket = s.IndexOf('[');
            return bracket > 0 ? s.Substring(0, bracket) : s;
        }

        private void BuildInfoText()
        {
            _sb.Length = 0;
            if (_snapshot == null) { _infoText = string.Empty; return; }
            _sb.Append("Mode: ").Append(_autoDemo ? "AUTO DEMO" : "MANUAL").Append("   ");
            _sb.Append(_playing ? ("RUN " + _speed.ToString("0.#") + "x") : "PAUSED").Append('\n');
            _sb.Append("t = ").Append(_snapshot.Time.ToString("F3")).Append(" s   solves=").Append(_snapshot.SolveCount).Append('\n');
            _sb.Append("singular=").Append(_snapshot.Singular ? "yes" : "no")
               .Append("  converged=").Append(_snapshot.Converged ? "yes" : "no").Append('\n');

            _sb.Append("\nDIAGNOSES\n");
            if (_snapshot.Diagnoses == null || _snapshot.Diagnoses.Length == 0)
            {
                _sb.Append("(none)\n");
            }
            else
            {
                int max = Math.Min(_snapshot.Diagnoses.Length, 5);
                for (int i = 0; i < max; i++)
                {
                    Diagnosis d = _snapshot.Diagnoses[i];
                    _sb.Append("L").Append((int)d.Layer).Append(' ').Append(d.Code)
                       .Append(" (").Append(d.Level).Append(") ").Append(d.MessageKey).Append('\n');
                }
            }

            _sb.Append("\nEVENTS (latest)\n");
            IReadOnlyList<StateEvent> events = _session.Trace.Events;
            if (events.Count == 0)
            {
                _sb.Append("(none yet)\n");
            }
            else
            {
                int start = Math.Max(0, events.Count - 11);
                for (int i = start; i < events.Count; i++)
                {
                    StateEvent ev = events[i];
                    ElementBase e = _net.Get(ev.ElementId);
                    string name = e != null ? e.Name : ("E" + ev.ElementId);
                    _sb.Append("t=").Append(ev.Time.ToString("F2")).Append(' ').Append(name)
                       .Append(' ').Append(ShortState(ev.From)).Append(" -> ").Append(ShortState(ev.To)).Append('\n');
                }
            }

            _sb.Append("\nLEGEND\n");
            _sb.Append("green = energized / closed / running\n");
            _sb.Append("amber = timing (pulling, KT delay)\n");
            _sb.Append("blue  = pressed / starting\n");
            _sb.Append("red   = tripped / blown\n");
            _infoText = _sb.ToString();
        }

        // ---- IMGUI drawing ----

        private void EnsureStyles()
        {
            if (_boxLabel != null) return;
            _boxLabel = new GUIStyle(GUI.skin.label);
            _boxLabel.alignment = TextAnchor.MiddleCenter;
            _boxLabel.richText = true;
            _boxLabel.wordWrap = false;
            _boxLabel.normal.textColor = Color.white;

            _panelLabel = new GUIStyle(GUI.skin.label);
            _panelLabel.fontSize = 12;
            _panelLabel.wordWrap = false;
            _panelLabel.normal.textColor = new Color(0.90f, 0.93f, 0.96f, 1f);

            _panelTitle = new GUIStyle(GUI.skin.label);
            _panelTitle.fontSize = 13;
            _panelTitle.fontStyle = FontStyle.Bold;
            _panelTitle.normal.textColor = new Color(0.85f, 0.92f, 1f, 1f);

            _topLabel = new GUIStyle(GUI.skin.label);
            _topLabel.fontSize = 16;
            _topLabel.fontStyle = FontStyle.Bold;
            _topLabel.normal.textColor = Color.white;

            _button = new GUIStyle(GUI.skin.button);
            _button.fontSize = 12;

            _buttonLabel = new GUIStyle(GUI.skin.label);
            _buttonLabel.alignment = TextAnchor.MiddleCenter;
            _buttonLabel.fontSize = 12;
            _buttonLabel.wordWrap = false;
            _buttonLabel.normal.textColor = Color.white;

            _tooltipLabel = new GUIStyle(GUI.skin.label);
            _tooltipLabel.fontSize = 12;
            _tooltipLabel.wordWrap = false;
            _tooltipLabel.richText = true;
            _tooltipLabel.normal.textColor = new Color(0.92f, 0.95f, 0.98f, 1f);
        }

        private void OnGUI()
        {
            EnsureStyles();
            if (_loadError != null)
            {
                GUI.Label(new Rect(16, 16, Screen.width - 32, 80), "Circuit demo failed to start:\n" + _loadError, _panelLabel);
                return;
            }
            if (_session == null || _snapshot == null || _white == null) return;

            ComputeViewport();
            UpdateHover();
            if (Event.current.type == EventType.Repaint)
                DrawScene();

            DrawTopBar();
            DrawControlPanel();
            DrawInfoPanel();
            DrawTooltip();
        }

        private static float GetLeftWidth()
        {
            return Screen.width < 980 ? 186f : LeftPanelWidth;
        }

        private static float GetRightWidth()
        {
            if (Screen.width < 760) return 0f;
            return Screen.width < 980 ? 246f : RightPanelWidth;
        }

        private void ComputeViewport()
        {
            float x = GetLeftWidth() + 10f;
            float y = TopBarHeight + 8f;
            float w = Mathf.Max(120f, Screen.width - GetLeftWidth() - GetRightWidth() - 20f);
            float h = Mathf.Max(120f, Screen.height - TopBarHeight - 16f);
            _viewRect = new Rect(x, y, w, h);

            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            for (int i = 0; i < _boxes.Count; i++)
            {
                LayoutBox b = _boxes[i];
                minX = Mathf.Min(minX, b.X - b.W * 0.5f);
                maxX = Mathf.Max(maxX, b.X + b.W * 0.5f);
                minY = Mathf.Min(minY, b.Y - b.H * 0.5f);
                maxY = Mathf.Max(maxY, b.Y + b.H * 0.5f);
            }
            minX -= 1.0f; maxX += 1.0f; minY -= 1.0f; maxY += 1.0f;
            float worldW = Mathf.Max(0.1f, maxX - minX);
            float worldH = Mathf.Max(0.1f, maxY - minY);
            _scale = Mathf.Min(_viewRect.width / worldW, _viewRect.height / worldH);
            float drawW = worldW * _scale;
            float drawH = worldH * _scale;
            _offX = _viewRect.x + (_viewRect.width - drawW) * 0.5f - minX * _scale;
            _offY = _viewRect.y + (_viewRect.height - drawH) * 0.5f + maxY * _scale;
        }

        private Vector2 W2G(float wx, float wy)
        {
            return new Vector2(_offX + wx * _scale, _offY - wy * _scale);
        }

        private void DrawRect(Rect r, Color c)
        {
            Color prev = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, _white);
            GUI.color = prev;
        }

        private void DrawLine(Vector2 a, Vector2 b, float thickness, Color color)
        {
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 0.01f) return;
            float angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            Matrix4x4 prevM = GUI.matrix;
            Color prevC = GUI.color;
            GUIUtility.RotateAroundPivot(angle, a);
            GUI.color = color;
            GUI.DrawTexture(new Rect(a.x, a.y - thickness * 0.5f, len, thickness), _white);
            GUI.color = prevC;
            GUI.matrix = prevM;
        }

        private Rect BoxRect(ElementVisual v)
        {
            Vector2 tl = W2G(v.X - v.W * 0.5f, v.Y + v.H * 0.5f);
            Vector2 br = W2G(v.X + v.W * 0.5f, v.Y - v.H * 0.5f);
            return new Rect(tl.x, tl.y, br.x - tl.x, br.y - tl.y);
        }

        private void DrawBorder(Rect r, Color c, float thickness)
        {
            DrawRect(new Rect(r.x, r.y, r.width, thickness), c);
            DrawRect(new Rect(r.x, r.yMax - thickness, r.width, thickness), c);
            DrawRect(new Rect(r.x, r.y, thickness, r.height), c);
            DrawRect(new Rect(r.xMax - thickness, r.y, thickness, r.height), c);
        }

        private static float DistancePointSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            float abx = b.x - a.x;
            float aby = b.y - a.y;
            float len2 = abx * abx + aby * aby;
            if (len2 < 1e-6f) return (p - a).magnitude;
            float t = ((p.x - a.x) * abx + (p.y - a.y) * aby) / len2;
            if (t < 0f) t = 0f;
            else if (t > 1f) t = 1f;
            float qx = a.x + abx * t;
            float qy = a.y + aby * t;
            float dx = p.x - qx;
            float dy = p.y - qy;
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        // Live node description of one pin: electrical net index + magnitude/phase of the
        // solved node voltage (phase referenced to the MNA internal reference).
        private string NetLabel(PinRef pin)
        {
            if (_snapshot == null || _snapshot.Topology == null || _termIndex == null) return "?";
            int term;
            if (!_termIndex.TryGetValue(pin, out term)) return "?";
            int[] t2n = _snapshot.Topology.TermToNet;
            if (t2n == null || term < 0 || term >= t2n.Length) return "?";
            int net = t2n[term];
            if (net < 0) return "no net";
            Complex v = Complex.Zero;
            if (_snapshot.NetVoltage != null && net < _snapshot.NetVoltage.Length) v = _snapshot.NetVoltage[net];
            double deg = v.Phase * 57.29577951308232;
            return "net " + net + " |V|=" + v.Magnitude.ToString("F1") + "V  ph=" + deg.ToString("F0") + "deg";
        }

        private string BuildElementTooltip(int elementId)
        {
            ElementBase e = _net.Get(elementId);
            if (e == null || _snapshot == null || _snapshot.States == null || elementId >= _snapshot.States.Length)
                return string.Empty;
            SimState st = _snapshot.States[elementId];
            _tipSb.Length = 0;
            _tipSb.Append(e.Name).Append("  [").Append(e.TypeKey).Append("]  id=").Append(e.Id).Append('\n');
            _tipSb.Append("state: ").Append(StateText(e, in st));
            string poles = PolesText(in st);
            if (poles.Length > 0) _tipSb.Append("  poles=").Append(poles);
            _tipSb.Append('\n');
            string detail = DetailText(e, in st);
            if (!string.IsNullOrEmpty(detail)) _tipSb.Append("detail: ").Append(detail).Append('\n');

            switch (e.TypeKey)
            {
                case "InductionMotor":
                {
                    double rpm = st.Speed * 60.0 / (2.0 * Math.PI);
                    InductionMotor mm = e as InductionMotor;
                    double slipPct = mm != null && mm.SyncSpeed > 0 ? (1.0 - st.Speed / mm.SyncSpeed) * 100.0 : 0.0;
                    _tipSb.Append("speed=").Append(rpm.ToString("F1")).Append(" rpm  slip=")
                          .Append(slipPct.ToString("F2")).Append("%  Te=")
                          .Append(st.AuxScratch.ToString("F2")).Append(" Nm\n");
                    break;
                }
                case "ThermalRelay":
                    _tipSb.Append("thermal Q=").Append(st.Thermal.ToString("F3")).Append('\n');
                    break;
                case "Contactor":
                case "Relay":
                {
                    Contactor c = e as Contactor;
                    if (c != null)
                    {
                        double vc = _session.VoltageBetween(e.Id, c.CoilPinA, c.CoilPinB).Magnitude;
                        _tipSb.Append("coil |V|=").Append(vc.ToString("F1")).Append(" V  Un=")
                              .Append(c.Un.ToString("F0")).Append(" V\n");
                    }
                    break;
                }
                case "TimeRelay":
                {
                    double vc = _session.VoltageBetween(e.Id, TimeRelay.PinCoilA1, TimeRelay.PinCoilA2).Magnitude;
                    _tipSb.Append("coil |V|=").Append(vc.ToString("F1")).Append(" V\n");
                    break;
                }
            }

            _tipSb.Append("nodes (pin -> net, |V|, phase):\n");
            for (int p = 0; p < e.PinCount; p++)
            {
                _tipSb.Append("  ").Append(e.Pins[p].Name).Append("  ")
                      .Append(NetLabel(new PinRef(e.Id, p))).Append('\n');
            }
            return _tipSb.ToString();
        }

        private string BuildWireTooltip(WireInfo w)
        {
            LineElement line = w.Line;
            _tipSb.Length = 0;
            _tipSb.Append("WIRE id=").Append(line.Id);
            if (!string.IsNullOrEmpty(line.WireLabel)) _tipSb.Append("  label=").Append(line.WireLabel);
            _tipSb.Append('\n');
            _tipSb.Append(w.AText).Append("  ->  ").Append(w.BText).Append('\n');
            _tipSb.Append("A node: ").Append(NetLabel(line.A)).Append('\n');
            _tipSb.Append("B node: ").Append(NetLabel(line.B)).Append('\n');
            if (line.RemovedByFault) _tipSb.Append("state: removed by fault\n");
            else _tipSb.Append("state: intact (ideal wire)\n");
            double len = 0.0;
            int pts = w.Points == null ? 0 : w.Points.Length;
            if (w.Points != null)
            {
                for (int i = 1; i < w.Points.Length; i++)
                {
                    double dx = w.Points[i].X - w.Points[i - 1].X;
                    double dy = w.Points[i].Y - w.Points[i - 1].Y;
                    len += Math.Sqrt(dx * dx + dy * dy);
                }
            }
            _tipSb.Append("route: ").Append(pts).Append(" pts, length=").Append(len.ToString("F2")).Append('\n');
            return _tipSb.ToString();
        }

        // Hover hit-test in GUI space: element boxes first (they sit on top), then wires.
        private void UpdateHover()
        {
            _mouseGui = Event.current.mousePosition;
            _hoverElement = -1;
            _hoverWire = -1;
            if (!_viewRect.Contains(_mouseGui))
            {
                _tooltipText = string.Empty;
                return;
            }

            for (int i = 0; i < _visuals.Count; i++)
            {
                ElementVisual v = _visuals[i];
                if (BoxRect(v).Contains(_mouseGui))
                {
                    _hoverElement = v.Id;
                    break;
                }
            }

            if (_hoverElement < 0)
            {
                float best = 7f;
                int bestIndex = -1;
                for (int i = 0; i < _wires.Count; i++)
                {
                    Vec3[] pts = _wires[i].Points;
                    if (pts == null) continue;
                    for (int j = 1; j < pts.Length; j++)
                    {
                        Vector2 a = W2G(pts[j - 1].X, pts[j - 1].Y);
                        Vector2 b = W2G(pts[j].X, pts[j].Y);
                        float d = DistancePointSegment(_mouseGui, a, b);
                        if (d < best)
                        {
                            best = d;
                            bestIndex = i;
                        }
                    }
                }
                _hoverWire = bestIndex;
            }

            if (_hoverElement >= 0) _tooltipText = BuildElementTooltip(_hoverElement);
            else if (_hoverWire >= 0) _tooltipText = BuildWireTooltip(_wires[_hoverWire]);
            else _tooltipText = string.Empty;
        }

        private void DrawTooltip()
        {
            if (string.IsNullOrEmpty(_tooltipText)) return;
            float w = 336f;
            if (w > Screen.width - 16f) w = Screen.width - 16f;
            int lines = 1;
            for (int i = 0; i < _tooltipText.Length; i++) if (_tooltipText[i] == '\n') lines++;
            float h = 14f + lines * 16f;
            float x = _mouseGui.x + 16f;
            float y = _mouseGui.y + 16f;
            if (x + w > Screen.width - 8f) x = _mouseGui.x - w - 14f;
            if (x < 8f) x = 8f;
            if (y + h > Screen.height - 8f) y = Screen.height - h - 8f;
            if (y < 8f) y = 8f;
            Rect r = new Rect(x, y, w, h);
            DrawRect(r, new Color(0.03f, 0.05f, 0.08f, 0.97f));
            DrawBorder(r, new Color(0.60f, 0.76f, 0.92f, 0.9f), 1.5f);
            _tooltipLabel.fontSize = 12;
            GUI.Label(new Rect(r.x + 8f, r.y + 6f, r.width - 16f, r.height - 12f), _tooltipText, _tooltipLabel);
        }

        // Momentary push button driven by mouse down/up (SB1/SB2 press & release).
        private void DrawHoldButton(Rect r, string label, int elementId)
        {
            Event e = Event.current;
            bool over = r.Contains(e.mousePosition);
            if (e.type == EventType.MouseDown && e.button == 0 && over && _heldButtonId < 0)
            {
                _heldButtonId = elementId;
                _holdStartTime = _session.Time;
                ApplyManual(OpKind.ButtonPress, elementId);
                e.Use();
            }
            else if (e.type == EventType.MouseUp && e.button == 0 && _heldButtonId == elementId)
            {
                ReleaseHeldButton();
                e.Use();
            }

            bool down = _heldButtonId == elementId;
            Color bg = down
                ? new Color(0.16f, 0.52f, 0.90f, 1f)
                : (over ? new Color(0.24f, 0.30f, 0.38f, 1f) : new Color(0.17f, 0.21f, 0.27f, 1f));
            DrawRect(r, bg);
            DrawBorder(r, down ? new Color(0.72f, 0.90f, 1f, 0.95f) : ColBorder, 1.5f);
            _buttonLabel.fontSize = _button.fontSize;
            GUI.Label(r, label, _buttonLabel);
        }

        private void DrawScene()
        {
            DrawRect(new Rect(0, 0, Screen.width, Screen.height), new Color(0.045f, 0.06f, 0.085f, 1f));
            DrawRect(_viewRect, new Color(0.07f, 0.09f, 0.12f, 1f));

            // wires
            for (int i = 0; i < _wires.Count; i++)
            {
                Vec3[] pts = _wires[i].Points;
                if (pts == null) continue;
                for (int j = 1; j < pts.Length; j++)
                {
                    Vector2 a = W2G(pts[j - 1].X, pts[j - 1].Y);
                    Vector2 b = W2G(pts[j].X, pts[j].Y);
                    DrawLine(a, b, 2f, ColWire);
                }
            }
            // highlight hovered wire on top of the wire layer
            if (_hoverWire >= 0 && _hoverWire < _wires.Count)
            {
                Vec3[] hp = _wires[_hoverWire].Points;
                if (hp != null)
                {
                    Color hl = new Color(1f, 0.86f, 0.28f, 1f);
                    for (int j = 1; j < hp.Length; j++)
                        DrawLine(W2G(hp[j - 1].X, hp[j - 1].Y), W2G(hp[j].X, hp[j].Y), 4f, hl);
                    Vector2 sa = W2G(hp[0].X, hp[0].Y);
                    Vector2 sb = W2G(hp[hp.Length - 1].X, hp[hp.Length - 1].Y);
                    DrawRect(new Rect(sa.x - 3f, sa.y - 3f, 6f, 6f), hl);
                    DrawRect(new Rect(sb.x - 3f, sb.y - 3f, 6f, 6f), hl);
                }
            }

            // junction dots
            for (int i = 0; i < _junctionDots.Count; i++)
            {
                Vector2 p = W2G(_junctionDots[i].X, _junctionDots[i].Y);
                DrawRect(new Rect(p.x - 3f, p.y - 3f, 6f, 6f), new Color(0.85f, 0.9f, 0.95f, 1f));
            }

            // element boxes + labels
            for (int i = 0; i < _visuals.Count; i++)
            {
                ElementVisual v = _visuals[i];
                Rect r = BoxRect(v);
                DrawRect(r, v.BoxColor);
                if (v.Id == _hoverElement)
                {
                    DrawBorder(r, new Color(1f, 0.90f, 0.35f, 0.98f), 2.5f);
                }
                else
                {
                    DrawBorder(r, ColBorder, 1.5f);
                }
                if (r.width >= 24f && r.height >= 18f)
                {
                    int fs = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(r.height / 4.2f, r.width / 6.3f)), 8, 14);
                    _boxLabel.fontSize = fs;
                    GUI.Label(r, v.LabelText, _boxLabel);
                }
            }

            // hovered element: show its pin interaction points (nodes)
            if (_hoverElement >= 0)
            {
                ElementBase he = _net.Get(_hoverElement);
                if (he != null)
                {
                    Color pinCol = new Color(1f, 0.90f, 0.35f, 1f);
                    for (int p = 0; p < he.PinCount; p++)
                    {
                        Vec3 pp, nn;
                        if (!TryPinAnchor(he, p, out pp, out nn)) continue;
                        Vector2 g = W2G(pp.X, pp.Y);
                        DrawRect(new Rect(g.x - 3.5f, g.y - 3.5f, 7f, 7f), pinCol);
                    }
                }
            }
        }

        private void DrawTopBar()
        {
            Rect bar = new Rect(0, 0, Screen.width, TopBarHeight);
            DrawRect(bar, new Color(0.035f, 0.05f, 0.075f, 1f));
            string state = (_autoDemo ? "AUTO DEMO" : "MANUAL") + "  " +
                           (_playing ? ("RUNNING " + _speed.ToString("0.#") + "x") : "PAUSED");
            GUI.Label(new Rect(12, 7, Screen.width - 24, 26),
                "CircuitMin2D  Star-Delta 380V  t=" + _snapshot.Time.ToString("F3") + "s  [" + state + "]" +
                (_snapshot.Singular ? "  [SINGULAR]" : string.Empty), _topLabel);
        }

        private void DrawControlPanel()
        {
            float x = 8f;
            float y = TopBarHeight + 8f;
            float w = GetLeftWidth();
            float h = Screen.height - y - 8f;
            DrawRect(new Rect(x, y, w, h), ColPanel);
            _button.fontSize = w < 200f ? 11 : 12;

            float cx = x + 10f;
            float cw = w - 20f;
            float half = (cw - 6f) * 0.5f;
            float cy = y + 8f;

            GUI.Label(new Rect(cx, cy, cw, 20), "CONTROLS", _panelTitle);
            cy += 24f;
            if (GUI.Button(new Rect(cx, cy, cw, 26), _playing ? "Pause" : "Play", _button)) TogglePlay();
            cy += 30f;

            if (GUI.Button(new Rect(cx, cy, half, 24), "1x", _button)) _speed = 1f;
            if (GUI.Button(new Rect(cx + half + 6f, cy, half, 24), "2x", _button)) _speed = 2f;
            cy += 27f;
            if (GUI.Button(new Rect(cx, cy, half, 24), "5x", _button)) _speed = 5f;
            if (GUI.Button(new Rect(cx + half + 6f, cy, half, 24), "10x", _button)) _speed = 10f;
            cy += 28f;

            if (GUI.Button(new Rect(cx, cy, half, 24), "Step +0.1s", _button)) StepSim(0.1);
            if (GUI.Button(new Rect(cx + half + 6f, cy, half, 24), "Step +0.5s", _button)) StepSim(0.5);
            cy += 28f;

            if (GUI.Button(new Rect(cx, cy, cw, 26), "Auto Demo (reset + run)", _button)) ResetSimulation(true, true);
            cy += 30f;
            if (GUI.Button(new Rect(cx, cy, cw, 26), "Reset (manual, paused)", _button)) ResetSimulation(false, false);
            cy += 34f;

            GUI.Label(new Rect(cx, cy, cw, 20), "MANUAL OPERATIONS", _panelTitle);
            cy += 24f;
            if (GUI.Button(new Rect(cx, cy, half, 26), "QS Close", _button)) ApplyManual(OpKind.SwitchClose, _qsId);
            if (GUI.Button(new Rect(cx + half + 6f, cy, half, 26), "QS Open", _button)) ApplyManual(OpKind.SwitchOpen, _qsId);
            cy += 32f;

            GUI.Label(new Rect(cx, cy, cw, 18), "SB2 = START (NO, hold mouse)", _panelLabel);
            cy += 20f;
            DrawHoldButton(new Rect(cx, cy, cw, 30), "SB2  (press & hold)", _sb2Id);
            cy += 34f;

            GUI.Label(new Rect(cx, cy, cw, 18), "SB1 = STOP (NC, hold mouse)", _panelLabel);
            cy += 20f;
            DrawHoldButton(new Rect(cx, cy, cw, 30), "SB1  (press & hold)", _sb1Id);
            cy += 34f;

            if (GUI.Button(new Rect(cx, cy, cw, 26), "FR Reset (thermal relay)", _button)) ApplyManual(OpKind.FrReset, _frId);
            cy += 32f;

            GUI.Label(new Rect(cx, cy, cw, 64),
                "Hover a box or wire for live node data.\nHold SB1/SB2: sim runs while held.\nQS/FR ops auto-settle 0.5s when paused\n(contactors release, motor coasts down).", _panelLabel);
        }

        private void DrawInfoPanel()
        {
            float w = GetRightWidth();
            if (w <= 0f) return;
            float x = Screen.width - w - 8f;
            float y = TopBarHeight + 8f;
            float h = Screen.height - y - 8f;
            DrawRect(new Rect(x, y, w, h), ColPanel);
            _panelLabel.fontSize = w < 280f ? 11 : 12;
            GUI.Label(new Rect(x + 10f, y + 8f, w - 20f, h - 16f), _infoText, _panelLabel);
        }
    }
}
