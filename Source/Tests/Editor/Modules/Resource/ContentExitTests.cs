using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Blanketmen.Hypnos.Editor.Build;
using Blanketmen.Hypnos.Resource;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.Editor.Resource
{
    [Category("Behavior")]
    public sealed class ContentExitTests : ContentBuildFixture
    {
        private sealed class LateFailureReceiver : ILogReceiver
        {
            public uint category;

            public bool IsEnabled(LogLevel level, uint category) => true;

            public void Receive(LogEntry entry)
            {
                if (entry.Content.Contains("Late bundle failure"))
                {
                    category = entry.Category;
                }
                // Let Logging forward the original entry to the Console for LogAssert.
                throw new InvalidOperationException();
            }
        }

        private sealed class Header : IBundleBuildProtection, IBundleProtection, IDisposable
        {
            private int attempts;
            public readonly UniTaskCompletionSource resume = new UniTaskCompletionSource();
            public int opened;
            public int released;
            public string Id { get; }
            public bool CanOpenPackagedFile => false;

            public Header(string id) => Id = id;

            public void Protect(Stream input, Stream output)
            {
                output.WriteByte(42);
                input.CopyTo(output);
            }

            public async UniTask<OpenedBundle> OpenAsync(string location, uint crc)
            {
                int attempt = ++attempts;
                if (attempt > 2)
                {
                    await resume.Task;
                    if (attempt == 3)
                    {
                        throw new IOException("Late bundle failure");
                    }
                    throw new OperationCanceledException();
                }
                AssetBundle bundle = await AssetBundle.LoadFromFileAsync(location, crc, 1);
                if (bundle == null)
                {
                    return null;
                }
                OpenedBundle result = new OpenedBundle(bundle, this);
                if (++opened == 2)
                {
                    await resume.Task;
                }
                return result;
            }

            public void Dispose() => released++;
        }

        private static readonly string[] PlainGroups = Enumerable.Range(0, 8).Select(i => "Plain" + i).ToArray();

        [SerializeField] private PlayModeSession session = new PlayModeSession();

        [UnityTearDown]
        public IEnumerator Restore() => session.Restore();

        private void BuildInstaller()
        {
            Header header = new Header("exit");
            foreach (string name in new[] { "Held", "Protected", "Failed", "Canceled" }.Concat(PlainGroups))
            {
                AssetGroupConfig group = Group(name);
                group.IsBuiltIn = true;
                if (!PlainGroups.Contains(name))
                {
                    group.ProtectionId = header.Id;
                }
                EditorUtility.SetDirty(group);
                AssetDatabase.SaveAssetIfDirty(group);
                Prefab(name);
            }
            ContentBuilder builder = new ContentBuilder(releases, new[] { header });
            ContentBuildResult result = builder.Build(config, profileName, target);
            Assert.IsTrue(result.IsSuccess, string.Join(", ", result.Errors.Select(issue => issue.Reason)));
            string installer = Path.Combine(releases, "installer");
            Assert.IsTrue(builder.TryPrepareInstaller(profileName, target, installer, out string error), error);
        }

        [UnityTest, Timeout(45000)]
        public IEnumerator PendingBundleOpensDoNotPreventShutdownOrReleaseOfHeldProtection()
        {
            BuildInstaller();
            Group("Direct");
            SaveSceneCopy("Direct/Map.unity");
            SaveSceneCopy("Direct/Other.unity");
            // Unity can drop the first bundle opens and scenes queued behind them on exit.
            // Loading the protected prefab or a held scene first masks that timing.
            yield return session.Enter(reloadScene: false);
            yield return CheckBundleShutdown(withProtection: false);
            yield return session.Enter();
            yield return CheckBundleShutdown(withProtection: true);
        }

        private IEnumerator CheckBundleShutdown(bool withProtection)
        {
            const uint Category = 16u;
            LateFailureReceiver receiver = new LateFailureReceiver();
            Header header = new Header("exit");
            string installer = Path.Combine(releases, "installer", "Hypnos");
            AssetBundle[] initial = Resources.FindObjectsOfTypeAll<AssetBundle>();
            ResourceManager manager = new ResourceManager(new ResourceConfig(releases, protections: new[] { header }, logCategory: Category),
                new ContentStorage(releases, new FileInstallerContent(installer)));
            ResourceManager loading = new ResourceManager(new ResourceConfig(Path.Combine(releases, "loading"), editorContent: EditorContent.Direct));
            ResourceManager active = new ResourceManager(new ResourceConfig(Path.Combine(releases, "active"), editorContent: EditorContent.Direct));
            UniTask ending = default;
            UniTask loadingEnd = default;
            void OnQuit()
            {
                ending = manager.EndAsync();
                loadingEnd = loading.EndAsync();
            }
            Application.quitting += OnQuit;
            try
            {
                DisableListeners(SceneManager.GetActiveScene());
                yield return UniTask.ToCoroutine(async () =>
                {
                    Assert.IsTrue((await loading.StartAsync()).IsSuccess);
                    Assert.IsTrue((await active.StartAsync()).IsSuccess);
                    Assert.IsTrue((await manager.StartAsync()).IsSuccess);
                });
                UniTask<ResourceResult<IAssetHandle<GameObject>>>[] requests;
                if (withProtection)
                {
                    yield return UniTask.ToCoroutine(async () =>
                        Assert.IsTrue((await manager.LoadAssetAsync<GameObject>("Held/item.prefab")).IsSuccess));
                    Assert.AreEqual(1, header.opened);
                    UniTask<ResourceResult<IAssetHandle<GameObject>>> wrapped = manager.LoadAssetAsync<GameObject>("Protected/item.prefab");
                    double openedBy = EditorApplication.timeSinceStartup + 10;
                    while (header.opened < 2 && EditorApplication.timeSinceStartup < openedBy)
                    {
                        yield return null;
                    }
                    Assert.AreEqual(2, header.opened);
                    requests = new[]
                    {
                        wrapped,
                        manager.LoadAssetAsync<GameObject>("Failed/item.prefab"),
                        manager.LoadAssetAsync<GameObject>("Canceled/item.prefab")
                    };
                }
                else
                {
                    requests = PlainGroups.Select(group => manager.LoadAssetAsync<GameObject>(group + "/item.prefab")).ToArray();
                }
                Assert.IsTrue(requests.All(request => request.Status == UniTaskStatus.Pending));
                UniTask<ResourceResult<ISceneHandle>> scene = loading.LoadSceneAsync("Direct/Map.unity");
                UniTask<ResourceResult<ISceneHandle>> other = active.LoadSceneAsync("Direct/Other.unity");
                UniTask<ResourceResult<ISceneHandle>> queued = active.LoadSceneAsync("Direct/Other.unity");
                Assert.AreEqual(UniTaskStatus.Pending, scene.Status);
                Assert.AreEqual(UniTaskStatus.Pending, other.Status);
                Assert.AreEqual(UniTaskStatus.Pending, queued.Status);
                // ExitPlayMode yields another frame before requesting exit.
                EditorApplication.isPlaying = false;
                double deadline = EditorApplication.timeSinceStartup + 5;
                while ((EditorApplication.isPlaying || ending.Status == UniTaskStatus.Pending || loadingEnd.Status == UniTaskStatus.Pending ||
                    other.Status == UniTaskStatus.Pending || queued.Status == UniTaskStatus.Pending) &&
                    EditorApplication.timeSinceStartup < deadline)
                {
                    yield return null;
                }
                Assert.IsFalse(EditorApplication.isPlaying);
                Assert.AreEqual(UniTaskStatus.Succeeded, loadingEnd.Status, "Pending scene shutdown");
                Assert.AreEqual(ResourceFailureReason.Canceled, scene.GetAwaiter().GetResult().Failure);
                Assert.AreEqual(UniTaskStatus.Succeeded, other.Status, "Scene without shutdown");
                Assert.AreEqual(ResourceFailureReason.Canceled, other.GetAwaiter().GetResult().Failure);
                Assert.AreEqual(UniTaskStatus.Succeeded, queued.Status, "Queued scene without shutdown");
                Assert.AreEqual(ResourceFailureReason.Canceled, queued.GetAwaiter().GetResult().Failure);
                Assert.AreEqual(UniTaskStatus.Succeeded, ending.Status,
                    withProtection ? "Ending with pending protected opens" : "Ending with pending unprotected opens");
                foreach (UniTask<ResourceResult<IAssetHandle<GameObject>>> request in requests)
                {
                    Assert.AreEqual(ResourceFailureReason.Canceled, request.GetAwaiter().GetResult().Failure);
                }
                if (withProtection)
                {
                    Assert.AreEqual(1, header.released, "Previously held protection");
                    LogAssert.Expect(LogType.Error, new Regex("IOException: Late bundle failure"));
                    Logging.AttachReceiver(receiver);
                    header.resume.TrySetResult();
                    while (header.released < header.opened && EditorApplication.timeSinceStartup < deadline)
                    {
                        yield return null;
                    }
                    Assert.AreEqual(header.opened, header.released, "Late delivery from protection");
                    Assert.AreEqual(Category, receiver.category, "Late bundle failure category");
                }
                Assert.IsEmpty(Resources.FindObjectsOfTypeAll<AssetBundle>().Except(initial));
            }
            finally
            {
                Logging.DetachReceiver(receiver);
                Application.quitting -= OnQuit;
                active.EndAsync().Forget();
                loading.EndAsync().Forget();
                manager.EndAsync().Forget();
                header.resume.TrySetResult();
            }
        }

        [UnityTest, Timeout(45000)]
        public IEnumerator ShutdownFinishesSceneCleanupAndInstallerWorkAcrossPlayModeExit()
        {
            Group("Direct");
            SaveSceneCopy("Direct/Map.unity");
            yield return session.Enter();
            yield return CheckSceneAndInstallerShutdown();
        }

        private static void DisableListeners(Scene scene)
        {
            foreach (AudioListener listener in scene.GetRootGameObjects().SelectMany(obj => obj.GetComponentsInChildren<AudioListener>()))
            {
                listener.enabled = false;
            }
        }

        private IEnumerator CheckSceneAndInstallerShutdown()
        {
            string installer = Directory.CreateDirectory(Path.Combine(releases, "installer")).FullName;
            byte[] data = new byte[16 * 1024 * 1024];
            string hash = ContentHash.Compute(data);
            ContentFile file = new ContentFile(hash, data.Length, ContentFileKind.RawFile);
            ContentManifest manifest = new ContentManifest(new[] { file }, new[] { new ManifestEntry("Data/a.bin", ContentKind.RawFile, hash) });
            File.WriteAllBytes(Path.Combine(installer, InstallerLayout.ManifestName), manifest.Write());
            File.WriteAllBytes(Path.Combine(installer, InstallerLayout.FileListName), InstallerLayout.WriteFileList(new[] { hash }));
            File.WriteAllBytes(Path.Combine(installer, InstallerLayout.FileName(hash)), data);
            ResourceManager held = new ResourceManager(new ResourceConfig(Path.Combine(releases, "held"), editorContent: EditorContent.Direct));
            ResourceManager loading = new ResourceManager(new ResourceConfig(Path.Combine(releases, "loading"), editorContent: EditorContent.Direct));
            PackagedInstallerContent packaged = new PackagedInstallerContent(new Uri(installer).AbsoluteUri);
            ResourceManager copying = new ResourceManager(new ResourceConfig(releases), new ContentStorage(releases, packaged));
            string other = Path.Combine(releases, "startup");
            ContentStorage storage = new ContentStorage(other, packaged);
            ResourceManager starting = new ResourceManager(new ResourceConfig(other), storage);
            UniTask heldEnd = default;
            UniTask loadingEnd = default;
            UniTask copyingEnd = default;
            UniTask startingEnd = default;
            void OnQuit()
            {
                heldEnd = held.EndAsync();
                loadingEnd = loading.EndAsync();
                copyingEnd = copying.EndAsync();
                startingEnd = starting.EndAsync();
            }
            Application.quitting += OnQuit;
            try
            {
                yield return UniTask.ToCoroutine(async () =>
                {
                    Assert.IsTrue((await held.StartAsync()).IsSuccess);
                    Assert.IsTrue((await loading.StartAsync()).IsSuccess);
                    Assert.IsTrue((await copying.StartAsync()).IsSuccess);
                    // The test runner's default scene can include an audio listener in each copy.
                    DisableListeners(SceneManager.GetActiveScene());
                    ResourceResult<ISceneHandle> first = await held.LoadSceneAsync("Direct/Map.unity");
                    Assert.IsTrue(first.IsSuccess);
                    DisableListeners(first.Value.Scene);
                    await storage.ReadInstallerAsync();
                    storage.MarkDamaged(hash);
                });
                UniTask<ResourceResult> startup = starting.StartAsync();
                UniTask<ResourceResult<IRawFileHandle>> raw = copying.LoadRawFileAsync("Data/a.bin");
                UniTask<ResourceResult<ISceneHandle>> scene = loading.LoadSceneAsync("Direct/Map.unity");
                Assert.AreEqual(UniTaskStatus.Pending, scene.Status);
                EditorApplication.isPlaying = false;
                double deadline = EditorApplication.timeSinceStartup + 15;
                while ((EditorApplication.isPlaying || heldEnd.Status == UniTaskStatus.Pending ||
                    loadingEnd.Status == UniTaskStatus.Pending || copyingEnd.Status == UniTaskStatus.Pending ||
                    startingEnd.Status == UniTaskStatus.Pending) &&
                    EditorApplication.timeSinceStartup < deadline)
                {
                    yield return null;
                }
                Assert.IsFalse(EditorApplication.isPlaying);
                Assert.AreEqual(UniTaskStatus.Succeeded, heldEnd.Status, "Held scene shutdown");
                Assert.AreEqual(UniTaskStatus.Succeeded, loadingEnd.Status, "Pending scene shutdown");
                Assert.AreNotEqual(UniTaskStatus.Pending, scene.Status, "Interrupted scene");
                Assert.AreEqual(ResourceFailureReason.Canceled, scene.GetAwaiter().GetResult().Failure, "Interrupted scene");
                Assert.AreEqual(UniTaskStatus.Succeeded, copyingEnd.Status, "Packaged copy shutdown");
                Assert.AreEqual(ResourceFailureReason.Canceled, raw.GetAwaiter().GetResult().Failure, "Interrupted copy");
                Assert.AreEqual(UniTaskStatus.Succeeded, startingEnd.Status, "Installer startup shutdown");
                Assert.AreEqual(ResourceFailureReason.Canceled, startup.GetAwaiter().GetResult().Failure, "Interrupted startup");
                Assert.IsTrue(storage.IsLocal(hash), "Installer verification was left unfinished");
            }
            finally
            {
                Application.quitting -= OnQuit;
                held.EndAsync().Forget();
                loading.EndAsync().Forget();
                copying.EndAsync().Forget();
                starting.EndAsync().Forget();
            }
        }
    }
}
