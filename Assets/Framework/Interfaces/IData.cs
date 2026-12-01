
using UnityEngine;

namespace Framework.Interfaces
{ 
    /// <summary>数据装配与读写契约：业务代码只经此接口取数，不见路径 / 反序列化细节（G1-07、G2-01）。</summary>
    public interface IData
    {
        /// <summary>把 JSON 文本装配为 T 类型模型；同一输入多次装配结果等价，失败不返回半成品。</summary>
        T AssemblyData<T> (string data);

        /// <summary>读取 T 类型缓存模型（只读，不触发反序列化）；取不到返回 default(T)。</summary>
        T GetData<T> ();

        /// <summary>持久化写入 T；失败返回 false 并记日志，不静默。</summary>
        bool SaveData<T> (T data);

        /// <summary>按声明校验 T 是否通过。</summary>
        bool ValidateData<T> (T data);
    }
}