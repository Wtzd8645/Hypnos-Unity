using System;
using System.IO;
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
        // The Edit Mode runner serializes the fixture across domain reloads.
        [SerializeField] protected string root;
        [SerializeField] protected string releases;
        protected EditionConfig edition;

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
            edition = new EditionConfig { name = name, platform = EditorUserBuildSettings.activeBuildTarget };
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
                if (Directory.Exists(releases))
                {
                    Directory.Delete(releases, true);
                }
            }
        }

        protected AssetGroupSettings Group(string name, BundlingMode mode = BundlingMode.Together)
        {
            AssetDatabase.CreateFolder(root, name);
            AssetGroupSettings group = ScriptableObject.CreateInstance<AssetGroupSettings>();
            group.GroupName = name;
            group.Folder = AssetDatabase.LoadAssetAtPath<DefaultAsset>(root + "/" + name);
            group.Mode = mode;
            string path = root + "/" + name + ".asset";
            AssetDatabase.CreateAsset(group, path);
            edition.groupGuids.Add(AssetDatabase.AssetPathToGUID(path));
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
