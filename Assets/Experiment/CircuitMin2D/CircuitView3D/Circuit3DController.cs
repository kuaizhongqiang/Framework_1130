using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using CircuitCore.Elements;
using CircuitCore.Model;
using Framework.Common.Managers;
using UnityEngine;
using UnityEngine.InputSystem;
using WireGeometry;
using WireGeometry.Routing;
using WireMesh;
using UnityEngine.Scripting;

namespace CircuitView3D
{
    // Runtime 3D circuit view/controller: single clock, element operation + wire editing,
    // raycast picking with Input System, tube wires routed in a layered plane, HUD and
    // the WebGL page probe bridge.
    [Preserve]
    public sealed class Circuit3DController : MonoBehaviour
    {
        public const int GroundLayer = 6;

        [Header("Scene data (assigned by Circuit3DSceneBuilder)")]
        public TextAsset netlistJson;
        public TextAsset qfNetlistJson;
        public TextAsset paramsJson;
        public TextAsset elementsJson;
        public Element3DView[] elementViews = new Element3DView[0];
        public Material lineMaterial;

        private sealed class WireVisual
        {
            public int lineId;
            public GameObject go;
            public Mesh mesh;
        }

        private CircuitSessionHost _host;
        private Circuit3DSnapshotBuilder _snapshotBuilder;
        private ElementOpService _opService;
        private WireCommandService _wireService;
        private Circuit3DEventBus _eventBus;
        private ElementBundleLoader _loader;
        private CircuitHud _hud;

        private readonly Dictionary<int, Element3DView> _viewsById = new Dictionary<int, Element3DView>();
        private readonly Dictionary<int, MeshRenderer> _indicators = new Dictionary<int, MeshRenderer>();
        private readonly List<WireVisual> _wires = new List<WireVisual>();
        private readonly StringBuilder _hudText = new StringBuilder(2048);
        private readonly StringBuilder _json = new StringBuilder(512);
        private readonly LayeredGridRouter3D _router = new LayeredGridRouter3D { LayerY = 2.4f, CellSize = 0.25f };

        private Circuit3DSnapshotDto _lastSnapshot;
        private Circuit3DDiagnosisDto[] _lastDiagnoses;
        private GameObject _wireRoot;
        private Material _runtimeWireMaterial;
        private Camera _camera;
        private bool _ready;
        private bool _paused;
        private string _lastError = string.Empty;
        private string _bundleStatus = "pending";
        private double _lastSnapshotTime = -1.0;

        private int _selectedElementId = -1;
        private int _wireFromElement = -1;
        private int _wireFromPin = -1;
        private int _heldButtonId = -1;
        private bool _dragging;
        private Vector3 _dragOffset;
        private float _lastRerouteTime;
        private MaterialPropertyBlock _mpb;

        public CircuitSessionHost Host { get { return _host; } }
        public bool IsReady { get { return _ready; } }
        public bool IsPaused { get { return _paused; } }
        public string LastError { get { return _lastError; } }
        public string BundleStatus { get { return _bundleStatus; } }
        public Circuit3DEventBus EventBus { get { return _eventBus; } }
        public ElementBundleLoader Loader { get { return _loader; } }

        private void Awake()
        {
            _camera = Camera.main;
            if (_camera == null) _camera = FindObjectOfType<Camera>();
        }

        private void Start()
        {
            Initialize();
        }

