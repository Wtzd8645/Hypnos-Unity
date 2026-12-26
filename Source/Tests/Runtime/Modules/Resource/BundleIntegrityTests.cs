using System;
using System.Collections;
using System.IO;
using Blanketmen.Hypnos.Resource;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.Resource
{
    [Category("Behavior")]
    [PrebuildSetup("Blanketmen.Hypnos.Tests.Editor.Resource.PlayModeContent")]
    [PostBuildCleanup("Blanketmen.Hypnos.Tests.Editor.Resource.PlayModeContent")]
    public class BundleIntegrityTests : LoadingFixture
    {
        private const string Protected = "Protected/item.prefab";

        private sealed class Header : IBundleProtection
        {
            private sealed class Retained : IDisposable
            {
                private readonly Header owner;
                private readonly AssetBundle bundle;

                public Retained(Header owner, AssetBundle bundle)
                {
                    this.owner = owner;
                    this.bundle = bundle;
                }

                public void Dispose()
                {
                    owner.wasReleasedBeforeUnload |= bundle != null;
                    owner.released++;
                    owner.onRelease?.Invoke();
                    if (owner.releaseError != null)
                    {
                        throw owner.releaseError;
                    }
                }
            }

            public Action onRelease;
            public Exception releaseError;
            public bool shouldReject;
            public bool wasReleasedBeforeUnload;
            public AssetBundle lastBundle;
            public int opened;
            public int released;
            public uint crc;

            public string Id => "header";
            public bool CanOpenPackagedFile => false;

            public async UniTask<OpenedBundle> OpenAsync(string location, uint crc)
            {
                this.crc = crc;
                if (shouldReject)
                {
                    return null;
                }
                AssetBundle bundle = await AssetBundle.LoadFromFileAsync(location, crc, 1);
                if (bundle == null)
                {
                    return null;
                }
                opened++;
                lastBundle = bundle;
                return new OpenedBundle(bundle, new Retained(this, bundle));
            }
        }

        [UnityTest, Timeout(15000)]
        public IEnumerator ANewRequestDuringFinalReleaseOpensOnlyAfterThePreviousBundleIsGone() => Run(async () =>
        {
            await manager.EndAsync();
            Header header = new Header();
            manager = new ResourceManager(new ResourceConfig(directory, protections: new[] { header }), storage);
            await manager.StartAsync();
            IAssetHandle<GameObject> first = (await manager.LoadAssetAsync<GameObject>(Protected)).Value;
            UniTask<ResourceResult<IAssetHandle<GameObject>>> next = default;
            header.onRelease = () =>
            {
                header.onRelease = null;
                next = manager.LoadAssetAsync<GameObject>(Protected);
            };
            first.Release();
            IAssetHandle<GameObject> second = (await next).Value;
            CheckReferences(second.Asset);
            second.Release();
            Assert.AreEqual(2, header.opened);
            Assert.AreEqual(2, header.released);
            Assert.IsFalse(header.wasReleasedBeforeUnload);
        });

        [UnityTest, Timeout(30000)]
        public IEnumerator DamagedBuiltInBundlesCanBeReplacedByDownloads() => Run(() => CheckDamageAsync(First, true));

        [UnityTest, Timeout(30000)]
        public IEnumerator DamagedDownloadsAreRejectedAndReplaced() => Run(() => CheckDamageAsync(First, false));

        private async UniTask CheckDamageAsync(string assetId, bool isBuiltIn)
        {
            if (!isBuiltIn)
            {
                File.WriteAllBytes(Path.Combine(installer, InstallerLayout.FileListName), Array.Empty<byte>());
            }
            await manager.StartAsync();
            string version = manager.CurrentVersionId;
            DownloadScope scope = new DownloadScope(new[] { assetId });
            string hash = storage.BuiltInManifest.Entries[assetId].FileHash;
            ContentFile file = storage.BuiltInManifest.Files[hash];
            if (!isBuiltIn)
            {
                Assert.IsTrue((await manager.DownloadAsync(version, scope)).IsSuccess);
            }
            IAssetHandle<GameObject> first = (await manager.LoadAssetAsync<GameObject>(assetId)).Value;
            CheckReferences(first.Asset);
            first.Release();
            AssetBundle[] baseline = GetOpenBundles();
            foreach (string damage in new[] { "truncate", "header", "data" })
            {
                if (isBuiltIn && damage != "truncate")
                {
                    await manager.EndAsync();
                    string original = Path.Combine(Output, "release", hash);
                    File.Copy(original, Path.Combine(installer, InstallerLayout.FileName(hash)), true);
                    string directoryForRepair = Path.Combine(directory, damage);
                    storage = new ContentStorage(directoryForRepair, new FileInstallerContent(installer));
                    manager = new ResourceManager(new ResourceConfig(directoryForRepair, source), storage);
                    await manager.StartAsync();
                }
                string path = storage.GetLocation(hash);
                byte[] bytes = File.ReadAllBytes(path);
                if (damage == "truncate")
                {
                    Array.Resize(ref bytes, bytes.Length / 2);
                }
                else if (damage == "header")
                {
                    bytes[assetId == Protected ? 1 : 0] ^= 1;
                }
                else
                {
                    // Unity may pad the end of a bundle, and damage to the padding leaves the content intact.
                    for (int index = bytes.Length - 32; index < bytes.Length; index++)
                    {
                        bytes[index] ^= 0xFF;
                    }
                }
                File.WriteAllBytes(path, bytes);
                int calls = source.calls.Count;
                bool previous = LogAssert.ignoreFailingMessages;
                try
                {
                    // Unity emits platform-specific errors for intentionally invalid bundle data.
                    LogAssert.ignoreFailingMessages = true;
                    Assert.AreEqual(ResourceFailureReason.FileDamaged, (await manager.LoadAssetAsync<GameObject>(assetId)).Failure, damage);
                }
                finally
                {
                    LogAssert.ignoreFailingMessages = previous;
                }
                Assert.AreEqual(ResourceFailureReason.NotDownloaded, (await manager.LoadAssetAsync<GameObject>(assetId)).Failure);
                Assert.AreEqual(calls, source.calls.Count);
                Assert.AreEqual(file.Size, manager.GetRequiredBytes(version, scope).Value);
                CollectionAssert.AreEquivalent(baseline, GetOpenBundles());
                Assert.IsTrue((await manager.DownloadAsync(version, scope)).IsSuccess);
                IAssetHandle<GameObject> repaired = (await manager.LoadAssetAsync<GameObject>(assetId)).Value;
                CheckReferences(repaired.Asset);
                repaired.Release();
            }
        }

        [UnityTest, Timeout(30000)]
        public IEnumerator ProtectedBundlesUseTheManifestCrcAndReleaseRetainedResourcesAfterUnload() => Run(async () =>
        {
            await manager.EndAsync();
            Header header = new Header();
            manager = new ResourceManager(new ResourceConfig(directory, source, protections: new[] { header }), storage);
            await CheckDamageAsync(Protected, false);
            string hash = storage.BuiltInManifest.Entries[Protected].FileHash;
            Assert.AreEqual(storage.BuiltInManifest.Files[hash].Crc, header.crc);
            Assert.AreEqual(header.opened, header.released);
            Assert.IsFalse(header.wasReleasedBeforeUnload);
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator MissingProtectionAndFailedOpenOfIntactBytesNameTheInputsAndKeepTheFile() => Run(async () =>
        {
            await manager.StartAsync();
            string hash = storage.BuiltInManifest.Entries[Protected].FileHash;
            Exception missing = await OpenFailureAsync();
            StringAssert.Contains("header", missing.Message);
            StringAssert.Contains(Protected, missing.Message);
            await manager.EndAsync();

            Header header = new Header { shouldReject = true };
            manager = new ResourceManager(new ResourceConfig(directory, protections: new[] { header }), storage);
            await manager.StartAsync();
            Exception unexpected = await OpenFailureAsync();
            StringAssert.Contains(hash, unexpected.Message);
            StringAssert.Contains(Protected, unexpected.Message);
            header.shouldReject = false;
            CheckReferences((await manager.LoadAssetAsync<GameObject>(Protected)).Value.Asset);
        });

        private async UniTask<Exception> OpenFailureAsync()
        {
            try
            {
                await manager.LoadAssetAsync<GameObject>(Protected);
            }
            catch (InvalidOperationException error)
            {
                return error;
            }
            throw new AssertionException("Expected an open failure.");
        }

        [UnityTest, Timeout(15000)]
        public IEnumerator ShutdownReleasesProtectionWhenUnityHasAlreadyDestroyedTheBundle() => UniTask.ToCoroutine(async () =>
        {
            await manager.EndAsync();
            Header header = new Header();
            manager = new ResourceManager(new ResourceConfig(directory, protections: new[] { header }), storage);
            AssetBundle[] baseline = GetOpenBundles();
            UniTask<ResourceResult<IAssetHandle<GameObject>>> pending = default;
            try
            {
                await manager.StartAsync();
                CheckReferences((await manager.LoadAssetAsync<GameObject>(Protected)).Value.Asset);
                pending = manager.LoadAssetAsync<GameObject>(Second);
                Assert.AreEqual(UniTaskStatus.Pending, pending.Status);
                header.lastBundle.Unload(true);
                Assert.IsTrue(header.lastBundle == null);
            }
            finally
            {
                await manager.EndAsync();
            }
            Assert.AreEqual(ResourceFailureReason.Canceled, (await pending).Failure);
            Assert.AreEqual(1, header.released);
            CollectionAssert.AreEquivalent(baseline, GetOpenBundles());
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator ReleaseFailureDoesNotPreventShutdownOfOtherBundlesOrScenes() => UniTask.ToCoroutine(async () =>
        {
            await manager.EndAsync();
            Header header = new Header();
            manager = new ResourceManager(new ResourceConfig(directory, protections: new[] { header }), storage);
            AssetBundle[] baseline = GetOpenBundles();
            UnityEngine.SceneManagement.Scene instance = default;
            AggregateException failure = null;
            try
            {
                await manager.StartAsync();
                CheckReferences((await manager.LoadAssetAsync<GameObject>(Protected)).Value.Asset);
                CheckReferences((await manager.LoadAssetAsync<GameObject>(Second)).Value.Asset);
                instance = (await manager.LoadSceneAsync(Map)).Value.Scene;
                header.releaseError = new IOException("Release failed.");
            }
            finally
            {
                try
                {
                    await manager.EndAsync();
                }
                catch (AggregateException error)
                {
                    failure = error;
                }
            }
            Assert.IsNotNull(failure);
            CollectionAssert.Contains(failure.Flatten().InnerExceptions, header.releaseError);
            Assert.IsFalse(instance.isLoaded);
            CollectionAssert.AreEquivalent(baseline, GetOpenBundles());
        });
    }
}
