using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Blanketmen.Hypnos.Resource
{
    internal sealed class ManifestContentProvider : IContentProvider
    {
        private sealed class Location : IContentLocation
        {
            private readonly ManifestContentProvider provider;
            private readonly ManifestEntry entry;
            private readonly ContentFile file;
            private readonly ContentFile[] bundles;

            public Location(ManifestContentProvider provider, ContentManifest manifest, ManifestEntry entry)
            {
                this.provider = provider;
                this.entry = entry;
                file = manifest.Files[entry.FileHash];
                bundles = file.Kind == ContentFileKind.Bundle
                    ? file.Dependencies.Select(hash => manifest.Files[hash]).Append(file).ToArray()
                    : Array.Empty<ContentFile>();
                foreach (ContentFile bundle in bundles)
                {
                    provider.bundles.Retain(bundle.Hash);
                }
            }

            public UniTask<ResourceResult<string>> GetFilePathAsync() => provider.storage.GetFilePathAsync(file);

            public async UniTask<ResourceResult<UnityEngine.Object>> LoadAssetAsync(Type type, Func<bool> isNeeded)
            {
                ResourceResult<AssetBundle> bundle = await OpenAsync(isNeeded);
                if (!bundle.IsSuccess)
                {
                    return new ResourceResult<UnityEngine.Object>(bundle.Failure);
                }
                UnityEngine.Object asset = await bundle.Value.LoadAssetAsync(entry.LoadName, type);
                return new ResourceResult<UnityEngine.Object>(asset);
            }

            public async UniTask<ResourceResult<Scene>> LoadSceneAsync(Func<bool> isNeeded)
            {
                ResourceResult<AssetBundle> bundle = await OpenAsync(isNeeded);
                if (!bundle.IsSuccess)
                {
                    return new ResourceResult<Scene>(bundle.Failure);
                }
                return await provider.scenes.LoadAsync(entry.LoadName, isNeeded);
            }

            private async UniTask<ResourceResult<AssetBundle>> OpenAsync(Func<bool> isNeeded)
            {
                ResourceResult<AssetBundle> result = null;
                foreach (ContentFile bundle in bundles)
                {
                    result = await provider.bundles.OpenAsync(bundle);
                    if (!isNeeded())
                    {
                        return new ResourceResult<AssetBundle>(ResourceFailureReason.Canceled);
                    }
                    if (!result.IsSuccess)
                    {
                        return result;
                    }
                }
                return result;
            }

            public void Dispose()
            {
                List<Exception> failures = null;
                for (int i = bundles.Length - 1; i >= 0; i--)
                {
                    try
                    {
                        provider.bundles.Release(bundles[i].Hash);
                    }
                    catch (Exception error)
                    {
                        (failures ??= new List<Exception>()).Add(error);
                    }
                }
                if (failures != null)
                {
                    throw new AggregateException($"Cannot release bundles for '{entry.AssetId}'.", failures);
                }
            }
        }

        private readonly ContentStorage storage;
        private readonly ContentVersions versions;
        private readonly BundleStore bundles;
        private readonly AdditiveSceneLoader scenes = new AdditiveSceneLoader(
            path => SceneManager.LoadSceneAsync(path, LoadSceneMode.Additive));

        public ManifestContentProvider(ContentStorage storage, ContentVersions versions,
            IReadOnlyDictionary<string, IBundleProtection> protections, uint logCategory)
        {
            this.storage = storage;
            this.versions = versions;
            bundles = new BundleStore(storage, protections, logCategory);
        }

        public ResourceResult<IContentLocation> Locate(string assetId, ContentKind kind)
        {
            ContentManifest manifest = versions.Current;
            if (manifest == null)
            {
                return new ResourceResult<IContentLocation>(ResourceFailureReason.NoCurrentVersion);
            }
            if (!manifest.Entries.TryGetValue(assetId, out ManifestEntry entry))
            {
                return new ResourceResult<IContentLocation>(ResourceFailureReason.ContentNotFound);
            }
            if (entry.Kind != kind)
            {
                return new ResourceResult<IContentLocation>(ResourceFailureReason.TypeMismatch);
            }
            ContentFile file = manifest.Files[entry.FileHash];
            if (!storage.IsLocal(file.Hash) || !file.Dependencies.All(storage.IsLocal))
            {
                return new ResourceResult<IContentLocation>(ResourceFailureReason.NotDownloaded);
            }
            return new ResourceResult<IContentLocation>(new Location(this, manifest, entry));
        }
    }
}
