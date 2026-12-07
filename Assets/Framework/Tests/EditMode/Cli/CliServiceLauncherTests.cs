using System.IO;
using Framework.Cli;
using NUnit.Framework;

namespace Framework.Tests
{
    /// <summary>独立包拉起器：落点正确、编辑器内拒绝拉起（不真开进程）。</summary>
    public class CliServiceLauncherTests
    {
        [Test]
        public void ExecutablePath_PointsAtStreamingAssetsCli()
        {
            string path = CliServiceLauncher.ExecutablePath();
            StringAssert.Contains("StreamingAssets", path);
            StringAssert.EndsWith(Path.Combine("cli", "framework-cli.exe"), path);
            Assert.AreEqual("cli", CliServiceLauncher.RelativeDirectory);
        }

        [Test]
        public void TryLaunch_InEditor_IsRefusedWithoutSpawning()
        {
            string message;
            bool launched = CliServiceLauncher.TryLaunch(out message);
            Assert.IsFalse(launched, "editor must never spawn the service");
            StringAssert.Contains("editor", message);
        }
    }
}
