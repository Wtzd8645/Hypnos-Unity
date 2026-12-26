using System;
using System.Collections;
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
    public class SceneLoadingTests : LoadingFixture
    {
        [UnityTest, Timeout(15000)]
        public IEnumerator AdditiveInstancesReleaseIndependentlyAndRemainHeldUntilUnloadCompletes() => Run(async () =>
        {
            await manager.StartAsync();
            Scene active = SceneManager.GetActiveScene();
            int original = SceneManager.sceneCount;
            AssetBundle[] baseline = GetOpenBundles();
            UniTask<ResourceResult<ISceneHandle>> first = manager.LoadSceneAsync(Map);
            UniTask<ResourceResult<ISceneHandle>> second = manager.LoadSceneAsync(Map);
            ISceneHandle a = (await first).Value;
            ISceneHandle b = (await second).Value;
            Scene one = a.Scene;
            Scene two = b.Scene;
            Assert.AreEqual(original + 2, SceneManager.sceneCount);
            Assert.AreNotEqual(one, two);
            Assert.IsTrue(one.isLoaded && two.isLoaded);
            Assert.AreEqual(active, SceneManager.GetActiveScene());
            await SceneManager.UnloadSceneAsync(two);
            await b.ReleaseAsync();
            Assert.IsTrue(one.isLoaded);
            string target = Save(RawManifest(4));
            UniTask unloading = a.ReleaseAsync();
            UniTask repeated = a.ReleaseAsync();
            Assert.Throws<ObjectDisposedException>(() => _ = a.Scene);
            Assert.AreEqual(UniTaskStatus.Pending, repeated.Status);
            CollectionAssert.AreEqual(new[] { Map }, (await manager.ActivateAsync(target)).HeldAssetIds);
            Assert.IsTrue(GetOpenBundles().Except(baseline).Any(bundle => bundle.isStreamedSceneAssetBundle));
            await unloading;
            await repeated;
            await a.ReleaseAsync();
            Assert.IsFalse(one.isLoaded);
            Assert.AreEqual(original, SceneManager.sceneCount);
            Assert.AreEqual(active, SceneManager.GetActiveScene());
            Assert.IsTrue((await manager.ActivateAsync(target)).IsSuccess);
            CollectionAssert.AreEquivalent(baseline, GetOpenBundles());
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator CanceledAndHeldScenesAreGoneWhenTheModuleEnds() => Run(async () =>
        {
            await manager.StartAsync();
            int original = SceneManager.sceneCount;
            Scene active = SceneManager.GetActiveScene();
            AssetBundle[] baseline = GetOpenBundles();
            ISceneHandle held = (await manager.LoadSceneAsync(Map)).Value;
            using CancellationTokenSource cancel = new CancellationTokenSource();
            UniTask<ResourceResult<ISceneHandle>> pending = manager.LoadSceneAsync(Map, cancel.Token);
            Assert.AreEqual(UniTaskStatus.Pending, pending.Status);
            cancel.Cancel();
            ResourceResult<ISceneHandle> result = await pending;
            Assert.AreEqual(ResourceFailureReason.Canceled, result.Failure);
            Assert.IsNull(result.Value);
            Assert.IsTrue(held.Scene.isLoaded);
            await manager.EndAsync();
            Assert.Throws<ObjectDisposedException>(() => _ = held.Scene);
            await held.ReleaseAsync();
            Assert.AreEqual(original, SceneManager.sceneCount);
            Assert.AreEqual(active, SceneManager.GetActiveScene());
            CollectionAssert.AreEquivalent(baseline, GetOpenBundles());
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator CancellationDuringSceneActivationUnloadsTheInstanceBeforeChangingVersions() => Run(async () =>
        {
            await manager.StartAsync();
            Scene active = SceneManager.GetActiveScene();
            int original = SceneManager.sceneCount;
            AssetBundle[] baseline = GetOpenBundles();
            using CancellationTokenSource cancel = new CancellationTokenSource();
            SceneManager.sceneLoaded += OnSceneLoaded;
            try
            {
                Assert.AreEqual(ResourceFailureReason.Canceled, (await manager.LoadSceneAsync(Map, cancel.Token)).Failure);
            }
            finally
            {
                SceneManager.sceneLoaded -= OnSceneLoaded;
            }
            await UniTask.WaitUntil(() => SceneManager.sceneCount == original && !GetOpenBundles().Except(baseline).Any());
            Assert.AreEqual(active, SceneManager.GetActiveScene());
            Assert.IsTrue((await manager.ActivateAsync(Save(RawManifest(1)))).IsSuccess);

            void OnSceneLoaded(Scene scene, LoadSceneMode mode)
            {
                if (scene.name == "Map")
                {
                    cancel.Cancel();
                }
            }
        });
    }
}