        public void Initialize()
        {
            if (_host != null) return;
            _host = new CircuitSessionHost();
            _snapshotBuilder = new Circuit3DSnapshotBuilder();
            _opService = new ElementOpService();
            _wireService = new WireCommandService(_host.Builder);
            _eventBus = new Circuit3DEventBus();
            _mpb = new MaterialPropertyBlock();

            _loader = gameObject.AddComponent<ElementBundleLoader>();
            _loader.Initialize(elementsJson != null ? elementsJson.text : ReadProjectText("Assets/Experiment/CircuitMin2D/Data/elements3d.json"));

            _hud = gameObject.AddComponent<CircuitHud>();
            _hud.Controller = this;

            for (int i = 0; i < elementViews.Length; i++)
            {
                Element3DView view = elementViews[i];
                if (view == null) continue;
                _viewsById[view.ElementId] = view;
                Transform indicator = view.transform.Find("stateVisual/Indicator");
                if (indicator != null)
                {
                    MeshRenderer renderer = indicator.GetComponent<MeshRenderer>();
                    if (renderer != null) _indicators[view.ElementId] = renderer;
                }
            }

            string netText = netlistJson != null ? netlistJson.text : ReadProjectText("Assets/Experiment/CircuitMin2D/Data/circuits/circuit3d_demo.json");
            string paramsText = paramsJson != null ? paramsJson.text : ReadProjectText("Assets/Experiment/CircuitMin2D/Data/params.json");
            if (!_host.LoadFromJson(netText, paramsText))
            {
                _lastError = _host.LastError;
                Log.Sink.Error("CIRCUIT3D", "load failed: " + _lastError);
                return;
            }
            _ready = true;
            RebuildWires();
            RefreshSnapshot(true);
            InstallProbe();
            PublishProbeSnapshot();
            StartCoroutine(ProbeBundleLoad());
            Log.Sink.Info("CIRCUIT3D", "ready elements=" + _host.Builder.ElementCount + " wires=" + _host.Builder.WireCount + " views=" + _viewsById.Count);
        }

        private static string ReadProjectText(string assetRelativePath)
        {
            try
            {
                string assetsDir = System.IO.Path.GetDirectoryName(Application.dataPath);
                string path = System.IO.Path.Combine(assetsDir, assetRelativePath);
                if (System.IO.File.Exists(path)) return System.IO.File.ReadAllText(path);
            }
            catch { }
            return string.Empty;
        }

        private System.Collections.IEnumerator ProbeBundleLoad()
        {
            if (_loader == null) yield break;
            bool done = false;
            // Verify the AA (WebGL: stage-index + fetch + LoadFromMemoryAsync) path by loading
            // one real element prefab through the Framework facade.
            _loader.LoadPrefabAsync("QS", (prefab, channel, error) =>
            {
                if (prefab != null && string.IsNullOrEmpty(error))
                    _bundleStatus = "ok:" + channel;
                else
                    _bundleStatus = "fail:" + (error ?? "null");
                done = true;
                Log.Sink.Info("CIRCUIT3D", "bundle probe " + _bundleStatus);
            });
            float waited = 0f;
            while (!done && waited < 20f) { waited += Time.unscaledDeltaTime; yield return null; }
            if (!done) _bundleStatus = "fail:timeout";
            SetProbeBundle(_bundleStatus);
        }

        private void Update()
        {
            if (!_ready) return;
            if (!_paused)
            {
                float dt = Mathf.Min(Time.deltaTime, 0.1f);
                if (dt > 0f) _host.Advance(dt);
            }
            HandleInput();
            if (_dragging && Time.unscaledTime - _lastRerouteTime >= 0.1f)
            {
                _lastRerouteTime = Time.unscaledTime;
                RebuildWires();
            }
            if (_lastSnapshot == null || Time.unscaledTime - _lastSnapshotTime >= 0.05f)
                RefreshSnapshot(false);
        }

        // ---- public operations (HUD / probe / CLI adapter) ----

        public bool Operate(int elementId, string opKind, out string error)
        {
            error = null;
            if (!_ready || _host == null) { error = "not_ready"; return false; }
            ElementOpResult result = _opService.TryOperate(_host, elementId, opKind);
            if (!result.Ok)
            {
                error = result.Code + ": " + result.Message;
                _lastError = error;
                return false;
            }
            _eventBus.Enqueue(result.EventType, result.EventPayloadJson);
            RefreshSnapshot(true);
            PublishProbeSnapshot();
            return true;
        }

        public void StepSim(double seconds)
        {
            if (!_ready || _host == null || seconds <= 0.0) return;
            _host.Advance((float)seconds);
            RefreshSnapshot(true);
            PublishProbeSnapshot();
        }

