using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Blanketmen.Hypnos.Audio;
using Blanketmen.Hypnos.Editor.Audio;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Issue = Blanketmen.Hypnos.Editor.Audio.AudioCueCheck.Issue;

namespace Blanketmen.Hypnos.Tests.Editor.Audio
{
    [Category("Behavior")]
    public sealed class AudioCueCheckTests
    {
        private static void SetCategories(AudioConfig asset, params string[] names)
        {
            using SerializedObject data = new SerializedObject(asset);
            SerializedProperty categories = data.FindProperty("categories");
            categories.arraySize = names.Length;
            for (int i = 0; i < names.Length; i++)
            {
                categories.GetArrayElementAtIndex(i).FindPropertyRelative("name").stringValue = names[i];
            }
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetCue(AudioCue asset, string category, params AudioClip[] sounds)
        {
            using SerializedObject data = new SerializedObject(asset);
            data.FindProperty("category").stringValue = category;
            SerializedProperty clips = data.FindProperty("clips");
            clips.arraySize = sounds.Length;
            for (int i = 0; i < sounds.Length; i++)
            {
                clips.GetArrayElementAtIndex(i).objectReferenceValue = sounds[i];
            }
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private string folder;
        private AudioConfig config;
        private AudioClip clip;

        [SetUp]
        public void SetUp()
        {
            folder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", Guid.NewGuid().ToString("N")));
            config = ScriptableObject.CreateInstance<AudioConfig>();
            SetCategories(config, "Original");
            AssetDatabase.CreateAsset(config, folder + "/Config.asset");
            clip = AudioClip.Create("Test", 8000, 1, 8000, false);
            AssetDatabase.CreateAsset(clip, folder + "/Test.asset");
        }

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(folder);
        }

        private AudioCue CreateCue(string name)
        {
            AudioCue cue = ScriptableObject.CreateInstance<AudioCue>();
            SetCue(cue, "Fx");
            AssetDatabase.CreateAsset(cue, folder + "/" + name + ".asset");
            return cue;
        }

        [Test]
        public void ReportsEachIssueByPathUsingUnsavedContentWithoutSavingOrDiscardingEdits()
        {
            AudioCue empty = CreateCue("Empty");
            AudioCue missing = CreateCue("Missing");
            AudioCue unknown = CreateCue("Unknown");
            AudioCue valid = CreateCue("Valid");
            SetCategories(config, "Fx", " ", "Fx");
            SetCue(missing, "Fx", clip, null);
            SetCue(unknown, "fx", clip);
            SetCue(valid, "Fx", clip);
            ScriptableObject[] assets = { config, empty, missing, unknown, valid };
            foreach (ScriptableObject asset in assets)
            {
                if (asset != empty)
                {
                    EditorUtility.SetDirty(asset);
                }
            }
            string[] paths = assets.Select(asset => AssetDatabase.GetAssetPath(asset)).ToArray();
            byte[][] files = paths.Select(File.ReadAllBytes).ToArray();
            bool[] dirty = assets.Select(asset => EditorUtility.IsDirty(asset)).ToArray();
            string[] edits = assets.Select(asset => EditorJsonUtility.ToJson(asset)).ToArray();

            AudioCueCheckResult result = AudioCueCheck.Run(config);

            Assert.That(result.HasPassed, Is.False);
            Assert.That(result.Incomplete.Where(item => paths.Contains(item.path)), Is.Empty);
            Assert.That(result.Issues.Where(item => paths.Contains(item.path)).Select(item => (item.path, item.reason)),
                Is.EquivalentTo(new[]
                {
                    (paths[0], Issue.EmptyCategoryName), (paths[0], Issue.DuplicateCategoryName),
                    (paths[1], Issue.NoClips), (paths[2], Issue.MissingClip), (paths[3], Issue.UnknownCategory)
                }));
            for (int i = 0; i < paths.Length; i++)
            {
                Assert.That(File.ReadAllBytes(paths[i]), Is.EqualTo(files[i]), paths[i]);
                Assert.That(EditorJsonUtility.ToJson(assets[i]), Is.EqualTo(edits[i]), paths[i]);
                Assert.That(EditorUtility.IsDirty(assets[i]), Is.EqualTo(dirty[i]), paths[i]);
            }
        }

        private string EmbeddedCueText(bool withSibling, params AudioClip[] siblingClips)
        {
            string path = folder + "/Template.asset";
            AudioConfig container = ScriptableObject.CreateInstance<AudioConfig>();
            AssetDatabase.CreateAsset(container, path);
            AudioCue cue = ScriptableObject.CreateInstance<AudioCue>();
            cue.name = "Embedded";
            AssetDatabase.AddObjectToAsset(cue, container);
            if (withSibling)
            {
                AudioCue sibling = ScriptableObject.CreateInstance<AudioCue>();
                sibling.name = "Sibling";
                SetCue(sibling, "Original", siblingClips);
                AssetDatabase.AddObjectToAsset(sibling, container);
            }
            EditorUtility.SetDirty(container);
            AssetDatabase.SaveAssetIfDirty(container);
            string text = File.ReadAllText(path);
            AssetDatabase.DeleteAsset(path);

            // Document order depends on Unity's local IDs. Damage the last cue only.
            string[] documents = Regex.Split(text, @"(?m)(?=^--- !u!)");
            string main = documents.Single(doc => doc.Contains("  categories:"));
            string readable = withSibling ? documents.Single(doc => doc.Contains("  m_Name: Sibling")) : "";
            return documents[0] + main + readable + documents.Single(doc => doc.Contains("  m_Name: Embedded"));
        }

        [TestCase("conflict", false)]
        [TestCase("conflict", true)]
        [TestCase("container conflict", true)]
        [TestCase("missing header", true)]
        [TestCase("truncated", false)]
        [TestCase("truncated", true)]
        [TestCase("truncated reference", true)]
        [TestCase("truncated payload", true)]
        [TestCase("truncated sibling", true)]
#if UNITY_6000_0_OR_NEWER
        [TestCase("missing script", false)]
        [TestCase("missing script", true)]
#endif
        public void UnreadableCueIsIncompleteAndCannotPass(string damage, bool isEmbedded)
        {
            bool withSibling = damage == "truncated sibling";
            string text;
            string otherScript = "";
            if (damage == "missing header")
            {
                string[] documents = Regex.Split(EmbeddedCueText(true, clip), @"(?m)(?=^--- !u!)");
                // Join the broken cue to the container, leaving the healthy cue searchable.
                string headerless = documents[3].Substring(documents[3].IndexOf('\n') + 1);
                text = documents[0] + documents[1] + headerless + documents[2];
            }
            else if (isEmbedded)
            {
                text = EmbeddedCueText(withSibling);
            }
            else
            {
                string template = AssetDatabase.GetAssetPath(CreateCue("Template"));
                text = File.ReadAllText(template);
                AssetDatabase.DeleteAsset(template);
                if (damage == "conflict")
                {
                    // Only the second side's script GUID identifies the cue.
                    otherScript = File.ReadLines(AssetDatabase.GetAssetPath(config))
                        .Single(line => line.StartsWith("  m_Script:", StringComparison.Ordinal)) + "\n";
                    text = Regex.Replace(text, @"(?m)^  m_EditorClassIdentifier:.*\n", "");
                }
            }

            int script = damage == "container conflict"
                ? text.IndexOf("  m_Script:", StringComparison.Ordinal)
                : text.LastIndexOf("  m_Script:", StringComparison.Ordinal);
            Assert.That(script, Is.Positive);
            int end = text.IndexOf('\n', script);
            int guid = text.IndexOf("guid: ", script, StringComparison.Ordinal) + 6;
            string damaged = damage switch
            {
                "missing header" => text,
                "conflict" or "container conflict" => text.Insert(end + 1, ">>>>>>> incoming\n")
                    .Insert(script, $"<<<<<<< HEAD\n{otherScript}=======\n"),
                "truncated" or "truncated sibling" when isEmbedded => text.Substring(0, end + 1),
                "truncated reference" => text.Substring(0, guid + 32),
                "truncated payload" => text.Substring(0, end + 1) + "  clips: [",
                "truncated" => text.Substring(0, guid + 4),
                _ => text.Remove(guid, 32).Insert(guid, Guid.NewGuid().ToString("N"))
            };

            string path = folder + "/Broken.asset";
            if (isEmbedded)
            {
                // Keep the container's main object ID when importing the damaged copy.
                AudioConfig container = ScriptableObject.CreateInstance<AudioConfig>();
                AssetDatabase.CreateAsset(container, path);
                Resources.UnloadAsset(container);
            }
            bool wasIgnoring = LogAssert.ignoreFailingMessages;
            try
            {
                LogAssert.ignoreFailingMessages = true;
                File.WriteAllText(path, damaged);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                AudioCueCheckResult result = AudioCueCheck.Run(config);

                Assert.That(result.Incomplete.Count(item => item.path == path), Is.EqualTo(1));
                Assert.That(result.Incomplete.Single(item => item.path == path).reason, Is.Not.Null.And.Not.Empty);
                Assert.That(result.HasPassed, Is.False);
                Assert.That(result.Issues.Where(item => item.path == path).Select(item => item.reason),
                    Is.EquivalentTo(withSibling ? new[] { Issue.NoClips } : Array.Empty<Issue>()));
            }
            finally
            {
                LogAssert.ignoreFailingMessages = wasIgnoring;
            }
        }

        [TestCase(".anim")]
        [TestCase(".prefab")]
        public void UnreadableSiblingMakesTheContainerIncompleteOnce(string extension)
        {
            string path = folder + "/Mixed" + extension;
            if (extension == ".prefab")
            {
                string template = folder + "/Template.prefab";
                GameObject root = new GameObject("Mixed");
                try
                {
                    PrefabUtility.SaveAsPrefabAsset(root, template);
                    File.Copy(template, path);
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(root);
                }
            }
            else
            {
                AssetDatabase.CreateAsset(new AnimationClip(), path);
            }

            string[] documents = Regex.Split(EmbeddedCueText(true, clip), @"(?m)(?=^--- !u!)");
            string broken = documents[3];
            int guid = broken.IndexOf("guid: ", StringComparison.Ordinal) + 6;
            File.AppendAllText(path, documents[2] + broken.Remove(guid, 32).Insert(guid, Guid.NewGuid().ToString("N")));
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            Assert.That(AssetDatabase.GetMainAssetTypeAtPath(path), Is.EqualTo(extension == ".prefab" ? typeof(GameObject) : typeof(AnimationClip)));
            Assert.That(AssetDatabase.FindAssets("t:AudioCue"), Does.Contain(AssetDatabase.AssetPathToGUID(path)));

            AudioCueCheckResult result = AudioCueCheck.Run(config);

            Assert.That(result.Issues.Any(item => item.path == path), Is.False);
            Assert.That(result.Incomplete.Count(item => item.path == path), Is.EqualTo(1));
            Assert.That(result.HasPassed, Is.False);
        }

        [TestCase("Container.asset")]
        [TestCase("Container.anim")]
        public void CueUnderAnotherMainAssetReportsItsIssueOnceAtTheContainingPath(string fileName)
        {
            string path = folder + "/" + fileName;
            UnityEngine.Object main = fileName.EndsWith(".anim", StringComparison.Ordinal)
                ? new AnimationClip()
                : ScriptableObject.CreateInstance<AudioConfig>();
            AssetDatabase.CreateAsset(main, path);
            AudioCue cue = ScriptableObject.CreateInstance<AudioCue>();
            cue.name = "Embedded";
            SetCue(cue, "Original");
            AssetDatabase.AddObjectToAsset(cue, main);
            EditorUtility.SetDirty(main);
            AssetDatabase.SaveAssetIfDirty(main);
            AssetDatabase.ImportAsset(path);
            Assert.That(AssetDatabase.IsMainAsset(main), Is.True);
            Assert.That(AssetDatabase.IsSubAsset(cue), Is.True);

            AudioCueCheckResult result = AudioCueCheck.Run(config);

            Assert.That(result.Issues.Where(item => item.path == path).Select(item => item.reason),
                Is.EquivalentTo(new[] { Issue.NoClips }));
            Assert.That(result.Incomplete.Any(item => item.path == path), Is.False);
        }

        [Test]
        public void UnrelatedCueWithTheSameClassNameDoesNotAffectTheCheck()
        {
            Other.AudioCue other = ScriptableObject.CreateInstance<Other.AudioCue>();
            string path = folder + "/Other.asset";
            AssetDatabase.CreateAsset(other, path);
            Resources.UnloadAsset(other);

            AudioCueCheckResult result = AudioCueCheck.Run(config);

            Assert.That(result.Incomplete.Any(item => item.path == path), Is.False);
            Assert.That(result.Issues.Any(item => item.path == path), Is.False);
        }

        [Test]
        public void AnUnloadedCueIsStillCheckedForAllIssues()
        {
            AudioCue cue = CreateCue("Cold");
            string path = AssetDatabase.GetAssetPath(cue);
            Resources.UnloadAsset(cue);
            Assert.That(AssetDatabase.IsMainAssetAtPathLoaded(path), Is.False);

            AudioCueCheckResult result = AudioCueCheck.Run(config);

            Assert.That(result.Issues.Where(item => item.path == path).Select(item => item.reason),
                Is.EquivalentTo(new[] { Issue.NoClips, Issue.UnknownCategory }));
        }
    }
}
