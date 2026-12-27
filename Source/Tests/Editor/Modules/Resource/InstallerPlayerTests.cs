using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Blanketmen.Hypnos.Editor.Build;
using Blanketmen.Hypnos.Resource;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Profile;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.Editor.Resource
{
    [Category("Behavior")]
    public sealed class InstallerPlayerTests : BuildProfileFixture, IPreprocessBuildWithReport
    {
        private static string player;
        private static bool hasInspectedLinkerInput;
        private static string linkXml;

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            if (player != null && Path.GetFullPath(report.summary.outputPath) == player)
            {
                // Mono can skip the linker. Inspect its actual input while the player build owns it.
                IUnityLinkerProcessor processor = new ContentPlayerProcessor();
                string path = processor.GenerateAdditionalLinkXmlFile(report, default);
                linkXml = path == null ? null : File.ReadAllText(path);
                hasInspectedLinkerInput = true;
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

        /// <summary>A null Build Profile path builds without an active Build Profile.</summary>
        private BuildResult BuildPlayer(string profilePath, string directory)
        {
            string scene = root + "/Entry.unity";
            if (!File.Exists(scene))
            {
                SaveSceneCopy("Entry.unity");
            }
            player = Path.Combine(releases, directory, "Game.exe");
            hasInspectedLinkerInput = false;
            linkXml = null;
            try
            {
                if (profilePath == null)
                {
                    BuildProfile.SetActiveBuildProfile(null);
                    return BuildPipeline.BuildPlayer(new BuildPlayerOptions
                    {
                        scenes = new[] { scene },
                        locationPathName = player,
                        targetGroup = BuildTargetGroup.Standalone,
                        target = target
                    }).summary.result;
                }
                BuildProfile profile = AssetDatabase.LoadAssetAtPath<BuildProfile>(profilePath);
                profile.overrideGlobalScenes = true;
                profile.scenes = new[] { new EditorBuildSettingsScene(scene, true) };
                return BuildPipeline.BuildPlayer(new BuildPlayerWithProfileOptions
                {
                    buildProfile = profile,
                    locationPathName = player
                }).summary.result;
            }
            finally
            {
                player = null;
            }
        }

        private void CheckPlayerBuildFails(string profilePath, params string[] logContents)
        {
            string pattern = string.Concat(logContents.Select(content => "(?=.*" + Regex.Escape(content) + ")"));
            LogAssert.Expect(LogType.Exception, new Regex("^" + pattern, RegexOptions.Singleline));
            // Unity also logs its own summaries of the failed build.
            LogAssert.ignoreFailingMessages = true;
            try
            {
                Assert.AreEqual(BuildResult.Failed, BuildPlayer(profilePath, "Failed"));
            }
            finally
            {
                LogAssert.ignoreFailingMessages = false;
            }
            Assert.IsFalse(File.Exists(Path.Combine(releases, "Failed", "Game.exe")));
        }

        private void CheckPlayerBuildsWithoutContent(string profilePath, string directory)
        {
            Assert.AreEqual(BuildResult.Succeeded, BuildPlayer(profilePath, directory));
            string playerData = Path.Combine(releases, directory, "Game_Data");
            Assert.IsTrue(Directory.Exists(playerData));
            Assert.IsFalse(Directory.Exists(Path.Combine(playerData, "StreamingAssets", InstallerLayout.DirectoryName)));
            Assert.IsTrue(hasInspectedLinkerInput);
            Assert.IsNull(linkXml);
        }

        [Test]
        public void PlayersIncludeContentOnlyFromAnActiveProfileWithAConfig()
        {
            AssetGroupConfig data = Group("Data", BundlingMode.RawFile);
            data.IsBuiltIn = true;
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssetIfDirty(data);
            Write("Data/table.bin", "local");
            Group("Books");
            Write("Books/remote.txt");
            SaveConfig();
            string configPath = AssetDatabase.GetAssetPath(config);
            BuildProfile profile = CreateProfile(profileName, config);
            string profilePath = AssetDatabase.GetAssetPath(profile);
            Assert.AreNotEqual(profile, BuildProfile.GetActiveBuildProfile());

            Assert.AreEqual(BuildResult.Succeeded, BuildPlayer(profilePath, "WithContent"));

            string content = Path.Combine(releases, "WithContent", "Game_Data", "StreamingAssets", InstallerLayout.DirectoryName);
            byte[] manifestBytes = File.ReadAllBytes(Path.Combine(content, InstallerLayout.ManifestName));
            ContentManifest manifest = ContentManifest.Read(manifestBytes).Value;
            string published = Directory.GetFiles(OutputPath(profileName), manifest.VersionId, SearchOption.AllDirectories).Single();
            CollectionAssert.AreEqual(File.ReadAllBytes(published), manifestBytes);
            string hash = manifest.Entries["Data/table.bin"].FileHash;
            CollectionAssert.AreEqual(InstallerLayout.WriteFileList(new[] { hash }),
                File.ReadAllBytes(Path.Combine(content, InstallerLayout.FileListName)));
            Assert.AreEqual("local", File.ReadAllText(Path.Combine(content, InstallerLayout.FileName(hash))));
            Assert.IsTrue(hasInspectedLinkerInput);
            StringAssert.Contains("TextAsset", linkXml);

            string recordPath = Path.Combine(OutputPath(profileName), InstallerBuild.Latest);
            byte[] record = File.ReadAllBytes(recordPath);
            File.Delete(recordPath);
            // The player build can unload the config.
            config = AssetDatabase.LoadAssetAtPath<ContentBuildConfig>(configPath);
            ContentBuildResult result = new ContentBuilder().Build(config, profileName, target);
            Assert.IsTrue(result.IsSuccess, string.Join("\n", result.Errors));
            Assert.AreEqual(manifest.VersionId, result.VersionId);
            Assert.AreEqual(Path.GetDirectoryName(published), Path.GetFullPath(result.DirectoryPath));
            CollectionAssert.AreEqual(record, File.ReadAllBytes(recordPath));

            CheckPlayerBuildsWithoutContent(null, "WithoutProfile");
            AssetDatabase.LoadAssetAtPath<BuildProfile>(profilePath).RemoveComponent<ContentBuildConfig>();
            CheckPlayerBuildsWithoutContent(profilePath, "WithoutConfig");
        }

        [Test]
        public void ContentErrorsFailThePlayerBuildWithTheirLocationAndReason()
        {
            config.Groups = new AssetGroupConfig[] { null };
            SaveConfig();
            ContentIssue issue = new ContentBuilder().Check(config, target).Errors.Single();
            string profilePath = AssetDatabase.GetAssetPath(CreateProfile(profileName, config));

            CheckPlayerBuildFails(profilePath, config.name + " [0]", issue.Reason);

            Assert.IsFalse(Directory.Exists(OutputPath(profileName)));
        }

        [Test]
        public void ProfilesWithTheSameNameCanNeitherBuildNorReadContent()
        {
            Group("Data", BundlingMode.RawFile);
            Write("Data/table.bin");
            SaveConfig();
            string otherPath = AssetDatabase.GetAssetPath(CreateProfile(profileName.ToUpperInvariant(), config));
            string movedPath = root + "/" + Path.GetFileName(otherPath);
            Assert.IsEmpty(AssetDatabase.MoveAsset(otherPath, movedPath));
            string profilePath = AssetDatabase.GetAssetPath(CreateProfile(profileName, config));

            CheckPlayerBuildFails(profilePath, profilePath, movedPath);

            BuildProfile.SetActiveBuildProfile(AssetDatabase.LoadAssetAtPath<BuildProfile>(profilePath));
            IInstallerContent installer = EditorContent.Services.CreateLatestBuildInstaller();
            string message = Assert.Catch<Exception>(() => installer.ReadManifestAsync().GetAwaiter().GetResult()).Message;
            StringAssert.Contains(profilePath, message);
            StringAssert.Contains(movedPath, message);
            Assert.IsFalse(Directory.Exists(OutputPath(profileName)));
        }
    }
}
