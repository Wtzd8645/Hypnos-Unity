using System.Collections.Generic;
using System.IO;
using System.Linq;
using Blanketmen.Hypnos.Editor.Build;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEngine;

namespace Blanketmen.Hypnos.Tests.Editor.Resource
{
    public abstract class BuildProfileFixture : ContentBuildFixture
    {
        /// <summary>The output directory of the default content builder.</summary>
        protected static string OutputPath(string name) =>
            Path.GetFullPath(Path.Combine(ContentBuilder.ReleaseDirectoryName, name));

        private readonly List<string> profilePaths = new List<string>();
        private readonly List<string> outputs = new List<string>();
        private string[] existingFolders;
        private BuildProfile originalProfile;

        [OneTimeSetUp]
        public void RequireWindows()
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64)
            {
                Assert.Ignore("Activating the temporary 64-bit Windows Build Profile would switch the active platform.");
            }
        }

        [SetUp]
        public void RememberProject()
        {
            profilePaths.Clear();
            outputs.Clear();
            existingFolders = Directory.GetDirectories("Assets", "*", SearchOption.AllDirectories);
            originalProfile = BuildProfile.GetActiveBuildProfile();
        }

        [TearDown]
        public void RestoreProject()
        {
            try
            {
                BuildProfile.SetActiveBuildProfile(originalProfile);
            }
            finally
            {
                foreach (string path in profilePaths)
                {
                    DeleteProfile(path);
                }
                foreach (string output in outputs.Where(Directory.Exists))
                {
                    Directory.Delete(output, true);
                }
            }
        }

        private void DeleteProfile(string path)
        {
            AssetDatabase.DeleteAsset(path);
            string folder = Path.GetDirectoryName(path);
            while (Directory.Exists(folder) && !existingFolders.Contains(folder) &&
                !Directory.EnumerateFileSystemEntries(folder).Any())
            {
                AssetDatabase.DeleteAsset(folder.Replace('\\', '/'));
                folder = Path.GetDirectoryName(folder);
            }
        }

        /// <summary>Saves the config, because Build Profiles hide unsaved objects as sub-assets.</summary>
        protected void SaveConfig()
        {
            config.hideFlags = HideFlags.None;
            AssetDatabase.CreateAsset(config, root + "/" + config.name + ".asset");
        }

        /// <summary>Creates a saved Windows Build Profile. A null config leaves it without one.</summary>
        protected BuildProfile CreateProfile(string name, ContentBuildConfig component)
        {
            outputs.Add(OutputPath(name));
            GUID platform = BuildProfile.GetInstalledPlatformModules().Single(module => module.displayName == "Windows").platformGuid;
            BuildProfile profile = BuildProfile.CreateBuildProfile(platform, name);
            profilePaths.Add(AssetDatabase.GetAssetPath(profile));
            Assert.AreEqual(name, profile.name);
            if (component != null)
            {
                profile.AddComponent(component);
                EditorUtility.SetDirty(profile);
                AssetDatabase.SaveAssetIfDirty(profile);
            }
            return profile;
        }

        /// <summary>Copies only the asset file, as a file manager would, so Unity gives the copy a new GUID.</summary>
        protected BuildProfile CopyProfileFile(BuildProfile source, string name)
        {
            outputs.Add(OutputPath(name));
            string sourcePath = AssetDatabase.GetAssetPath(source);
            string path = Path.GetDirectoryName(sourcePath).Replace('\\', '/') + "/" + name + ".asset";
            profilePaths.Add(path);
            File.Copy(sourcePath, path);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return AssetDatabase.LoadAssetAtPath<BuildProfile>(path);
        }
    }
}
