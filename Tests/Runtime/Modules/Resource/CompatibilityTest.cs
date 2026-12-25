#if UNITY_EDITOR
using System.Collections;
using System.IO;
using Blanketmen.Hypnos.Resource;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEditor.PackageManager;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.Resource
{
    [Category("Behavior")]
    public class CompatibilityTest : UpdateTestBase
    {
        [UnityTest, Timeout(10000)]
        public IEnumerator PublishedFilesAndAnExistingInstallationRemainReadable() => UniTask.ToCoroutine(async () =>
        {
            const string Version = "82e4f8725cb0bb727d6c898bc6ae700539a54c7ed1b585a8a6595b1063e568fa";
            const string First = "be921028f526bbc8cf3fdbc0d9129df5256dd0b1371420716385f9f0de6d8888";
            const string Second = "7d8676ca79e11501cc093d5096fb3d820cbe8a94c99dd5d1eb358d6041a8b340";
            string root = Path.Combine(PackageInfo.FindForAssembly(typeof(ResourceModule).Assembly).resolvedPath,
                "Tests/Runtime/Modules/Resource/Compatibility~");
            source.respond = (name, offset, receiver, token) => UniTask.FromResult(Send(receiver,
                File.ReadAllBytes(Path.Combine(root, "Published", name)), offset));
            DownloadScope scope = new DownloadScope(tags: new[] { "sample" });
            ResourceModule fresh = new ResourceModule(new ResourceOptions(directory, source), storage);
            await fresh.StartAsync();
            Assert.IsTrue((await fresh.FetchManifestAsync(Version)).IsSuccess);
            Assert.IsTrue((await fresh.DownloadAsync(Version, scope)).IsSuccess);
            CollectionAssert.AreEqual(new byte[] { 0, 12, 1, 255 }, File.ReadAllBytes(storage.GetLocation(First)));
            CollectionAssert.AreEqual(new byte[] { 0, 12, 2, 255 }, File.ReadAllBytes(storage.GetLocation(Second)));

            string copy = CopyStorage(Path.Combine(root, "Storage"));
            ContentStorage installed = new ContentStorage(copy, new FileInstallerContent(Path.Combine(copy, "installer")));
            source.calls.Clear();
            ResourceModule existing = new ResourceModule(new ResourceOptions(copy, source), installed);
            Assert.IsTrue((await existing.StartAsync()).IsSuccess);
            Assert.AreEqual(Version, existing.CurrentVersionId);
            Assert.AreEqual(4, existing.GetRequiredBytes(Version, scope).Value);
            Assert.IsTrue((await existing.DownloadAsync(Version, scope)).IsSuccess);
            CollectionAssert.AreEqual(new[] { (Second, 0L) }, source.calls);
            CollectionAssert.AreEqual(new byte[] { 0, 12, 1, 255 }, File.ReadAllBytes(installed.GetLocation(First)));
            CollectionAssert.AreEqual(new byte[] { 0, 12, 2, 255 }, File.ReadAllBytes(installed.GetLocation(Second)));
        });
    }
}
#endif