        public void TogglePause() { _paused = !_paused; }

        public bool Paused { get { return _paused; } }

        public string SnapshotJson()
        {
            if (_lastSnapshot == null) RefreshSnapshot(false);
            return Circuit3DSnapshotBuilder.Serialize(_lastSnapshot);
        }

        public void ReloadBase()
        {
            if (_host == null) return;
            string netText = netlistJson != null ? netlistJson.text : ReadProjectText("Assets/Experiment/CircuitMin2D/Data/circuits/circuit3d_demo.json");
            string paramsText = paramsJson != null ? paramsJson.text : ReadProjectText("Assets/Experiment/CircuitMin2D/Data/params.json");
            _host.LoadFromJson(netText, paramsText);
            _lastDiagnoses = null;
            _selectedElementId = -1;
            _wireFromElement = -1;
            _wireFromPin = -1;
            RebuildWires();
            RefreshSnapshot(true);
        }

        public void ReloadQfVariant()
        {
            if (_host == null) return;
            string qfText = qfNetlistJson != null ? qfNetlistJson.text : ReadProjectText("Assets/Experiment/CircuitMin2D/Data/circuits/circuit3d_demo_qf.json");
            string paramsText = paramsJson != null ? paramsJson.text : ReadProjectText("Assets/Experiment/CircuitMin2D/Data/params.json");
            if (string.IsNullOrEmpty(qfText)) { _lastError = "QF netlist missing"; return; }
            _host.LoadFromJson(qfText, paramsText);
            _lastDiagnoses = null;
            _selectedElementId = -1;
            LoadOrCreateQfView();
            RebuildWires();
            RefreshSnapshot(true);
        }

        private void LoadOrCreateQfView()
        {
            Element3DView existing;
            if (_viewsById.TryGetValue(12, out existing) && existing != null)
            {
                existing.gameObject.SetActive(true);
                RebuildWires();
                return;
            }
            _loader.LoadPrefabAsync("QF", (prefab, channel, error) =>
            {
                if (prefab == null)
                {
                    _lastError = "QF prefab load failed: " + error;
                    return;
                }
                GameObject instance = Instantiate(prefab, new Vector3(-5.5f, 0f, 1.5f), Quaternion.identity);
                instance.name = "Elem_12_QF";
                Element3DView view = instance.GetComponent<Element3DView>();
                if (view != null)
                {
                    view.Configure("Breaker", 12, null);
                    _viewsById[12] = view;
                }
                RebuildWires();
                RefreshSnapshot(true);
            });
        }

        public void RequestAddElement(string prefabKey)
        {
            if (!_ready || _loader == null) return;
            string typeKey = TypeKeyForPrefab(prefabKey);
            if (string.IsNullOrEmpty(typeKey)) { _lastError = "unknown prefab key: " + prefabKey; return; }
            int newId = NextElementId();
            _loader.LoadPrefabAsync(prefabKey, (prefab, channel, loadError) =>
            {
                if (prefab == null || !string.IsNullOrEmpty(loadError))
                {
                    _lastError = "add element load failed: " + (loadError ?? "null");
                    Log.Sink.Error("CIRCUIT3D", _lastError);
                    return;
                }
                Vector3 position = new Vector3(-6f + (newId % 5) * 2f, 0f, 4f);
                GameObject instance = Instantiate(prefab, position, Quaternion.identity);
                instance.name = "Elem_" + newId + "_" + prefabKey;
                Element3DView view = instance.GetComponent<Element3DView>();
                if (view == null) view = instance.AddComponent<Element3DView>();
                view.Configure(typeKey, newId, null);
                string error;
                if (!_host.ApplyTopologyChange(b =>
                {
                    b.AddElement(typeKey, newId, prefabKey + "_" + newId, null);
                }, out error))
                {
                    _lastError = error;
                    Destroy(instance);
                    return;
                }
                _viewsById[newId] = view;
                Transform indicator = view.transform.Find("stateVisual/Indicator");
                if (indicator != null)
                {
                    MeshRenderer renderer = indicator.GetComponent<MeshRenderer>();
                    if (renderer != null) _indicators[newId] = renderer;
                }
                _eventBus.Enqueue("circuit3d.element.added",
                    "{\"id\":" + newId + ",\"typeKey\":" + Circuit3DSnapshotBuilder.Quote(typeKey) + "}");
                RebuildWires();
                RefreshSnapshot(true);
            });
        }

