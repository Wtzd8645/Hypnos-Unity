using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Blanketmen.Hypnos.Resource
{
    /// <summary>
    /// Call all operations on the main thread. Start once and await EndAsync before
    /// reusing the storage directory. Asynchronous content operations wait for startup.
    /// </summary>
    public sealed class ResourceManager
    {
        private static (IContentVersions versions, IContentProvider provider) CreateContent(ResourceOptions options, ContentStorage storage)
        {
#if UNITY_EDITOR
            if (options.EditorContent == EditorContent.Direct)
            {
                return EditorContent.Services.CreateDirectContent();
            }
            if (options.EditorContent != null)
            {
                storage ??= new ContentStorage(options.StorageDirectory, EditorContent.Services.CreateInstaller(options.EditorContent));
            }
#endif
            storage ??= new ContentStorage(options.StorageDirectory, CreateInstaller());
            ContentVersions versions = new ContentVersions(storage, new ContentDownloads(options, storage));
            return (versions, new ManifestContentProvider(storage, versions, options.Protections, options.LogCategory));
        }

        private static IInstallerContent CreateInstaller()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return new PackagedInstallerContent(EnvironmentManager.StreamingAssetsPath + "/" + InstallerLayout.DirectoryName);
#else
            return new FileInstallerContent(Path.Combine(EnvironmentManager.StreamingAssetsPath, InstallerLayout.DirectoryName));
#endif
        }

        private readonly IContentVersions versions;
        private readonly ContentLoading loading;

        private readonly UniTaskCompletionSource<ResourceResult> startup = new UniTaskCompletionSource<ResourceResult>();
        private bool hasStarted;
        private Exception startupFailure;

        private readonly List<string> versionsInUse = new List<string>();
        private int activeOperations;
        private UniTaskCompletionSource operationsIdle;
        private UniTaskCompletionSource ending;

        /// <summary>Null until content is available. Direct loading starts with a local ID for the discovered asset IDs.</summary>
        public string CurrentVersionId => versions.CurrentVersionId;

        public ResourceManager(ResourceOptions options) : this(options, null)
        {
        }

        internal ResourceManager(ResourceOptions options, ContentStorage storage)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }
            IContentProvider provider;
            (versions, provider) = CreateContent(options, storage);
            loading = new ContentLoading(provider);
        }

        public UniTask<ResourceResult> StartAsync()
        {
            ThrowIfEnded();
            if (!hasStarted)
            {
                hasStarted = true;
                activeOperations++;
                CompleteStartupAsync().Forget();
            }
            return startup.Task;
        }

        private async UniTask CompleteStartupAsync()
        {
            try
            {
                startup.TrySetResult(await versions.StartAsync());
            }
            catch (Exception error)
            {
                if (!startup.TrySetException(error))
                {
                    startupFailure = error;
                }
            }
            finally
            {
                FinishOperation();
            }
        }

        private void ValidateVersion(string versionId)
        {
            ThrowIfEnded(versionId);
            if (!ContentHash.IsValid(versionId))
            {
                throw new ArgumentException($"Invalid content version '{versionId}'.", nameof(versionId));
            }
        }

        private void ValidateDownload(string versionId, DownloadScope scope)
        {
            ValidateVersion(versionId);
            if (scope == null)
            {
                throw new ArgumentNullException(nameof(scope), $"A scope is required for '{versionId}'.");
            }
        }

        public UniTask<ResourceResult> FetchManifestAsync(string versionId, CancellationToken cancellationToken = default)
        {
            ValidateVersion(versionId);
            return RunAsync(versionId, cancellationToken, () => versions.FetchManifestAsync(versionId, cancellationToken),
                result => result);
        }

        /// <summary>Cancellation is effective only until the activation record write starts.</summary>
        /// <remarks>
        /// Activation also counts content as held while it loads or unloads. A canceled load can return
        /// before Unity finishes, so its content stays held until cleanup completes.
        /// </remarks>
        public UniTask<ActivationResult> ActivateAsync(string versionId, CancellationToken cancellationToken = default)
        {
            ValidateVersion(versionId);
            return RunAsync(versionId, cancellationToken,
                () => UniTask.FromResult(versions.Activate(versionId, loading.HeldAssetIds, versionsInUse, cancellationToken)),
                result => new ActivationResult(result.Failure));
        }

        /// <summary>Requires successful startup. Throws InvalidOperationException until then.</summary>
        public ResourceResult<long> GetRequiredBytes(string versionId, DownloadScope scope)
        {
            ValidateDownload(versionId, scope);
            if (startup.Task.Status != UniTaskStatus.Succeeded || !startup.Task.GetAwaiter().GetResult().IsSuccess)
            {
                throw new InvalidOperationException($"Await successful startup before querying '{versionId}'.");
            }
            return versions.GetRequiredBytes(versionId, scope);
        }

        /// <summary>
        /// Higher priorities start first. Progress on the main thread covers files missing at submission.
        /// Their full sizes count toward the total and saved prefixes count toward completed bytes.
        /// </summary>
        public UniTask<ResourceResult> DownloadAsync(string versionId, DownloadScope scope, int priority = 0,
            Action<DownloadProgress> progress = null, CancellationToken cancellationToken = default)
        {
            ValidateDownload(versionId, scope);
            return RunAsync(versionId, cancellationToken,
                () => versions.DownloadAsync(versionId, scope, priority, progress, cancellationToken), result => result);
        }

        public UniTask<ResourceResult<IAssetHandle<T>>> LoadAssetAsync<T>(string assetId,
            CancellationToken cancellationToken = default) where T : UnityEngine.Object
        {
            return LoadAsync<IAssetHandle<T>>(assetId, cancellationToken, loading.LoadAssetAsync<T>);
        }

        /// <summary>
        /// A canceled load can return before Unity finishes loading and removing the scene,
        /// and the content remains held until then.
        /// </summary>
        public UniTask<ResourceResult<ISceneHandle>> LoadSceneAsync(string assetId, CancellationToken cancellationToken = default)
        {
            return LoadAsync<ISceneHandle>(assetId, cancellationToken, loading.LoadSceneAsync);
        }

        public UniTask<ResourceResult<IRawFileHandle>> LoadRawFileAsync(string assetId, CancellationToken cancellationToken = default)
        {
            return LoadAsync<IRawFileHandle>(assetId, cancellationToken, loading.LoadRawFileAsync);
        }

        private UniTask<ResourceResult<THandle>> LoadAsync<THandle>(string assetId, CancellationToken cancellationToken,
            Func<string, CancellationToken, UniTask<ResourceResult<THandle>>> load)
        {
            ThrowIfEnded(assetId);
            if (string.IsNullOrWhiteSpace(assetId))
            {
                throw new ArgumentException($"Invalid asset ID '{assetId}'.", nameof(assetId));
            }
            return RunAsync(null, cancellationToken, () => load(assetId, cancellationToken),
                result => new ResourceResult<THandle>(result.Failure));
        }

        private UniTask<T> RunAsync<T>(string versionId, CancellationToken cancellationToken, Func<UniTask<T>> run,
            Func<ResourceResult, T> onStartupFailure)
        {
            activeOperations++;
            UniTask<T> operation = RunAfterStartupAsync();

            // UniTask continuations can reenter EndAsync. Publish the public result before
            // signaling that the last operation has finished unwinding.
            if (operation.Status != UniTaskStatus.Pending)
            {
                FinishOperation();
                return operation;
            }
            UniTaskCompletionSource<T> result = new UniTaskCompletionSource<T>();
            PublishAsync(operation, result).Forget();
            return result.Task;

            async UniTask<T> RunAfterStartupAsync()
            {
                if (versionId != null)
                {
                    versionsInUse.Add(versionId);
                }
                try
                {
                    ResourceResult started = await WaitForStartupAsync(cancellationToken);
                    return started.IsSuccess ? await run() : onStartupFailure(started);
                }
                finally
                {
                    if (versionId != null)
                    {
                        versionsInUse.Remove(versionId);
                    }
                }
            }
        }

        private async UniTask PublishAsync<T>(UniTask<T> operation, UniTaskCompletionSource<T> result)
        {
            try
            {
                result.TrySetResult(await operation);
            }
            catch (Exception error)
            {
                result.TrySetException(error);
            }
            finally
            {
                FinishOperation();
            }
        }

        private void FinishOperation()
        {
            if (--activeOperations == 0)
            {
                operationsIdle?.TrySetResult();
            }
        }

        private async UniTask<ResourceResult> WaitForStartupAsync(CancellationToken cancellationToken)
        {
            try
            {
                ResourceResult result = await startup.Task.AttachExternalCancellation(cancellationToken);
                return ending != null || cancellationToken.IsCancellationRequested ? new ResourceResult(ResourceFailure.Canceled) : result;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                await UniTask.SwitchToMainThread();
                return new ResourceResult(ResourceFailure.Canceled);
            }
        }

        private void ThrowIfEnded(string id = null)
        {
            if (ending != null)
            {
                throw new ObjectDisposedException(nameof(ResourceManager), $"Cannot operate on '{id}' after module end.");
            }
        }

        public UniTask EndAsync()
        {
            if (ending == null)
            {
                ending = new UniTaskCompletionSource();
                CompleteEndAsync().Forget();
            }
            return ending.Task;
        }

        private async UniTask CompleteEndAsync()
        {
            List<Exception> errors = new List<Exception>();
            startup.TrySetResult(new ResourceResult(ResourceFailure.Canceled));
            try
            {
                loading.CancelPending();
            }
            catch (Exception error)
            {
                errors.Add(error);
            }
            try
            {
                await versions.StopDownloadsAsync();
            }
            catch (Exception error)
            {
                errors.Add(error);
            }
            try
            {
                await loading.StopAsync();
            }
            catch (Exception error)
            {
                errors.Add(error);
            }
            if (activeOperations != 0)
            {
                operationsIdle = new UniTaskCompletionSource();
                await operationsIdle.Task;
            }
            if (startupFailure != null)
            {
                errors.Add(startupFailure);
            }
            if (errors.Count == 0)
            {
                ending.TrySetResult();
            }
            else
            {
                ending.TrySetException(new AggregateException("Resource shutdown failed.", errors));
            }
        }
    }
}
