using System;
using System.IO;
using Blanketmen.Hypnos.Editor.Build;
using NUnit.Framework;
using UnityEditor;

namespace Blanketmen.Hypnos.Tests.Editor.Resource
{
    [Category("Behavior")]
    public class BuildConfigFileTests
    {
        private static void CheckEdition(BuildConfig config)
        {
            Assert.AreEqual(1, config.editionConfigs.Count);
            EditionConfig edition = config.editionConfigs[0];
            Assert.AreEqual(7, edition.id);
            Assert.AreEqual("Game & Tools", edition.name);
            Assert.AreEqual("2.1.3", edition.version);
            Assert.AreEqual(44, edition.buildVersion);
            Assert.AreEqual(BuildTarget.StandaloneWindows64, edition.platform);
        }

        [Test]
        public void ReadingAndSavingExistingXmlPreservesAllEditionFields()
        {
            string directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                string path = Path.Combine(directory, "BuildConfig.xml");
                File.WriteAllText(path, "<BuildConfig><editionConfigs><EditionConfig>" +
                    "<id>7</id><name>Game &amp; Tools</name><version>2.1.3</version><buildVersion>44</buildVersion>" +
                    "<platform>StandaloneWindows64</platform></EditionConfig></editionConfigs></BuildConfig>");
                BuildConfig config = BuildConfigFile.Load(path);
                CheckEdition(config);
                Assert.IsEmpty(config.editionConfigs[0].groupGuids);
                string guid = Guid.NewGuid().ToString("N");
                config.editionConfigs[0].groupGuids.Add(guid);
                File.Delete(path);
                BuildConfigFile.Save(config, path);
                BuildConfig saved = BuildConfigFile.Load(path);
                CheckEdition(saved);
                CollectionAssert.AreEqual(new[] { guid }, saved.editionConfigs[0].groupGuids);
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }
    }
}
