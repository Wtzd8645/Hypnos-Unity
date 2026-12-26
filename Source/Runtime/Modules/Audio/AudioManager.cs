using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using UnityEngine;
using UnityEngine.Audio;
using Object = UnityEngine.Object;

namespace Blanketmen.Hypnos.Audio
{
    /// <summary>
    /// Use on the Unity main thread. Keep each cue and its clips loaded until playback ends.
    /// Call Update once per frame with unscaled seconds. Notifications may control playback,
    /// but cannot reenter Update or dispose the manager during Update.
    /// </summary>
    public sealed class AudioManager : IDisposable
    {
        private sealed class CategoryState
        {
            internal AudioMixerGroup output;
            internal float volume = 1;
            internal bool isPaused;
        }

        private sealed class Voice
        {
            internal AudioCue cue;
            internal Transform target;
            internal AudioSource source;
            internal Playback playback;
            internal Action onEnded;

            internal CategoryState category;
            internal bool isIndividuallyPaused;
            internal bool hasTarget;

            internal float volume;
            internal float fadeGain;
            internal float fadeRemaining;
            internal bool isFadingOut;

            internal bool IsPaused => isIndividuallyPaused || category.isPaused;

            internal void ApplyVolume() => source.volume = volume * fadeGain * category.volume;

            internal void ApplyPause()
            {
                if (IsPaused)
                {
                    source.Pause();
                }
                else
                {
                    source.UnPause();
                }
            }

            /// <returns>False when playback must end.</returns>
            internal bool Advance(float elapsed)
            {
                if (source.clip == null)
                {
                    return false;
                }
                if (target != null)
                {
                    source.transform.position = target.position;
                }
                else if (hasTarget)
                {
                    if (source.loop)
                    {
                        return false;
                    }
                    hasTarget = false;
                }

                if (IsPaused)
                {
                    return true;
                }
                if (fadeRemaining > 0)
                {
                    fadeGain = Mathf.Lerp(fadeGain, isFadingOut ? 0 : 1, elapsed / fadeRemaining);
                    fadeRemaining = Mathf.Max(0, fadeRemaining - elapsed);
                    ApplyVolume();
                    if (isFadingOut && fadeRemaining == 0)
                    {
                        return false;
                    }
                }

                // Listener pause masks isPlaying but does not freeze the fade.
                return AudioListener.pause || source.isPlaying;
            }
        }

        private static bool IsTimeValid(float seconds) => seconds >= 0 && seconds <= float.MaxValue;

        private static void CheckTime(float seconds)
        {
            if (!IsTimeValid(seconds))
            {
                throw new ArgumentOutOfRangeException(nameof(seconds));
            }
        }

        private static void ValidatePosition(AudioCue cue, Vector3 position)
        {
            if (!float.IsFinite(position.x) || !float.IsFinite(position.y) || !float.IsFinite(position.z))
            {
                throw new ArgumentException($"Invalid position for '{cue.name}'.");
            }
        }

        private static void Attempt(Action action, ref List<Exception> failures)
        {
            try
            {
                action();
            }
            catch (Exception error)
            {
                (failures ??= new List<Exception>()).Add(error);
            }
        }

        private static void ThrowFailures(List<Exception> failures)
        {
            if (failures == null)
            {
                return;
            }
            if (failures.Count == 1)
            {
                ExceptionDispatchInfo.Capture(failures[0]).Throw();
            }
            throw new AggregateException(failures);
        }

        private readonly Dictionary<string, CategoryState> categories = new Dictionary<string, CategoryState>(StringComparer.Ordinal);
        private readonly GameObject root;
        private readonly List<Voice> active = new List<Voice>();

        private readonly Stack<AudioSource> available = new Stack<AudioSource>();
        private readonly Queue<Action> notifications = new Queue<Action>();

        private readonly System.Random random = new System.Random();
        private readonly ConditionalWeakTable<AudioCue, WeakReference<AudioClip>> lastClips = new();

        private Voice currentMusic;

        private bool isUpdating;
        private bool isDisposed;

        public AudioManager(AudioConfig config)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }
            foreach (AudioCategory category in config.Categories)
            {
                if (string.IsNullOrWhiteSpace(category.name)
                    || !categories.TryAdd(category.name, new CategoryState { output = category.output }))
                {
                    throw new ArgumentException($"Empty or duplicate category '{category.name}'.", nameof(config));
                }
            }

