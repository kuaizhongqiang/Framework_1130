
using UnityEngine;
using Framework.Utils;

// WHY: 每个具体类型 T 独立持有自己的静态 s_Instance，勿把实例管理上移到非泛型基类，否则不同管理器会共用同一实例。
/// <summary>全局管理器泛型单例基类：线程安全全局唯一、DontDestroyOnLoad 跨场景持留、延迟初始化。</summary>
 
namespace Framework.ServeBase
{
    public abstract class SingletonGlobalMgr<T> : SingletonBase where T : SingletonGlobalMgr<T>
    {
        private static T s_Instance;
        private static readonly object s_Lock = new object();
        private static bool s_AppQuitting;

        /// <summary>全局唯一实例（线程安全，自动创建；退出时返回 null）。</summary>
        public static T Instance
        {
            get
            {
                if (s_AppQuitting)
                {
                    Log.Warning($"[SingletonGlobalMgr] 实例 '{typeof(T)}' 已在退出时销毁。返回 null。");
                    return null;
                }

                lock (s_Lock)
                {
                    if (s_Instance == null)
                    {
                        var found = FindObjectsByType<T>(
                            FindObjectsInactive.Include, FindObjectsSortMode.None);

                        for (int i = 0; i < found.Length; i++)
                        {
                            if (found[i] != null)
                            {
                                s_Instance = found[i];
                                break;
                            }
                        }

                        if (s_Instance == null)
                        {
                            var go = new GameObject($"{typeof(T).Name} (Singleton)");
                            s_Instance = go.AddComponent<T>();
                        }

                        DontDestroyOnLoad(s_Instance.gameObject);
                    }
                }

                return s_Instance;
            }
        }

        /// <summary>单例是否存在</summary>
        public static bool Exists => s_Instance != null;

        /// <summary>安全获取实例（退出时不触发创建）</summary>
        public static T SafeInstance => s_AppQuitting ? null : s_Instance;

        // ── 生命周期 ──────────────────────────────────────────────

        /// <summary>Awake 中注册单例（仅保留一份）并设置 DontDestroyOnLoad；重复实例被销毁。</summary>
        protected virtual void Awake()
        {
            if (s_Instance == null)
            {
                s_Instance = this as T;
                DontDestroyOnLoad(gameObject);
            }
            else if (s_Instance != this)
            {
                Log.Warning($"[SingletonGlobalMgr] {typeof(T)} 的重复实例，已销毁。");
                Destroy(gameObject);
            }
        }

        /// <summary>应用退出时抑制 Instance 访问</summary>
        protected virtual void OnApplicationQuit()
        {
            s_AppQuitting = true;
        }

        /// <summary>自身销毁时清空静态实例（**不置退出标记**）。</summary>
        /// <remarks>WHY 不在这里置 `s_AppQuitting`：编辑器「退出播放」与场景切换都会走到这里，
        /// 而如果本次会话没有发生域重载（Enter Play Mode Options 关了 Reload Domain），静态字段会保留 ——
        /// 一旦置位，下一次播放里所有 `Instance` 访问都永久返回 null，
        /// 表现为「7 个管理器一个都没初始化、`Awake` 里的服务装配全 NRE、步骤链永远不启动」。
        /// 真正的应用退出由 <see cref="OnApplicationQuit"/> 负责。</remarks>
        protected virtual void OnDestroy()
        {
            if (s_Instance == this)
                s_Instance = null;
        }
    }

}
