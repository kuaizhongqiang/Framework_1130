using System;
using CircuitCore.Elements;
using CircuitCore.Io;
using CircuitCore.Model;

namespace CircuitView2D.Driver
{
    // Io.ElementFactory implementation that honours structural parameters (pole counts,
    // aux contact counts) at construction time. The registry's (id,name) factory cannot
    // change the pin array, so Contactor/Fuse/KnifeSwitch/ThermalRelay need explicit
    // construction from the netlist instance params before NetlistJson resolves endpoints.
    public sealed class NetlistFactory
    {
        public static ElementBase Create(ElementSpec spec)
        {
            if (spec == null) throw new ArgumentNullException("spec");
            ElementParams p = spec.Params ?? new ElementParams();
            int id = spec.Id;
            string name = spec.Name;
            ElementBase e;

            switch (spec.TypeKey)
            {
                case "Contactor":
                case "Relay":
                {
                    int main = (int)p.GetNumber("mainPoles", 3);
                    int auxNo = (int)p.GetNumber("auxNo", spec.TypeKey == "Relay" ? 0 : 1);
                    int auxNc = (int)p.GetNumber("auxNc", 0);
                    e = new Contactor(id, name, main, auxNo, auxNc,
                        p.GetNumber("CoilR", 1000), p.GetNumber("CoilX", 0),
                        p.GetNumber("PullTimeMs", 20), p.GetNumber("ReleaseTimeMs", 20),
                        p.GetNumber("AuxLeadMs", 0), p.GetNumber("Un", 380));
                    if (spec.TypeKey == "Relay") e.TypeKey = "Relay";
                    break;
                }
                case "Fuse":
                    e = new Fuse(id, name, (int)p.GetNumber("poles", 3),
                        p.GetNumber("Resistance", 1e-3), p.GetNumber("I2tLimit", 1e5),
                        p.GetNumber("InstantTripCurrent", double.PositiveInfinity));
                    break;
                case "KnifeSwitch":
                    e = new KnifeSwitch(id, name, (int)p.GetNumber("poles", 3));
                    break;
                case "Breaker":
                    e = new Breaker(id, name, (int)p.GetNumber("poles", 3));
                    break;
                case "ThermalRelay":
                    e = new ThermalRelay(id, name,
                        p.GetNumber("RatedCurrent", p.GetNumber("SettingCurrent", 10)),
                        p.GetNumber("R", 1e-3), p.GetNumber("HeatRate", 0.05),
                        p.GetNumber("TauCool", 30), p.GetNumber("TripThreshold", 1.0),
                        p.GetNumber("ResetThreshold", 0.5), (int)p.GetNumber("poles", 3));
                    break;
                case "InductionMotor":
                    e = new InductionMotor(id, name,
                        p.GetNumber("R1", 1.0), p.GetNumber("X1", 2.0), p.GetNumber("Xm", 40.0),
                        p.GetNumber("R2", 1.0), p.GetNumber("X2", 2.0),
                        (int)p.GetNumber("polePairs", 2), p.GetNumber("J", 0.02),
                        p.GetNumber("B", 0.0), p.GetNumber("LoadTorque", 0.0),
                        p.GetNumber("Frequency", 50.0), p.GetNumber("RatedVoltage", 380.0));
                    break;
                case "TimeRelay":
                    e = new TimeRelay(id, name, p.GetNumber("DelaySec", 5),
                        p.GetNumber("CoilR", 1000), p.GetNumber("CoilX", 0),
                        p.GetNumber("ReleaseDelaySec", 0));
                    break;
                case "Transformer":
                    e = new Transformer(id, name, p.GetNumber("turnsRatio", 1.0));
                    break;
                case "PiecewiseLinearElement":
                    e = new PiecewiseLinearElement(id, name, p.GetNumber("vf", 0.7),
                        p.GetNumber("ron", 10.0), p.GetNumber("roff", 1e6));
                    break;
                case "PushButton":
                    e = new PushButton(id, name, p.GetNumber("normallyClosed", 0) != 0);
                    break;
                case "LimitSwitch":
                    e = new LimitSwitch(id, name, p.GetNumber("normallyClosed", 0) != 0);
                    break;
                case "PhotoResistor":
                    e = new PhotoResistor(id, name, p.GetNumber("R10", 1000),
                        p.GetNumber("Gamma", 0.7), p.GetNumber("ReferenceLux", 10));
                    break;
                case "Lamp":
                    e = new Lamp(id, name, p.GetNumber("R", 500), p.GetNumber("OnCurrent", 0.2));
                    break;
                case "Resistor":
                    e = new Resistor(id, name, p.GetNumber("R", 1000));
                    break;
                case "Impedance":
                    e = new Impedance(id, name, p.GetNumber("R", 100), p.GetNumber("X", 0));
                    break;
                case "VoltageSource1P":
                    e = new VoltageSource1P(id, name, p.GetNumber("Amplitude", 380),
                        p.GetNumber("PhaseRad", 0), p.GetNumber("Rs", 0.1));
                    break;
                case "VoltageSource3P":
                    e = new VoltageSource3P(id, name, p.GetNumber("LineVoltage", 380),
                        p.GetNumber("Rs", 0.1));
                    break;
                default:
                    throw new NotSupportedException("Unknown element type: " + spec.TypeKey);
            }

            if (spec.Pins != null) e.Pins = spec.Pins;
            e.Params = ElementParams.Merge(e.Params, p);
            return e;
        }
    }
}
