using System;
using System.Collections.Generic;
using Blanketmen.Hypnos.Audio;
using UnityEditor;
using UnityEngine;

namespace Blanketmen.Hypnos.Editor.Audio
{
    [CustomEditor(typeof(AudioCue))]
    internal sealed class AudioCueInspector : UnityEditor.Editor
    {
        private static void DrawRange(SerializedProperty property, string label, Func<float, float, bool> isValid)
        {
            Vector2 range = property.vector2Value;
            EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
            using (new EditorGUI.IndentLevelScope())
            {
                float start = EditorGUILayout.DelayedFloatField("Minimum", range.x);
                float end = EditorGUILayout.DelayedFloatField("Maximum", range.y);
                if ((range.x != start || range.y != end) && float.IsFinite(start) && float.IsFinite(end) && isValid(start, end))
                {
                    property.vector2Value = new Vector2(start, end);
                }
            }
        }

        private void DrawCategory()
        {
            SerializedProperty category = serializedObject.FindProperty("category");
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PropertyField(category);
                if (!GUILayout.Button("Choose", GUILayout.ExpandWidth(false)))
                {
                    return;
                }
            }

            SortedSet<string> names = new SortedSet<string>(StringComparer.Ordinal);
            foreach (string guid in AssetDatabase.FindAssets("t:AudioConfig"))
            {
                AudioConfig config = AssetDatabase.LoadAssetAtPath<AudioConfig>(AssetDatabase.GUIDToAssetPath(guid));
                if (config == null)
                {
                    continue;
                }
                foreach (AudioCategory item in config.Categories)
                {
                    if (!string.IsNullOrWhiteSpace(item.name))
                    {
                        names.Add(item.name);
                    }
                }
            }

            GenericMenu menu = new GenericMenu();
            if (names.Count == 0)
            {
                menu.AddDisabledItem(new GUIContent("No categories configured"));
            }
            foreach (string name in names)
            {
                menu.AddItem(new GUIContent(name), category.stringValue == name, () =>
                {
                    serializedObject.Update();
                    serializedObject.FindProperty("category").stringValue = name;
                    serializedObject.ApplyModifiedProperties();
                });
            }
            menu.ShowAsContext();
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("clips"), true);
            DrawCategory();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("isLooping"));
            EditorGUILayout.IntSlider(serializedObject.FindProperty("priority"), 0, 256);
            SerializedProperty limit = serializedObject.FindProperty("maxInstances");
            limit.intValue = Mathf.Max(1, EditorGUILayout.DelayedIntField("Max Instances", limit.intValue));

            DrawRange(serializedObject.FindProperty("volume"), "Volume (0 to 1)",
                (min, max) => min >= 0 && min <= max && max <= 1);
            DrawRange(serializedObject.FindProperty("pitch"), "Pitch (above 0 to 3)",
                (min, max) => min > 0 && min <= max && max <= 3);
            DrawRange(serializedObject.FindProperty("distance"), "3D Attenuation (0 < start < end)",
                (start, end) => start > 0 && start < end);
            serializedObject.ApplyModifiedProperties();
        }
    }
}
