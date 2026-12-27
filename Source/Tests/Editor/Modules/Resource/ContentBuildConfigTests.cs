using System.Linq;
using Blanketmen.Hypnos.Editor.Build;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build.Profile;

namespace Blanketmen.Hypnos.Tests.Editor.Resource
{
    [Category("Behavior")]
    public sealed class ContentBuildConfigTests : BuildProfileFixture
    {
        [Test]
        public void ProfilesShareTheSavedConfigAndItsGroupOrder()
        {
            string[] groups = new[] { Group("Second"), Group("First") }.Select(AssetDatabase.GetAssetPath).ToArray();
            SaveConfig();
            string configPath = AssetDatabase.GetAssetPath(config);
            string[] profiles = new[] { CreateProfile(profileName, config), CreateProfile(CreateProfileName(), config) }
                .Select(AssetDatabase.GetAssetPath).ToArray();
            foreach (string path in profiles.Append(configPath))
            {
                // Build Profiles store each reference in a sub-asset.
                foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
                {
                    UnityEngine.Resources.UnloadAsset(asset);
                }
                Assert.IsFalse(AssetDatabase.IsMainAssetAtPathLoaded(path), path);
            }

            foreach (string path in profiles)
            {
                ContentBuildConfig loaded = AssetDatabase.LoadAssetAtPath<BuildProfile>(path).GetComponent<ContentBuildConfig>();
                Assert.AreEqual(configPath, AssetDatabase.GetAssetPath(loaded));
                CollectionAssert.AreEqual(groups, loaded.Groups.Select(AssetDatabase.GetAssetPath));
            }
        }
    }
}
