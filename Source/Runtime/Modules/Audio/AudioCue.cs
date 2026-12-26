using System;
using UnityEngine;

namespace Blanketmen.Hypnos.Audio
{
    [CreateAssetMenu(menuName = "Blanketmen/Hypnos/Audio/Audio Cue", fileName = "AudioCue")]
    public sealed class AudioCue : ScriptableObject
    {
        [SerializeField] private AudioClip[] clips = Array.Empty<AudioClip>();
        [SerializeField] private string category;
        [SerializeField] private int maxInstances = 8;
        [SerializeField] private Vector2 volume = Vector2.one;
        [SerializeField] private Vector2 pitch = Vector2.one;
        [SerializeField] private bool isLooping;
        [SerializeField] private int priority = 128;
        [SerializeField] private Vector2 distance = new Vector2(1, 500);

        public ReadOnlySpan<AudioClip> Clips => clips;
        public string Category => category;
        public int MaxInstances => maxInstances;
        public Vector2 Volume => volume;
        public Vector2 Pitch => pitch;
        public bool IsLooping => isLooping;
        public int Priority => priority;
        public Vector2 Distance => distance;
    }
}
