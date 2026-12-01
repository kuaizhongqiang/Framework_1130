
using System;
using System.Collections.Generic;

namespace Framework.Models
{
    /// <summary>项目数据根模型：一个项目包含的全部内容片段及当前片段。</summary>
    [Serializable]
    public class ProjectData
    {
        /// <summary>项目下的全部内容片段。</summary>
        public List<ProjectClip> clips;

        /// <summary>当前选中的内容片段。</summary>
        public ProjectClip currentClip;
    }

    /// <summary>内容片段模型：绑定一个任务类型及其所需数据。</summary>
    [Serializable]
    public class ProjectClip
    {
        /// <summary>片段 id。</summary>
        public string id;

        /// <summary>片段名称。</summary>
        public string name;

        /// <summary>关联的任务类型 key（取值见 TaskTypeConstant）。</summary>
        public string taskKey;

        /// <summary>片段所需的数据项列表。</summary>
        public List<DataStructure> datas;
    }

    /// <summary>数据项模型：描述一条数据的标识与资源定位（字段契约见 design/data-schema.md）。</summary>
    [Serializable]
    public class DataStructure
    {
        /// <summary>数据 / 资源 id，统一缓存键。</summary>
        public string id;

        /// <summary>资源类型（assetsType），决定 AssetsManager 的分派来源。</summary>
        public string assetsType;

        /// <summary>资源路径 / id（assetsPath）。</summary>
        public string assetsPath;
    }
}