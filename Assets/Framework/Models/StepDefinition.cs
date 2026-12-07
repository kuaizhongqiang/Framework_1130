using System;

namespace Framework.Models
{
    /// <summary>一个步骤的数据定义，对应 clips/&lt;clipId&gt;.json 的 steps[] 元素（字段真源：design/data-schema.md §4.4）。</summary>
    /// <remarks>纯数据，不持有任何场景对象；运行期由 Framework.Common.Steps.StepRunner 装配（契约：design/steps.md）。</remarks>
    [Serializable]
    public class StepDefinition
    {
        /// <summary>步骤 id，形态 &lt;clipId&gt;.s&lt;NN&gt;，全局唯一、发布后只追加不改名（key-naming.md R4/R5/R10）。</summary>
        public string stepId;

        /// <summary>条件类型 id（小写），开集，以注册表能否创建实例为唯一判据（design/steps.md §1）。</summary>
        public string kind;

        /// <summary>文案 key；中文只进 i18n，本字段只存 key（key-naming.md R3/R6/R7）。</summary>
        public string titleKey;

        /// <summary>条件私有载荷，可为空；本期只定义 observe 的 waitSeconds（P3）。</summary>
        public StepParam param;
    }

    /// <summary>步骤载荷：由 kind 自行解释；本期只有 observe 使用 waitSeconds。</summary>
    /// <remarks>新增其它 kind 的载荷属任务层（G1-06）范畴，不往本类堆字段；未声明的字段会被 JsonUtility 静默丢弃。</remarks>
    [Serializable]
    public class StepParam
    {
        /// <summary>观察步等待秒数；observe 必填且必须大于 0，缺失或非正为 Fatal（design/steps.md §1）。</summary>
        public float waitSeconds;
    }
}