        private static string TypeKeyForPrefab(string prefabKey)
        {
            switch (prefabKey)
            {
                case "G": return "VoltageSource3P";
                case "QS": return "KnifeSwitch";
                case "QF": return "Breaker";
                case "KM": return "Contactor";
                case "KT": return "TimeRelay";
                case "FR": return "ThermalRelay";
                case "FU": return "Fuse";
                case "SB": return "PushButton";
                case "M": return "InductionMotor";
                default: return null;
            }
        }

        private int NextElementId()
        {
            int max = -1;
            for (int i = 0; i < _host.Builder.Elements.Count; i++)
                if (_host.Builder.Elements[i] != null && _host.Builder.Elements[i].Id > max) max = _host.Builder.Elements[i].Id;
            return max + 1;
        }

        public void DeleteSelected()
        {
            if (!_ready || _selectedElementId < 0) return;
            int id = _selectedElementId;
            _selectedElementId = -1;
            string error;
            if (!_host.ApplyTopologyChange(b => b.RemoveElement(id), out error))
            {
                _lastError = error;
                return;
            }
            Element3DView view;
            if (_viewsById.TryGetValue(id, out view))
            {
                _viewsById.Remove(id);
                _indicators.Remove(id);
                if (view != null) Destroy(view.gameObject);
            }
            _eventBus.Enqueue("circuit3d.element.removed", "{\"id\":" + id + "}");
            RebuildWires();
            RefreshSnapshot(true);
        }

        public void DeleteLastWire()
        {
            if (!_ready || _host == null || _host.Builder.WireCount == 0) return;
            LineElement last = _host.Builder.Lines[_host.Builder.Lines.Count - 1];
            WireCommandResult result = _wireService.RemoveWire(last.Id);
            if (!result.Ok) { _lastError = result.Code + ": " + result.Message; return; }
            string error;
            if (!_host.ApplyTopologyChange(b => { }, out error)) { _lastError = error; return; }
            _eventBus.Enqueue(WireCommandService.EventWireRemoved,
                "{\"id\":" + result.WireId + "}");
            RebuildWires();
            RefreshSnapshot(true);
        }

        // ---- wire routing / rendering ----

        private void EnsureWireRoot()
        {
            if (_wireRoot != null) return;
            _wireRoot = new GameObject("Circuit3D_Wires");
            _wireRoot.transform.SetParent(transform, false);
        }

        private Material WireMaterial()
        {
            if (lineMaterial != null) return lineMaterial;
            if (_runtimeWireMaterial != null) return _runtimeWireMaterial;
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            _runtimeWireMaterial = new Material(shader);
            _runtimeWireMaterial.name = "Mat_RuntimeWire";
            if (_runtimeWireMaterial.HasProperty("_BaseColor"))
                _runtimeWireMaterial.SetColor("_BaseColor", new Color(0.55f, 0.74f, 0.95f, 1f));
            else if (_runtimeWireMaterial.HasProperty("_Color"))
                _runtimeWireMaterial.SetColor("_Color", new Color(0.55f, 0.74f, 0.95f, 1f));
            return _runtimeWireMaterial;
        }

        private void ClearWires()
        {
            for (int i = 0; i < _wires.Count; i++)
            {
                WireVisual w = _wires[i];
                if (w.mesh != null) Destroy(w.mesh);
                if (w.go != null) Destroy(w.go);
            }
            _wires.Clear();
        }

