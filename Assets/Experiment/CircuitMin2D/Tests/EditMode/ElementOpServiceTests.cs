using CircuitCore.Model;
using CircuitView3D;
using NUnit.Framework;

namespace CircuitMin2D.Tests
{
    public class ElementOpServiceTests
    {
        [Test]
        public void MapsQsSbFrAndRejectsUnsupported()
        {
            CircuitSessionHost host = new CircuitSessionHost();
            Assert.IsTrue(host.LoadFixedDemo(), host.LastError);
            ElementOpService service = new ElementOpService();

            ElementOpResult qs = service.TryOperate(host, 1, "SwitchClose");
            Assert.IsTrue(qs.Ok, qs.Code + ": " + qs.Message);
            Assert.AreEqual(ElementOpService.EventElementOperated, qs.EventType);
            Assert.AreEqual("Closed", Circuit3DSnapshotBuilder.StateTextOf(host.Netlist.Get(1), host.Session.GetStateClone(1)));

            ElementOpResult sb = service.TryOperate(host, 10, "ButtonPress");
            Assert.IsTrue(sb.Ok, sb.Code);
            Assert.AreEqual(OpKind.ButtonPress, sb.Kind);
            Assert.AreEqual("Pressed", Circuit3DSnapshotBuilder.StateTextOf(host.Netlist.Get(10), host.Session.GetStateClone(10)));

            ElementOpResult fr = service.TryOperate(host, 8, "FrReset");
            Assert.IsTrue(fr.Ok, fr.Code);

            ElementOpResult badKind = service.TryOperate(host, 1, "NotAnOp");
            Assert.IsFalse(badKind.Ok);
            Assert.AreEqual("bad_param", badKind.Code);

            ElementOpResult unsupported = service.TryOperate(host, 1, "ButtonPress");
            Assert.IsFalse(unsupported.Ok);
            Assert.AreEqual("unsupported_operation", unsupported.Code);

            ElementOpResult unknown = service.TryOperate(host, 99, "SwitchClose");
            Assert.IsFalse(unknown.Ok);
            Assert.AreEqual("unknown_element", unknown.Code);

            ElementOpResult notReady = new ElementOpService().TryOperate(new CircuitSessionHost(), 1, "SwitchClose");
            Assert.IsFalse(notReady.Ok);
            Assert.AreEqual("not_ready", notReady.Code);
        }

        [Test]
        public void QfManualOpenClose_OnlyK2Operations()
        {
            CircuitSessionHost host = new CircuitSessionHost();
            Assert.IsTrue(host.LoadFixedDemoWithQf(), host.LastError);
            ElementOpService service = new ElementOpService();
            ElementOpResult close = service.TryOperate(host, 12, "SwitchClose");
            Assert.IsTrue(close.Ok, close.Code);
            Assert.AreEqual("Closed", Circuit3DSnapshotBuilder.StateTextOf(host.Netlist.Get(12), host.Session.GetStateClone(12)));
            ElementOpResult open = service.TryOperate(host, 12, "SwitchOpen");
            Assert.IsTrue(open.Ok, open.Code);
            Assert.AreEqual("Open", Circuit3DSnapshotBuilder.StateTextOf(host.Netlist.Get(12), host.Session.GetStateClone(12)));
            ElementOpResult trip = service.TryOperate(host, 12, "Trip");
            Assert.IsFalse(trip.Ok);
            Assert.AreEqual("bad_param", trip.Code);
        }
    }
}
