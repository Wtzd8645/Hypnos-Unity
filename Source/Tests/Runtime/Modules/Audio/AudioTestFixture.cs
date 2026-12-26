using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Blanketmen.Hypnos.Audio;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.Audio
{
    public abstract class AudioTestFixture
    {
        // Use the persisted field names so the same fixtures can author assets in players.
        [System.Serializable]
        protected sealed class CueData
        {
            public AudioClip[] clips;
            public string category;
            public int maxInstances;
            public Vector2 volume;
            public Vector2 pitch;
            public bool isLooping;
            public int priority;
            public Vector2 distance;
        }

        [System.Serializable]
        private sealed class ConfigData
        {
            public AudioCategory[] categories;
        }

        protected static void EditCue(AudioCue asset, System.Action<CueData> edit)
        {
            CueData data = JsonUtility.FromJson<CueData>(JsonUtility.ToJson(asset));
            edit(data);
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(data), asset);
        }

        protected static void SetCategories(AudioConfig asset, params AudioCategory[] categories)
        {
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(new ConfigData { categories = categories }), asset);
        }

        protected static T[] SceneObjects<T>() where T : Object
        {
#if UNITY_2022_2_OR_NEWER
            return Object.FindObjectsByType<T>(FindObjectsSortMode.None);
#else
            return Object.FindObjectsOfType<T>();
#endif
        }

        private readonly List<Object> owned = new List<Object>();
        private bool wasPaused;

        protected AudioManager manager;
        protected AudioConfig config;
        protected AudioCue cue;
        protected AudioClip clip;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            wasPaused = AudioListener.pause;
            AudioListener.pause = false;
            GameObject listener = Own(new GameObject("Audio test"));
            if (SceneObjects<AudioListener>().Length == 0)
            {
                listener.AddComponent<AudioListener>();
            }

            AudioSource probe = listener.AddComponent<AudioSource>();
            probe.clip = Clip(0.08f);
            probe.Play();
            bool didStart = probe.isPlaying;
            float deadline = Time.realtimeSinceStartup + 3;
            while (probe.isPlaying && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            if (!didStart || probe.isPlaying || Time.realtimeSinceStartup >= deadline)
            {
                Assert.Inconclusive("Unity audio did not play a short clip to completion.");
            }

            config = Own(ScriptableObject.CreateInstance<AudioConfig>());
            SetCategories(config, new AudioCategory { name = "Fx" }, new AudioCategory { name = "fx" });
            manager = new AudioManager(config);
            clip = Clip(30);
            cue = Cue(clip);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            try
            {
                manager?.Dispose();
            }
            finally
            {
                manager = null;
                AudioListener.pause = wasPaused;
                foreach (Object item in owned)
                {
                    if (item != null)
                    {
                        Object.Destroy(item);
                    }
                }
                owned.Clear();
            }
            yield return null;
        }

        protected T Own<T>(T item) where T : Object
        {
            owned.Add(item);
            return item;
        }

        protected AudioClip Clip(float seconds) => Own(AudioClip.Create("Silence", (int)(44100 * seconds), 1, 44100, false));

        protected AudioCue Cue(AudioClip sound, string category = "Fx")
        {
            AudioCue asset = Own(ScriptableObject.CreateInstance<AudioCue>());
            asset.name = "Test cue";
            EditCue(asset, data =>
            {
                data.clips = new[] { sound };
                data.category = category;
                data.maxInstances = 8;
                data.volume = Vector2.one;
                data.pitch = Vector2.one;
                data.isLooping = false;
            });
            return asset;
        }

        protected AudioSource Source(AudioClip sound) =>
            SceneObjects<AudioSource>().Single(source => source.clip == sound);
    }
}
