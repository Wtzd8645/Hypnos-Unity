using System.IO;
using System.Linq;
using Blanketmen.Hypnos.Editor.Build;
using NUnit.Framework;
using UnityEditor;

namespace Blanketmen.Hypnos.Tests.Editor.Resource
{
    [Category("Behavior")]
    public sealed class AssetGroupTests : ContentBuildFixture
    {
        [Test]
        public void MovingTheFolderKeepsCaseSensitiveIdsAndNewFilesJoinTheGroup()
        {
            Group("Gui");
            Write("Gui/Login/Panel.txt");
            ContentBuilder builder = new ContentBuilder();
            Assert.AreEqual("Gui/Login/Panel.txt", builder.Check(config, target).Units.Single().Assets.Single().AssetId);

            AssetDatabase.CreateFolder(root, "Other");
            Assert.IsEmpty(AssetDatabase.MoveAsset(root + "/Gui", root + "/Other/Moved"));
            Write("Other/Moved/panel.txt");
            CollectionAssert.AreEquivalent(new[] { "Gui/Login/Panel.txt", "Gui/panel.txt" },
                builder.Check(config, target).Units.Single().Assets.Select(asset => asset.AssetId));
        }

        [Test]
        public void AModelWithSubAssetsContributesOneAssetId()
        {
            Group("Models", BundlingMode.PerFile);
            Write("Models/triangle.obj", "o Triangle\nv 0 0 0\nv 0 1 0\nv 1 0 0\nf 1 2 3\n");
            Assert.IsNotEmpty(AssetDatabase.LoadAllAssetRepresentationsAtPath(root + "/Models/triangle.obj"));

            ContentPlan plan = new ContentBuilder().Check(config, target);

            Assert.IsEmpty(plan.Errors);
            Assert.AreEqual("Models/triangle.obj", plan.Units.Single().Assets.Single().AssetId);
        }

        [TestCase(BundlingMode.Together, "Asset:G/a.txt,G/b.txt,G/x/a.txt,G/x/y/b.txt,G/z/c.txt", "Scene:G/x/s.unity")]
        [TestCase(BundlingMode.BySubfolder, "Asset:G/a.txt,G/b.txt", "Asset:G/x/a.txt,G/x/y/b.txt", "Asset:G/z/c.txt", "Scene:G/x/s.unity")]
        [TestCase(BundlingMode.PerFile, "Asset:G/a.txt", "Asset:G/b.txt", "Asset:G/x/a.txt", "Asset:G/x/y/b.txt", "Asset:G/z/c.txt", "Scene:G/x/s.unity")]
        [TestCase(BundlingMode.RawFile, "RawFile:G/a.txt", "RawFile:G/b.txt", "RawFile:G/x/a.txt", "RawFile:G/x/y/b.txt", "RawFile:G/z/c.txt", "RawFile:G/x/s.unity")]
        public void ModeDeterminesUnitsAndScenesAreSeparate(BundlingMode mode, params string[] expected)
        {
            Group("G", mode);
            Write("G/a.txt");
            Write("G/b.txt");
            Write("G/x/a.txt");
            Write("G/x/y/b.txt");
            Write("G/z/c.txt");
            SaveSceneCopy("G/x/s.unity");
            ContentPlan plan = new ContentBuilder().Check(config, target);
            CollectionAssert.AreEquivalent(expected, plan.Units.Select(unit => unit.Kind + ":" +
                string.Join(",", unit.Assets.Select(asset => asset.AssetId).OrderBy(id => id, System.StringComparer.Ordinal))));
        }

