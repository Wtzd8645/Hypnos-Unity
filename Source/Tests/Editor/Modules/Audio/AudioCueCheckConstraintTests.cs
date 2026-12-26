using System;
using System.IO;
using Blanketmen.Hypnos.Audio;
using Blanketmen.Hypnos.Editor.Audio;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Blanketmen.Hypnos.Tests.Editor.Audio
{
    [Category("ConstraintCheck")]
    public sealed class AudioCueCheckConstraintTests
    {
        private string folder;
        private AudioConfig config;

        [SetUp]
        public void SetUp()
        {
            folder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", Guid.NewGuid().ToString("N")));
            config = ScriptableObject.CreateInstance<AudioConfig>();
            AssetDatabase.CreateAsset(config, folder + "/Config.asset");
        }

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(folder);
        }

        [Test]
        public void CheckingPreservesLoadedAndUnloadedAssets()
        {
            AudioCue loaded = ScriptableObject.CreateInstance<AudioCue>();
            AudioCue cold = ScriptableObject.CreateInstance<AudioCue>();
            Other.AudioCue unrelated = ScriptableObject.CreateInstance<Other.AudioCue>();
            string coldPath = folder + "/Cold.asset";
            string unrelatedPath = folder + "/Other.asset";
            string containerPath = folder + "/Container.asset";
            AssetDatabase.CreateAsset(loaded, folder + "/Loaded.asset");
            AssetDatabase.CreateAsset(cold, coldPath);
            AssetDatabase.CreateAsset(unrelated, unrelatedPath);
            AudioConfig container = ScriptableObject.CreateInstance<AudioConfig>();
            AudioCue embedded = ScriptableObject.CreateInstance<AudioCue>();
            AssetDatabase.CreateAsset(container, containerPath);
            AssetDatabase.AddObjectToAsset(embedded, container);
            EditorUtility.SetDirty(container);
            AssetDatabase.SaveAssetIfDirty(container);
            AssetDatabase.ImportAsset(containerPath);
            Resources.UnloadAsset(embedded);
            Resources.UnloadAsset(container);
            Resources.UnloadAsset(cold);
            Resources.UnloadAsset(unrelated);
            Assert.That(AssetDatabase.IsMainAssetAtPathLoaded(containerPath), Is.False);
            Assert.That(AssetDatabase.IsMainAssetAtPathLoaded(coldPath), Is.False);
            Assert.That(AssetDatabase.IsMainAssetAtPathLoaded(unrelatedPath), Is.False);

            AudioCueCheck.Run(config);

            Assert.That(loaded != null && config != null, Is.True);
            Assert.That(AssetDatabase.IsMainAssetAtPathLoaded(containerPath), Is.False);
            Assert.That(AssetDatabase.IsMainAssetAtPathLoaded(coldPath), Is.False);
            Assert.That(AssetDatabase.IsMainAssetAtPathLoaded(unrelatedPath), Is.False);
        }

        [Test]
        public void CheckingAnUnloadedCueLeavesItsReferencedClipUnloaded()
        {
            string clipPath = folder + "/Sound.asset";
            AudioClip clip = AudioClip.Create("Sound", 8000, 1, 8000, false);
            AssetDatabase.CreateAsset(clip, clipPath);
            AudioCue cue = ScriptableObject.CreateInstance<AudioCue>();
            using (SerializedObject data = new SerializedObject(cue))
            {
                SerializedProperty clips = data.FindProperty("clips");
                clips.arraySize = 1;
                clips.GetArrayElementAtIndex(0).objectReferenceValue = clip;
                data.ApplyModifiedPropertiesWithoutUndo();
            }
            AssetDatabase.CreateAsset(cue, folder + "/Cue.asset");
            Resources.UnloadAsset(cue);
            Resources.UnloadAsset(clip);
            Assert.That(AssetDatabase.IsMainAssetAtPathLoaded(clipPath), Is.False);

            AudioCueCheck.Run(config);

            Assert.That(AssetDatabase.IsMainAssetAtPathLoaded(clipPath), Is.False);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void CheckingLeavesPrefabContainersUnloaded(bool isHypnosCue)
        {
            string template = folder + "/Template.prefab";
            GameObject root = new GameObject("Template");
            try
            {
                PrefabUtility.SaveAsPrefabAsset(root, template);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
            ScriptableObject embedded = isHypnosCue
                ? ScriptableObject.CreateInstance<AudioCue>()
                : ScriptableObject.CreateInstance<Other.AudioCue>();
            // Import a fresh prefab without loading its hierarchy. Unity 2021 does not
            // persist the added sub-asset with SaveAssetIfDirty on an imported prefab.
            string assetPath = folder + "/Embedded.asset";
            AssetDatabase.CreateAsset(embedded, assetPath);
            string text = File.ReadAllText(assetPath);
            string path = folder + "/Cold.prefab";
            File.WriteAllText(path, File.ReadAllText(template) + text.Substring(text.IndexOf("--- !u!", StringComparison.Ordinal)));
            AssetDatabase.DeleteAsset(assetPath);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            Assert.That(AssetDatabase.FindAssets("t:AudioCue"), Does.Contain(AssetDatabase.AssetPathToGUID(path)));
            Assert.That(AssetDatabase.IsMainAssetAtPathLoaded(path), Is.False);

            AudioCueCheck.Run(config);

            Assert.That(AssetDatabase.IsMainAssetAtPathLoaded(path), Is.False);
        }
    }
}
