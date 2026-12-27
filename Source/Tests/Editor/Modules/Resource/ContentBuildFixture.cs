using System;
using System.IO;
using System.Linq;
using Blanketmen.Hypnos.Editor.Build;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Blanketmen.Hypnos.Tests.Editor.Resource
{
    public abstract class ContentBuildFixture
    {
        /// <summary>
        /// Creates a random Build Profile name. It is short because published paths add two long hashes and must fit
        /// the Windows path limit, and starts with a letter so that changing its case always changes the name.
        /// </summary>
        protected static string CreateProfileName() => "p" + Guid.NewGuid().ToString("N").Substring(0, 11);

        // The Edit Mode runner serializes the fixture across domain reloads.
        [SerializeField] protected string root;
        [SerializeField] protected string releases;
        protected ContentBuildConfig config;
        protected string profileName;
        protected BuildTarget target;

        [SetUp]
        public void CreateWorkspace()
        {
            // NUnit repeats SetUp when resuming a test after entering Play Mode.
            if (EditorApplication.isPlaying && root != null)
            {
                return;
            }
            string name = "Content" + Guid.NewGuid().ToString("N");
            root = "Assets/" + name;
            releases = Path.Combine(Path.GetTempPath(), name);
            config = ScriptableObject.CreateInstance<ContentBuildConfig>();
            config.name = name;
            // Content builds load scenes, which destroys other unsaved objects.
            config.hideFlags = HideFlags.HideAndDontSave;
            profileName = CreateProfileName();
            target = EditorUserBuildSettings.activeBuildTarget;
            AssetDatabase.CreateFolder("Assets", name);
        }

        [TearDown]
        public void DeleteWorkspace()
        {
            try
            {
                Assert.IsTrue(AssetDatabase.DeleteAsset(root));
            }
            finally
            {
                if (config != null && !EditorUtility.IsPersistent(config))
                {
                    UnityEngine.Object.DestroyImmediate(config);
                }
                if (Directory.Exists(releases))
                {
                    Directory.Delete(releases, true);
                }
            }
        }

        protected AssetGroupConfig Group(string name, BundlingMode mode = BundlingMode.Together)
        {
            AssetDatabase.CreateFolder(root, name);
            AssetGroupConfig group = ScriptableObject.CreateInstance<AssetGroupConfig>();
            group.GroupName = name;
            group.Folder = AssetDatabase.LoadAssetAtPath<DefaultAsset>(root + "/" + name);
            group.Mode = mode;
            string path = root + "/" + name + ".asset";
            AssetDatabase.CreateAsset(group, path);
            config.Groups = config.Groups.Append(group).ToArray();
            return group;
        }

        protected string SaveSceneCopy(string relativePath)
        {
            string path = root + "/" + relativePath;
            Assert.IsTrue(EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), path, true));
            return path;
        }

        protected void Write(string relativePath, string text = "data")
        {
            string path = root + "/" + relativePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        }

        protected Material MaterialAsset(string path)
        {
            Material material = new Material(Shader.Find("Unlit/Texture"));
            AssetDatabase.CreateAsset(material, root + "/" + path);
            return material;
        }

        protected void Prefab(string name, params Material[] materials)
        {
            GameObject instance = new GameObject(name);
            try
            {
                instance.AddComponent<MeshRenderer>().sharedMaterials = materials;
                Assert.IsNotNull(PrefabUtility.SaveAsPrefabAsset(instance, root + "/" + name + "/item.prefab"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }
    }
}
