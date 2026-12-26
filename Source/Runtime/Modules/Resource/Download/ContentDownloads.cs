using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Blanketmen.Hypnos.Resource
{
    internal sealed class ContentDownloads
    {
        private sealed class Job
        {
            public readonly (string hash, bool isManifest) key;
            public readonly ContentFile file;
            public int users;
            public long? queuedBytes;
            public CancellationTokenSource cancellation;
            public bool hasFinished;
            public UniTaskCompletionSource stopped;
            public ResourceFailureReason failure;
            public ExceptionDispatchInfo error;

            public Job((string hash, bool isManifest) key, ContentFile file)
            {
                this.key = key;
                this.file = file;
            }
        }

        private sealed class Request
        {
            public readonly List<Job> jobs = new List<Job>();
            public readonly string version;
            public readonly int priority;
            public long? reportedBytes;
            public readonly CancellationToken token;
            public readonly IReadOnlyCollection<ContentFile> files;

            public Request(string version, int priority, IReadOnlyCollection<ContentFile> files, CancellationToken token)
            {
                this.version = version;
                this.priority = priority;
                this.files = files;
                this.token = token;
            }
        }

        private static IReadOnlyCollection<ContentFile> SelectFiles(ContentManifest manifest, DownloadScope scope)
        {
            Dictionary<string, ContentFile> files = new Dictionary<string, ContentFile>();
            foreach (string id in scope.AssetIds)
            {
                if (!manifest.Entries.TryGetValue(id, out ManifestEntry entry))
                {
                    return null;
                }
                Include(manifest.Files[entry.FileHash]);
            }
            foreach (string tag in scope.Tags)
            {
                IReadOnlyList<ContentFile> tagged = manifest.GetFilesByTag(tag);
                if (tagged.Count == 0)
                {
                    return null;
                }
                foreach (ContentFile file in tagged)
                {
                    Include(file);
                }
            }
            return files.Values;

            void Include(ContentFile file)
            {
                files.TryAdd(file.Hash, file);
                foreach (string hash in file.Dependencies)
                {
                    files.TryAdd(hash, manifest.Files[hash]);
                }
            }
        }

        private readonly ResourceConfig config;
        private readonly ContentStorage storage;
        private readonly List<Request> requests = new List<Request>();
        private readonly Dictionary<(string hash, bool isManifest), Job> jobs = new Dictionary<(string, bool), Job>();
        private readonly HashSet<string> running = new HashSet<string>();
        private bool isScheduling;
        private int activeRequests;
        private UniTaskCompletionSource stopped;

        private bool IsStopping => stopped != null;

        // Cleanup must retain files needed by outstanding requests.
        public IEnumerable<string> FilesInUse => requests.SelectMany(request => request.files).Select(file => file.Hash).Concat(running);

        public ContentDownloads(ResourceConfig config, ContentStorage storage)
        {
            this.config = config;
            this.storage = storage;
        }

        public async UniTask<ResourceResult> FetchManifestAsync(string versionId, CancellationToken cancellationToken)
        {
            Request request = new Request(versionId, 0, Array.Empty<ContentFile>(), cancellationToken);
            Include(request);
            return new ResourceResult(await ExecuteAsync(request, null));
        }

        public ResourceResult<long> GetRequiredBytes(ContentManifest manifest, DownloadScope scope)
        {
            IReadOnlyCollection<ContentFile> files = SelectFiles(manifest, scope);
            if (files == null)
            {
                return new ResourceResult<long>(ResourceFailureReason.ContentNotFound);
            }

            long required = 0;
            foreach (ContentFile file in files)
            {
                long saved = GetSavedBytes(file);
                required = checked(required + (saved > file.Size ? file.Size : file.Size - saved));
            }
            return new ResourceResult<long>(required);
        }

        private long GetSavedBytes(ContentFile file)
        {
            // A worker can move the verified file between these reads. Check the destination last.
            long partial = storage.GetPartialLength(file.Hash);
            return partial == file.Size || storage.IsLocal(file.Hash) ? file.Size : partial;
        }

        public async UniTask<ResourceResult> DownloadAsync(ContentManifest manifest, DownloadScope scope, int priority,
            Action<DownloadProgress> progress, CancellationToken cancellationToken)
        {
            IReadOnlyCollection<ContentFile> files = SelectFiles(manifest, scope);
            if (files == null)
            {
                return new ResourceResult(ResourceFailureReason.ContentNotFound);
            }
            Request request = new Request(manifest.VersionId, priority, files, cancellationToken);
            foreach (ContentFile file in files)
            {
                if (!storage.IsLocal(file.Hash))
                {
                    Include(request, file);
                }
            }
            return new ResourceResult(await ExecuteAsync(request, progress));
        }

        public UniTask StopAsync()
        {
            // A player-loop continuation can be discarded on Play Mode exit.
            // The last request signals completion after its source and writer have stopped.
            stopped ??= new UniTaskCompletionSource();
            if (activeRequests == 0)
            {
                stopped.TrySetResult();
            }
            return stopped.Task;
        }

        private void Include(Request request, ContentFile file = null)
        {
            (string, bool) key = file == null ? (request.version, true) : (file.Hash, false);
            if (!jobs.TryGetValue(key, out Job job) || job.hasFinished)
            {
                job = new Job(key, file);
                jobs[key] = job;
            }
            request.jobs.Add(job);
            job.users++;
        }

        private async UniTask<ResourceFailureReason> ExecuteAsync(Request request, Action<DownloadProgress> progress)
        {
            activeRequests++;
            requests.Add(request);
            Exception failure = null;
            try
            {
                while (true)
                {
                    if (IsStopping || request.token.IsCancellationRequested)
                    {
                        return ResourceFailureReason.Canceled;
                    }
                    Schedule();
                    bool isComplete = true;
                    foreach (Job job in request.jobs)
                    {
                        job.error?.Throw();
                        if (job.failure != ResourceFailureReason.None)
                        {
                            return job.failure;
                        }
                        isComplete &= job.hasFinished;
                    }
                    if (progress != null)
                    {
                        ReportProgress(request, progress);
                    }
                    if (IsStopping || request.token.IsCancellationRequested)
                    {
                        return ResourceFailureReason.Canceled;
                    }
                    if (isComplete)
                    {
                        return ResourceFailureReason.None;
                    }
                    await UniTask.Yield();
                }
            }
            catch (Exception error)
            {
                failure = error;
                throw;
            }
            finally
            {
                try
                {
                    await ReleaseAsync(request);
                }
                catch (Exception cleanup) when (failure != null)
                {
                    throw new AggregateException($"Download and cleanup failed for '{request.version}'.", failure, cleanup);
                }
                finally
                {
                    if (--activeRequests == 0)
                    {
                        stopped?.TrySetResult();
                    }
                }
            }
        }

        private void ReportProgress(Request request, Action<DownloadProgress> progress)
        {
            long total = 0;
            long completed = 0;
            foreach (Job job in request.jobs)
            {
                long size = job.file.Size;
                total = checked(total + size);
                long saved = size;
                if (!job.hasFinished)
                {
                    saved = job.cancellation == null
                        ? (job.queuedBytes ??= GetSavedBytes(job.file))
                        : Math.Min(size, GetSavedBytes(job.file));
                }
                completed += saved > size ? 0 : saved;
            }
            if (request.reportedBytes != completed)
            {
                request.reportedBytes = completed;
                progress(new DownloadProgress(completed, total));
            }
        }

        private async UniTask ReleaseAsync(Request request)
        {
            requests.Remove(request);
            List<Job> stopping = null;
            foreach (Job job in request.jobs)
            {
                if (--job.users == 0)
                {
                    if (jobs.TryGetValue(job.key, out Job registered) && registered == job)
                    {
                        jobs.Remove(job.key);
                    }
                    if (!job.hasFinished && job.cancellation != null)
                    {
                        (stopping ??= new List<Job>()).Add(job);
                    }
                }
            }
            if (stopping == null)
            {
                return;
            }

            List<Exception> errors = null;
            foreach (Job job in stopping)
            {
                try
                {
                    job.cancellation.Cancel();
                }
                catch (Exception error)
                {
                    (errors ??= new List<Exception>()).Add(error);
                }
            }
            foreach (Job job in stopping)
            {
                if (!job.hasFinished)
                {
                    job.stopped = new UniTaskCompletionSource();
                    await job.stopped.Task;
                }
                job.cancellation.Dispose();
                if (job.error != null)
                {
                    (errors ??= new List<Exception>()).Add(job.error.SourceException);
                }
            }
            if (errors != null)
            {
                throw new AggregateException($"Stopping downloads for '{request.version}' failed.", errors);
            }
        }

        private void Schedule()
        {
            if (isScheduling)
            {
                return;
            }
            isScheduling = true;
            try
            {
                while (!IsStopping && running.Count < config.MaxConcurrentDownloads)
                {
                    Job next = null;
                    int priority = int.MinValue;
                    foreach (Request request in requests)
                    {
                        if (request.token.IsCancellationRequested || next != null && request.priority <= priority ||
                            request.jobs.Any(job => job.error != null || job.failure != ResourceFailureReason.None))
                        {
                            continue;
                        }
                        Job candidate = request.jobs.Find(job => job.cancellation == null && !running.Contains(job.key.hash));
                        if (candidate != null)
                        {
                            next = candidate;
                            priority = request.priority;
                        }
                    }
                    if (next == null)
                    {
                        break;
                    }
                    next.cancellation = new CancellationTokenSource();
                    running.Add(next.key.hash);
                    RunAsync(next).Forget();
                }
            }
            finally
            {
                isScheduling = false;
            }
        }

        private async UniTask RunAsync(Job job)
        {
            try
            {
                ContentTransfer transfer = new ContentTransfer(config, storage, job.key.hash);
                job.failure = await transfer.RunAsync(job.file, job.cancellation.Token, () =>
                    !IsStopping && requests.Any(request => !request.token.IsCancellationRequested && request.jobs.Contains(job)));
            }
            catch (OperationCanceledException) when (job.cancellation.IsCancellationRequested)
            {
                job.failure = ResourceFailureReason.Canceled;
            }
            catch (Exception error)
            {
                job.error = ExceptionDispatchInfo.Capture(error);
            }
            finally
            {
                if (job.users > 0)
                {
                    job.cancellation.Dispose();
                }
                running.Remove(job.key.hash);
                job.hasFinished = true;
                job.stopped?.TrySetResult();
            }
        }
    }
}
