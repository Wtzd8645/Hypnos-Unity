using System;
using System.Collections;
using System.IO;
using Blanketmen.Hypnos.Resource;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.Resource
{
    [Category("Behavior")]
    public class PackagedContentTests
    {
        [UnityTest, Timeout(15000)]
        public IEnumerator PackagedRawFilesAreVerifiedAndCopiedOnceBeforeProvidingAReadablePath() => UniTask.ToCoroutine(async () =>
        {
            string directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                string installer = Directory.CreateDirectory(Path.Combine(directory, "installer")).FullName;
                byte[] data = new byte[150000];
                data[data.Length - 1] = 7;
                string hash = ContentHash.Compute(data);
                ContentFile file = new ContentFile(hash, data.Length, ContentFileKind.RawFile);
                ContentManifest manifest = new ContentManifest(new[] { file }, new[] { new ManifestEntry("Data/a.bin", ContentKind.RawFile, hash) });
                File.WriteAllBytes(Path.Combine(installer, InstallerLayout.ManifestName), manifest.Write());
                File.WriteAllBytes(Path.Combine(installer, InstallerLayout.FileListName), InstallerLayout.WriteFileList(new[] { hash }));
                string path = Path.Combine(installer, InstallerLayout.FileName(hash));
                File.WriteAllBytes(path, data);
                string location = new Uri(installer).AbsoluteUri;
                ContentStorage storage = new ContentStorage(directory, new PackagedInstallerContent(location));
                await storage.ReadInstallerAsync();
                Assert.AreEqual(new Uri(path).AbsoluteUri, storage.GetLocation(hash));
                Assert.IsTrue(await storage.VerifyAsync(file));
                ResourceResult<string> result = await storage.GetFilePathAsync(file);
                Assert.IsTrue(result.IsSuccess);
                File.Delete(path);
                CollectionAssert.AreEqual(data, File.ReadAllBytes(result.Value));
                Assert.AreEqual(result.Value, (await storage.GetFilePathAsync(file)).Value);
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator StartupRestoresOnlyRepairedPackagedFilesWithoutASource() => UniTask.ToCoroutine(async () =>
        {
            string directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                byte[] data = { 7, 3 };
                string hash = ContentHash.Compute(data);
                ContentFile file = new ContentFile(hash, data.Length, ContentFileKind.RawFile);
                ContentManifest manifest = new ContentManifest(new[] { file }, new[] { new ManifestEntry("Data/a.bin", ContentKind.RawFile, hash) });
                File.WriteAllBytes(Path.Combine(directory, InstallerLayout.ManifestName), manifest.Write());
                File.WriteAllBytes(Path.Combine(directory, InstallerLayout.FileListName), InstallerLayout.WriteFileList(new[] { hash }));
                string path = Path.Combine(directory, InstallerLayout.FileName(hash));
                File.WriteAllBytes(path, new byte[] { 0, 0 });
                PackagedInstallerContent installer = new PackagedInstallerContent(new Uri(directory).AbsoluteUri);
                ContentStorage storage = new ContentStorage(directory, installer);
                await storage.ReadInstallerAsync();
                Assert.AreEqual(ResourceFailureReason.FileDamaged, (await storage.GetFilePathAsync(file)).Failure);
                ContentStorage damaged = new ContentStorage(directory, installer);
                await damaged.ReadInstallerAsync();
                Assert.IsFalse(damaged.IsLocal(hash));

                File.WriteAllBytes(path, data);
                ContentStorage repaired = new ContentStorage(directory, installer);
                ResourceManager manager = new ResourceManager(new ResourceConfig(directory), repaired);
                Assert.IsTrue((await manager.StartAsync()).IsSuccess);
                try
                {
                    Assert.IsTrue(repaired.IsLocal(hash));
                    IRawFileHandle handle = (await manager.LoadRawFileAsync("Data/a.bin")).Value;
                    CollectionAssert.AreEqual(data, File.ReadAllBytes(handle.Path));
                    handle.Release();
                }
                finally
                {
                    await manager.EndAsync();
                }
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator MissingPackagedManifestAllowsStartupWithoutACurrentVersion() => UniTask.ToCoroutine(async () =>
        {
            string directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                ContentStorage storage = new ContentStorage(directory, new PackagedInstallerContent(new Uri(directory).AbsoluteUri));
                ResourceManager manager = new ResourceManager(new ResourceConfig(directory), storage);
                Assert.IsTrue((await manager.StartAsync()).IsSuccess);
                Assert.IsNull(manager.CurrentVersionId);
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        });
    }
}
