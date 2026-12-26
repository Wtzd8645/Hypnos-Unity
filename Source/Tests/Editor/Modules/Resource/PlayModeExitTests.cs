using System;
using System.Collections;
using System.IO;
using System.Threading;
using Blanketmen.Hypnos.Resource;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.Editor.Resource
{
    [Category("Behavior")]
    public class PlayModeExitTests
    {
        private sealed class DelayedSource : IContentSource
        {
            public readonly UniTaskCompletionSource<ContentSourceResult> response = new UniTaskCompletionSource<ContentSourceResult>();
            public CancellationToken Token { get; private set; }

            public UniTask<ContentSourceResult> FetchAsync(string fileName, long offset, IContentReceiver receiver, CancellationToken token)
            {
                Token = token;
                receiver.Begin(0);
                receiver.Write(new byte[] { 1 }, 0, 1);
                return response.Task;
            }
        }

        [SerializeField] private PlayModeSession session = new PlayModeSession();
        private ResourceManager manager;
        private UniTask ending;

        private void OnQuitting() => ending = manager.EndAsync();

        [UnityTest, Timeout(45000)]
        public IEnumerator ShutdownCompletesWhenTheSourceReturnsAfterLeavingPlayMode()
        {
            yield return session.Enter();
            string directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
            DelayedSource source = new DelayedSource();
            manager = new ResourceManager(new ResourceConfig(directory, source),
                new ContentStorage(directory, new FileInstallerContent(Path.Combine(directory, "installer"))));
            Application.quitting += OnQuitting;
            try
            {
                yield return UniTask.ToCoroutine(async () => Assert.IsTrue((await manager.StartAsync()).IsSuccess));
                UniTask<ResourceResult> fetch = manager.FetchManifestAsync(new string('a', 64));
                Assert.AreEqual(UniTaskStatus.Pending, fetch.Status);
                yield return new ExitPlayMode();
                double deadline = EditorApplication.timeSinceStartup + 10;
                while (!source.Token.IsCancellationRequested && EditorApplication.timeSinceStartup < deadline)
                {
                    yield return null;
                }
                Assert.IsTrue(source.Token.IsCancellationRequested);
                Assert.AreEqual(UniTaskStatus.Pending, ending.Status);
                source.response.TrySetResult(ContentSourceResult.TemporaryFailure);
                while ((ending.Status == UniTaskStatus.Pending || fetch.Status == UniTaskStatus.Pending) &&
                    EditorApplication.timeSinceStartup < deadline)
                {
                    yield return null;
                }
                Assert.AreEqual(UniTaskStatus.Succeeded, ending.Status);
                Assert.AreEqual(UniTaskStatus.Succeeded, fetch.Status);
                Assert.AreEqual(ResourceFailureReason.Canceled, fetch.GetAwaiter().GetResult().Failure);
            }
            finally
            {
                Application.quitting -= OnQuitting;
                source.response.TrySetResult(ContentSourceResult.TemporaryFailure);
                manager.EndAsync().Forget();
                Directory.Delete(directory, true);
            }
        }

        [UnityTearDown]
        public IEnumerator LeavePlayMode() => session.Restore();
    }
}
