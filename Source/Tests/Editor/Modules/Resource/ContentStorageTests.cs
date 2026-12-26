using System;
using System.IO;
using System.Collections;
using Cysharp.Threading.Tasks;
using UnityEngine.TestTools;
using Blanketmen.Hypnos.Resource;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.Editor.Resource
{
    [Category("Behavior")]
    public class ContentStorageTests
    {
        private string directory;
        private ContentStorage storage;

        [SetUp]
        public void SetUp()
        {
            directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
            storage = new ContentStorage(directory, new FileInstallerContent(Path.Combine(directory, "installer")));
        }

        [TearDown]
        public void TearDown()
        {
            Directory.Delete(directory, true);
        }

        [Test]
        public void OnlyTheCompleteVerifiedFileBecomesLocalAndAPartialSurvivesReopening()
        {
            byte[] data = { 1, 2, 3 };
            string hash = ContentHash.Compute(data);
            ContentFile file = new ContentFile(hash, data.Length, ContentFileKind.RawFile);
            using (Stream stream = storage.OpenPartial(hash, 0))
            {
                stream.WriteByte(1);
            }
            storage = new ContentStorage(directory, new FileInstallerContent(Path.Combine(directory, "installer")));
            Assert.AreEqual(1, storage.GetPartialLength(hash));
            Assert.IsFalse(storage.IsLocal(hash));
            Assert.AreEqual(ResourceFailureReason.FileDamaged, storage.CommitPartial(file));
            using (Stream stream = storage.OpenPartial(hash, 1))
            {
                stream.WriteByte(4);
                stream.WriteByte(5);
            }
            Assert.AreEqual(ResourceFailureReason.FileDamaged, storage.CommitPartial(file));
            Assert.IsFalse(storage.IsLocal(hash));
            using (Stream stream = storage.OpenPartial(hash, 0))
            {
                stream.Write(data, 0, data.Length);
            }
            Assert.AreEqual(ResourceFailureReason.None, storage.CommitPartial(file));
            Assert.IsTrue(storage.IsLocal(hash));
            Assert.AreEqual(0, storage.GetPartialLength(hash));
            CollectionAssert.AreEqual(data, File.ReadAllBytes(storage.GetLocation(hash)));
        }

        [UnityTest, Timeout(15000)]
        public IEnumerator DownloadedFileOverridesBuiltInContentAndReplacesDamagedFiles() => UniTask.ToCoroutine(async () =>
        {
            byte[] data = { 6, 8, 9 };
            string hash = ContentHash.Compute(data);
            ContentFile file = new ContentFile(hash, data.Length, ContentFileKind.RawFile);
            ContentManifest manifest = new ContentManifest(new[] { file }, new[] { new ManifestEntry("Data/f.bin", ContentKind.RawFile, hash) });
            string installer = Directory.CreateDirectory(Path.Combine(directory, "installer")).FullName;
            File.WriteAllBytes(Path.Combine(installer, InstallerLayout.ManifestName), manifest.Write());
            File.WriteAllBytes(Path.Combine(installer, InstallerLayout.FileListName), InstallerLayout.WriteFileList(new[] { hash }));
            string path = Path.Combine(installer, InstallerLayout.FileName(hash));
            File.WriteAllBytes(path, data);
            await storage.ReadInstallerAsync();
            Assert.AreEqual(path, storage.GetLocation(hash));
            Assert.AreEqual(path, (await storage.GetFilePathAsync(file)).Value);
            File.WriteAllBytes(path, new byte[] { 0 });
            Assert.IsFalse(await storage.VerifyAsync(file));
            storage.MarkDamaged(hash);
            Assert.IsFalse(storage.IsLocal(hash));

            using (Stream stream = storage.OpenPartial(hash, 0))
            {
                stream.Write(data, 0, data.Length);
            }
            Assert.AreEqual(ResourceFailureReason.None, storage.CommitPartial(file));
            storage = new ContentStorage(directory, new FileInstallerContent(installer));
            await storage.ReadInstallerAsync();
            string completed = storage.GetLocation(hash);
            Assert.AreNotEqual(path, completed);
            CollectionAssert.AreEqual(data, File.ReadAllBytes(completed));
            File.WriteAllBytes(completed, new byte[] { 8, 8, 9 });
            Assert.IsFalse(await storage.VerifyAsync(file));
            storage.MarkDamaged(hash);
            Assert.IsFalse(storage.IsLocal(hash));
            Assert.IsTrue(File.Exists(path));
        });

        [Test]
        public void OnlyValidatedManifestsCanBeSavedAndActivationReplacesThePreviousRecord()
        {
            ContentManifest first = new ContentManifest(Array.Empty<ContentFile>(), Array.Empty<ManifestEntry>());
            ContentFile file = new ContentFile(new string('e', 64), 8, ContentFileKind.RawFile);
            ContentManifest second = new ContentManifest(new[] { file }, Array.Empty<ManifestEntry>());
            Assert.AreEqual(ResourceFailureReason.ManifestNotFound, storage.ReadManifest(first.VersionId).Failure);
            Assert.AreEqual(ResourceFailureReason.None, storage.SaveManifest(first.VersionId, first.Write()));
            Assert.AreEqual(ResourceFailureReason.FileDamaged, storage.SaveManifest(first.VersionId, second.Write()));
            byte[] future = BitConverter.GetBytes(ContentManifest.FormatVersion + 1);
            string id = ContentHash.Compute(future);
            Assert.AreEqual(ResourceFailureReason.UnsupportedManifestFormat, storage.SaveManifest(id, future));
            Assert.AreEqual(ResourceFailureReason.ManifestNotFound, storage.ReadManifest(id).Failure);
            Assert.AreEqual(first.VersionId, storage.ReadManifest(first.VersionId).Value.VersionId);
            Assert.AreEqual(ResourceFailureReason.None, storage.WriteActivation(first.VersionId));
            Assert.AreEqual(first.VersionId, storage.ReadActivation());
            Assert.AreEqual(ResourceFailureReason.None, storage.SaveManifest(second.VersionId, second.Write()));
            Assert.AreEqual(ResourceFailureReason.None, storage.WriteActivation(second.VersionId));
            Assert.AreEqual(second.VersionId, storage.ReadActivation());
        }
    }
}
