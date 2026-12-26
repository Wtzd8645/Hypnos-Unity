using Blanketmen.Hypnos.Audio;
using UnityEditor;
using UnityEngine;

namespace Blanketmen.Hypnos.Editor.Audio
{
    [CustomEditor(typeof(AudioConfig))]
    internal sealed class AudioConfigInspector : UnityEditor.Editor
    {
        private const string CheckMenu = HypnosEditorConfig.ProjectDir + "Audio/Check Audio Cues";

        [MenuItem(CheckMenu, true)]
        private static bool CanCheck() => Selection.activeObject is AudioConfig;

        [MenuItem(CheckMenu)]
        private static void CheckSelection() => Check((AudioConfig)Selection.activeObject);

        private static void Check(AudioConfig config)
        {
            AudioCueCheckResult result = AudioCueCheck.Run(config);
            foreach ((string path, AudioCueCheck.Issue reason, string detail) in result.Issues)
            {
                Debug.LogWarning($"{path} — {ObjectNames.NicifyVariableName(reason.ToString())} ({detail})", config);
            }
            foreach ((string path, string reason) in result.Incomplete)
            {
                Debug.LogWarning($"{path} — Incomplete audio check. {reason}", config);
            }
            if (result.HasPassed)
            {
                Debug.Log($"Audio cue check passed for {config.name}.", config);
            }
        }

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            if (GUILayout.Button("Check Audio Cues"))
            {
                Check((AudioConfig)target);
            }
        }
    }
}
