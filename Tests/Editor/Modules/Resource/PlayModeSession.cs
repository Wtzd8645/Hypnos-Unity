using System;
using System.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.Editor.Resource
{
    [Serializable]
    internal sealed class PlayModeSession
    {
        [SerializeField] private bool changed;
        [SerializeField] private bool wasDirty;
        [SerializeField] private bool optionsEnabled;
        [SerializeField] private int options;

        private static UnityEngine.Object Settings => AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/EditorSettings.asset")[0];

        private void SetOptions(UnityEngine.Object settings, bool enabled, int value)
        {
            // Unity can report effective options that differ from the values a later save will write.
            using SerializedObject serialized = new SerializedObject(settings);
            SerializedProperty toggle = serialized.FindProperty("m_EnterPlayModeOptionsEnabled");
            SerializedProperty flags = serialized.FindProperty("m_EnterPlayModeOptions");
            if (!changed)
            {
                optionsEnabled = toggle.boolValue;
                options = flags.intValue;
                changed = true;
            }
            wasDirty |= EditorUtility.IsDirty(settings);
            toggle.boolValue = enabled;
            flags.intValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        public EnterPlayMode Enter(bool reloadScene = true)
        {
            // A content build can force a domain reload even when the Editor option disables it.
            EnterPlayModeOptions required = reloadScene ? EnterPlayModeOptions.None : EnterPlayModeOptions.DisableSceneReload;
            EnterPlayModeOptions current = EditorSettings.enterPlayModeOptionsEnabled
                ? EditorSettings.enterPlayModeOptions : EnterPlayModeOptions.None;
            if (current != required)
            {
                UnityEngine.Object settings = Settings;
                SetOptions(settings, true, (int)required);
                // Entering Play Mode or building content can flush temporary settings to disk.
                EditorUtility.ClearDirty(settings);
            }
            return new EnterPlayMode();
        }

        public IEnumerator Restore()
        {
            try
            {
                if (EditorApplication.isPlaying)
                {
                    yield return new ExitPlayMode();
                }
            }
            finally
            {
                if (changed)
                {
                    UnityEngine.Object settings = Settings;
                    SetOptions(settings, optionsEnabled, options);
                    if (wasDirty)
                    {
                        EditorUtility.SetDirty(settings);
                    }
                    else
                    {
                        EditorUtility.ClearDirty(settings);
                    }
                    changed = false;
                    wasDirty = false;
                }
            }
        }
    }
}
