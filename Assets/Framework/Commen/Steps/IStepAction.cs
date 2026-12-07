namespace Framework.Common.Steps
{
    /// <summary>步骤动作槽契约：显隐 / 动画 / 机位 / 相机模式四类槽的统一入口（design/steps.md §3、step-demo.md）。</summary>
    /// <remarks>WHY 全部同步：跳转成本必须与距离线性且可预测，动作槽在快进里只做「摆到最终态」。
    /// 需要等待的表现（例如等动画播完）属条件（Waiting）职责，不属动作槽。
    /// WHY 四个方法而不是两个：`Forward` 只能重放、不能撤销，回跳时先出现的东西不会自己消失，
    /// 所以必须有 <see cref="RestoreInitial"/> 回到初始快照。</remarks>
    public interface IStepAction
    {
        /// <summary>进入该步（Prepare）时执行。</summary>
        void Prepare();

        /// <summary>离开该步（Complete）时执行。</summary>
        void Complete();

        /// <summary>摆到「该步 Complete 之后」的场景态；跳转到更后面的步骤时对前缀步调用。</summary>
        void ApplyFinalState();

        /// <summary>回到初始快照；跳转前对全部动作槽逆序调用，保证回跳不残留。</summary>
        void RestoreInitial();
    }
}
