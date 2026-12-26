using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Blanketmen.Hypnos.Resource
{
    internal interface IContentVersions
    {
        string CurrentVersionId { get; }
        UniTask<ResourceResult> StartAsync();
        UniTask<ResourceResult> FetchManifestAsync(string versionId, CancellationToken cancellationToken);
        ActivationResult Activate(string versionId, IEnumerable<string> heldAssetIds,
            IEnumerable<string> versionsInUse, CancellationToken cancellationToken);
        ResourceResult<long> GetRequiredBytes(string versionId, DownloadScope scope);
        UniTask<ResourceResult> DownloadAsync(string versionId, DownloadScope scope, int priority,
            Action<DownloadProgress> progress, CancellationToken cancellationToken);
        UniTask StopDownloadsAsync();
    }

    internal sealed class ContentVersions : IContentVersions
    {
        private readonly ContentStorage storage;
        private readonly ContentDownloads downloads;

        public ContentManifest Current { get; private set; }
        public string CurrentVersionId => Current?.VersionId;

        public ContentVersions(ContentStorage storage, ContentDownloads downloads)
        {
            this.storage = storage;
            this.downloads = downloads;
        }

        public async UniTask<ResourceResult> StartAsync()
        {
            ResourceFailureReason failure = await storage.ReadInstallerAsync();
            if (failure != ResourceFailureReason.None)
            {
                return new ResourceResult(failure);
            }
            string recorded = storage.ReadActivation();
            ResourceResult<ContentManifest> restored = recorded == null ? null : storage.ReadManifest(recorded);
            Current = restored?.IsSuccess == true ? restored.Value : storage.BuiltInManifest;
            return new ResourceResult();
        }

        public async UniTask<ResourceResult> FetchManifestAsync(string versionId, CancellationToken cancellationToken)
        {
            ResourceResult<ContentManifest> local = storage.ReadManifest(versionId);
            if (local.IsSuccess || local.Failure == ResourceFailureReason.UnsupportedManifestFormat)
            {
                return new ResourceResult(local.Failure);
            }
            return await downloads.FetchManifestAsync(versionId, cancellationToken);
        }

        public ResourceResult<long> GetRequiredBytes(string versionId, DownloadScope scope)
        {
            ResourceResult<ContentManifest> manifest = storage.ReadManifest(versionId);
            return manifest.IsSuccess ? downloads.GetRequiredBytes(manifest.Value, scope)
                : new ResourceResult<long>(manifest.Failure);
        }

        public UniTask<ResourceResult> DownloadAsync(string versionId, DownloadScope scope, int priority,
            Action<DownloadProgress> progress, CancellationToken cancellationToken)
        {
            ResourceResult<ContentManifest> manifest = storage.ReadManifest(versionId);
            return manifest.IsSuccess ? downloads.DownloadAsync(manifest.Value, scope, priority, progress, cancellationToken)
                : UniTask.FromResult(new ResourceResult(manifest.Failure));
        }

        public UniTask StopDownloadsAsync() => downloads.StopAsync();

        public ActivationResult Activate(string versionId, IEnumerable<string> heldAssetIds,
            IEnumerable<string> versionsInUse, CancellationToken cancellationToken)
        {
            if (Current?.VersionId == versionId)
            {
                return new ActivationResult();
            }
            ResourceResult<ContentManifest> manifest = storage.ReadManifest(versionId);
            if (!manifest.IsSuccess)
            {
                return new ActivationResult(manifest.Failure);
            }

            // Stay on the main thread without calling consumer code until the switch is complete.
            ContentManifest target = manifest.Value;
            List<string> changed = new List<string>();
            foreach (string id in heldAssetIds.Distinct())
            {
                string hash = Current.Entries[id].FileHash;
                if (!target.Entries.TryGetValue(id, out ManifestEntry next) || hash != next.FileHash ||
                    !Current.Files[hash].Dependencies.SequenceEqual(target.Files[hash].Dependencies))
                {
                    changed.Add(id);
                }
            }
            if (cancellationToken.IsCancellationRequested)
            {
                return new ActivationResult(ResourceFailureReason.Canceled);
            }
            if (changed.Count != 0)
            {
                return new ActivationResult(ResourceFailureReason.ContentHeld, changed);
            }

            ResourceFailureReason failure;
            try
            {
                failure = storage.WriteActivation(versionId);
            }
            catch (Exception error)
            {
                throw StorageErrors.WithFile(versionId, error);
            }
            if (failure != ResourceFailureReason.None)
            {
                return new ActivationResult(failure);
            }
            Current = target;
            try
            {
                storage.Cleanup(Current, downloads.FilesInUse, versionsInUse);
                return new ActivationResult();
            }
            catch (Exception error)
            {
                return new ActivationResult(cleanupFailure: error);
            }
        }
    }
}
