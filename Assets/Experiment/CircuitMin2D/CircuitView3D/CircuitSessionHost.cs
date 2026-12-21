using System;
using CircuitCore.Model;
using CircuitCore.Solver;
using UnityEngine.Scripting;

namespace CircuitView3D
{
    // Owns the CircuitSession lifecycle for the 3D view: single simulation clock,
    // topology rebuild with per-id state migration, and immediate local operation processing.
    [Preserve]
    public sealed class CircuitSessionHost
    {
        public readonly RuntimeNetlistBuilder Builder = new RuntimeNetlistBuilder();
        private CircuitSession _session;
        private double _hostClock;
        private double _timeBase;
        private int _sequence = 1;

        public string LastError { get; private set; }
        public CircuitSession Session { get { return _session; } }
        public Netlist Netlist { get { return _session != null ? _session.Netlist : null; } }
        public bool Ready { get { return _session != null; } }
        public double HostClock { get { return _hostClock; } }
        public double SessionTime { get { return _session != null ? _session.Time : 0.0; } }

        public CircuitSessionHost() { LastError = string.Empty; }

        public bool LoadFixedDemo()
        {
            Builder.Clear();
            if (!Builder.LoadFixedDemo()) { LastError = Builder.LastError; return false; }
            _hostClock = 0.0;
            _timeBase = 0.0;
            _sequence = 1;
            return RebuildFromBuilder(null);
        }

        public bool LoadFixedDemoWithQf()
        {
            Builder.Clear();
            if (!Builder.LoadFixedDemoWithQf()) { LastError = Builder.LastError; return false; }
            _hostClock = 0.0;
            _timeBase = 0.0;
            _sequence = 1;
            return RebuildFromBuilder(null);
        }

        public bool LoadFromJson(string netlistJson, string paramsJson)
        {
            Builder.Clear();
            if (!Builder.LoadFromJson(netlistJson, paramsJson)) { LastError = Builder.LastError; return false; }
            _hostClock = 0.0;
            _timeBase = 0.0;
            _sequence = 1;
            return RebuildFromBuilder(null);
        }

        public SimState[] CaptureStates()
        {
            if (_session == null) return null;
            CircuitSolution snap = _session.Snapshot();
            return snap != null ? snap.States : null;
        }

        public bool RebuildFromBuilder(SimState[] previousStates)
        {
            try
            {
                Netlist net;
                SimState[] states;
                string error;
                if (!Builder.TryBuild(out net, out states, out error, previousStates))
                {
                    LastError = error;
                    return false;
                }
                // Preserve the host clock; the new session restarts at local time 0.
                _timeBase = _hostClock;
                CircuitSession next = new CircuitSession();
                next.Load(net, states);
                _session = next;
                LastError = string.Empty;
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                return false;
            }
        }

        public bool ApplyTopologyChange(Action<RuntimeNetlistBuilder> mutate, out string error)
        {
            error = string.Empty;
            if (mutate == null) return true;
            SimState[] previous = CaptureStates();
            mutate(Builder);
            if (!RebuildFromBuilder(previous))
            {
                error = LastError;
                return false;
            }
            return true;
        }

        public bool Advance(double deltaSeconds)
        {
            if (_session == null) return false;
            if (deltaSeconds < 0.0) deltaSeconds = 0.0;
            _hostClock += deltaSeconds;
            try
            {
                _session.AdvanceTo(_hostClock - _timeBase);
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                return false;
            }
        }

        // Applies an operation at the current session time and processes it immediately
        // (Apply alone queues; AdvanceTo(session.Time) runs the fixed point at that time).
        public bool Operate(int elementId, OpKind kind, double value = 0.0, string key = null)
        {
            if (_session == null) { LastError = "session not loaded"; return false; }
            OperationEvent op = OperationEvent.Simple(_session.Time, _sequence++, kind, elementId);
            op.Value = value;
            if (!string.IsNullOrEmpty(key)) op.Key = key;
            try
            {
                _session.Apply(op);
                _session.AdvanceTo(_session.Time);
                LastError = string.Empty;
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                return false;
            }
        }

        public bool Operate(OperationEvent op)
        {
            if (_session == null) { LastError = "session not loaded"; return false; }
            try
            {
                _session.Apply(op);
                _session.AdvanceTo(_session.Time);
                LastError = string.Empty;
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                return false;
            }
        }

        public CircuitSolution Snapshot()
        {
            return _session != null ? _session.Snapshot() : null;
        }
    }
}
