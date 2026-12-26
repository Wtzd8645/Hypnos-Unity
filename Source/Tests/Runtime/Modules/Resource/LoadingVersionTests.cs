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
    public class LoadingVersionTests : LoadingFixture
    {
        [UnityTest, Timeout(15000)]
        public IEnumerator ActivationChecksPendingLoadsAndDependencyChangesAndKeepsUnchangedHandles() => Run(async () =>
        {
            await manager.StartAsync();
            ContentManifest current = storage.BuiltInManifest;
            ContentFile first = current.Files[current.Entries[First].FileHash];
            Assert.IsNotEmpty(first.Dependencies);
            ContentFile extra = current.Files[current.Entries["Levels/Map.unity"].FileHash];
            ContentFile changed = new ContentFile(first.Hash, first.Size, first.Kind, first.Crc, first.ProtectionId,
                first.Dependencies.Concat(extra.Dependencies).Append(extra.Hash));
            string target = Save(new ContentManifest(current.Files.Values.Select(file => file == first ? changed : file),
                current.Entries.Values.Where(entry => entry.AssetId != AssetId)));
            IRawFileHandle raw = (await manager.LoadRawFileAsync(AssetId)).Value;
            UniTask<ResourceResult<IAssetHandle<GameObject>>> load = manager.LoadAssetAsync<GameObject>(First);
            Assert.AreEqual(UniTaskStatus.Pending, load.Status);
            ActivationResult blocked = await manager.ActivateAsync(target);
            Assert.AreEqual(ResourceFailureReason.ContentHeld, blocked.Failure);
            CollectionAssert.AreEquivalent(new[] { AssetId, First }, blocked.HeldAssetIds);
            Assert.AreEqual(current.VersionId, manager.CurrentVersionId);
            raw.Release();
            IAssetHandle<GameObject> handle = (await load).Value;
            CollectionAssert.AreEqual(new[] { First }, (await manager.ActivateAsync(target)).HeldAssetIds);
            CheckReferences(handle.Asset);
            handle.Release();
            IAssetHandle<GameObject> unchanged = (await manager.LoadAssetAsync<GameObject>(Second)).Value;
            Assert.IsTrue((await manager.ActivateAsync(target)).IsSuccess);
            Assert.AreEqual(target, manager.CurrentVersionId);
            CheckReferences(unchanged.Asset);
            Assert.AreEqual(ResourceFailureReason.ContentNotFound, (await manager.LoadRawFileAsync(AssetId)).Failure);
            unchanged.Release();
        });
    }
}
