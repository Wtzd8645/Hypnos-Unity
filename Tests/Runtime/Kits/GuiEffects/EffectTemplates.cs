#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace Blanketmen.Hypnos.Tests.GuiEffects
{
    internal static class EffectTemplates
    {
        private const string Path = "Packages/com.blanketmen.hypnos/Tests/Runtime/Kits/GuiEffects/EffectTemplates.prefab";

        // Instantiate authored components so Play Mode exercises the references serialized into prefabs.
        internal static T Create<T>(Transform parent) where T : Component
        {
            GameObject templates = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            return Object.Instantiate(templates.GetComponentInChildren<T>(), parent, false);
        }
    }
}
#endif
