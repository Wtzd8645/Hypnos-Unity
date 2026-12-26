using System;
using System.IO;
using Blanketmen.Hypnos.Resource;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.Editor.Resource
{
    [Category("Behavior")]
    public class ResourceArgumentTests
    {
        [Test]
        public void InvalidVersionAndAssetIdsThrowWithTheOffendingId()
        {
            string directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                ResourceManager manager = new ResourceManager(new ResourceConfig(directory));
                const string Version = "../invalid";
                const string Id = " ";
                StringAssert.Contains(Version, Assert.Catch<ArgumentException>(() => manager.FetchManifestAsync(Version)).Message);
                StringAssert.Contains(Version, Assert.Catch<ArgumentException>(() => manager.ActivateAsync(Version)).Message);
                StringAssert.Contains(Version, Assert.Catch<ArgumentException>(() => manager.GetRequiredBytes(Version, new DownloadScope(tags: new[] { "tag" }))).Message);
                Assert.Catch<ArgumentException>(() => manager.LoadSceneAsync(Id));
                Assert.Catch<ArgumentException>(() => manager.LoadRawFileAsync(Id));
                Assert.Catch<ArgumentException>(() => manager.LoadAssetAsync<UnityEngine.Object>(Id));
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }
    }
}
