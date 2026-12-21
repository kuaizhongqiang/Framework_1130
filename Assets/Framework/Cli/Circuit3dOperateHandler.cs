using Framework.Common.Cli;

namespace Framework.Cli
{
    // circuit3d.operate handler: validates the stable payload shape, then forwards to the 3D
    // controller through Circuit3dSnapshotAdapter (reflection only, K3).
    /// <summary>circuit3d.operate：操作 3D 电路元件（经反射转发到 CircuitView3D）。</summary>
    public sealed class Circuit3dOperateHandler : ICliCommandHandler
    {
        public string Type
        {
            get { return CliGen.Commands.Circuit3dOperate; }
        }

        public CliReply Handle(CliCommand command)
        {
            int elementId;
            if (!CliJson.TryGetInt(command.PayloadJson, "id", out elementId))
                return CliReply.Fail("missing_param", "id is required");

            string opKind;
            if (!CliJson.TryGetString(command.PayloadJson, "opKind", out opKind) || string.IsNullOrEmpty(opKind))
                return CliReply.Fail("missing_param", "opKind is required");

            if (!IsKnownOpKind(opKind))
                return CliReply.Fail("bad_param", "unknown opKind: " + opKind);

            string code;
            string message;
            if (Circuit3dSnapshotAdapter.TryOperate(elementId, opKind, out code, out message))
                return CliReply.Success();

            if (code == "not_ready" || code == "bad_param" || code == "unknown_element"
                || code == "unsupported_operation" || code == "exception")
                return CliReply.Fail(code, message);
            return CliReply.Fail("exception", string.IsNullOrEmpty(message) ? code : message);
        }

        static bool IsKnownOpKind(string opKind)
        {
            switch (opKind)
            {
                case "SwitchClose":
                case "SwitchOpen":
                case "ButtonPress":
                case "ButtonRelease":
                case "FrReset":
                    return true;
                default:
                    return false;
            }
        }
    }
}
