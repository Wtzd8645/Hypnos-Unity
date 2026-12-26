using System;
using System.IO;
using System.Linq;
using Blanketmen.Hypnos.Editor.Build;
using Blanketmen.Hypnos.Resource;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Blanketmen.Hypnos.Tests.Editor.Resource
{
    [Category("Behavior")]
    public sealed class ContentBuildTest : ContentBuildFixture
    {
        private class HeaderProtection : IBundleBuildProtection
        {
            public string Id { get; }
            public bool ShouldFail { get; set; }

            public HeaderProtection(string id)
            {
                Id = id;
            }

            public void Protect(Stream bundle, Stream destination)
            {
                destination.WriteByte(123);
                if (ShouldFail)
                {
                    throw new IOException("Interrupted protection");
                }
                bundle.CopyTo(destination);
            }
        }

        private sealed class DefaultProtection : HeaderProtection
        {
            public DefaultProtection() : base("Hypnos.Tests.Header") { }
        }

        private sealed class AlternateProtection : HeaderProtection
        {
            public static string ConfiguredId { get; set; } = typeof(AlternateProtection).FullName;

            public AlternateProtection() : base(ConfiguredId) { }
        }

        private static ContentManifest Read(ContentBuildResult result)
        {
            Assert.IsTrue(result.IsSuccess, string.Join("\n", result.Errors));
            Assert.IsNotEmpty(result.VersionId);
            string path = Path.Combine(result.DirectoryPath, result.VersionId);
            ContentManifest manifest = ContentManifest.Read(File.ReadAllBytes(path)).Value;
            Assert.AreEqual(result.VersionId, manifest.VersionId);
            CollectionAssert.AreEquivalent(manifest.Files.Keys.Append(result.VersionId),
                Directory.GetFiles(result.DirectoryPath).Select(Path.GetFileName));
            foreach (ContentFile file in manifest.Files.Values)
            {
                using FileStream stream = File.OpenRead(Path.Combine(result.DirectoryPath, file.Hash));
                Assert.AreEqual(file.Size, stream.Length);
                Assert.AreEqual(file.Hash, ContentHash.Compute(stream));
            }
            return manifest;
        }

        [Test]
        public void OnlySelectedGroupsPublishAndEqualReadOnlyRawFilesShareBytesAndTags()
        {
            Group("Other", BundlingMode.RawFile);
            Write("Other/excluded.txt", "excluded");
            edition.groupGuids.Clear();
            Group("Data", BundlingMode.RawFile).Tags = new[] { "base" };
            Group("Copy", BundlingMode.RawFile).Tags = new[] { "optional" };
            Write("Data/table.bin");
            Write("Copy/again.txt");
            ContentBuilder builder = new ContentBuilder(releases);
            string table = root + "/Data/table.bin";
            string copy = root + "/Copy/again.txt";
            ContentBuildResult result;
            try
            {
                File.SetAttributes(table, FileAttributes.ReadOnly);
                File.SetAttributes(copy, FileAttributes.ReadOnly);
                result = builder.Build(edition);
                Assert.IsTrue(File.GetAttributes(table).HasFlag(FileAttributes.ReadOnly));
                Assert.IsTrue(File.GetAttributes(copy).HasFlag(FileAttributes.ReadOnly));
            }
            finally
            {
                File.SetAttributes(table, FileAttributes.Normal);
                File.SetAttributes(copy, FileAttributes.Normal);
            }
            ContentManifest manifest = Read(result);
            CollectionAssert.AreEquivalent(new[] { "Data/table.bin", "Copy/again.txt" }, manifest.Entries.Keys);
            ContentFile file = manifest.Files.Values.Single();
            Assert.AreEqual(ContentFileKind.RawFile, file.Kind);
            CollectionAssert.AreEquivalent(new[] { "base", "optional" }, file.Tags);
            Assert.AreEqual("data", File.ReadAllText(Path.Combine(result.DirectoryPath, file.Hash)));
        }

        [Test]
        public void DiscoveredProtectionPreservesBundleCrcAndExplicitProvidersReplaceDiscovery()
        {
            DefaultProtection provider = new DefaultProtection();
            AssetGroupSettings group = Group("Books");
            group.ProtectionId = provider.Id;
            EditorUtility.SetDirty(group);
            AssetDatabase.SaveAssetIfDirty(group);
            Write("Books/a.txt", "original");
            AssetGroupSettings raw = Group("Tables", BundlingMode.RawFile);
            raw.ProtectionId = provider.Id;
            Write("Tables/b.bin");
            ContentBuilder empty = new ContentBuilder(releases, Array.Empty<IBundleBuildProtection>());
            Assert.IsTrue(empty.Check(edition).Errors.Any(issue => issue.Reason.Contains(provider.Id)));
            ContentBuildResult result = new ContentBuilder(releases).Build(edition);
            ContentManifest manifest = Read(result);
            ManifestEntry entry = manifest.Entries["Books/a.txt"];
            ContentFile file = manifest.Files[entry.FileHash];
            Assert.AreEqual(provider.Id, file.ProtectionId);
            Assert.IsEmpty(manifest.Files[manifest.Entries["Tables/b.bin"].FileHash].ProtectionId);
            string path = Path.Combine(result.DirectoryPath, file.Hash);
            Assert.AreEqual(123, File.ReadAllBytes(path)[0]);
            Assert.AreNotEqual(0u, file.Crc.Value);
            AssetBundle bundle = AssetBundle.LoadFromFile(path, file.Crc.Value, 1);
            Assert.IsNotNull(bundle);
            try
            {
                Assert.AreEqual("original", bundle.LoadAsset<TextAsset>(entry.LoadName).text);
            }
            finally
            {
                bundle.Unload(true);
            }

            string[] before = Directory.GetFiles(releases, "*", SearchOption.AllDirectories);
            Write("Books/a.txt", "changed");
            provider.ShouldFail = true;
            ContentBuilder builder = new ContentBuilder(releases, new[] { provider });
            ContentBuildResult failure = builder.Build(edition);
            Assert.IsFalse(failure.IsSuccess);
            Assert.IsTrue(failure.Errors.Any(error => error.Reason.Contains("Interrupted protection")));
            AssetDatabase.LoadAssetAtPath<AssetGroupSettings>(root + "/Books.asset").GroupName = "";
            Assert.IsFalse(builder.Build(edition).IsSuccess);
            CollectionAssert.AreEquivalent(before, Directory.GetFiles(releases, "*", SearchOption.AllDirectories));
            Read(result);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void InvalidDiscoveredIdsReportTheAffectedTypesAndBlockPublication(bool isDuplicate)
        {
            string original = AlternateProtection.ConfiguredId;
            try
            {
                AlternateProtection.ConfiguredId = isDuplicate ? new DefaultProtection().Id : " ";
                ContentBuilder builder = new ContentBuilder(releases);
                ContentPlan plan = builder.Check(edition);
                string issue = plan.Errors.Single().ToString();
                StringAssert.Contains(typeof(AlternateProtection).FullName, issue);
                if (isDuplicate)
                {
                    StringAssert.Contains(typeof(DefaultProtection).FullName, issue);
                    StringAssert.Contains(AlternateProtection.ConfiguredId, issue);
                }
                Assert.IsFalse(builder.Build(edition).IsSuccess);
                Assert.IsFalse(Directory.Exists(releases));
                Assert.IsEmpty(new ContentBuilder(releases, Array.Empty<IBundleBuildProtection>()).Check(edition).Errors);
                Assert.Throws<ArgumentException>(() => new ContentBuilder(releases,
                    new IBundleBuildProtection[] { new DefaultProtection(), new AlternateProtection() }));
            }
            finally
            {
                AlternateProtection.ConfiguredId = original;
            }
        }

        [Test]
        public void ColdAndWarmBuildsMatchAndOtherBundlesSurviveChangesToReferencesAndReferencedContent()
        {
            Group("A");
            Group("B");
            Group("C");
            Group("Palette");
            Material shared = MaterialAsset("shared.mat");
            Material palette = MaterialAsset("Palette/red.mat");
            Prefab("A", shared, palette);
            Prefab("B", shared);
            Prefab("C", palette);
            ContentBuilder builder = new ContentBuilder(releases);
            UnityEditor.Build.Pipeline.Utilities.BuildCache.PurgeCache(false);
            ContentManifest cold = Read(builder.Build(edition));
            ContentManifest warm = Read(builder.Build(edition));
            CollectionAssert.AreEquivalent(cold.Files.Keys, warm.Files.Keys);
            Assert.AreEqual(cold.VersionId, warm.VersionId);

            const string PaletteId = "Palette/red.mat";
            string paletteHash = warm.Entries[PaletteId].FileHash;
            CollectionAssert.Contains(warm.Files[warm.Entries["A/item.prefab"].FileHash].Dependencies, paletteHash);
            palette = AssetDatabase.LoadAssetAtPath<Material>(root + "/Palette/red.mat");
            palette.renderQueue = 3100;
            EditorUtility.SetDirty(palette);
            AssetDatabase.SaveAssetIfDirty(palette);
            ContentManifest changed = Read(builder.Build(edition));
            Assert.AreNotEqual(paletteHash, changed.Entries[PaletteId].FileHash);
            CollectionAssert.IsSubsetOf(warm.Files.Keys.Where(hash => hash != paletteHash), changed.Files.Keys);

            Prefab("C", AssetDatabase.LoadAssetAtPath<Material>(root + "/Palette/red.mat"),
                AssetDatabase.LoadAssetAtPath<Material>(root + "/shared.mat"));
            ContentManifest added = Read(builder.Build(edition));
            string previous = changed.Entries["C/item.prefab"].FileHash;
            Assert.AreNotEqual(previous, added.Entries["C/item.prefab"].FileHash);
            CollectionAssert.IsSubsetOf(changed.Files.Keys.Where(hash => hash != previous), added.Files.Keys);

            Prefab("C", AssetDatabase.LoadAssetAtPath<Material>(root + "/Palette/red.mat"));
            ContentManifest removed = Read(builder.Build(edition));
            string usingShared = added.Entries["C/item.prefab"].FileHash;
            Assert.AreNotEqual(usingShared, removed.Entries["C/item.prefab"].FileHash);
            CollectionAssert.IsSubsetOf(added.Files.Keys.Where(hash => hash != usingShared), removed.Files.Keys);
        }

        [Test]
        public void InstallerUsesTheLastSuccessfulEditionIncludingBuiltInDependenciesAndRejectsDamage()
        {
            ContentBuilder builder = new ContentBuilder(releases);
            string staging = Path.Combine(releases, "installer");
            Assert.IsFalse(builder.TryPrepareInstaller(edition, staging, out _));
            AssetGroupSettings builtIn = Group("Base");
            builtIn.IsBuiltIn = true;
            EditorUtility.SetDirty(builtIn);
            AssetDatabase.SaveAssetIfDirty(builtIn);
            Group("Palette");
            Group("Optional");
            Write("Optional/a.txt");
            Prefab("Base", MaterialAsset("Palette/mat.mat"));
            ContentBuildResult first = builder.Build(edition);
            Read(first);

            Group("Data", BundlingMode.RawFile).IsBuiltIn = true;
            Write("Data/table.bin");
            ContentBuildResult last = builder.Build(edition);
            ContentManifest manifest = Read(last);
            Assert.AreNotEqual(first.VersionId, last.VersionId);
            edition.id++;
            Assert.IsFalse(builder.TryPrepareInstaller(edition, staging, out _));
            edition.id--;
            edition.groupGuids.Add(Guid.NewGuid().ToString("N"));
            Assert.IsFalse(builder.Build(edition).IsSuccess);

            Assert.IsTrue(builder.TryPrepareInstaller(edition, staging, out string error), error);
            string directory = Path.Combine(staging, InstallerLayout.DirectoryName);
            FileInstallerContent installer = new FileInstallerContent(directory);
            CollectionAssert.AreEqual(manifest.Write(), installer.ReadManifestAsync().GetAwaiter().GetResult());
            ContentFile prefab = manifest.Files[manifest.Entries["Base/item.prefab"].FileHash];
            string rawHash = manifest.Entries["Data/table.bin"].FileHash;
            string[] hashes = prefab.Dependencies.Append(prefab.Hash).Append(rawHash).ToArray();
            CollectionAssert.Contains(hashes, manifest.Entries["Palette/mat.mat"].FileHash);
            CollectionAssert.DoesNotContain(hashes, manifest.Entries["Optional/a.txt"].FileHash);
            CollectionAssert.AreEqual(InstallerLayout.WriteFileList(hashes), installer.ReadFileListAsync().GetAwaiter().GetResult());
            Assert.AreEqual(hashes.Length + 2, Directory.GetFiles(directory).Length);
            foreach (string hash in hashes)
            {
                Assert.AreEqual(hash, ContentHash.Compute(File.ReadAllBytes(installer.GetLocation(hash))));
            }
            StringAssert.Contains("TextAsset", File.ReadAllText(Path.Combine(staging, "link.xml")));
            File.WriteAllText(Path.Combine(last.DirectoryPath, rawHash), "bad");
            Assert.IsFalse(builder.TryPrepareInstaller(edition, staging + "-damaged", out _));
        }

        [Test]
        public void ScenesKeepTheFullUnityPathAsTheirLoadName()
        {
            Group("Levels");
            string path = SaveSceneCopy("Levels/Map.unity");
            ContentBuildResult result = new ContentBuilder(releases).Build(edition);
            ContentManifest manifest = Read(result);
            ManifestEntry scene = manifest.Entries["Levels/Map.unity"];
            Assert.AreEqual(ContentKind.Scene, scene.Kind);
            Assert.AreEqual(path, scene.LoadName);
            AssetBundle bundle = AssetBundle.LoadFromFile(Path.Combine(result.DirectoryPath, scene.FileHash));
            Assert.IsNotNull(bundle);
            try
            {
                CollectionAssert.Contains(bundle.GetAllScenePaths(), path);
            }
            finally
            {
                bundle.Unload(true);
            }
        }

        [Test]
        public void PlayerBuildFailsWhenTheEditionHasNoContentBuild()
        {
            UnityEngine.TestTools.LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex(edition.name));
            Assert.IsFalse(BuildEditor.BuildExecutable(edition));
        }

        [Test]
        public void RebuildingTheSameVersionUpdatesTheInstallerSelection()
        {
            AssetGroupSettings group = Group("Books", BundlingMode.RawFile);
            Write("Books/data.txt");
            ContentBuilder builder = new ContentBuilder(releases);
            ContentManifest first = Read(builder.Build(edition));
            group.IsBuiltIn = true;
            ContentManifest second = Read(builder.Build(edition));
            Assert.AreEqual(first.VersionId, second.VersionId);
            string staging = Path.Combine(releases, "staging");
            Assert.IsTrue(builder.TryPrepareInstaller(edition, staging, out string error), error);
            FileInstallerContent content = new FileInstallerContent(Path.Combine(staging, InstallerLayout.DirectoryName));
            Assert.IsTrue(File.Exists(content.GetLocation(second.Files.Keys.Single())));
        }
    }
}
