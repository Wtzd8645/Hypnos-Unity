using System;
using System.IO;
using System.Linq;
using Blanketmen.Hypnos.Editor.Build;
using Blanketmen.Hypnos.Resource;
using NUnit.Framework;
using UnityEditor.Build.Profile;

namespace Blanketmen.Hypnos.Tests.Editor.Resource
{
    [Category("Behavior")]
    public sealed class LatestBuildTests : BuildProfileFixture
    {
        private const string NoActiveProfile = @"(?i)\bno\b.*\bactive\b";
        private const string NoConfig = @"(?i)\bno\b.*\bconfig\b";

        private static IInstallerContent CreateInstaller() => EditorContent.Services.CreateLatestBuildInstaller();

        private static byte[] ReadManifest(IInstallerContent installer) => installer.ReadManifestAsync().GetAwaiter().GetResult();

        private static string ReadError()
        {
            IInstallerContent installer = CreateInstaller();
            return Assert.Catch<Exception>(() => ReadManifest(installer)).Message;
        }

        private static void CheckReads(IInstallerContent installer, ContentBuildResult result)
        {
            CollectionAssert.AreEqual(File.ReadAllBytes(Path.Combine(result.DirectoryPath, result.VersionId)), ReadManifest(installer));
            string hash = result.AssetIdsByFile.Keys.Single();
            CollectionAssert.AreEqual(InstallerLayout.WriteFileList(new[] { hash }),
                installer.ReadFileListAsync().GetAwaiter().GetResult());
            Assert.AreEqual(Path.Combine(result.DirectoryPath, hash), Path.GetFullPath(installer.GetLocation(hash)));
        }

        private ContentBuildResult Build(string name)
        {
            ContentBuildResult result = new ContentBuilder().Build(config, name, target);
            Assert.IsTrue(result.IsSuccess, string.Join("\n", result.Errors));
            return result;
        }

        /// <summary>Leaves valid content that a failed read must not use instead.</summary>
        private void CreateBuiltProfile(string name)
        {
            Group("Data", BundlingMode.RawFile);
            Write("Data/table.bin");
            SaveConfig();
            CreateProfile(name, config);
            Build(name);
        }

        [Test]
        public void InstallersReadTheLatestBuildOfTheActiveProfileAndKeepItAcrossRebuilds()
        {
            Group("Data", BundlingMode.RawFile).IsBuiltIn = true;
            Write("Data/table.bin", "first");
            SaveConfig();
            BuildProfile.SetActiveBuildProfile(CreateProfile(profileName, config));
            ContentBuildResult first = Build(profileName);
            IInstallerContent installer = CreateInstaller();
            CheckReads(installer, first);

            Write("Data/table.bin", "second");
            ContentBuildResult second = Build(profileName);
            Assert.AreNotEqual(first.VersionId, second.VersionId);

            CheckReads(installer, first);
            CheckReads(CreateInstaller(), second);
        }

        [Test]
        public void ProfilesReadTheContentBuiltForTheirFileNameWhateverTheirObjectName()
        {
            Group("Data", BundlingMode.RawFile).IsBuiltIn = true;
            Write("Data/table.bin", "original");
            SaveConfig();
            BuildProfile original = CreateProfile(profileName, config);
            string copyName = CreateProfileName();
            BuildProfile copy = CopyProfileFile(original, copyName);
            ContentBuildResult originalResult = Build(profileName);
            Write("Data/table.bin", "copy");
            ContentBuildResult copyResult = Build(copyName);
            Assert.AreNotEqual(originalResult.VersionId, copyResult.VersionId);
            BuildProfile.SetActiveBuildProfile(copy);
            Assume.That(copy.name, Is.EqualTo(original.name), "Unity no longer keeps the object name of a copied asset file.");

            CheckReads(CreateInstaller(), copyResult);
        }

        [Test]
        public void ReadingFailsWithoutAnActiveProfile()
        {
            CreateBuiltProfile(profileName);
            BuildProfile.SetActiveBuildProfile(null);

            StringAssert.IsMatch(NoActiveProfile, ReadError());
        }

        [Test]
        public void ReadingFailsWhenTheActiveProfileHasNoConfig()
        {
            CreateBuiltProfile(CreateProfileName());
            BuildProfile profile = CreateProfile(profileName, null);
            Build(profileName);
            BuildProfile.SetActiveBuildProfile(profile);

            string error = ReadError();
            StringAssert.IsMatch(NoConfig, error);
            StringAssert.Contains(profileName, error);
        }

        [Test]
        public void ReadingFailsWhenTheActiveProfileHasNoContentBuild()
        {
            CreateBuiltProfile(CreateProfileName());
            BuildProfile.SetActiveBuildProfile(CreateProfile(profileName, config));

            string error = ReadError();
            StringAssert.Contains(OutputPath(profileName), error);
            StringAssert.DoesNotMatch(NoActiveProfile, error);
            StringAssert.DoesNotMatch(NoConfig, error);
        }
    }
}
