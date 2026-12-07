namespace Framework.Objects
{
    /// <summary>默认交互对象：InteractiveBase 的具体实现，只做注册与事件转发，不带任何业务行为。</summary>
    /// <remarks>WHY 需要它：`InteractiveBase` 是抽象类，交互管理器与点击条件都要求场景里有具体实例；
    /// 业务对象应从本类派生（或在自身实现 IObj），本类只提供「可被点中」的最小语义，不含业务 id 与文案（G1-09）。</remarks>
    public sealed class InteractiveObject : InteractiveBase
    {
        /// <summary>对象类型标识（框架级默认值）。</summary>
        public override string objType
        {
            get { return "interactive"; }
        }
    }
}