            root = new GameObject("Hypnos Audio");
            Object.DontDestroyOnLoad(root);
        }

        public Playback Play(AudioCue cue, float fadeIn = 0, Action onEnded = null)
        {
            CategoryState category = ValidateCue(cue, fadeIn);
            return Start(cue, category, fadeIn, onEnded).playback;
        }

        public Playback Play(AudioCue cue, Vector3 position, float fadeIn = 0, Action onEnded = null)
        {
            CategoryState category = ValidateCue(cue, fadeIn);
            ValidatePosition(cue, position);
            return Start(cue, category, fadeIn, onEnded, position).playback;
        }

        public Playback Play(AudioCue cue, Transform target, float fadeIn = 0, Action onEnded = null)
        {
            CategoryState category = ValidateCue(cue, fadeIn);
            if (target == null)
            {
                throw new ArgumentException($"Missing follow target for '{cue.name}'.");
            }
            Vector3 position = target.position;
            ValidatePosition(cue, position);
            return Start(cue, category, fadeIn, onEnded, position, target).playback;
        }

        public Playback PlayMusic(AudioCue cue, float fade, Action onEnded = null)
        {
            CategoryState category = ValidateCue(cue, fade);
            if (currentMusic != null && currentMusic.cue == cue)
            {
                currentMusic.onEnded += onEnded;
                return currentMusic.playback;
            }

            currentMusic = Start(cue, category, fade, onEnded, replacedVoice: currentMusic);
            return currentMusic.playback;
        }

        private Voice Start(AudioCue cue, CategoryState category, float fadeIn, Action onEnded,
            Vector3? position = null, Transform target = null, Voice replacedVoice = null)
        {
            AudioClip clip = ChooseClip(cue);
            float volume = Sample(cue.Volume);
            float pitch = Sample(cue.Pitch);

            replacedVoice?.playback.Stop(fadeIn);
            MakeRoom(cue);

            AudioSource source = AcquireSource();
            source.transform.position = position.GetValueOrDefault();
            source.spatialBlend = position.HasValue ? 1 : 0;
            // Unity clamps each distance against the other, even on a newly created source.
            source.minDistance = 0;
            source.maxDistance = cue.Distance.y;
            source.minDistance = cue.Distance.x;
            source.priority = cue.Priority;
            source.loop = cue.IsLooping;
            source.outputAudioMixerGroup = category.output;
            source.clip = clip;
            source.pitch = pitch;

            Voice voice = new Voice
            {
                cue = cue,
                category = category,
                playback = new Playback(this),
                volume = volume,
                fadeGain = fadeIn == 0 ? 1 : 0,
                fadeRemaining = fadeIn,
                source = source,
                hasTarget = target != null,
                target = target,
                onEnded = onEnded
            };
            voice.ApplyVolume();
            source.Play();
            voice.ApplyPause();
            active.Add(voice);
            return voice;
        }

        private CategoryState ValidateCue(AudioCue cue, float fade)
        {
            ThrowIfDisposed();
            if (cue == null)
            {
                throw new ArgumentNullException(nameof(cue));
            }
            if (cue.Clips.IsEmpty)
            {
                throw new ArgumentException($"'{cue.name}' requires at least one clip.");
            }
            foreach (AudioClip clip in cue.Clips)
            {
                if (clip == null)
                {
                    throw new ArgumentException($"'{cue.name}' contains a missing clip.");
                }
            }
            if (cue.Category == null || !categories.TryGetValue(cue.Category, out CategoryState category))
            {
                throw new ArgumentException($"'{cue.name}' has unknown category '{cue.Category}'.");
            }
            if (!IsTimeValid(fade))
            {
                throw new ArgumentException($"Invalid fade time for '{cue.name}'.");
            }
            return category;
        }

        private AudioSource AcquireSource()
        {
            if (available.Count > 0)
            {
                return available.Pop();
            }

            AudioSource source = new GameObject("Voice").AddComponent<AudioSource>();
            source.transform.SetParent(root.transform, false);
            source.playOnAwake = false;
            source.dopplerLevel = 0;
            return source;
        }

        private float Sample(Vector2 range) => Mathf.Lerp(range.x, range.y, (float)random.NextDouble());

        private AudioClip ChooseClip(AudioCue cue)
        {
            WeakReference<AudioClip> last = lastClips.GetValue(cue, _ => new WeakReference<AudioClip>(null));
            last.TryGetTarget(out AudioClip previous);

            AudioClip selected = cue.Clips[0];
            int candidates = 0;
            foreach (AudioClip clip in cue.Clips)
            {
                // Reservoir sampling gives every eligible entry equal weight, including duplicates.
                if (clip == previous)
                {
                    continue;
                }
                candidates++;
                if (random.Next(candidates) == 0)
                {
                    selected = clip;
                }
            }
            last.SetTarget(selected);
            return selected;
        }

        private void MakeRoom(AudioCue cue)
        {
            int limit = Math.Max(1, cue.MaxInstances);
            while (true)
            {
                int count = 0;
                Voice toEnd = null;
                // Active voices are in start order. Only the first fade can take precedence.
                foreach (Voice voice in active)
                {
                    if (voice.cue != cue)
                    {
                        continue;
                    }
                    count++;
                    if (toEnd == null || (voice.isFadingOut && !toEnd.isFadingOut))
                    {
                        toEnd = voice;
                    }
                }
                if (count < limit)
                {
                    return;
                }
                End(toEnd);
            }
        }

        public void SetCategoryVolume(string category, float volume)
        {
            CategoryState state = GetCategory(category);
            if (!(volume >= 0 && volume <= 1))
            {
                throw new ArgumentOutOfRangeException(nameof(volume), $"Invalid volume for '{category}'.");
            }
            state.volume = volume;
            foreach (Voice voice in active)
            {
                if (voice.category == state)
                {
                    voice.ApplyVolume();
                }
            }
        }

        public void SetCategoryPaused(string category, bool isPaused)
        {
            CategoryState state = GetCategory(category);
            state.isPaused = isPaused;
            foreach (Voice voice in active)
            {
                if (voice.category == state)
                {
                    voice.ApplyPause();
                }
            }
        }

        private CategoryState GetCategory(string category)
        {
            ThrowIfDisposed();
            if (category == null || !categories.TryGetValue(category, out CategoryState state))
            {
                throw new ArgumentException($"Unknown category '{category}'.");
            }
            return state;
        }

        internal void Stop(Playback playback, float fadeOut)
        {
            CheckTime(fadeOut);
            Voice voice = Find(playback);
            if (voice == currentMusic)
            {
                currentMusic = null;
            }
            if (fadeOut == 0 || voice.IsPaused)
            {
                End(voice);
            }
            else if (!voice.isFadingOut || fadeOut < voice.fadeRemaining)
            {
                voice.isFadingOut = true;
                voice.fadeRemaining = fadeOut;
            }
        }

        internal void SetPaused(Playback playback, bool isPaused)
        {
            Voice voice = Find(playback);
            voice.isIndividuallyPaused = isPaused;
            voice.ApplyPause();
        }

        private Voice Find(Playback playback) => active.Find(voice => voice.playback == playback);

        public void Update(float elapsed)
        {
            ThrowIfDisposed();
            CheckReentry();
            CheckTime(elapsed);
            isUpdating = true;
            try
            {
                UpdateVoices(elapsed);
                List<Exception> failures = null;
                Notify(ref failures);
                ThrowFailures(failures);
            }
            finally
            {
                isUpdating = false;
            }
        }

        private void UpdateVoices(float elapsed)
        {
            for (int i = active.Count - 1; i >= 0; i--)
            {
                Voice voice = active[i];
                if (!voice.Advance(elapsed))
                {
                    End(voice);
                }
            }
        }

        private void End(Voice voice)
        {
            if (voice == currentMusic)
            {
                currentMusic = null;
            }
            active.Remove(voice);
            voice.playback.Detach();
            if (voice.onEnded != null)
            {
                notifications.Enqueue(voice.onEnded);
            }

            if (voice.source != null)
            {
                voice.source.Stop();
                voice.source.clip = null;
                available.Push(voice.source);
            }
        }

        private void Notify(ref List<Exception> failures)
        {
            // Stops requested by callbacks belong to the next delivery.
            for (int count = notifications.Count; count > 0; count--)
            {
                foreach (Action callback in notifications.Dequeue().GetInvocationList())
                {
                    Attempt(callback, ref failures);
                }
            }
        }

        private void ThrowIfDisposed()
        {
            if (isDisposed)
            {
                throw new ObjectDisposedException(nameof(AudioManager));
            }
        }

        private void CheckReentry()
        {
            if (isUpdating)
            {
                throw new InvalidOperationException("Cannot update or dispose during an audio update.");
            }
        }

        public void Dispose()
        {
            if (isDisposed)
            {
                return;
            }
            CheckReentry();
            isDisposed = true;
            List<Exception> failures = null;
            while (active.Count > 0)
            {
                Voice voice = active[active.Count - 1];
                Attempt(() => End(voice), ref failures);
            }
            Notify(ref failures);
            if (root != null)
            {
                Attempt(() => Object.Destroy(root), ref failures);
            }
            available.Clear();
            categories.Clear();
            ThrowFailures(failures);
        }
    }
}
