using System.Text;
using UnityEngine;

namespace CircuitView3D
{
    // IMGUI HUD (10 Hz snapshot text) with OS dynamic font fallback. No uGUI/TMP.
    public sealed class CircuitHud : MonoBehaviour
    {
        public Circuit3DController Controller;
        private string _text = string.Empty;
        private float _lastRefresh;
        private GUIStyle _label;
        private GUIStyle _button;
        private Font _font;
        private float _fps;
        private int _frames;

        private void EnsureStyles()
        {
            if (_label != null) return;
            _font = null;
            try
            {
                if (Application.platform != RuntimePlatform.WebGLPlayer)
                    _font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "SimHei", "Arial" }, 13);
            }
            catch { _font = null; }
            _label = new GUIStyle(GUI.skin.label);
            _label.fontSize = 12;
            _label.wordWrap = false;
            _label.normal.textColor = new Color(0.88f, 0.94f, 1f, 1f);
            if (_font != null) _label.font = _font;
            _button = new GUIStyle(GUI.skin.button);
            _button.fontSize = 12;
            if (_font != null) _button.font = _font;
        }

        private void OnGUI()
        {
            if (Controller == null) return;
            EnsureStyles();
            _frames++;
            if (Time.unscaledTime - _lastRefresh >= 0.1f)
            {
                _text = Controller.BuildHudText();
                _lastRefresh = Time.unscaledTime;
                _fps = _frames / 0.1f * 0.1f;
                _frames = 0;
            }

            float width = Mathf.Min(380f, Screen.width - 16f);
            float height = Mathf.Min(430f, Screen.height - 16f);
            Rect panel = new Rect(8f, 8f, width, height);
            GUI.Box(panel, string.Empty);
            GUI.Label(new Rect(panel.x + 10f, panel.y + 6f, panel.width - 20f, 16f),
                "Circuit 3D  fps=" + _fps.ToString("F0") + (Controller.IsPaused ? "  [PAUSED]" : "  [RUNNING]"), _label);
            GUI.Label(new Rect(panel.x + 10f, panel.y + 24f, panel.width - 20f, height - 190f), _text, _label);

            float bx = panel.x + 10f;
            float by = panel.y + height - 158f;
            float bw = (panel.width - 26f) / 3f;
            float rowH = 24f;
            if (GUI.Button(new Rect(bx, by, bw, rowH), "Pause", _button)) Controller.TogglePause();
            if (GUI.Button(new Rect(bx + bw + 4f, by, bw, rowH), "QS Close", _button)) Controller.Operate(1, "SwitchClose", out _);
            if (GUI.Button(new Rect(bx + (bw + 4f) * 2f, by, bw, rowH), "QS Open", _button)) Controller.Operate(1, "SwitchOpen", out _);
            by += rowH + 4f;
            if (GUI.Button(new Rect(bx, by, bw, rowH), "SB2 Press", _button)) Controller.Operate(10, "ButtonPress", out _);
            if (GUI.Button(new Rect(bx + bw + 4f, by, bw, rowH), "SB2 Release", _button)) Controller.Operate(10, "ButtonRelease", out _);
            if (GUI.Button(new Rect(bx + (bw + 4f) * 2f, by, bw, rowH), "FR Reset", _button)) Controller.Operate(8, "FrReset", out _);
            by += rowH + 4f;
            if (GUI.Button(new Rect(bx, by, bw, rowH), "Add Switch", _button)) Controller.RequestAddElement("QS");
            if (GUI.Button(new Rect(bx + bw + 4f, by, bw, rowH), "Del Selected", _button)) Controller.DeleteSelected();
            if (GUI.Button(new Rect(bx + (bw + 4f) * 2f, by, bw, rowH), "Del Last Wire", _button)) Controller.DeleteLastWire();
            by += rowH + 4f;
            if (GUI.Button(new Rect(bx, by, bw, rowH), "Probe Snapshot", _button)) Controller.PublishProbeSnapshot();
            if (GUI.Button(new Rect(bx + bw + 4f, by, bw, rowH), "Reload Base", _button)) Controller.ReloadBase();
            if (GUI.Button(new Rect(bx + (bw + 4f) * 2f, by, bw, rowH), "QF Mode", _button)) Controller.ReloadQfVariant();

            GUI.Label(new Rect(8f, Screen.height - 22f, Screen.width - 16f, 18f),
                "Left-click element: select/operate; click two terminals to wire; drag selected element; Delete removes", _label);
        }
    }
}
