using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading;
using Blanketmen.Hypnos.Resource;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.Resource
{
    [Category("Behavior")]
    [PrebuildSetup("Blanketmen.Hypnos.Tests.Editor.Resource.PlayModeContent")]
    [PostBuildCleanup("Blanketmen.Hypnos.Tests.Editor.Resource.PlayModeContent")]
    public class ContentLoadingTests : LoadingFixture
    {
        [UnityTest, Timeout(15000)]
        public IEnumerator EndingDuringInstallerStartupCancelsTheStartAndItsWaiters() => Run(async () =>
        {
            await manager.EndAsync();
            storage = new ContentStorage(directory, new PackagedInstallerContent(new Uri(installer).AbsoluteUri));
            manager = new ResourceManager(new ResourceConfig(directory, source), storage);
            UniTask<ResourceResult> starting = manager.StartAsync();
            Assert.AreEqual(UniTaskStatus.Pending, starting.Status);
            UniTask<ResourceResult<IRawFileHandle>> pending = manager.LoadRawFileAsync(AssetId);
            UniTask<ActivationResult> activation = manager.ActivateAsync(Save(RawManifest(5)));
            await manager.EndAsync();
            Assert.AreEqual(UniTaskStatus.Succeeded, pending.Status);
            Assert.AreEqual(UniTaskStatus.Succeeded, activation.Status);
            Assert.AreEqual(ResourceFailureReason.Canceled, (await starting).Failure);
            Assert.AreEqual(ResourceFailureReason.Canceled, (await pending).Failure);
            Assert.AreEqual(ResourceFailureReason.Canceled, (await activation).Failure);
            Assert.IsNull(storage.ReadActivation());
            Assert.IsEmpty(source.calls);
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator RawFilesRequestedBeforeStartupHaveIndependentReadableHandles() => Run(async () =>
        {
            UniTask<ResourceResult<IRawFileHandle>> pending = manager.LoadRawFileAsync(AssetId);
            Assert.AreEqual(UniTaskStatus.Pending, pending.Status);
            Assert.IsTrue((await manager.StartAsync()).IsSuccess);
            IRawFileHandle first = (await pending).Value;
            IRawFileHandle second = (await manager.LoadRawFileAsync(AssetId)).Value;
            Assert.AreNotSame(first, second);
            first.Release();
            first.Release();
            Assert.Throws<ObjectDisposedException>(() => _ = first.Path);
            Assert.AreEqual(new string('x', 180003), File.ReadAllText(second.Path));
            second.Release();
            Assert.IsEmpty(source.calls);
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator ConcurrentPrefabsKeepSharedReferencesUntilEachLastReleaseAndCanReload() => Run(async () =>
        {
            await manager.StartAsync();
            AssetBundle[] baseline = GetOpenBundles();
            UniTask<ResourceResult<IAssetHandle<GameObject>>> one = manager.LoadAssetAsync<GameObject>(First);
            UniTask<ResourceResult<IAssetHandle<GameObject>>> two = manager.LoadAssetAsync<GameObject>(First);
            UniTask<ResourceResult<IAssetHandle<GameObject>>> other = manager.LoadAssetAsync<GameObject>(Second);
            IAssetHandle<GameObject> a = (await one).Value;
            IAssetHandle<GameObject> b = (await two).Value;
            IAssetHandle<GameObject> c = (await other).Value;
            Assert.AreNotSame(a, b);
            Assert.AreSame(a.Asset, b.Asset);
            CheckReferences(a.Asset);
            a.Release();
            a.Release();
            Assert.Throws<ObjectDisposedException>(() => _ = a.Asset);
            CheckReferences(b.Asset);
            b.Release();
            CheckReferences(c.Asset);
            c.Release();
            await UniTask.WaitUntil(() => !GetOpenBundles().Except(baseline).Any());
            IAssetHandle<GameObject> again = (await manager.LoadAssetAsync<GameObject>(First)).Value;
            CheckReferences(again.Asset);
            again.Release();
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator CancelingWaitersDoesNotPreventAnotherRequestFromLoadingTheSamePrefab() => Run(async () =>
        {
            await manager.StartAsync();
            AssetBundle[] baseline = GetOpenBundles();
            using CancellationTokenSource first = new CancellationTokenSource();
            using CancellationTokenSource last = new CancellationTokenSource();
            UniTask<ResourceResult<IAssetHandle<GameObject>>> one = manager.LoadAssetAsync<GameObject>(First, first.Token);
            UniTask<ResourceResult<IAssetHandle<GameObject>>> two = manager.LoadAssetAsync<GameObject>(First, last.Token);
            first.Cancel();
            last.Cancel();
            using CancellationTokenSource third = new CancellationTokenSource();
            UniTask<ResourceResult<IAssetHandle<GameObject>>> canceled = manager.LoadAssetAsync<GameObject>(First, third.Token);
            UniTask<ResourceResult<IAssetHandle<GameObject>>> kept = manager.LoadAssetAsync<GameObject>(First);
            third.Cancel();
            Assert.AreEqual(ResourceFailureReason.Canceled, (await one).Failure);
            Assert.AreEqual(ResourceFailureReason.Canceled, (await two).Failure);
            ResourceResult<IAssetHandle<GameObject>> result = await canceled;
            Assert.AreEqual(ResourceFailureReason.Canceled, result.Failure);
            Assert.IsNull(result.Value);
            IAssetHandle<GameObject> handle = (await kept).Value;
            CheckReferences(handle.Asset);
            handle.Release();
            await UniTask.WaitUntil(() => !GetOpenBundles().Except(baseline).Any());
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator UnknownIdsAndWrongKindsOrTypesFailWithoutAffectingOtherLoads() => Run(async () =>
        {
            await manager.StartAsync();
            UniTask<ResourceResult<IAssetHandle<GameObject>>> pending = manager.LoadAssetAsync<GameObject>(First);
            Assert.AreEqual(ResourceFailureReason.ContentNotFound, (await manager.LoadAssetAsync<GameObject>("first/item.prefab")).Failure);
            Assert.AreEqual(ResourceFailureReason.ContentNotFound, (await manager.LoadSceneAsync("Levels/missing.unity")).Failure);
            Assert.AreEqual(ResourceFailureReason.TypeMismatch, (await manager.LoadAssetAsync<GameObject>(Map)).Failure);
            Assert.AreEqual(ResourceFailureReason.TypeMismatch, (await manager.LoadAssetAsync<TextAsset>(AssetId)).Failure);
            Assert.AreEqual(ResourceFailureReason.TypeMismatch, (await manager.LoadSceneAsync(First)).Failure);
            Assert.AreEqual(ResourceFailureReason.TypeMismatch, (await manager.LoadRawFileAsync(First)).Failure);
            Assert.AreEqual(ResourceFailureReason.TypeMismatch, (await manager.LoadAssetAsync<Material>(First)).Failure);
            Assert.AreEqual(ResourceFailureReason.TypeMismatch, (await manager.LoadAssetAsync<MeshRenderer>(First)).Failure);
            ResourceResult<IAssetHandle<UnityEngine.Object>> prefab = await manager.LoadAssetAsync<UnityEngine.Object>(First);
            Assert.AreEqual(ResourceFailureReason.None, prefab.Failure);
            Assert.IsInstanceOf<GameObject>(prefab.Value.Asset);
            prefab.Value.Release();
            CheckReferences((await pending).Value.Asset);
            Assert.IsEmpty(source.calls);
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator MissingDependencyPreventsOpeningAnyBundleOrRequestingADownload() => Run(async () =>
        {
            ContentManifest manifest = ContentManifest.Read(File.ReadAllBytes(Path.Combine(installer, InstallerLayout.ManifestName))).Value;
            string missing = manifest.Files[manifest.Entries[First].FileHash].Dependencies.First();
            File.WriteAllBytes(Path.Combine(installer, InstallerLayout.FileListName),
                InstallerLayout.WriteFileList(manifest.Files.Keys.Where(hash => hash != missing)));
            await manager.StartAsync();
            AssetBundle[] baseline = GetOpenBundles();
            Assert.AreEqual(ResourceFailureReason.NotDownloaded, (await manager.LoadAssetAsync<GameObject>(First)).Failure);
            Assert.IsEmpty(source.calls);
            CollectionAssert.AreEquivalent(baseline, GetOpenBundles());
            Assert.IsTrue((await manager.DownloadAsync(manager.CurrentVersionId, new DownloadScope(new[] { First }))).IsSuccess);
            Assert.AreEqual(missing, source.calls.Single().name);
            CheckReferences((await manager.LoadAssetAsync<GameObject>(First)).Value.Asset);
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator CancelingEveryWaiterUnloadsWithoutAnEndOrAnotherLoad() => Run(async () =>
        {
            await manager.StartAsync();
            AssetBundle[] baseline = GetOpenBundles();
            using CancellationTokenSource cancel = new CancellationTokenSource();
            UniTask<ResourceResult<IAssetHandle<GameObject>>> a = manager.LoadAssetAsync<GameObject>(First, cancel.Token);
            UniTask<ResourceResult<IAssetHandle<GameObject>>> b = manager.LoadAssetAsync<GameObject>(First, cancel.Token);
            cancel.Cancel();
            Assert.AreEqual(ResourceFailureReason.Canceled, (await a).Failure);
            Assert.AreEqual(ResourceFailureReason.Canceled, (await b).Failure);
            string next = Save(RawManifest(1));
            ActivationResult result;
            do
            {
                await UniTask.Yield();
                result = await manager.ActivateAsync(next);
            } while (result.Failure == ResourceFailureReason.ContentHeld);
            Assert.IsTrue(result.IsSuccess);
            CollectionAssert.AreEquivalent(baseline, GetOpenBundles());
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator EndingWaitsForTheSourceAndUnityAndAllowsReopeningTheDirectory() => Run(async () =>
        {
            AssetBundle[] baseline = GetOpenBundles();
            await manager.StartAsync();
            IRawFileHandle raw = (await manager.LoadRawFileAsync(AssetId)).Value;
            IAssetHandle<GameObject> asset = (await manager.LoadAssetAsync<GameObject>(First)).Value;
            UniTaskCompletionSource exit = new UniTaskCompletionSource();
            bool hasCanceled = false;
            source.respond = async (hash, offset, receiver, token) =>
            {
                await UniTask.WaitUntil(() => token.IsCancellationRequested);
                hasCanceled = true;
                await exit.Task;
                return ContentSourceResult.TemporaryFailure;
            };
            string version = Save(RawManifest(5, 4, 3));
            UniTask<ResourceResult> download = manager.DownloadAsync(version, SingleFile);
            await UniTask.WaitUntil(() => source.calls.Count > 0);
            ISceneHandle scene = (await manager.LoadSceneAsync(Map)).Value;
            Scene instance = scene.Scene;
            CheckReferences(asset.Asset);
            UniTask<ResourceResult<IAssetHandle<GameObject>>> pending = manager.LoadAssetAsync<GameObject>(Second);
            Assert.AreEqual(UniTaskStatus.Pending, pending.Status);
            UniTask ending = manager.EndAsync();
            UniTask repeated = manager.EndAsync();
            try
            {
                await UniTask.WaitUntil(() => hasCanceled);
                Assert.AreEqual(UniTaskStatus.Pending, repeated.Status);
                Assert.AreEqual(ResourceFailureReason.Canceled, (await pending).Failure);
            }
            finally
            {
                exit.TrySetResult();
            }
            await ending;
            await repeated;
            await manager.EndAsync();
            Assert.AreEqual(ResourceFailureReason.Canceled, (await download).Failure);
            Assert.IsFalse(instance.isLoaded);
            Assert.Throws<ObjectDisposedException>(() => _ = raw.Path);
            Assert.Throws<ObjectDisposedException>(() => _ = asset.Asset);
            Assert.Throws<ObjectDisposedException>(() => manager.LoadRawFileAsync(AssetId));
            Assert.Throws<ObjectDisposedException>(() => manager.StartAsync());
            Assert.Throws<ObjectDisposedException>(() => manager.GetRequiredBytes(version, SingleFile));
            CollectionAssert.AreEquivalent(baseline, GetOpenBundles());
            manager = new ResourceManager(new ResourceConfig(directory), new ContentStorage(directory, new FileInstallerContent(installer)));
            Assert.IsTrue((await manager.StartAsync()).IsSuccess);
            CheckReferences((await manager.LoadAssetAsync<GameObject>(First)).Value.Asset);
            await manager.EndAsync();
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator ShutdownWaitsForSourceExitBeforeUnloadingHeldContent() => Run(async () =>
        {
            await manager.StartAsync();
            IAssetHandle<GameObject> asset = (await manager.LoadAssetAsync<GameObject>(First)).Value;
            string version = Save(RawManifest(3));
            UniTaskCompletionSource exit = new UniTaskCompletionSource();
            source.respond = async (hash, offset, receiver, token) =>
            {
                await exit.Task;
                return ContentSourceResult.TemporaryFailure;
            };
            UniTask<ResourceResult> pending = manager.DownloadAsync(version, SingleFile);
            await UniTask.WaitUntil(() => source.calls.Count > 0);
            UniTask ending = manager.EndAsync();
            try
            {
                CheckReferences(asset.Asset);
            }
            finally
            {
                exit.TrySetResult();
            }
            await ending;
            Assert.AreEqual(UniTaskStatus.Succeeded, pending.Status, "The download must report before shutdown completes.");
            Assert.AreEqual(ResourceFailureReason.Canceled, (await pending).Failure);
        });
    }
}