        public void RebuildWires()
        {
            if (_host == null || _host.Netlist == null) return;
            EnsureWireRoot();
            ClearWires();
            Netlist net = _host.Netlist;
            LineMesh3D tube = null;
            Mesh mesh = null;
            for (int i = 0; i < net.Lines.Length; i++)
            {
                LineElement line = net.Lines[i];
                if (line == null || line.RemovedByFault) continue;
                Element3DView va, vb;
                if (!_viewsById.TryGetValue(line.A.ElementId, out va) || va == null) continue;
                if (!_viewsById.TryGetValue(line.B.ElementId, out vb) || vb == null) continue;
                TerminalAnchor ta = va.FindTerminal(line.A.PinIndex);
                TerminalAnchor tb = vb.FindTerminal(line.B.PinIndex);
                if (ta == null || tb == null) continue;
                Vector3 pa = ta.WorldPosition;
                Vector3 pb = tb.WorldPosition;
                LinePathRequest request = new LinePathRequest();
                request.Start = new Vec3(pa.x, pa.y, pa.z);
                request.End = new Vec3(pb.x, pb.y, pb.z);
                request.CellSize = 0.25f;
                request.Clearance = 1;
                request.GridMarginCells = 8;
                LinePathResult routed = _router.Plan(request);
                Vec3[] points = routed != null && routed.Success && routed.Path != null
                    ? routed.Path.Points
                    : (routed != null ? routed.Fallback : null);
                if (points == null || points.Length < 2) continue;

                GameObject go = new GameObject("Wire_" + line.Id);
                go.transform.SetParent(_wireRoot.transform, false);
                MeshFilter filter = go.AddComponent<MeshFilter>();
                MeshRenderer renderer = go.AddComponent<MeshRenderer>();
                mesh = new Mesh();
                mesh.name = "WireMesh_" + line.Id;
                filter.sharedMesh = mesh;
                renderer.sharedMaterial = WireMaterial();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                tube = new LineMesh3D(mesh);
                LineDrawData3D data = LineDrawData3D.Default();
                data.width = 0.035f;
                data.radialSegments = 6;
                data.sectionSegments = 8;
                tube.UpdateMeshFromPath(points, data);
                WireVisual visual = new WireVisual();
                visual.lineId = line.Id;
                visual.go = go;
                visual.mesh = mesh;
                _wires.Add(visual);
            }
        }

        // ---- snapshot / HUD / visuals ----

        public void RefreshSnapshot(bool force)
        {
            if (_host == null || !_host.Ready) return;
            Circuit3DSnapshotDto dto = _snapshotBuilder.Build(_host.Session);
            if (_lastDiagnoses != null)
            {
                Circuit3DDiagnosisDto[] added;
                Circuit3DDiagnosisDto[] removed;
                if (Circuit3DSnapshotBuilder.TryDiffDiagnoses(_lastDiagnoses, dto.readings.diagnoses, out added, out removed))
                    EnqueueDiagnosisChanged(added, removed);
            }
            _lastDiagnoses = dto.readings.diagnoses;
            _lastSnapshot = dto;
            _lastSnapshotTime = Time.unscaledTime;
            ApplyIndicatorColors(dto);
        }

        private void EnqueueDiagnosisChanged(Circuit3DDiagnosisDto[] added, Circuit3DDiagnosisDto[] removed)
        {
            _json.Length = 0;
            _json.Append("{\"added\":[");
            if (added != null)
            {
                for (int i = 0; i < added.Length; i++)
                {
                    if (i > 0) _json.Append(',');
                    Circuit3DSnapshotBuilder.WriteDiagnosis(_json, added[i]);
                }
            }
            _json.Append("],\"removed\":[");
            if (removed != null)
            {
                for (int i = 0; i < removed.Length; i++)
                {
                    if (i > 0) _json.Append(',');
                    Circuit3DSnapshotBuilder.WriteDiagnosis(_json, removed[i]);
                }
            }
            _json.Append("]}");
            _eventBus.Enqueue("circuit3d.diagnosis.changed", _json.ToString());
        }

