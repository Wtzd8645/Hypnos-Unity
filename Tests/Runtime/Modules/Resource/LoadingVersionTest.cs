using System.Collections;
using System.Linq;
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
    public class LoadingVersionTest : LoadingTestBase
    {
        [UnityTest, Timeout(15000)]
        public IEnumerator ActivationChecksPendingLoadsAndDependencyChangesAndKeepsUnchangedHandles() => Run(async () =>
        {
            await module.StartAsync();
            ContentManifest current = storage.BuiltInManifest;
            ContentFile first = current.Files[current.Entries[First].FileHash];
            Assert.IsNotEmpty(first.Dependencies);
            ContentFile extra = current.Files[current.Entries["Levels/Map.unity"].FileHash];
            ContentFile changed = new ContentFile(first.Hash, first.Size, first.Kind, first.Crc, first.ProtectionId,
                first.Dependencies.Concat(extra.Dependencies).Append(extra.Hash));
            string target = Save(new ContentManifest(current.Files.Values.Select(file => file == first ? changed : file),
                current.Entries.Values.Where(entry => entry.AssetId != AssetId)));
            IRawFileHandle raw = (await module.LoadRawFileAsync(AssetId)).Value;
            UniTask<ResourceResult<IAssetHandle<GameObject>>> load = module.LoadAssetAsync<GameObject>(First);
            Assert.AreEqual(UniTaskStatus.Pending, load.Status);
            ActivationResult blocked = await module.ActivateAsync(target);
            Assert.AreEqual(ResourceFailure.ContentHeld, blocked.Failure);
            CollectionAssert.AreEquivalent(new[] { AssetId, First }, blocked.HeldAssetIds);
            Assert.AreEqual(current.VersionId, module.CurrentVersionId);
            raw.Release();
            IAssetHandle<GameObject> handle = (await load).Value;
            CollectionAssert.AreEqual(new[] { First }, (await module.ActivateAsync(target)).HeldAssetIds);
            CheckReferences(handle.Asset);
            handle.Release();
            IAssetHandle<GameObject> unchanged = (await module.LoadAssetAsync<GameObject>(Second)).Value;
            Assert.IsTrue((await module.ActivateAsync(target)).IsSuccess);
            Assert.AreEqual(target, module.CurrentVersionId);
            CheckReferences(unchanged.Asset);
            Assert.AreEqual(ResourceFailure.ContentNotFound, (await module.LoadRawFileAsync(AssetId)).Failure);
            unchanged.Release();
        });
    }
}
