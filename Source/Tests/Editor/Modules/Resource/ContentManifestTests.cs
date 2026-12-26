using System;
using System.Linq;
using System.Security.Cryptography;
using Blanketmen.Hypnos.Resource;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.Editor.Resource
{
    [Category("Behavior")]
    public class ContentManifestTests
    {
        [Test]
        public void ScenesRequireFullProjectPathsAndRawFilesCannotBeProtected()
        {
            string hash = new string('a', 64);
            ContentFile bundle = new ContentFile(hash, 5, ContentFileKind.Bundle, 10);
            ManifestEntry scene = new ManifestEntry("Scenes/Main.unity", ContentKind.Scene, hash, "Main.unity");
            Assert.Throws<ArgumentException>(() => new ContentManifest(new[] { bundle }, new[] { scene }));

            ContentFile raw = new ContentFile(hash, 5, ContentFileKind.RawFile, protectionId: "protected");
            Assert.Throws<ArgumentException>(() => new ContentManifest(new[] { raw }, Array.Empty<ManifestEntry>()));
        }

        [Test]
        public void ManifestRejectsUnsafeFileNamesAndUnresolvedDependencies()
        {
            string hash = new string('a', 64);
            ContentFile file = new ContentFile(hash, 3, ContentFileKind.Bundle, 34);
            ManifestEntry[] entries = Array.Empty<ManifestEntry>();
            byte[] bytes = new ContentManifest(new[] { file }, entries).Write();
            bytes[Array.IndexOf(bytes, (byte)'a')] = (byte)'/';
            Assert.AreEqual(ResourceFailureReason.FileDamaged, ContentManifest.Read(bytes).Failure);

            ContentFile missing = new ContentFile(hash, 3, ContentFileKind.Bundle, 34,
                dependencies: new[] { new string('b', 64) });
            Assert.Throws<ArgumentException>(() => new ContentManifest(new[] { missing }, entries));
        }

        [Test]
        public void UnsupportedVersionIsReportedBeforeReadingAnyBodyFields()
        {
            byte[] header = BitConverter.GetBytes(ContentManifest.FormatVersion + 1);
            Assert.AreEqual(ResourceFailureReason.UnsupportedManifestFormat, ContentManifest.Read(header).Failure);
        }

        [Test]
        public void BrokenDataInTheCurrentFormatIsReportedAsDamage()
        {
            ContentManifest empty = new ContentManifest(Array.Empty<ContentFile>(), Array.Empty<ManifestEntry>());
            byte[] bytes = empty.Write();
            Assert.AreEqual(ResourceFailureReason.FileDamaged, ContentManifest.Read(bytes.Take(2).ToArray()).Failure);
            Assert.AreEqual(ResourceFailureReason.FileDamaged, ContentManifest.Read(bytes.Take(bytes.Length - 1).ToArray()).Failure);
            Assert.AreEqual(ResourceFailureReason.FileDamaged, ContentManifest.Read(bytes.Concat(new byte[] { 1 }).ToArray()).Failure);
        }

        [Test]
        public void ManifestPreservesFileAndContentLookupsAndHasOneVersionRegardlessOfInputOrder()
        {
            string shared = new string('a', 64);
            string dependency = new string('b', 64);
            string bundle = new string('c', 64);
            string raw = new string('d', 64);
            ContentFile[] files =
            {
                new ContentFile(shared, 3, ContentFileKind.Bundle, 34),
                new ContentFile(dependency, 7, ContentFileKind.Bundle, 35, dependencies: new[] { shared }),
                new ContentFile(raw, 0, ContentFileKind.RawFile, tags: new[] { "common" }),
                new ContentFile(bundle, 3000000000L, ContentFileKind.Bundle, uint.MaxValue, "offset",
                    new[] { dependency, shared }, new[] { "common", "UI" })
            };
            ManifestEntry[] entries =
            {
                new ManifestEntry("Gui/登入.prefab", ContentKind.Asset, bundle, "login"),
                new ManifestEntry("Scenes/Main.unity", ContentKind.Scene, dependency, "Assets/Main.unity"),
                new ManifestEntry("Data/file.bin", ContentKind.RawFile, raw)
            };

            ContentManifest manifest = new ContentManifest(files, entries);
            byte[] bytes = manifest.Write();
            files[3] = new ContentFile(bundle, 3000000000L, ContentFileKind.Bundle, uint.MaxValue, "offset",
                new[] { shared, dependency }, new[] { "UI", "common" });
            CollectionAssert.AreEqual(bytes, new ContentManifest(files.Reverse(), entries.Reverse()).Write());
            using SHA256 sha = SHA256.Create();
            string expected = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
            Assert.AreEqual(expected, manifest.VersionId);

            ResourceResult<ContentManifest> result = ContentManifest.Read(bytes);
            Assert.IsTrue(result.IsSuccess);
            ContentManifest restored = result.Value;
            Assert.AreEqual(expected, restored.VersionId);
            Assert.IsFalse(restored.Entries.ContainsKey("gui/登入.prefab"));
            foreach (ManifestEntry entry in entries)
            {
                ManifestEntry found = restored.Entries[entry.AssetId];
                Assert.AreEqual(entry.Kind, found.Kind);
                Assert.AreEqual(entry.LoadName, found.LoadName);
                Assert.AreEqual(entry.FileHash, found.FileHash);
            }
            ContentFile file = restored.Files[bundle];
            Assert.AreEqual(3000000000L, file.Size);
            Assert.AreEqual(uint.MaxValue, file.Crc);
            Assert.AreEqual("offset", file.ProtectionId);
            CollectionAssert.AreEquivalent(new[] { shared, dependency }, file.Dependencies);
            CollectionAssert.AreEquivalent(new[] { raw, bundle }, restored.GetFilesByTag("common").Select(item => item.Hash));
            Assert.IsEmpty(restored.GetFilesByTag("ui"));
            Assert.AreEqual(ContentFileKind.RawFile, restored.Files[raw].Kind);
            Assert.IsNull(restored.Files[raw].Crc);
        }
    }
}
