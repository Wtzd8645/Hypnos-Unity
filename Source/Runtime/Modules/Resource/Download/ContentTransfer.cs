using System;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Blanketmen.Hypnos.Resource
{
    internal sealed class ContentTransfer
    {
        private readonly ResourceConfig config;
        private readonly ContentStorage storage;
        private readonly string hash;

        public ContentTransfer(ResourceConfig config, ContentStorage storage, string hash)
        {
            this.config = config;
            this.storage = storage;
            this.hash = hash;
        }

        public async UniTask<ResourceFailureReason> RunAsync(ContentFile file, CancellationToken token, Func<bool> isNeeded)
        {
            try
            {
                if (file == null)
                {
                    return await RetryAsync(() => FetchManifestAsync(token), token, isNeeded);
                }

                // A preceding canceled transfer may have committed while this one waited.
                if (storage.IsLocal(hash))
                {
                    return ResourceFailureReason.None;
                }
                long length = storage.GetPartialLength(hash);
                if (length == file.Size && storage.HasPartial(hash))
                {
                    ResourceFailureReason verified = await VerifyAsync(file);
                    if (verified != ResourceFailureReason.FileDamaged)
                    {
                        return verified;
                    }
                }
                else if (length > file.Size)
                {
                    storage.DiscardPartial(hash);
                }
                return await RetryAsync(() => FetchFileAsync(file, token), token, isNeeded);
            }
            catch (Exception error) when (StorageErrors.IsInsufficientSpace(error))
            {
                return ResourceFailureReason.InsufficientSpace;
            }
            catch (Exception error) when (!(error is OperationCanceledException && token.IsCancellationRequested))
            {
                throw StorageErrors.WithFile(hash, error);
            }
        }

        private async UniTask<ResourceFailureReason> RetryAsync(Func<UniTask<(ResourceFailureReason failure, bool shouldRetry)>> attempt,
            CancellationToken token, Func<bool> isNeeded)
        {
            for (int remaining = config.RetryCount; ; remaining--)
            {
                token.ThrowIfCancellationRequested();
                if (!isNeeded())
                {
                    return ResourceFailureReason.Canceled;
                }
                (ResourceFailureReason failure, bool shouldRetry) = await attempt();
                if (!shouldRetry || remaining == 0)
                {
                    return failure;
                }
            }
        }

        private async UniTask<(ResourceFailureReason failure, bool shouldRetry)> FetchManifestAsync(CancellationToken token)
        {
            using MemoryStream manifest = new MemoryStream();
            ContentSourceResult response = await FetchAsync(0, _ => manifest, token);
            if (response != ContentSourceResult.Completed)
            {
                return (ResourceFailureReason.DownloadFailed, response != ContentSourceResult.FileNotFound);
            }
            byte[] bytes = await UniTask.RunOnThreadPool(() =>
            {
                byte[] received = manifest.ToArray();
                return ContentHash.Compute(received) == hash ? received : null;
            });
            token.ThrowIfCancellationRequested();
            return bytes == null ? (ResourceFailureReason.FileDamaged, true)
                : (await UniTask.RunOnThreadPool(() => storage.SaveManifest(hash, bytes)), false);
        }

        private async UniTask<(ResourceFailureReason failure, bool shouldRetry)> FetchFileAsync(ContentFile file, CancellationToken token)
        {
            ContentSourceResult response = await FetchAsync(storage.GetPartialLength(hash),
                start => storage.OpenPartial(hash, start), token);
            if (response == ContentSourceResult.FileNotFound)
            {
                return (ResourceFailureReason.DownloadFailed, false);
            }
            if (response == ContentSourceResult.OffsetUnavailable)
            {
                storage.DiscardPartial(hash);
            }
            else if (storage.GetPartialLength(hash) >= file.Size && storage.HasPartial(hash))
            {
                ResourceFailureReason failure = await VerifyAsync(file);
                return (failure, failure == ResourceFailureReason.FileDamaged);
            }
            return (ResourceFailureReason.DownloadFailed, true);
        }

        private async UniTask<ResourceFailureReason> VerifyAsync(ContentFile file)
        {
            ResourceFailureReason failure = await UniTask.RunOnThreadPool(() => storage.CommitPartial(file));
            if (failure == ResourceFailureReason.FileDamaged)
            {
                storage.DiscardPartial(hash);
            }
            return failure;
        }

        private async UniTask<ContentSourceResult> FetchAsync(long offset, Func<long, Stream> open, CancellationToken token)
        {
            if (config.ContentSource == null)
            {
                throw new InvalidOperationException("No content source was supplied.");
            }

            DownloadReceiver receiver = new DownloadReceiver(hash, offset, open);
            ContentSourceResult response = default;
            Exception sourceError = null;
            try
            {
                response = await config.ContentSource.FetchAsync(hash, offset, receiver, token);
                bool isValid = response switch
                {
                    ContentSourceResult.Completed => receiver.Start.HasValue,
                    ContentSourceResult.TemporaryFailure => true,
                    ContentSourceResult.FileNotFound or ContentSourceResult.OffsetUnavailable => !receiver.Start.HasValue,
                    _ => false
                };
                if (!isValid)
                {
                    throw new InvalidOperationException($"Unexpected response {response} for '{hash}'.");
                }
            }
            catch (Exception error)
            {
                sourceError = error;
            }

            Exception writeError = null;
            try
            {
                await receiver.FinishAsync();
            }
            catch (Exception error)
            {
                writeError = error;
            }

            await UniTask.SwitchToMainThread();
            // Write may have propagated the first error before the worker also failed to close the stream.
            bool isWriteError = sourceError == writeError ||
                writeError is AggregateException aggregate && aggregate.InnerExceptions.Contains(sourceError);
            if (sourceError != null && !isWriteError && !token.IsCancellationRequested)
            {
                InvalidOperationException failure = new InvalidOperationException("Content source failed.", sourceError);
                if (writeError != null)
                {
                    throw new AggregateException(failure, writeError);
                }
                throw failure;
            }
            if (writeError != null)
            {
                ExceptionDispatchInfo.Capture(writeError).Throw();
            }
            token.ThrowIfCancellationRequested();
            return response;
        }
    }
}
