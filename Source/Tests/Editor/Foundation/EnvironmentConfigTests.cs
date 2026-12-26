using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Blanketmen.Hypnos.Tests.Foundation
{
    [Category("Behavior")]
    public class EnvironmentConfigTests
    {
        [Test]
        public void AssetWrittenBeforeTheAssemblyChangeRetainsAllSettings()
        {
            const string Path = "Packages/com.blanketmen.hypnos/Resource/Tests/Foundation/EnvironmentConfig.asset";
            EnvironmentConfig config = AssetDatabase.LoadAssetAtPath<EnvironmentConfig>(Path);

            Assert.IsTrue(config != null);
            Assert.IsFalse(config.runInBackground);
            Assert.IsFalse(config.neverSleepScreen);
            Assert.AreEqual(90, config.targetFrameRate);
            Assert.AreEqual(new Vector2(1920, 1080), config.maxScreenResolution);
        }
    }
}
