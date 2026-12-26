using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Blanketmen.Hypnos.Resource
{
    internal sealed class BundleStore
    {
        private static readonly UnprotectedBundle Unprotected = new UnprotectedBundle();

        private sealed class UnprotectedBundle : IBundleProtection
        {
            public string Id => string.Empty;
            public bool CanOpenPackagedFile => true;

            public async UniTask<ProtectedBundle> OpenAsync(string location, uint crc)
            {
                AssetBundle bundle = await AssetBundle.LoadFromFileAsync(location, crc);
                return bundle == null ? null : new ProtectedBundle(bundle);
            }
        }

        private sealed class Entry
        {
            public int users;
            public UniTaskCompletionSource<ResourceResult<AssetBundle>> ready;
            public ProtectedBundle opened;
        }

        // Returns false only if the Play Mode session ends before the open request completes.
        private static async UniTask<bool> OpenBundleAsync(Entry entry, IBundleProtection protection, string location,
            uint crc, CancellationToken session, uint logCategory)
        {
#if UNITY_EDITOR
            try
            {
                session.ThrowIfCancellationRequested();
                UniTaskCompletionSource<ProtectedBundle> delivery = new UniTaskCompletionSource<ProtectedBundle>();
                using CancellationTokenRegistration registration = session.Register(() => delivery.TrySetCanceled(session));
                DeliverAsync(protection.OpenAsync(location, crc), delivery, logCategory).Forget();
                entry.opened = await delivery.Task;
            }
            catch (OperationCanceledException) when (session.IsCancellationRequested)
            {
                return false;
            }
#else
            entry.opened = await protection.OpenAsync(location, crc);
#endif
            return true;
        }

#if UNITY_EDITOR
        // Unity can discard an open request without completing it. Keep only the
        // handoff alive if the native request outlives the Play Mode session.
        private static async UniTask DeliverAsync(UniTask<ProtectedBundle> opening,
            UniTaskCompletionSource<ProtectedBundle> delivery, uint logCategory)
        {
            ProtectedBundle opened;
            try
            {
                opened = await opening;
            }
            catch (Exception error)
            {
                if (!delivery.TrySetException(error) && !(error is OperationCanceledException))
                {
                    Logging.ReportException(logCategory, error);
                }
                return;
            }
            if (!delivery.TrySetResult(opened) && opened != null)
            {
                Unload(opened);
            }
        }
#endif

        private static void Unload(ProtectedBundle opened)
        {
            ExceptionDispatchInfo failure = null;
            try
            {
                // Unity may have destroyed the native bundle while leaving Play Mode.
                if (opened.Bundle != null)
                {
                    opened.Bundle.Unload(true);
                }
            }
            catch (Exception error)
            {
                failure = ExceptionDispatchInfo.Capture(error);
            }
            try
            {
                opened.Dispose();
            }
            catch (Exception error) when (failure != null)
            {
                throw new AggregateException(failure.SourceException, error);
            }
            failure?.Throw();
        }

        private readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();
        private readonly Dictionary<string, UniTaskCompletionSource> unloading = new Dictionary<string, UniTaskCompletionSource>();
        private readonly ContentStorage storage;
        private readonly IReadOnlyDictionary<string, IBundleProtection> protections;
        private readonly uint logCategory;

        public BundleStore(ContentStorage storage, IReadOnlyDictionary<string, IBundleProtection> protections, uint logCategory)
        {
            this.storage = storage;
            this.protections = protections;
            this.logCategory = logCategory;
        }

        public void Retain(string hash)
        {
            if (!entries.TryGetValue(hash, out Entry entry))
            {
                entry = new Entry();
                entries.Add(hash, entry);
            }
            entry.users++;
        }

        public UniTask<ResourceResult<AssetBundle>> OpenAsync(ContentFile file)
        {
            Entry entry = entries[file.Hash];
            if (entry.ready == null)
            {
                entry.ready = new UniTaskCompletionSource<ResourceResult<AssetBundle>>();
                CompleteOpenAsync(entry, file).Forget();
            }
            return entry.ready.Task;
        }

        private async UniTask CompleteOpenAsync(Entry entry, ContentFile file)
        {
            try
            {
                // Unload can reenter via Unity callbacks before the native bundle is gone.
                if (unloading.TryGetValue(file.Hash, out UniTaskCompletionSource previous))
                {
                    await previous.Task;
                }
                entry.ready.TrySetResult(await OpenFileAsync(entry, file));
            }
            catch (Exception error)
            {
                entry.ready.TrySetException(new InvalidOperationException($"Cannot open '{file.Hash}': {error.Message}", error));
            }
        }

        private async UniTask<ResourceResult<AssetBundle>> OpenFileAsync(Entry entry, ContentFile file)
        {
            IBundleProtection protection = Unprotected;
            if (file.ProtectionId != Unprotected.Id && !protections.TryGetValue(file.ProtectionId, out protection))
            {
                throw new InvalidOperationException($"Missing protection '{file.ProtectionId}'.");
            }
            string location = storage.GetLocation(file.Hash);
            if (location == null)
            {
                return new ResourceResult<AssetBundle>(ResourceFailure.NotDownloaded);
            }
            CancellationToken session = EditorContent.PlayModeEnded;
            if (!protection.CanOpenPackagedFile)
            {
                ResourceResult<string> path = await storage.GetFilePathAsync(file);
                if (!path.IsSuccess)
                {
                    return new ResourceResult<AssetBundle>(path.Failure);
                }
                location = path.Value;
            }

            Exception failure = null;
            try
            {
                if (!await OpenBundleAsync(entry, protection, location, file.Crc.Value, session, logCategory))
                {
                    return new ResourceResult<AssetBundle>(ResourceFailure.Canceled);
                }
            }
            catch (Exception error)
            {
                failure = error;
            }
            if (entry.opened != null)
            {
                return new ResourceResult<AssetBundle>(entry.opened.Bundle);
            }
            if (await storage.VerifyAsync(file))
            {
                throw new InvalidOperationException($"Opening intact bundle '{file.Hash}' failed.", failure);
            }
            storage.MarkDamaged(file.Hash);
            return new ResourceResult<AssetBundle>(ResourceFailure.FileDamaged);
        }

        public void Release(string hash)
        {
            Entry entry = entries[hash];
            if (--entry.users != 0)
            {
                return;
            }
            entries.Remove(hash);
            if (entry.opened == null)
            {
                return;
            }
            UniTaskCompletionSource completed = new UniTaskCompletionSource();
            unloading.Add(hash, completed);
            try
            {
                Unload(entry.opened);
            }
            finally
            {
                unloading.Remove(hash);
                completed.TrySetResult();
            }
        }
    }
}
