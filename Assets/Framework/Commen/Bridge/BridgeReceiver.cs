using Framework.Common.Managers;
using Framework.Utils;
using UnityEngine;

namespace Framework.Common.Bridge
{
    /// <summary>下行入口宿主：`SendMessage` 按 **GameObject 名** 查找，故必须挂在名为 `Bridge` 的对象上。</summary>
    /// <remarks>契约 `contracts/bridge.json` 的 `bridgeNames.gameObject` = `Bridge`、`entryMethod` = `OnBridgeMessage`；
    /// 这两个名字改名即断链（Unity 侧静默失败，页面侧只看到命令没有回执）。
    /// 只做转发，不解析：解析、计数、handler 分发全在 ConnectionManager。</remarks>
    public sealed class BridgeReceiver : MonoBehaviour
    {
        /// <summary>页面下行唯一入口（`SendMessage('Bridge','OnBridgeMessage', json)`）。</summary>
        public void OnBridgeMessage(string json)
        {
            ConnectionManager connection = ConnectionManager.SafeInstance;
            if (connection == null)
            {
                Log.Warning("[Bridge] 下行到达但 ConnectionManager 未就绪，整条丢弃");
                return;
            }

            connection.OnBridgeMessage(json);
        }
    }
}
