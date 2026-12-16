using System.Text;
using UnityEngine;
using TMPro;

namespace CircuitView2D
{
    // HUD: node voltages, branch currents and phase, two-point voltage difference,
    // element states, diagnoses and event timeline. Phase is referenced to L1 (0 deg).
    public sealed class HudPanel
    {
        private readonly TextMeshPro _text;
        private readonly StringBuilder _sb = new StringBuilder(2048);
        private readonly ViewSnapshot _snapshot;

        public HudPanel(TextMeshPro text, ViewSnapshot snapshot)
        {
            _text = text;
            _snapshot = snapshot;
        }

        public void Refresh()
        {
            _sb.Length = 0;
            _sb.Append("CircuitMin2D HUD  t=").Append(_snapshot.TimeSec.ToString("F3")).Append("s");
            _sb.Append("  converged=").Append(_snapshot.Converged ? "yes" : "no").Append('\n');
            _sb.Append("Phase reference: L1 = 0deg\n\n");

            _sb.Append("[Elements]\n");
            for (int i = 0; i < _snapshot.Elements.Length; i++)
            {
                ViewSnapshot.ElementRow e = _snapshot.Elements[i];
                _sb.Append(e.Name).Append('(').Append(e.TypeKey).Append(") ")
                   .Append(e.StateText).Append(" V=").Append(e.Voltage.ToString("F1"))
                   .Append(" I=").Append(e.Current.ToString("F2"))
                   .Append(" ph=").Append(e.PhaseDeg.ToString("F0")).Append("deg\n");
            }

            _sb.Append("\n[Diagnoses]\n");
            if (_snapshot.Diagnoses.Length == 0) _sb.Append("(none)\n");
            for (int i = 0; i < _snapshot.Diagnoses.Length; i++)
            {
                ViewSnapshot.DiagRow d = _snapshot.Diagnoses[i];
                _sb.Append("L").Append(d.Layer).Append(' ').Append(d.Code)
                   .Append(' ').Append(d.Level).Append(": ").Append(d.Message).Append('\n');
            }

            _sb.Append("\n[Timeline / HUD lines]\n");
            for (int i = 0; i < _snapshot.HudLines.Length; i++)
                _sb.Append(_snapshot.HudLines[i]).Append('\n');

            if (_text != null) _text.text = _sb.ToString();
        }
    }
}
