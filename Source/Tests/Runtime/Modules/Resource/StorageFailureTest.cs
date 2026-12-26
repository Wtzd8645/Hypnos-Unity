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
    public class StorageFailureTest : UpdateTestBase
    {
        private ResourceModule CreatePackagedModule(byte[] data, ControlledFiles files)
        {
            ContentManifest manifest = RawManifest(data);
            string hash = ContentHash.Compute(data);
            string installer = Directory.CreateDirectory(Path.Combine(directory, "installer")).FullName;
            File.WriteAllBytes(Path.Combine(installer, InstallerLayout.ManifestName), manifest.Write());
            File.WriteAllBytes(Path.Combine(installer, InstallerLayout.FileListName), InstallerLayout.WriteFileList(new[] { hash }));
            File.WriteAllBytes(Path.Combine(installer, InstallerLayout.FileName(hash)), data);
            storage = new ContentStorage(directory, new PackagedInstallerContent(new Uri(installer).AbsoluteUri), files);
            return new ResourceModule(new ResourceOptions(directory), storage);
        }

        [UnityTest, Timeout(15000)]
        public IEnumerator PackagedRawFileCanBeCopiedAfterFreeingSpaceWithoutChangingTheActiveVersion() => UniTask.ToCoroutine(async () =>
        {
            byte[] data = { 7, 8, 9 };
            string version = RawManifest(data).VersionId;
            ControlledFiles files = new ControlledFiles
            {
                writeError = new IOException("Write failed", 28),
                closeError = new IOException("Close failed", 28)
            };
            ResourceModule module = CreatePackagedModule(data, files);
            try
            {
                Assert.IsTrue((await module.StartAsync()).IsSuccess);
                Assert.AreEqual(ResourceFailure.InsufficientSpace, (await module.LoadRawFileAsync(AssetId)).Failure);
                Assert.AreEqual(version, module.CurrentVersionId);

                files.writeError = null;
                files.closeError = null;
                ResourceResult<IRawFileHandle> loaded = await module.LoadRawFileAsync(AssetId);
                Assert.IsTrue(loaded.IsSuccess);
                CollectionAssert.AreEqual(data, File.ReadAllBytes(loaded.Value.Path));
                loaded.Value.Release();
                Assert.AreEqual(version, module.CurrentVersionId);
            }
            finally
            {
                await module.EndAsync();
            }
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator ClosingTheCopyOnAFullDiskDoesNotMaskAnotherWriteError() => UniTask.ToCoroutine(async () =>
        {
            byte[] data = { 3, 5 };
            ControlledFiles files = new ControlledFiles
            {
                writeError = new IOException("Unexpected write failure"),
                closeError = new IOException("Disk full", 112)
            };
            ResourceModule module = CreatePackagedModule(data, files);
            try
            {
                await module.StartAsync();
                Exception failure = await CaptureAsync(module.LoadRawFileAsync(AssetId));
                StringAssert.Contains(ContentHash.Compute(data), failure.Message);
                CollectionAssert.AreEquivalent(new[] { files.writeError, files.closeError },
                    ((AggregateException)failure.InnerException).Flatten().InnerExceptions);
            }
            finally
            {
                await module.EndAsync();
            }
        });

        [UnityTest, Timeout(10000)]
        public IEnumerator ActivationPreservesBothWriteAndCloseErrorsWhenOnlyOneIsDiskFull() => UniTask.ToCoroutine(async () =>
        {
            string original = Save(RawManifest(1));
            string target = Save(RawManifest(2));
            storage.WriteActivation(original);
            ControlledFiles files = new ControlledFiles
            {
                writeError = new IOException("Disk full", 112),
                closeError = new IOException("Unexpected close failure")
            };
            storage = OpenStorage(files);
            ResourceModule module = new ResourceModule(new ResourceOptions(directory), storage);
            try
            {
                await module.StartAsync();
                Exception failure = await CaptureAsync(module.ActivateAsync(target));
                StringAssert.Contains(target, failure.Message);
                Assert.IsInstanceOf<AggregateException>(failure);
                CollectionAssert.AreEquivalent(new[] { files.writeError, files.closeError },
                    ((AggregateException)failure).Flatten().InnerExceptions);
                Assert.AreEqual(original, storage.ReadActivation());
                Assert.AreEqual(original, module.CurrentVersionId);
            }
            finally
            {
                await module.EndAsync();
            }
        });
    }
}
