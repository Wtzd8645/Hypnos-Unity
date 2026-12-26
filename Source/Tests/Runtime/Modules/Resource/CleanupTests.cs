using System;
using System.Collections;
using System.IO;
using System.Linq;
using Blanketmen.Hypnos.Resource;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.Resource
{
    [Category("DeliveryAcceptance")]
    public class CleanupTests : UpdateFixture
    {
        [UnityTest, Timeout(10000)]
        public IEnumerator CleanupProtectsCurrentAndRunningFilesAndRetriesFailuresOnTheNextSwitch() => UniTask.ToCoroutine(async () =>
        {
            ContentFile Seed(byte value)
            {
                ContentFile file = RawManifest(value).Files.Values.Single();
                using (Stream stream = storage.OpenPartial(file.Hash, 0))
                {
                    stream.WriteByte(value);
                }
                Assert.AreEqual(ResourceFailureReason.None, storage.CommitPartial(file));
                return file;
            }

            ContentFile old = Seed(0);
            ContentFile locked = Seed(1);
            ContentFile current = Seed(2);
            ContentFile finished = Seed(3);
            ContentFile downloading = RawManifest(4, 5).Files.Values.Single();
            string previous = Save(RawManifest(0));
            storage.WriteActivation(previous);
            string target = Save(RawManifest(2));
            string active = Save(new ContentManifest(new[] { finished, downloading }, new[]
            {
                new ManifestEntry("Data/one.bin", ContentKind.RawFile, finished.Hash),
                new ManifestEntry("Data/two.bin", ContentKind.RawFile, downloading.Hash)
            }));
            UniTaskCompletionSource release = new UniTaskCompletionSource();
            source.respond = async (name, offset, receiver, token) =>
            {
                receiver.Begin(0);
                receiver.Write(new byte[] { 4 }, 0, 1);
                await release.Task;
                receiver.Write(new byte[] { 5 }, 0, 1);
                return ContentSourceResult.Completed;
            };
            ResourceManager manager = new ResourceManager(new ResourceConfig(directory, source), storage);
            await manager.StartAsync();
            DownloadScope scope = new DownloadScope(new[] { "Data/one.bin", "Data/two.bin" });
            UniTask<ResourceResult> running = manager.DownloadAsync(active, scope);
            string path = storage.GetLocation(locked.Hash);
            bool isWindows = Path.DirectorySeparatorChar == '\\';
            try
            {
                await UniTask.WaitUntil(() => storage.GetPartialLength(downloading.Hash) > 0);
                if (isWindows)
                {
                    File.SetAttributes(path, FileAttributes.ReadOnly);
                }
                ActivationResult result = await manager.ActivateAsync(target);
                Assert.IsTrue(result.IsSuccess);
                Assert.AreEqual(target, manager.CurrentVersionId);
                Assert.IsFalse(storage.IsLocal(old.Hash));
                Assert.AreEqual(ResourceFailureReason.ManifestNotFound, storage.ReadManifest(previous).Failure);
                Assert.IsTrue(storage.IsLocal(current.Hash));
                Assert.IsTrue(storage.IsLocal(finished.Hash));
                Assert.IsTrue(storage.ReadManifest(active).IsSuccess);
                Assert.AreEqual(1, storage.GetPartialLength(downloading.Hash));
                if (isWindows)
                {
                    Assert.IsNotNull(result.CleanupFailure);
                    Assert.IsTrue(File.Exists(path));
                }
            }
            finally
            {
                if (File.Exists(path))
                {
                    File.SetAttributes(path, FileAttributes.Normal);
                }
                release.TrySetResult();
                Assert.IsTrue((await running).IsSuccess);
            }
            ActivationResult next = await manager.ActivateAsync(Save(RawManifest(6)));
            Assert.IsTrue(next.IsSuccess);
            Assert.IsNull(next.CleanupFailure);
            Assert.AreEqual(ResourceFailureReason.ManifestNotFound, manager.GetRequiredBytes(active, scope).Failure);
            Assert.IsFalse(File.Exists(path));
            Assert.IsFalse(storage.IsLocal(finished.Hash));
            Assert.IsFalse(storage.IsLocal(downloading.Hash));
        });
    }
}
