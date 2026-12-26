using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Blanketmen.Hypnos.Resource;
using Cysharp.Threading.Tasks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

namespace Blanketmen.Hypnos.Editor.Build
{
    internal sealed class DirectContent : IContentProvider, IContentVersions
    {
        private sealed class Location : IContentLocation
        {
            private readonly string path;
            private readonly AdditiveSceneLoader scenes;

            public Location(string path, AdditiveSceneLoader scenes)
            {
                this.path = path;
                this.scenes = scenes;
            }

            public UniTask<ResourceResult<string>> GetFilePathAsync() =>
                UniTask.FromResult(new ResourceResult<string>(Path.GetFullPath(FileUtil.GetPhysicalPath(path))));

            public async UniTask<ResourceResult<UnityEngine.Object>> LoadAssetAsync(Type type, Func<bool> isNeeded)
            {
                await UniTask.Yield();
                if (!isNeeded())
                {
                    return new ResourceResult<UnityEngine.Object>(ResourceFailureReason.Canceled);
                }
                return new ResourceResult<UnityEngine.Object>(AssetDatabase.LoadAssetAtPath(path, type));
            }

            public UniTask<ResourceResult<Scene>> LoadSceneAsync(Func<bool> isNeeded) =>
                scenes.LoadAsync(path, isNeeded);

            public void Dispose()
            {
                // AssetDatabase owns the imported assets.
            }
        }

        private readonly Dictionary<string, (ContentKind kind, string path)> assets =
            new Dictionary<string, (ContentKind, string)>(StringComparer.Ordinal);
        private readonly HashSet<string> tags = new HashSet<string>(StringComparer.Ordinal);
        private readonly AdditiveSceneLoader scenes = new AdditiveSceneLoader(
            path => EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Additive)));

        public string CurrentVersionId { get; private set; }

        public UniTask<ResourceResult> StartAsync()
        {
            string[] groups = AssetDatabase.FindAssets("t:AssetGroupConfig");
            ContentPlan plan = AssetGroupRules.Calculate(groups, "Project", BuildTarget.NoTarget,
                shouldCheckFolderOverlap: false, isProtectionSupported: _ => true);
            if (plan.Errors.Count > 0)
            {
                string details = string.Join(Environment.NewLine, plan.Errors.Select(issue => $"{issue.Location}: {issue.Reason}"));
                throw new InvalidOperationException(details);
            }
            foreach (PlannedAsset asset in plan.Assets)
            {
                tags.UnionWith(asset.Tags);
                assets.Add(asset.AssetId, (asset.Kind, asset.Path));
            }
            // Direct content has no published manifest. Supply a valid local ID for version queries.
            string ids = string.Join("\n", assets.Keys.OrderBy(id => id, StringComparer.Ordinal));
            CurrentVersionId = ContentHash.Compute(System.Text.Encoding.UTF8.GetBytes(ids));
            return UniTask.FromResult(new ResourceResult());
        }

        public ResourceResult<IContentLocation> Locate(string assetId, ContentKind kind)
        {
            if (!assets.TryGetValue(assetId, out (ContentKind kind, string path) asset))
            {
                return new ResourceResult<IContentLocation>(ResourceFailureReason.ContentNotFound);
            }
            return asset.kind == kind ? new ResourceResult<IContentLocation>(new Location(asset.path, scenes))
                : new ResourceResult<IContentLocation>(ResourceFailureReason.TypeMismatch);
        }

        public UniTask<ResourceResult> FetchManifestAsync(string versionId, CancellationToken cancellationToken) =>
            UniTask.FromResult(new ResourceResult());

        public ActivationResult Activate(string versionId, IEnumerable<string> heldAssetIds,
            IEnumerable<string> versionsInUse, CancellationToken cancellationToken)
        {
            CurrentVersionId = versionId;
            return new ActivationResult();
        }

        public ResourceResult<long> GetRequiredBytes(string versionId, DownloadScope scope) =>
            scope.AssetIds.All(assets.ContainsKey) && scope.Tags.All(tags.Contains)
                ? new ResourceResult<long>(0L) : new ResourceResult<long>(ResourceFailureReason.ContentNotFound);

        public UniTask<ResourceResult> DownloadAsync(string versionId, DownloadScope scope, int priority,
            Action<DownloadProgress> progress, CancellationToken cancellationToken)
        {
            ResourceResult<long> result = GetRequiredBytes(versionId, scope);
            if (result.IsSuccess)
            {
                progress?.Invoke(new DownloadProgress(0, 0));
            }
            return UniTask.FromResult<ResourceResult>(result);
        }

        public UniTask StopDownloadsAsync() => UniTask.CompletedTask;
    }
}
