
namespace Framework.Common.Constants
{
    /// <summary>数据文件根键名常量（命名规则见 design/key-naming.md）。</summary>
    public static class DataConstant
    {
        /// <summary>项目数据根键。</summary>
        public const string ProjectDataRoot = "projectData";

        /// <summary>任务类型根键。</summary>
        public const string TaskTypeRoot = "taskType";

        /// <summary>场景状态根键。</summary>
        public const string SceneStateRoot = "sceneState";

        /// <summary>版本信息根键。</summary>
        public const string VersionRoot = "version";
    }

    /// <summary>任务类型 id 常量：对应 ProjectClip.taskKey 的取值。</summary>
    public static class TaskTypeConstant
    {
        /// <summary>默认 / 无任务类型。</summary>
        public const string TaskType_Default = "none";

        /// <summary>目的任务。</summary>
        public const string TaskType_Purpose = "purpose";

        /// <summary>答题任务。</summary>
        public const string TaskType_Quiz = "quiz";

        /// <summary>原理任务。</summary>
        public const string TaskType_Principle = "principle";

        /// <summary>结构认知任务。</summary>
        public const string TaskType_Structure = "structure";

        /// <summary>连线任务。</summary>
        public const string TaskType_LineConnect = "lineConnect";

        /// <summary>训练任务。</summary>
        public const string TaskType_Training = "training";

        /// <summary>设备任务。</summary>
        public const string TaskType_Equipment = "equipment";

        /// <summary>信息展示任务。</summary>
        public const string TaskType_Info = "info";

        /// <summary>检查任务。</summary>
        public const string TaskType_Inspection = "inspection";

        /// <summary>安装任务。</summary>
        public const string TaskType_Install = "install";
    }
}