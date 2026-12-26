using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Blanketmen.Hypnos.Resource
{
    internal sealed class AdditiveSceneLoader
    {
        internal static async UniTask UnloadAsync(Scene scene, string assetId)
        {
            if (!scene.IsValid())
            {
                return;
            }
            // On Play Mode exit Unity removes the scenes itself and may never
            // complete a second unload requested from OnApplicationQuit.
            if (!scene.isLoaded || EditorContent.IsExitingPlayMode())
            {
                await UniTask.WaitUntil(() => !scene.IsValid());
                return;
            }
            AsyncOperation operation = SceneManager.UnloadSceneAsync(scene);
            if (operation == null)
            {
                throw new InvalidOperationException($"Cannot unload scene '{assetId}'.");
            }
            await operation;
        }

        private readonly Func<string, AsyncOperation> begin;
        private UniTask previousScene = UniTask.CompletedTask;

        internal AdditiveSceneLoader(Func<string, AsyncOperation> begin)
        {
            this.begin = begin;
        }

        // Unity reports the instance through sceneLoaded, not through the operation.
        // Serialize admissions so two requests for the same path cannot claim one event.
        internal async UniTask<ResourceResult<Scene>> LoadAsync(string path, Func<bool> isNeeded)
        {
            // A queued request still belongs to the session that started it.
            CancellationToken session = EditorContent.PlayModeEnded;
            UniTask previous = previousScene;
            UniTaskCompletionSource completed = new UniTaskCompletionSource();
            previousScene = completed.Task;
            await previous;
            Scene instance = default;
            SceneManager.sceneLoaded += OnSceneLoaded;
            // Leaving Play Mode can stop the player loop before the await resumes.
            Application.quitting += OnQuitting;
            try
            {
                if (session.IsCancellationRequested || !isNeeded())
                {
                    return new ResourceResult<Scene>(ResourceFailureReason.Canceled);
                }
                AsyncOperation operation = begin(path);
                if (operation != null)
                {
#if UNITY_EDITOR
                    // Unity may drop the operation without signaling completion on exit.
                    if (await operation.WithCancellation(session, cancelImmediately: true).SuppressCancellationThrow())
                    {
                        return new ResourceResult<Scene>(ResourceFailureReason.Canceled);
                    }
#else
                    await operation;
#endif
                }
                if (!instance.IsValid())
                {
                    if (!isNeeded())
                    {
                        return new ResourceResult<Scene>(ResourceFailureReason.Canceled);
                    }
                    throw new InvalidOperationException($"Cannot load scene '{path}'.");
                }
                return new ResourceResult<Scene>(instance);
            }
            finally
            {
                Detach();
                completed.TrySetResult();
            }

            void OnQuitting() => Detach();

            void Detach()
            {
                Application.quitting -= OnQuitting;
                SceneManager.sceneLoaded -= OnSceneLoaded;
            }

            void OnSceneLoaded(Scene scene, LoadSceneMode mode)
            {
                if (mode == LoadSceneMode.Additive && string.Equals(path, scene.path, StringComparison.OrdinalIgnoreCase))
                {
                    instance = scene;
                }
            }
        }
    }
}