        private void ApplyIndicatorColors(Circuit3DSnapshotDto dto)
        {
            if (dto == null) return;
            for (int i = 0; i < dto.elements.Length; i++)
            {
                Circuit3DElementDto e = dto.elements[i];
                MeshRenderer renderer;
                if (!_indicators.TryGetValue(e.id, out renderer) || renderer == null) continue;
                Color color = StateColor(e.stateText);
                _mpb.Clear();
                _mpb.SetColor("_BaseColor", color);
                _mpb.SetColor("_Color", color);
                renderer.SetPropertyBlock(_mpb);
            }
        }

        private static Color StateColor(string stateText)
        {
            if (string.IsNullOrEmpty(stateText)) return new Color(0.4f, 0.4f, 0.4f, 1f);
            switch (stateText)
            {
                case "Closed":
                case "Energized":
                case "Running":
                case "On":
                    return new Color(0.20f, 0.85f, 0.35f, 1f);
                case "Starting":
                case "Pressed":
                case "Pulling":
                case "Releasing":
                    return new Color(0.25f, 0.60f, 0.95f, 1f);
                case "Tripped":
                case "Blown":
                case "Jammed":
                case "Fault":
                    return new Color(0.92f, 0.25f, 0.20f, 1f);
                default:
                    return new Color(0.55f, 0.55f, 0.55f, 1f);
            }
        }

        public string BuildHudText()
        {
            if (_lastSnapshot == null) return "loading...";
            Circuit3DSnapshotDto dto = _lastSnapshot;
            _hudText.Length = 0;
            _hudText.Append("t=").Append(dto.time.ToString("F2", CultureInfo.InvariantCulture))
                   .Append("s  E=").Append(dto.elements.Length)
                   .Append("  W=").Append(dto.wires.Length)
                   .Append("  bundle=").Append(_bundleStatus)
                   .Append('\n');
            for (int i = 0; i < dto.elements.Length; i++)
            {
                Circuit3DElementDto e = dto.elements[i];
                _hudText.Append('#').Append(e.id).Append(' ').Append(e.typeKey).Append(": ").Append(e.stateText).Append('\n');
                if (_hudText.Length > 1200) break;
            }
            Circuit3DReadingsDto r = dto.readings;
            if (r != null)
            {
                if (r.motorLineCurrents != null && r.motorLineCurrents.Length > 0)
                {
                    _hudText.Append("M line currents: ");
                    for (int i = 0; i < r.motorLineCurrents.Length && i < 6; i++)
                    {
                        if (i > 0) _hudText.Append(' ');
                        _hudText.Append("p").Append(r.motorLineCurrents[i].phase).Append('=')
                               .Append(r.motorLineCurrents[i].magnitude.ToString("F2", CultureInfo.InvariantCulture));
                    }
                    _hudText.Append('\n');
                }
                if (r.netVoltages != null && r.netVoltages.Length > 0)
                {
                    _hudText.Append("|Vnet|: ");
                    for (int i = 0; i < r.netVoltages.Length && i < 6; i++)
                    {
                        if (i > 0) _hudText.Append(' ');
                        _hudText.Append(r.netVoltages[i].net).Append('=')
                               .Append(r.netVoltages[i].magnitude.ToString("F0", CultureInfo.InvariantCulture));
                    }
                    _hudText.Append('\n');
                }
                _hudText.Append("diag(").Append(r.diagnoses != null ? r.diagnoses.Length : 0).Append("): ");
                if (r.diagnoses != null)
                {
                    for (int i = 0; i < r.diagnoses.Length && i < 5; i++)
                    {
                        if (i > 0) _hudText.Append(',');
                        _hudText.Append(r.diagnoses[i].code);
                    }
                }
                _hudText.Append('\n');
            }
            if (!string.IsNullOrEmpty(_lastError)) _hudText.Append("ERR: ").Append(_lastError).Append('\n');
            return _hudText.ToString();
        }

