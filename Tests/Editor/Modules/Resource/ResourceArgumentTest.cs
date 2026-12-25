using System;
using System.IO;
using Blanketmen.Hypnos.Resource;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.Editor.Resource
{
    [Category("Behavior")]
    public class ResourceArgumentTest
    {
        [Test]
        public void InvalidVersionAndAssetIdsThrowWithTheOffendingId()
        {
            string directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                ResourceModule module = new ResourceModule(new ResourceOptions(directory));
                const string Version = "../invalid";
                const string Id = " ";
                StringAssert.Contains(Version, Assert.Catch<ArgumentException>(() => module.FetchManifestAsync(Version)).Message);
                StringAssert.Contains(Version, Assert.Catch<ArgumentException>(() => module.ActivateAsync(Version)).Message);
                StringAssert.Contains(Version, Assert.Catch<ArgumentException>(() => module.GetRequiredBytes(Version, new DownloadScope(tags: new[] { "tag" }))).Message);
                Assert.Catch<ArgumentException>(() => module.LoadSceneAsync(Id));
                Assert.Catch<ArgumentException>(() => module.LoadRawFileAsync(Id));
                Assert.Catch<ArgumentException>(() => module.LoadAssetAsync<UnityEngine.Object>(Id));
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }
    }
}
