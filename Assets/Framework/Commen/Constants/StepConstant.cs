
namespace Framework.Common.Constants
{
    /// <summary>步骤数据根键与条件类型 id 常量（命名规则见 design/key-naming.md）。</summary>
    public static class StepConstant
    {
        /// <summary>步骤根键。</summary>
        public const string StepRoot = "step";

        /// <summary>步骤数据根键。</summary>
        public const string StepDataRoot = "stepData";

        /// <summary>条件根键。</summary>
        public const string ConditionRoot = "condition";

        /// <summary>条件数据根键。</summary>
        public const string ConditionDataRoot = "conditionData";

        /// <summary>默认 / 无条件类型。</summary>
        public const string ConditionType_Default = "none";

        /// <summary>点击条件。</summary>
        public const string ConditionType_Click = "click";

        /// <summary>工具条件。</summary>
        public const string ConditionType_Tool = "tool";

        /// <summary>拖拽条件。</summary>
        public const string ConditionType_Drag = "drag";

        /// <summary>UI 条件。</summary>
        public const string ConditionType_UI = "ui";

        /// <summary>开始条件。</summary>
        public const string ConditionType_Start = "start";

        /// <summary>完成条件。</summary>
        public const string ConditionType_Finish = "finish";
    }

    /// <summary>步骤 UI 面板 id 常量。</summary>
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