        [TestCase(BundlingMode.Together)]
        [TestCase(BundlingMode.BySubfolder)]
        [TestCase(BundlingMode.PerFile)]
        [TestCase(BundlingMode.RawFile)]
        public void FilesWithoutAssetGuidsProduceNeitherContentNorWarnings(BundlingMode mode)
        {
            Group("Data", mode);
            Write("Data/visible.txt");
            Write("Data/imported.unknown");
            string folder = root + "/Data";
            string[] ignored = { ".DS_Store", ".local/file.txt", "backup~/file.txt", "cvs/file.txt", "data.tmp" };
            foreach (string relative in ignored)
            {
                string path = folder + "/" + relative;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, "ignored");
            }
            AssetDatabase.ImportAsset(folder, ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceSynchronousImport);
            foreach (string relative in ignored)
            {
                Assert.IsEmpty(AssetDatabase.AssetPathToGUID(folder + "/" + relative), relative);
            }
            Assert.IsNotEmpty(AssetDatabase.AssetPathToGUID(folder + "/imported.unknown"));

            ContentPlan plan = new ContentBuilder().Check(config, target);

            Assert.IsEmpty(plan.Errors);
            string[] expected = mode == BundlingMode.RawFile
                ? new[] { "Data/visible.txt", "Data/imported.unknown" }
                : new[] { "Data/visible.txt" };
            CollectionAssert.AreEquivalent(expected, plan.Units.SelectMany(unit => unit.Assets).Select(asset => asset.AssetId));
            string[] warnings = mode == BundlingMode.RawFile ? System.Array.Empty<string>() : new[] { folder + "/imported.unknown" };
            CollectionAssert.AreEquivalent(warnings, plan.Warnings.Select(issue => issue.Location));
        }

        [TestCase("settings")]
        [TestCase("folder")]
        [TestCase("blank")]
        [TestCase("slash")]
        [TestCase("backslash")]
        [TestCase("emptyTag")]
        [TestCase("blankTag")]
        [TestCase("duplicate")]
        [TestCase("sameFolder")]
        [TestCase("nested")]
        [TestCase("protection")]
        public void InvalidGroupsReportTheLocationAndReasonBeforeProducingContent(string problem)
        {
            AssetGroupConfig first = Group("First");
            AssetGroupConfig second = Group("Second");
            Write("First/Child/a.txt");
            Write("Second/b.txt");
            string location = AssetDatabase.GetAssetPath(second);
            string reason;
            switch (problem)
            {
                case "settings":
                    Assert.IsTrue(AssetDatabase.DeleteAsset(location));
                    location = config.name + " [1]";
                    reason = "settings";
                    break;
                case "folder":
                    Assert.IsTrue(AssetDatabase.DeleteAsset(root + "/Second"));
                    reason = "folder";
                    break;
                case "blank":
                    second.GroupName = " ";
                    reason = "name";
                    break;
                case "slash":
                    second.GroupName = "Bad/Name";
                    reason = "name";
                    break;
                case "backslash":
                    second.GroupName = "Bad\\Name";
                    reason = "name";
                    break;
                case "emptyTag":
                case "blankTag":
                    second.Tags = new[] { "valid", problem == "emptyTag" ? "" : "  " };
                    reason = "tag";
                    break;
                case "duplicate":
                    second.GroupName = first.GroupName;
                    reason = "name";
                    break;
                case "sameFolder":
                    second.Folder = first.Folder;
                    reason = "folder";
                    break;
                case "nested":
                    second.Folder = AssetDatabase.LoadAssetAtPath<DefaultAsset>(root + "/First/Child");
                    reason = "folder";
                    break;
                default:
                    second.ProtectionId = "NotProvided";
                    reason = second.ProtectionId;
                    break;
            }
            ContentBuilder builder = new ContentBuilder(releases);
            ContentPlan plan = builder.Check(config, target);
            Assert.IsTrue(plan.Errors.Any(error => error.Location.Contains(location) &&
                error.Reason.IndexOf(reason, System.StringComparison.OrdinalIgnoreCase) >= 0));
            ContentBuildResult result = builder.Build(config, profileName, target);
            Assert.IsFalse(result.IsSuccess);
            Assert.IsTrue(result.Errors.Any(error => error.Location.Contains(location)));
            Assert.IsFalse(System.IO.Directory.Exists(releases));
        }

