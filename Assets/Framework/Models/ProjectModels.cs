
using System;
using System.Collections.Generic;

namespace Framework.Models
{
    [Serializable]
    public class ProjectData
    {
        public List<ProjectClip> clips;
        public ProjectClip currentClip;
    }

    [Serializable]
    public class ProjectClip
    {
        public string id;
        public string name;
        public string taskKey;
        public List<DataStructure> datas;
    }

    [Serializable]
    public class DataStructure
    {
        public string id;
        public string assetsType;
        public string assetsPath;
    }
}