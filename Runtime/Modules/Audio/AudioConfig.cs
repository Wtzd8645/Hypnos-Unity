using System;
using UnityEngine;
using UnityEngine.Audio;

namespace Blanketmen.Hypnos.Audio
{
    [Serializable]
    public struct AudioCategory
    {
        public string name;
        public AudioMixerGroup output;
    }

    [CreateAssetMenu(menuName = "Blanketmen/Hypnos/Audio/Audio Config", fileName = "AudioConfig")]
    public sealed class AudioConfig : ScriptableObject
    {
        [SerializeField] private AudioCategory[] categories = Array.Empty<AudioCategory>();

        public ReadOnlySpan<AudioCategory> Categories => categories;
    }
}
