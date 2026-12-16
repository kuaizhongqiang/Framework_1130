using CircuitCore.Model;

namespace CircuitCore.Elements
{
    // Intermediate relay KA: same coil state machine, hysteresis, timer cancellation and
    // per-pole contact model as Contactor; contacts are all auxiliary (no main poles).
    // Pin layout: aux NO "13-14","23-24"...; aux NC "21-22","31-32"...; coil "A1","A2".
    public sealed class Relay : Contactor
    {
        public Relay(int id, string name, int auxNo = 2, int auxNc = 2,
                     double coilR = 1000, double coilX = 0, double pullMs = 20,
                     double releaseMs = 20, double auxLeadMs = 0, double un = 380)
            : base(id, name, 0, auxNo, auxNc, coilR, coilX, pullMs, releaseMs, auxLeadMs, un)
        {
            TypeKey = "Relay";
        }
    }
}
