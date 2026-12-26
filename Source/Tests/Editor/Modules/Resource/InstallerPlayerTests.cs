using System.IO;
using System.Linq;
using Blanketmen.Hypnos.Editor.Build;
using Blanketmen.Hypnos.Resource;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine.Rendering;

namespace Blanketmen.Hypnos.Tests.Editor.Resource
{
    [Category("Behavior")]
    public sealed class InstallerPlayerTests : ContentBuildFixture, IPreprocessBuildWithReport
    {
        private static string player;
        private static string linkXml;

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            if (player != null && Path.GetFullPath(report.summary.outputPath) == player)
            {
                // Mono can skip the linker. Inspect its actual input while the player build owns it.
                IUnityLinkerProcessor processor = new ContentPlayerProcessor();
                string path = processor.GenerateAdditionalLinkXmlFile(report, default);
                linkXml = File.Exists(path) ? File.ReadAllText(path) : null;
            }
        }

        [OneTimeSetUp]
        public void RequireBuiltInRenderPipeline()
        {
            if (GraphicsSettings.currentRenderPipeline != null)
            {
                Assert.Ignore("A scriptable render pipeline is active. Building a player can modify its assets and project settings.");
            }
        }

        [Test]
        public void PlayerReceivesBuiltInContentAndTheLinkerInputForAllGroups()
        {
            if (edition.platform != BuildTarget.StandaloneWindows && edition.platform != BuildTarget.StandaloneWindows64)
            {
                Assert.Ignore("This test inspects the Windows standalone player layout.");
            }
            edition.name = System.Guid.NewGuid().ToString("N").Substring(0, 12);
            string scene = SaveSceneCopy("Entry.unity");
            Group("Data", BundlingMode.RawFile).IsBuiltIn = true;
            Write("Data/table.bin", "local");
            Group("Books");
            Write("Books/remote.txt");
            ContentBuilder builder = new ContentBuilder();
            string output = builder.GetEditionPath(edition);
            try
            {
                ContentBuildResult result = builder.Build(edition);
                Assert.IsTrue(result.IsSuccess, string.Join("\n", result.Errors));
                string hash = result.AssetIdsByFile.Single(pair => pair.Value.Contains("Data/table.bin")).Key;
                player = Path.Combine(releases, "Game.exe");
                BuildPlayerOptions options = new BuildPlayerOptions
                {
                    target = edition.platform,
                    targetGroup = BuildPipeline.GetBuildTargetGroup(edition.platform),
                    scenes = new[] { scene },
                    locationPathName = player
                };
                Assert.IsTrue(ContentPlayerProcessor.Build(edition, options));
                string content = Path.Combine(releases, "Game_Data", "StreamingAssets", InstallerLayout.DirectoryName);
                CollectionAssert.AreEqual(File.ReadAllBytes(Path.Combine(result.DirectoryPath, result.VersionId)),
                    File.ReadAllBytes(Path.Combine(content, InstallerLayout.ManifestName)));
                CollectionAssert.AreEqual(InstallerLayout.WriteFileList(new[] { hash }),
                    File.ReadAllBytes(Path.Combine(content, InstallerLayout.FileListName)));
                Assert.AreEqual("local", File.ReadAllText(Path.Combine(content, InstallerLayout.FileName(hash))));
                StringAssert.Contains("TextAsset", linkXml);
            }
            finally
            {
                player = null;
                linkXml = null;
                if (Directory.Exists(output))
                {
                    Directory.Delete(output, true);
                }
            }
        }
    }
}
