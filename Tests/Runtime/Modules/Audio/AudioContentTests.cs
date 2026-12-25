#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Blanketmen.Hypnos.Audio;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.Audio
{
    [Category("Behavior")]
    public sealed class AudioContentTests : AudioTestFixture, IPrebuildSetup
    {
        private const string MixerPath = "Packages/com.blanketmen.hypnos/Tests/Runtime/Modules/Audio/Test.mixer";
        private const string DirectoryPath = "Library/HypnosAudioTests";
        private const string BundleName = "audiotests";

        private static void WriteSilence(string path)
        {
            const int SampleRate = 8000;
            const int Size = SampleRate * 2 * 30;
            using BinaryWriter writer = new BinaryWriter(File.Create(path));
            writer.Write("RIFF".ToCharArray());
            writer.Write(36 + Size);
            writer.Write("WAVEfmt ".ToCharArray());
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(SampleRate);
            writer.Write(SampleRate * 2);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write("data".ToCharArray());
            writer.Write(Size);
            writer.Write(new byte[Size]);
        }

        private AssetBundle bundle;
        private AudioCue bundled;

        public void Setup()
        {
            Directory.CreateDirectory(DirectoryPath);
            string folder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", Guid.NewGuid().ToString("N")));
            if (string.IsNullOrEmpty(folder))
            {
                throw new InvalidOperationException("Could not create an audio test folder.");
            }
            try
            {
                string wav = folder + "/Silence.wav";
                WriteSilence(wav);
                AssetDatabase.ImportAsset(wav);
                AudioCue asset = ScriptableObject.CreateInstance<AudioCue>();
                EditCue(asset, data =>
                {
                    data.category = "Fx";
                    data.clips = new[] { AssetDatabase.LoadAssetAtPath<AudioClip>(wav) };
                    data.volume = Vector2.one;
                });
                string path = folder + "/Bundled.asset";
                AssetDatabase.CreateAsset(asset, path);
                AssetBundleBuild build = new AssetBundleBuild { assetBundleName = BundleName, assetNames = new[] { path } };
                if (BuildPipeline.BuildAssetBundles(DirectoryPath, new[] { build }, BuildAssetBundleOptions.ForceRebuildAssetBundle,
                    EditorUserBuildSettings.activeBuildTarget) == null)
                {
                    throw new InvalidOperationException("Could not build audio test bundle.");
                }
            }
            finally
            {
                AssetDatabase.DeleteAsset(folder);
            }
        }

        [SetUp]
        public void LoadBundle()
        {
            bundle = AssetBundle.LoadFromFile(DirectoryPath + "/" + BundleName);
            bundled = bundle.LoadAllAssets<AudioCue>().Single();
        }

        [TearDown]
        public void UnloadBundle()
        {
            if (bundle != null)
            {
                bundle.Unload(true);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BundleUnloadEndsOnlyTheAffectedPlaybackOnUpdate(bool isPaused)
        {
            int calls = 0;
            Playback other = manager.Play(cue);
            Playback playback = manager.Play(bundled, onEnded: () => calls++);
            Assert.That(Source(bundled.Clips[0]).isPlaying, Is.True);
            if (isPaused)
            {
                playback.Pause();
            }
            bundle.Unload(true);
            Assert.That(calls, Is.Zero);
            manager.Update(0);
            Assert.That(calls, Is.EqualTo(1));
            Assert.That(playback.HasEnded, Is.True);
            manager.Update(0);
            Assert.That(calls, Is.EqualTo(1));
            Assert.That(other.HasEnded, Is.False);
            Assert.That(Source(clip).isPlaying, Is.True);
        }

        [Test]
        public void ImmediateStopReleasesAllClipReferencesBeforeCallbackUnloadsBundle()
        {
            AudioClip sound = bundled.Clips[0];
            Playback playback = manager.Play(bundled, onEnded: () => bundle.Unload(true));
            Assert.That(Source(sound).isPlaying, Is.True);
            playback.Stop();
            Assert.That(sound != null, Is.True);
            Assert.That(SceneObjects<AudioSource>().Any(s => s.clip == sound), Is.False);
            manager.Update(0);
            Assert.That(sound == null, Is.True);
        }

        [Test]
        public void BundledCueUsesDirectConfigOutputAndReusedSourceReturnsToDirectPlayback()
        {
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            AudioMixerGroup output = mixer.FindMatchingGroups("Master").Single();
            manager.Dispose();
            SetCategories(config, new AudioCategory { name = "Fx", output = output }, new AudioCategory { name = "fx" });
            manager = new AudioManager(config);
            SetCategories(config, new AudioCategory { name = "Fx" }, new AudioCategory { name = "fx" });
            manager.SetCategoryVolume("Fx", 0.3f);
            Playback playback = manager.Play(bundled);
            AudioSource source = Source(bundled.Clips[0]);
            Assert.That(source.outputAudioMixerGroup, Is.EqualTo(output));
            Assert.That(source.volume, Is.EqualTo(0.3f).Within(0.001f));
            playback.Stop();
            manager.Play(Cue(clip, "fx"));
            Assert.That(Source(clip), Is.SameAs(source));
            Assert.That(source.outputAudioMixerGroup == null, Is.True);
        }
    }
}
#endif
