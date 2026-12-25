using System;
using System.IO;
using System.Linq;
using Blanketmen.Hypnos.Editor.Build;
using Blanketmen.Hypnos.Tests.Resource;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.Editor.Resource
{
    public sealed class PlayModeContent : ContentBuildFixture, IPrebuildSetup, IPostBuildCleanup
    {
        private const string Output = "Temp/HypnosPlayModeContent";

        private sealed class Header : IBundleBuildProtection
        {
            public string Id { get; }

            public Header(string id)
            {
                Id = id;
            }

            public void Protect(Stream bundle, Stream destination)
            {
                destination.WriteByte(42);
                bundle.CopyTo(destination);
            }
        }

        public void Setup()
        {
            CreateWorkspace();
            try
            {
                CreateAssets();
                ContentBuilder builder = new ContentBuilder(releases, new[] { new Header("header") });
                ContentBuildResult build = builder.Build(edition);
                Assert.IsTrue(build.IsSuccess, string.Join(", ", build.Errors.Select(issue => issue.Reason)));
                Assert.IsTrue(builder.TryPrepareInstaller(edition, Path.GetFullPath(Output + "/installer"), out string error), error);
                Directory.CreateDirectory(Output + "/release");
                foreach (string file in Directory.GetFiles(build.DirectoryPath))
                {
                    File.Copy(file, Path.Combine(Output, "release", Path.GetFileName(file)));
                }
                File.WriteAllText(Output + "/version", build.VersionId);
            }
            catch
            {
                Cleanup();
                throw;
            }
            finally
            {
                DeleteWorkspace();
            }
        }

        private void CreateAssets()
        {
            foreach (string name in new[] { "First", "Second", "Protected", "Levels", "Data", "UI" })
            {
                AssetGroupSettings group = Group(name, name == "Data" ? BundlingMode.RawFile : BundlingMode.Together);
                group.IsBuiltIn = true;
                if (name == "Protected")
                {
                    group.ProtectionId = "header";
                }
                EditorUtility.SetDirty(group);
                AssetDatabase.SaveAssetIfDirty(group);
            }
            Texture2D texture = new Texture2D(4, 4);
            AssetDatabase.CreateAsset(texture, root + "/texture.asset");
            Material material = MaterialAsset("shared.mat");
            material.mainTexture = texture;
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            Prefab("First", material);
            Prefab("Second", material);
            Prefab("Protected", material);
            GameObject ui = new GameObject("Panel", typeof(RectTransform), typeof(TestPanel));
            try
            {
                Assert.IsNotNull(PrefabUtility.SaveAsPrefabAsset(ui, root + "/UI/Panel.prefab"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(ui);
            }
            Write("Data/file.bin", new string('x', 180003));

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                Assert.IsTrue(EditorSceneManager.SaveScene(scene, root + "/Levels/Map.unity"));
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        public void Cleanup()
        {
            if (Directory.Exists(Output))
            {
                Directory.Delete(Output, true);
            }
        }
    }
}
