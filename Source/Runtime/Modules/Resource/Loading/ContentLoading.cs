using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Blanketmen.Hypnos.Resource
{
    internal sealed class ContentLoading
    {
        private abstract class Handle<T>
        {
            private readonly string assetId;
            private Load<T> load;

            protected T Value => load != null && !load.IsReleased ? load.Value : throw new ObjectDisposedException(assetId);

            protected Handle(Load<T> load)
            {
                this.load = load;
                assetId = load.assetId;
            }

            protected UniTask ReleaseLoadAsync()
            {
                Load<T> previous = load;
                load = null;
                return previous == null || previous.IsReleased ? UniTask.CompletedTask : previous.ReleaseAsync();
            }
        }

        private sealed class AssetHandle<T> : Handle<T>, IAssetHandle<T> where T : UnityEngine.Object
        {
            public T Asset => Value;

            public AssetHandle(Load<T> load) : base(load)
            {
            }

            public void Release() => ReleaseLoadAsync().GetAwaiter().GetResult();
        }

        private sealed class RawFileHandle : Handle<string>, IRawFileHandle
        {
            public string Path => Value;

            public RawFileHandle(Load<string> load) : base(load)
            {
            }

            public void Release() => ReleaseLoadAsync().GetAwaiter().GetResult();
        }

        private sealed class SceneHandle : ISceneHandle
        {
            private readonly Load<Scene> load;

            public Scene Scene => load.IsReleased ? throw new ObjectDisposedException(load.assetId) : load.Value;

            public SceneHandle(Load<Scene> load)
            {
                this.load = load;
            }

            public UniTask ReleaseAsync() => load.ReleaseAsync();
        }

        private abstract class Load
        {
            private readonly ContentLoading owner;
            protected readonly IContentLocation location;
            public readonly string assetId;
            private readonly Type assetType;
            private int users = 1;
            private bool isPending = true;
            private UniTaskCompletionSource finished;
            private UniTaskCompletionSource retired;

            public bool IsReleased => retired != null;

            protected Load(ContentLoading owner, IContentLocation location, string assetId, Type assetType)
            {
                this.owner = owner;
                this.location = location;
                this.assetId = assetId;
                this.assetType = assetType;
            }

            public void Retain() => users++;

            protected bool IsNeeded() => users > 0 && !owner.IsStopping;

            public UniTask WaitForCompletionAsync()
            {
                if (!isPending)
                {
                    return UniTask.CompletedTask;
                }
                finished ??= new UniTaskCompletionSource();
                return finished.Task;
            }

            public UniTask ReleaseAsync()
            {
                if (IsReleased)
                {
                    return retired.Task;
                }
                return --users == 0 && !isPending ? RetireAsync() : UniTask.CompletedTask;
            }

            protected void Finish()
            {
                isPending = false;
                if (users == 0 && !owner.stopping.IsCancellationRequested)
                {
                    RetireAsync().Forget();
                }
                finished?.TrySetResult();
            }

            protected abstract UniTask UnloadAsync();

            public UniTask RetireAsync()
            {
                if (retired == null)
                {
                    retired = new UniTaskCompletionSource();
                    if (assetType != null)
                    {
                        owner.assets.Remove((assetId, assetType));
                    }
                    CompleteReleaseAsync().Forget();
                }
                return retired.Task;
            }

            private async UniTask CompleteReleaseAsync()
            {
                Exception failure = null;
                try
                {
                    await UnloadAsync();
                }
                catch (Exception error)
                {
                    failure = error;
                }
                try
                {
                    location.Dispose();
                }
                catch (Exception error)
                {
                    failure = failure == null ? error : new AggregateException(failure, error);
                }
                owner.held.Remove(this);
                if (failure == null)
                {
                    retired.TrySetResult();
                }
                else
                {
                    retired.TrySetException(failure);
                }
            }
        }

        private sealed class Load<T> : Load
        {
            private readonly UniTaskCompletionSource<ResourceResult<T>> ready = new UniTaskCompletionSource<ResourceResult<T>>();
            private readonly Func<T, string, UniTask> unload;

            public T Value { get; private set; }
            public UniTask<ResourceResult<T>> Ready => ready.Task;

            public Load(ContentLoading owner, IContentLocation location, string assetId, Type assetType, Func<T, string, UniTask> unload)
                : base(owner, location, assetId, assetType)
            {
                this.unload = unload;
            }

            protected override async UniTask UnloadAsync()
            {
                if (unload != null)
                {
                    await unload(Value, assetId);
                }
                Value = default;
            }

            public async UniTask StartAsync(Func<IContentLocation, Func<bool>, UniTask<ResourceResult<T>>> fetch)
            {
                ResourceResult<T> result;
                try
                {
                    result = await fetch(location, IsNeeded);
                    Value = result.Value;
                }
                catch (Exception error)
                {
                    Finish();
                    ready.TrySetException(new InvalidOperationException($"Cannot load '{assetId}': {error.Message}", error));
                    return;
                }
                Finish();
                ready.TrySetResult(result);
            }
        }

        private static async UniTask<ResourceResult<T>> LoadTypedAssetAsync<T>(IContentLocation location, Func<bool> isNeeded)
            where T : UnityEngine.Object
        {
            ResourceResult<UnityEngine.Object> result = await location.LoadAssetAsync(typeof(T), isNeeded);
            if (!result.IsSuccess)
            {
                return new ResourceResult<T>(result.Failure);
            }
            UnityEngine.Object asset = result.Value;
            if (asset == null || !(asset is T typed) || asset is Component)
            {
                return new ResourceResult<T>(ResourceFailureReason.TypeMismatch);
            }
            return new ResourceResult<T>(typed);
        }

        private readonly CancellationTokenSource stopping = new CancellationTokenSource();
        private readonly HashSet<Load> held = new HashSet<Load>();
        private readonly IContentProvider provider;
        private readonly Dictionary<(string, Type), Load> assets = new Dictionary<(string, Type), Load>();

        private bool IsStopping => stopping.IsCancellationRequested || EditorContent.IsExitingPlayMode();

        // Pending loads and unloading scenes remain held until cleanup finishes.
        public IEnumerable<string> HeldAssetIds => held.Select(load => load.assetId);

        public ContentLoading(IContentProvider provider)
        {
            this.provider = provider;
        }

        public void CancelPending() => stopping.Cancel();

        public async UniTask StopAsync()
        {
            Load[] remaining = held.ToArray();
            foreach (Load load in remaining)
            {
                await load.WaitForCompletionAsync();
            }
            List<Exception> errors = new List<Exception>();
            foreach (Load load in remaining)
            {
                try
                {
                    await load.RetireAsync();
                }
                catch (Exception error)
                {
                    errors.Add(error);
                }
            }
            stopping.Dispose();
            if (errors.Count > 0)
            {
                throw new AggregateException("Content release failed.", errors);
            }
        }

        public UniTask<ResourceResult<IAssetHandle<T>>> LoadAssetAsync<T>(string assetId, CancellationToken cancellationToken)
            where T : UnityEngine.Object
        {
            return LoadAsync<T, IAssetHandle<T>>(assetId, ContentKind.Asset, cancellationToken, LoadTypedAssetAsync<T>,
                load => new AssetHandle<T>(load));
        }

        public UniTask<ResourceResult<ISceneHandle>> LoadSceneAsync(string assetId, CancellationToken cancellationToken)
        {
            return LoadAsync<Scene, ISceneHandle>(assetId, ContentKind.Scene, cancellationToken,
                (location, isNeeded) => location.LoadSceneAsync(isNeeded), load => new SceneHandle(load), AdditiveSceneLoader.UnloadAsync);
        }

        public UniTask<ResourceResult<IRawFileHandle>> LoadRawFileAsync(string assetId, CancellationToken cancellationToken)
        {
            return LoadAsync<string, IRawFileHandle>(assetId, ContentKind.RawFile, cancellationToken,
                (location, _) => location.GetFilePathAsync(), load => new RawFileHandle(load));
        }

        private async UniTask<ResourceResult<THandle>> LoadAsync<T, THandle>(string assetId, ContentKind kind, CancellationToken token,
            Func<IContentLocation, Func<bool>, UniTask<ResourceResult<T>>> fetch, Func<Load<T>, THandle> create,
            Func<T, string, UniTask> unload = null)
        {
            if (token.IsCancellationRequested || IsStopping)
            {
                return new ResourceResult<THandle>(ResourceFailureReason.Canceled);
            }
            Load<T> load;
            if (kind == ContentKind.Asset && assets.TryGetValue((assetId, typeof(T)), out Load shared))
            {
                load = (Load<T>)shared;
                load.Retain();
            }
            else
            {
                ResourceResult<IContentLocation> location = provider.Locate(assetId, kind);
                if (!location.IsSuccess)
                {
                    return new ResourceResult<THandle>(location.Failure);
                }
                load = new Load<T>(this, location.Value, assetId, kind == ContentKind.Asset ? typeof(T) : null, unload);
                held.Add(load);
                if (kind == ContentKind.Asset)
                {
                    assets.Add((assetId, typeof(T)), load);
                }
                load.StartAsync(fetch).Forget();
            }

            Exception failure = null;
            bool hasHandle = false;
            try
            {
                ResourceResult<T> result = await load.Ready.AttachExternalCancellation(token)
                    .AttachExternalCancellation(stopping.Token);
                if (token.IsCancellationRequested || IsStopping)
                {
                    return new ResourceResult<THandle>(ResourceFailureReason.Canceled);
                }
                if (!result.IsSuccess)
                {
                    return new ResourceResult<THandle>(result.Failure);
                }
                hasHandle = true;
                return new ResourceResult<THandle>(create(load));
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested || stopping.IsCancellationRequested)
            {
                await UniTask.SwitchToMainThread();
                return new ResourceResult<THandle>(ResourceFailureReason.Canceled);
            }
            catch (Exception error)
            {
                failure = error;
                throw;
            }
            finally
            {
                if (!hasHandle)
                {
                    try
                    {
                        await load.ReleaseAsync();
                    }
                    catch (Exception error) when (failure != null)
                    {
                        throw new AggregateException(failure, error);
                    }
                }
            }
        }
    }
}