        // ---- input: raycast picking, terminal wiring, element ops, drag ----

        private static bool OverHud(Vector2 screenPosition)
        {
            float guiY = Screen.height - screenPosition.y;
            return screenPosition.x < 400f && guiY < 450f;
        }

        private void HandleInput()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            Vector2 screen = mouse.position.ReadValue();
            if (mouse.leftButton.wasPressedThisFrame && !OverHud(screen))
                HandleLeftClick(screen);
            if (_dragging && mouse.leftButton.isPressed)
                HandleDrag(screen);
            if (mouse.leftButton.wasReleasedThisFrame)
            {
                _dragging = false;
                if (_heldButtonId >= 0)
                {
                    string error;
                    Operate(_heldButtonId, "ButtonRelease", out error);
                    _heldButtonId = -1;
                }
            }
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.deleteKey.wasPressedThisFrame)
            {
                if (_selectedElementId >= 0) DeleteSelected();
                else DeleteLastWire();
            }
        }

        private void HandleLeftClick(Vector2 screen)
        {
            if (_camera == null) _camera = Camera.main;
            if (_camera == null) return;
            Ray ray = _camera.ScreenPointToRay(new Vector3(screen.x, screen.y, 0f));
            RaycastHit[] hits = Physics.RaycastAll(ray, 200f);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            for (int i = 0; i < hits.Length; i++)
            {
                Collider collider = hits[i].collider;
                if (collider == null) continue;
                TerminalAnchor anchor = collider.GetComponentInParent<TerminalAnchor>();
                if (anchor != null)
                {
                    HandleTerminalClick(anchor);
                    return;
                }
                Element3DView view = collider.GetComponentInParent<Element3DView>();
                if (view != null)
                {
                    HandleElementClick(view, hits[i].point, ray);
                    return;
                }
                if (collider.gameObject.layer == GroundLayer)
                {
                    _selectedElementId = -1;
                    _wireFromElement = -1;
                    _wireFromPin = -1;
                    return;
                }
            }
        }

        private void HandleTerminalClick(TerminalAnchor anchor)
        {
            Element3DView view = anchor.GetComponentInParent<Element3DView>();
            if (view == null) return;
            int id = view.ElementId;
            int pin = anchor.PinIndex;
            if (_wireFromElement < 0)
            {
                _wireFromElement = id;
                _wireFromPin = pin;
                Log.Sink.Info("CIRCUIT3D", "wire start " + id + ":" + anchor.PinName);
                return;
            }
            if (_wireFromElement == id && _wireFromPin == pin)
            {
                _wireFromElement = -1;
                _wireFromPin = -1;
                return;
            }
            WireCommandResult result = _wireService.AddWire(_wireFromElement, _wireFromPin, id, pin, string.Empty);
            int fromId = _wireFromElement;
            int fromPin = _wireFromPin;
            _wireFromElement = -1;
            _wireFromPin = -1;
            if (!result.Ok)
            {
                _lastError = result.Code + ": " + result.Message;
                Log.Sink.Warn("CIRCUIT3D", "wire rejected: " + _lastError);
                return;
            }
            string error;
            if (!_host.ApplyTopologyChange(b => { }, out error))
            {
                _lastError = error;
                return;
            }
            _json.Length = 0;
            _json.Append("{\"id\":").Append(result.WireId)
                 .Append(",\"from\":{\"id\":").Append(fromId).Append(",\"pin\":").Append(fromPin).Append('}')
                 .Append(",\"to\":{\"id\":").Append(id).Append(",\"pin\":").Append(pin).Append("}}");
            _eventBus.Enqueue(result.EventType, _json.ToString());
            RebuildWires();
            RefreshSnapshot(true);
        }

        private void HandleElementClick(Element3DView view, Vector3 hitPoint, Ray ray)
        {
            _selectedElementId = view.ElementId;
            ElementBase element = _host.Netlist != null ? _host.Netlist.Get(view.ElementId) : null;
            if (element == null) return;
            switch (element.TypeKey)
            {
                case "KnifeSwitch":
                case "Breaker":
                {
                    string current = Circuit3DSnapshotBuilder.StateTextOf(element, _host.Session.GetStateClone(view.ElementId));
                    string op = current == "Closed" ? "SwitchOpen" : "SwitchClose";
                    string error;
                    if (!Operate(view.ElementId, op, out error)) Log.Sink.Warn("CIRCUIT3D", "operate failed: " + error);
                    break;
                }
                case "PushButton":
                {
                    _heldButtonId = view.ElementId;
                    _dragging = false;
                    string error;
                    if (!Operate(view.ElementId, "ButtonPress", out error)) Log.Sink.Warn("CIRCUIT3D", "operate failed: " + error);
                    break;
                }
                case "ThermalRelay":
                {
                    string error;
                    Operate(view.ElementId, "FrReset", out error);
                    break;
                }
            }
            // Allow dragging elements (except momentary buttons which need press/release).
            if (element.TypeKey != "PushButton")
            {
                _dragging = true;
                float planeY = view.transform.position.y;
                Vector3 planePoint = RayToPlane(ray, planeY);
                _dragOffset = view.transform.position - planePoint;
                _lastRerouteTime = Time.unscaledTime;
            }
        }

        private void HandleDrag(Vector2 screen)
        {
            if (_selectedElementId < 0 || _camera == null) return;
            Element3DView view;
            if (!_viewsById.TryGetValue(_selectedElementId, out view) || view == null) return;
            Ray ray = _camera.ScreenPointToRay(new Vector3(screen.x, screen.y, 0f));
            Vector3 planePoint = RayToPlane(ray, view.transform.position.y);
            Vector3 position = planePoint + _dragOffset;
            view.transform.position = new Vector3(position.x, view.transform.position.y, position.z);
            RebuildWires();
        }

        private static Vector3 RayToPlane(Ray ray, float planeY)
        {
            if (Mathf.Abs(ray.direction.y) < 1e-5f) return ray.origin;
            float t = (planeY - ray.origin.y) / ray.direction.y;
            if (t < 0f) t = 0f;
            return ray.origin + ray.direction * t;
        }

        // ---- WebGL probe bridge ----

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern void Circuit3DProbe_Install(string go, string operateMethod, string stepMethod);
        [DllImport("__Internal")] private static extern void Circuit3DProbe_Publish(string json);
        [DllImport("__Internal")] private static extern void Circuit3DProbe_SetBundle(string status);
