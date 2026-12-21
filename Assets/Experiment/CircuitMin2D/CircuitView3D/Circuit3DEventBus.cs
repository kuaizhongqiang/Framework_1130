using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Scripting;

namespace CircuitView3D
{
    // Bounded event queue (max 256) shared by controller and CLI adapter. On overflow
    // the oldest event is dropped with an ASCII [WARN] log; without a subscriber the
    // queue is still bounded so simulation never blocks.
    [Preserve]
    public sealed class Circuit3DEventBus
    {
        public const int MaxEvents = 256;

        public struct EventEntry
        {
            public string Type;
            public string PayloadJson;
        }

        private readonly Queue<EventEntry> _queue = new Queue<EventEntry>();
        private int _dropped;

        public int Count { get { return _queue.Count; } }
        public int Dropped { get { return _dropped; } }

        public void Enqueue(string type, string payloadJson)
        {
            if (string.IsNullOrEmpty(type)) return;
            if (_queue.Count >= MaxEvents)
            {
                _queue.Dequeue();
                _dropped++;
                Log.Sink.Warn("CIRCUIT3D-EVENT", "[WARN] event queue full (" + MaxEvents + "), dropped oldest");
            }
            EventEntry entry = new EventEntry();
            entry.Type = type;
            entry.PayloadJson = string.IsNullOrEmpty(payloadJson) ? "{}" : payloadJson;
            _queue.Enqueue(entry);
        }

        public bool TryDequeue(out EventEntry entry)
        {
            if (_queue.Count > 0)
            {
                entry = _queue.Dequeue();
                return true;
            }
            entry = default(EventEntry);
            return false;
        }

        public List<EventEntry> DrainEvents()
        {
            List<EventEntry> drained = new List<EventEntry>(_queue.Count);
            while (_queue.Count > 0) drained.Add(_queue.Dequeue());
            return drained;
        }

        public void Clear() { _queue.Clear(); _dropped = 0; }
    }
}
