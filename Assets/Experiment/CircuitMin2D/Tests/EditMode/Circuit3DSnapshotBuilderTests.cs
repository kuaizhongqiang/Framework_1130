using System.Collections.Generic;
using CircuitCore.Diagnose;
using CircuitCore.Model;
using CircuitCore.Solver;
using CircuitView3D;
using NUnit.Framework;

namespace CircuitMin2D.Tests
{
    public class Circuit3DSnapshotBuilderTests
    {
        [Test]
        public void Snapshot_MapsElementsWiresAndMotorStateText()
        {
            CircuitSessionHost host = new CircuitSessionHost();
            Assert.IsTrue(host.LoadFixedDemo(), host.LastError);
            host.Operate(1, OpKind.SwitchClose);
            host.Operate(10, OpKind.ButtonPress);
            for (int i = 0; i < 60; i++) host.Advance(0.1);

            Circuit3DSnapshotBuilder builder = new Circuit3DSnapshotBuilder();
            Circuit3DSnapshotDto dto = builder.Build(host.Session);
            Assert.AreEqual(12, dto.elements.Length);
            Assert.AreEqual(47, dto.wires.Length);
            Assert.AreEqual("Closed", FindElement(dto, 1).stateText);
            Assert.AreEqual("Running", FindElement(dto, 11).stateText);
            Assert.AreEqual(6.0, dto.time, 1e-6);

            Circuit3DWireDto firstWire = dto.wires[0];
            Assert.AreEqual(100, firstWire.id);
            Assert.AreEqual(0, firstWire.from.id);
            Assert.AreEqual("L1", firstWire.from.pin);
            Assert.AreEqual(1, firstWire.to.id);
            Assert.AreEqual("1", firstWire.to.pin);

            // terminal connected means its net has more than one terminal
            Circuit3DElementDto qs = FindElement(dto, 1);
            Assert.Greater(qs.terminals.Length, 0);
            bool anyConnected = false;
            for (int i = 0; i < qs.terminals.Length; i++) if (qs.terminals[i].connected) anyConnected = true;
            Assert.IsTrue(anyConnected);

            Assert.Greater(dto.readings.netVoltages.Length, 0);
            Assert.IsNotEmpty(dto.readings.motorLineCurrents);
            for (int i = 0; i < dto.readings.motorLineCurrents.Length; i++)
            {
                Circuit3DMotorCurrentDto c = dto.readings.motorLineCurrents[i];
                Assert.AreEqual(11, c.motorId);
                Assert.Greater(c.magnitude, 0.0);
            }
            Complex[] nv = host.Snapshot().NetVoltage;
            Assert.AreEqual(nv[0].Phase * 180.0 / System.Math.PI, dto.readings.netVoltages[0].phaseDeg, 1e-6);
            Assert.AreEqual(nv[0].Magnitude, dto.readings.netVoltages[0].magnitude, 1e-9);
        }

        [Test]
        public void Snapshot_InitialMotorIsStopped_AndSerializesTypedJson()
        {
            CircuitSessionHost host = new CircuitSessionHost();
            Assert.IsTrue(host.LoadFixedDemo(), host.LastError);
            Circuit3DSnapshotDto dto = new Circuit3DSnapshotBuilder().Build(host.Session);
            Assert.AreEqual("Stopped", FindElement(dto, 11).stateText);
            string json = Circuit3DSnapshotBuilder.Serialize(dto);
            StringAssert.Contains("\"stateText\":\"Stopped\"", json);
            StringAssert.Contains("\"readings\":{", json);
            StringAssert.Contains("\"diagnoses\":[", json);
        }