        [Test]
        public void ChecksReportAllProblemsWithoutSavingEditsOrLoadingUnloadedSettingsPermanently()
        {
            AssetGroupConfig group = Group("Edited");
            string path = AssetDatabase.GetAssetPath(group);
            byte[] before = System.IO.File.ReadAllBytes(path);
            group.GroupName = "Invalid/Name";
            group.Folder = null;
            group.ProtectionId = "missing";
            EditorUtility.SetDirty(group);
            AssetGroupConfig other = Group("Other");
            string otherPath = AssetDatabase.GetAssetPath(other);
            string folder = AssetDatabase.GetAssetPath(other.Folder);
            DefaultAsset reference = other.Folder;
            UnityEngine.Resources.UnloadAsset(other);
            UnityEngine.Resources.UnloadAsset(reference);
            Assert.IsFalse(AssetDatabase.IsMainAssetAtPathLoaded(folder));
            Assert.IsFalse(AssetDatabase.IsMainAssetAtPathLoaded(otherPath));

            ContentPlan plan = new ContentBuilder().Check(config, target);

            Assert.AreEqual(3, plan.Errors.Count);
            Assert.IsTrue(plan.Errors.All(error => error.Location.Contains(path)));
            Assert.IsTrue(EditorUtility.IsDirty(group));
            Assert.AreEqual("Invalid/Name", group.GroupName);
            CollectionAssert.AreEqual(before, System.IO.File.ReadAllBytes(path));
            Assert.IsFalse(AssetDatabase.IsMainAssetAtPathLoaded(otherPath));
            Assert.IsFalse(AssetDatabase.IsMainAssetAtPathLoaded(folder));
        }

        [Test]
        public void RawFilesIncludeUnknownFormatsButExcludeCodeAndGroupSettings()
        {
            Group("Data", BundlingMode.RawFile);
            Write("Data/file.unknown");
            Assert.IsEmpty(AssetDatabase.MoveAsset(root + "/Data.asset", root + "/Data/group.asset"));
            Write("Data/Code.asmdef", "{\"name\":\"" + config.name + "\"}");
            Write("Data/Script.cs", "// Intentionally empty");
            Write("Data/Other/Code.asmref", "{\"reference\":\"" + config.name + "\"}");
            foreach (string file in new[] { "Script.cs", "Code.asmdef", "Other/Code.asmref" })
            {
                string path = root + "/Data/" + file;
                Assert.IsNotEmpty(AssetDatabase.AssetPathToGUID(path), path);
                Assert.IsNotNull(AssetDatabase.GetMainAssetTypeAtPath(path), path);
            }

            ContentPlan plan = new ContentBuilder().Check(config, target);

            Assert.IsEmpty(plan.Errors);
            Assert.AreEqual("Data/file.unknown", plan.Units.Single().Assets.Single().AssetId);
        }

        [Test]
        public void PlannedContentListsPathsKindsAndGroupSettingsWithoutBuilding()
        {
            AssetGroupConfig books = Group("Books");
            books.IsBuiltIn = true;
            books.Tags = new[] { "local" };
            Write("Books/a.txt");
            Group("Tables", BundlingMode.RawFile);
            Write("Tables/b.bin");
            ContentPlan plan = new ContentBuilder(releases).Check(config, target);
            books.Tags[0] = "edited";

            Assert.IsEmpty(plan.Errors);
            Assert.AreEqual(2, plan.Assets.Count);
            PlannedAsset book = plan.Assets.Single(asset => asset.AssetId == "Books/a.txt");
            Assert.AreEqual(root + "/Books/a.txt", book.Path);
            Assert.AreEqual(Blanketmen.Hypnos.Resource.ContentKind.Asset, book.Kind);
            Assert.IsTrue(book.IsBuiltIn);
            CollectionAssert.AreEqual(new[] { "local" }, book.Tags);
            PlannedAsset table = plan.Assets.Single(asset => asset.AssetId == "Tables/b.bin");
            Assert.AreEqual(Blanketmen.Hypnos.Resource.ContentKind.RawFile, table.Kind);
            Assert.IsFalse(table.IsBuiltIn);
            Assert.IsFalse(Directory.Exists(releases));
        }
    }
}
