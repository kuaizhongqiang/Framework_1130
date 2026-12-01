using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Framework.Models
{
    /// <summary>数据目录路径配置（相对 StreamingAssets 根）。</summary>
    public static class PathConfig
    {
        /// <summary>StreamingAssets 根路径。</summary>
        public static string StreamingAssetsPath = "StreamingAssets/";

        /// <summary>配置文件目录（随发布拷贝 / 清理，非数据真源）。</summary>
        public static string ConfigPath = "Config/";
    }
    
    /// <summary>场景路径与场景名配置（对应 StructureConstant 的场景常量）。</summary>
    public static class SceneStructure
    {
        /// <summary>场景资源目录。</summary>
        public static string ScenePath = "Assets/Scenes/";

        /// <summary>设置场景名。</summary>
        public static string SetupName = "01_Setup";

        /// <summary>主内容场景名。</summary>
        public static string ContentName = "02_MainContent";
    }

    
}