        [Test]
        public void DiagnosisProjection_LevelAndParamsWhitelist()
        {
            Diagnosis raw = new Diagnosis();
            raw.Code = "TEST_DIAG";
            raw.Layer = DiagnosisLayer.L2;
            raw.Level = Severity.Warn;
            raw.MessageKey = "diag.test";
            raw.RelatedElements = new[] { 1, 2 };
            raw.RelatedLines = new[] { 100 };
            raw.Params = new object[] { 12.5, "text", true, null, new object[] { 1, "nested" } };

            Circuit3DDiagnosisDto dto = Circuit3DSnapshotBuilder.ProjectDiagnosis(raw);
            Assert.AreEqual("L2", dto.layer);
            Assert.AreEqual("Warn", dto.level);
            Assert.AreEqual("TEST_DIAG", dto.code);
            Assert.AreEqual(5, dto.paramValues.Length);
            Assert.AreEqual(12.5, (double)dto.paramValues[0], 1e-9);
            Assert.AreEqual("text", dto.paramValues[1]);
            Assert.AreEqual(true, dto.paramValues[2]);
            Assert.IsNull(dto.paramValues[3]);
            object[] nested = (object[])dto.paramValues[4];
            Assert.AreEqual(1.0, (double)nested[0], 1e-9);
            Assert.AreEqual("nested", nested[1]);

            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            Circuit3DSnapshotBuilder.WriteDiagnosis(sb, dto);
            string json = sb.ToString();
            StringAssert.Contains("\"code\":\"TEST_DIAG\"", json);
            StringAssert.Contains("\"level\":\"Warn\"", json);
            StringAssert.Contains("\"params\":[12.5,\"text\",true,null,[1,\"nested\"]]", json);
        }

        [Test]
        public void DiagnosisDiff_DedupAndDetectChanges()
        {
            Circuit3DDiagnosisDto a = new Circuit3DDiagnosisDto();
            a.code = "D1"; a.relatedElements = new[] { 2, 1 };
            Circuit3DDiagnosisDto b = new Circuit3DDiagnosisDto();
            b.code = "D2"; b.relatedElements = new[] { 3 };
            Circuit3DDiagnosisDto b2 = new Circuit3DDiagnosisDto();
            b2.code = "D2"; b2.relatedElements = new[] { 3 };

            Circuit3DDiagnosisDto[] added;
            Circuit3DDiagnosisDto[] removed;
            Assert.IsFalse(Circuit3DSnapshotBuilder.TryDiffDiagnoses(new[] { a, b }, new[] { b2, a }, out added, out removed));
            Assert.AreEqual(0, added.Length);
            Assert.AreEqual(0, removed.Length);

            Circuit3DDiagnosisDto c = new Circuit3DDiagnosisDto();
            c.code = "D3";
            Assert.IsTrue(Circuit3DSnapshotBuilder.TryDiffDiagnoses(new[] { a }, new[] { a, c }, out added, out removed));
            Assert.AreEqual(1, added.Length);
            Assert.AreEqual("D3", added[0].code);
            Assert.AreEqual(0, removed.Length);
        }

        [Test]
        public void Connected_FalseWhenTerminalHasNoPeerOnNet()
        {
            RuntimeNetlistBuilder builder = new RuntimeNetlistBuilder();
            builder.AddElement("KnifeSwitch", 0);
            Netlist net;
            SimState[] states;
            string error;
            Assert.IsTrue(builder.TryBuild(out net, out states, out error), error);
            CircuitSession session = new CircuitSession();
            session.Load(net, states);
            Circuit3DSnapshotDto dto = new Circuit3DSnapshotBuilder().Build(session);
            Assert.AreEqual(1, dto.elements.Length);
            for (int i = 0; i < dto.elements[0].terminals.Length; i++)
                Assert.IsFalse(dto.elements[0].terminals[i].connected);
        }

        private static Circuit3DElementDto FindElement(Circuit3DSnapshotDto dto, int id)
        {
            for (int i = 0; i < dto.elements.Length; i++)
                if (dto.elements[i].id == id) return dto.elements[i];
            Assert.Fail("element not found: " + id);
            return null;
        }
    }
}
