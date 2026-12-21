using CircuitCore.Model;
using CircuitView3D;
using NUnit.Framework;

namespace CircuitMin2D.Tests
{
    public class InteractionStateTests
    {
        [Test]
        public void ModeTransitions_AndCancel()
        {
            InteractionState state = new InteractionState();
            state.BeginSelect();
            Assert.AreEqual(InteractionMode.Select, state.Mode);

            state.BeginPlace("Lamp");
            Assert.AreEqual(InteractionMode.Place, state.Mode);
            Assert.AreEqual("Lamp", state.PendingTypeKey);

            Assert.IsTrue(state.BeginWire(1, 2));
            Assert.AreEqual(InteractionMode.WireFrom, state.Mode);
            Assert.AreEqual(1, state.PendingElementId);
            Assert.AreEqual(2, state.PendingPin);

            Assert.IsTrue(state.BeginElementOp(10, OpKind.ButtonPress));
            Assert.AreEqual(InteractionMode.ElementOp, state.Mode);
            Assert.AreEqual(OpKind.ButtonPress, state.PendingOp);

            state.Cancel();
            Assert.AreEqual(InteractionMode.Select, state.Mode);
            Assert.AreEqual(-1, state.PendingElementId);
            Assert.AreEqual(-1, state.PendingPin);
            Assert.AreEqual(string.Empty, state.PendingTypeKey);

            Assert.IsFalse(state.BeginWire(-1, 0));
            Assert.IsFalse(state.BeginElementOp(-1, OpKind.SwitchOpen));
        }
    }
}