#endif

        private void InstallProbe()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            Circuit3DProbe_Install(gameObject.name, "OnProbeOperate", "OnProbeStep");
#endif
        }

        private void SetProbeBundle(string status)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            Circuit3DProbe_SetBundle(status ?? string.Empty);
#endif
        }

        public void PublishProbeSnapshot()
        {
            if (_host == null || !_host.Ready) return;
            if (_lastSnapshot == null) RefreshSnapshot(false);
            string json = Circuit3DSnapshotBuilder.Serialize(_lastSnapshot);
#if UNITY_WEBGL && !UNITY_EDITOR
            Circuit3DProbe_Publish(json);
#endif
        }

        public void OnProbeOperate(string payload)
        {
            if (string.IsNullOrEmpty(payload)) return;
            string[] parts = payload.Split('|');
            if (parts.Length < 2) return;
            int id;
            if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out id)) return;
            string error;
            bool ok = Operate(id, parts[1], out error);
            if (!ok) Log.Sink.Warn("CIRCUIT3D", "probe operate failed: " + error);
            PublishProbeSnapshot();
        }

        public void OnProbeStep(string secondsText)
        {
            double seconds;
            if (double.TryParse(secondsText, NumberStyles.Float, CultureInfo.InvariantCulture, out seconds))
                StepSim(seconds);
            PublishProbeSnapshot();
        }

        private void OnDestroy()
        {
            ClearWires();
            if (_runtimeWireMaterial != null) Destroy(_runtimeWireMaterial);
        }
    }
}
