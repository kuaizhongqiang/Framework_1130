namespace Framework.Common.Constants
{
    /// <summary>步骤 UI 面板 id 常量。</summary>
    /// <remarks>2026-12-07：旧的 StepConstant 类（条件 id 与 stepData/condition 数据根键）已随场景组件期步骤资产一起移除（P2，见 Docs/design/steps.md §8）；
    /// 本类与步骤条件无关，保留待 UI 阶段使用。条件 id 的现行常量见 StepConditionIds。</remarks>
    public static class StepUIConstant
    {
        /// <summary>默认面板。</summary>
        public const string DefaultPanel = "defaultPanel";

        /// <summary>模型展示面板。</summary>
        public const string ModelShowPanel = "modelShowPanel";

        /// <summary>静态图展示面板。</summary>
        public const string StaticPicShowPanel = "staticPicShowPanel";

        /// <summary>视频播放面板。</summary>
        public const string VideoPlayerPanel = "videoPlayerPanel";

        /// <summary>图文混排面板。</summary>
        public const string PicTextMixPanel = "picTextMixPanel";

        /// <summary>单选题面板。</summary>
        public const string SingleQuizPanel = "singleQuizPanel";

        /// <summary>多选题面板。</summary>
        public const string MultipleQuizPanel = "multipleQuizPanel";
    }
}
