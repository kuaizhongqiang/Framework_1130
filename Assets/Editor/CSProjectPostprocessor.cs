using System;
using UnityEditor;

namespace Framework.Editor
{
    /// <summary>Unity 生成 .csproj 后，把 Configuration / Platform 的默认值提到 BaseIntermediateOutputPath 之前。</summary>
    /// <remarks>WHY：Unity 生成的 csproj 把中间目录写成
    /// <c>Temp\obj\$(Configuration)\$(MSBuildProjectName)</c>，而 <c>&lt;Configuration Condition="'$(Configuration)'==''"&gt;Debug&lt;/Configuration&gt;</c>
    /// 定义在它之后。C# Dev Kit（11.x）做设计时评估时不传 Configuration，于是 MSBuildProjectExtensionsPath 落到
    /// <c>Temp\obj\&lt;Project&gt;</c>（不存在），导入不到 .nuget.g.props / project.assets.json，表现为
    /// CS0518「预定义类型 System.Object 未定义」、CS0234「System.Collections 不存在」。注入默认值后路径稳定为
    /// <c>Temp\obj\Debug\&lt;Project&gt;</c>，与 Unity 还原目录一致。</remarks>
    public sealed class CSProjectPostprocessor : AssetPostprocessor
    {
        private const string Marker = "<BaseIntermediateOutputPath>";
        private const string InjectedFlag = "<_FrameworkPlatformDefaults>";

        private const string Injection =
            "<Configuration Condition=\" '$(Configuration)' == '' \">Debug</Configuration>\n    " +
            "<Platform Condition=\" '$(Platform)' == '' \">AnyCPU</Platform>\n    " +
            InjectedFlag + "true</_FrameworkPlatformDefaults>\n    ";

        /// <summary>Unity 生成 csproj 后回调；只注入一次，找不到标记则原样返回。</summary>
        public static string OnGeneratedCSProject(string path, string content)
        {
            if (string.IsNullOrEmpty(content))
                return content;

            if (content.IndexOf(InjectedFlag, StringComparison.Ordinal) >= 0)
                return content;

            int index = content.IndexOf(Marker, StringComparison.Ordinal);
            if (index < 0)
                return content;

            return content.Insert(index, Injection);
        }
    }
}
