using System.Collections;
using System.Collections.Generic;
using Framework.ServeBase;
using Framework.Utils;
using UnityEngine;
using UnityEngine.SceneManagement;
using AddressableMgr = Framework.Common.Managers.AddressableManager;
using AssetsMgr = Framework.Common.Managers.AssetsManager;
using CameraMgr = Framework.Common.Managers.CameraManager;
using ConnectionMgr = Framework.Common.Managers.ConnectionManager;
using DataMgr = Framework.Common.Managers.DataManager;
using InteractiveMgr = Framework.Common.Managers.InteractiveManager;
using SceneMgr = Framework.Common.Managers.SceneManager;
using USceneManager = UnityEngine.SceneManagement.SceneManager;

namespace Framework.Common
{
    /// <summary>启动编排：等 7 个管理器就绪 → Additive 加载内容场景 → 卸载启动场景（两段式启动链）。</summary>
    /// <remarks>场景结构（architecture.md §3）：01_Setup 只放本脚本、Manager（7 个管理器 + 相机 + 灯光）与空壳；内容场景 02_MainContent 只放 ContentRoot 与场景级组件（StepDirector），
    /// 不放 Camera / EventSystem（由常驻 Manager 承载，避免两份）。与 MCV / VRF / Rehab 的启动形态一致。</remarks>
    public sealed class Setup : MonoBehaviour
    {
        [Header("启动链")]
        [Tooltip("等待单个管理器的超时（秒）；超时逐项 Log.Error 后继续，不静默卡住。")]
        [SerializeField] private float initTimeoutSeconds = 15f;

        [Tooltip("启动时要 Additive 加载的内容场景名（不带扩展名）；为空则只完成等待链。")]
        [SerializeField] private string[] baseSceneNames = { "02_MainContent" };

        [Tooltip("加载内容场景后是否卸载本启动场景。")]
        [SerializeField] private bool unloadSetupScene = true;

        private bool _failed;

        private IEnumerator Start()
        {
            Log.Info("[Setup] 启动链开始 { scene=" + gameObject.scene.name + " }");

            ConnectionMgr bridge = ConnectionMgr.SafeInstance;
            if (bridge != null)
                bridge.Emit("loading.start", "{\"reason\":\"startup\"}");

            // 依赖顺序（C-02）：数据 → 场景 → 资源 → AA → 桥 → 相机 → 交互
            yield return WaitFor<DataMgr>("DataManager");
            yield return WaitFor<SceneMgr>("SceneManager");
            yield return WaitFor<AssetsMgr>("AssetsManager");
            yield return WaitFor<AddressableMgr>("AddressableManager");
            yield return WaitFor<ConnectionMgr>("ConnectionManager");
            yield return WaitFor<CameraMgr>("CameraManager");
            yield return WaitFor<InteractiveMgr>("InteractiveManager");

            if (_failed)
            {
                // 失败路径也必须发 loading.end（否则遮罩永远不解除），但绝不发 boot.ready。
                Emit("error.report", "{\"code\":\"not_ready\",\"message\":\"启动链超时\",\"severity\":\"fatal\"}");
                Emit("loading.end", "{\"reason\":\"startup\"}");
                yield break;
            }

            List<string> loaded = new List<string>();
            for (int i = 0; i < baseSceneNames.Length; i++)
            {
                string sceneName = baseSceneNames[i];
                if (string.IsNullOrEmpty(sceneName))
                    continue;

                AsyncOperation operation = USceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Additive);
                if (operation == null)
                {
                    Log.Error("[Setup] 内容场景加载失败（既不在 BuildSettings 也未登记 AA）{ scene=" + sceneName + " }");
                    _failed = true;
                    continue;
                }

                while (!operation.isDone)
                    yield return null;

                Scene loadedScene = USceneManager.GetSceneByName(sceneName);
                if (loadedScene.IsValid() && loadedScene.isLoaded)
                {
                    USceneManager.SetActiveScene(loadedScene);
                    loaded.Add(sceneName);
                    Log.Info("[Setup] 内容场景就绪 { scene=" + sceneName + " }");
                }
                else
                {
                    Log.Error("[Setup] 内容场景加载完成但不可用 { scene=" + sceneName + " }");
                    _failed = true;
                }
            }

            if (_failed)
            {
                Emit("error.report", "{\"code\":\"not_ready\",\"message\":\"内容场景加载失败\",\"severity\":\"fatal\"}");
                Emit("loading.end", "{\"reason\":\"startup\"}");
                yield break;
            }

            // 就绪权威只有这一处：loading.end 先收口遮罩，boot.ready 再翻状态。
            Emit("loading.end", "{\"reason\":\"startup\"}");
            Emit("boot.ready", "{}");

            if (unloadSetupScene && gameObject.scene.IsValid())
            {
                Log.Info("[Setup] 卸载启动场景 { scene=" + gameObject.scene.name + ", loaded=" + loaded.Count + " }");
                // 卸载会销毁本组件所在场景，协程随之结束，故不等待操作完成。
                USceneManager.UnloadSceneAsync(gameObject.scene);
                yield break;
            }

            Log.Info("[Setup] 启动链完成 { loaded=" + loaded.Count + " }");
        }

        /// <summary>上行出口；退出期拿不到实例就静默丢弃（不刷 Exit 期告警）。</summary>
        private static void Emit(string type, string payloadJson)
        {
            ConnectionMgr bridge = ConnectionMgr.SafeInstance;
            if (bridge != null)
                bridge.Emit(type, payloadJson);
        }

        /// <summary>逐个等待管理器就绪；用 Exists 探测避免「缺挂载时被 Instance 自动创建」掩盖配置错误。</summary>
        private IEnumerator WaitFor<T>(string label) where T : SingletonGlobalMgr<T>
        {
            float remain = initTimeoutSeconds;
            while (!(SingletonGlobalMgr<T>.Exists && SingletonGlobalMgr<T>.Instance.IsInit))
            {
                remain -= Time.unscaledDeltaTime;
                if (remain <= 0f)
                {
                    Log.Error("[Setup] 等待管理器超时 { mgr=" + label + ", timeout=" + initTimeoutSeconds + " }");
                    _failed = true;
                    yield break;
                }

                yield return null;
            }

            Log.Info("[Setup] 管理器就绪 { mgr=" + label + " }");
        }
    }
}
