using System;
using System.Collections.Generic;

namespace CircuitCore.Model
{
    // Merged parameter bag: instance overrides win over parameter-table defaults.
    public sealed class ElementParams
    {
        private readonly Dictionary<string, double> _numbers = new Dictionary<string, double>();
        private readonly Dictionary<string, string> _strings = new Dictionary<string, string>();

        public void SetNumber(string key, double value) { _numbers[key] = value; }
        public void SetString(string key, string value) { _strings[key] = value; }
        public bool TryGetNumber(string key, out double value) { return _numbers.TryGetValue(key, out value); }
        public bool TryGetString(string key, out string value) { return _strings.TryGetValue(key, out value); }

        public double GetNumber(string key, double fallback)
        {
            double v;
            return _numbers.TryGetValue(key, out v) ? v : fallback;
        }

        public string GetString(string key, string fallback)
        {
            string v;
            return _strings.TryGetValue(key, out v) ? v : fallback;
        }

        public IEnumerable<KeyValuePair<string, double>> Numbers { get { return _numbers; } }

        public static ElementParams Merge(ElementParams defaults, ElementParams overrides)
        {
            ElementParams result = new ElementParams();
            if (defaults != null)
            {
                foreach (KeyValuePair<string, double> kv in defaults._numbers) result._numbers[kv.Key] = kv.Value;
                foreach (KeyValuePair<string, string> kv in defaults._strings) result._strings[kv.Key] = kv.Value;
            }
            if (overrides != null)
            {
                foreach (KeyValuePair<string, double> kv in overrides._numbers) result._numbers[kv.Key] = kv.Value;
                foreach (KeyValuePair<string, string> kv in overrides._strings) result._strings[kv.Key] = kv.Value;
            }
            return result;
        }
    }
}
