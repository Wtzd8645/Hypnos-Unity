using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Blanketmen.Hypnos.Audio;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Blanketmen.Hypnos.Editor.Audio
{
    public static class AudioCueCheck
    {
        public enum Issue
        {
            EmptyCategoryName,
            DuplicateCategoryName,
            NoClips,
            MissingClip,
            UnknownCategory
        }

        public static AudioCueCheckResult Run(AudioConfig config)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            AudioCueCheckResult result = new AudioCueCheckResult();
            HashSet<string> names = CheckCategories(config, result);

            // A candidate can also load its container and unrelated sub-assets.
            HashSet<Object> loaded = new HashSet<Object>(Resources.FindObjectsOfTypeAll<Object>());
            HashSet<Object> inspected = new HashSet<Object>();
            string cueGuid = AssetDatabase.AssetPathToGUID("Packages/com.blanketmen.hypnos/Source/Runtime/Modules/Audio/AudioCue.cs");
            HashSet<string> candidates = new HashSet<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:AudioCue"))
            {
                candidates.Add(AssetDatabase.GUIDToAssetPath(guid));
            }

            foreach (string path in AssetDatabase.GetAllAssetPaths())
            {
                bool isCandidate = candidates.Contains(path);
                bool isAsset = path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase);
                if (!isCandidate && !isAsset)
                {
                    continue;
                }

                try
                {
                    (int expected, long? truncatedId) = isAsset ? CountCueDocuments(path, cueGuid) : default;
                    (int readable, bool hasUnreadable) = isCandidate
                        ? CheckCues(path, names, inspected, truncatedId, result)
                        : default;

                    // Other formats are searchable only while at least one cue remains readable.
                    if (isAsset ? expected > readable : hasUnreadable)
                    {
                        result.AddIncomplete(path, "Unity could not read all audio cues at this path.");
                    }
                }
                catch (Exception error)
                {
                    result.AddIncomplete(path, error.Message);
                }
            }

            foreach (Object asset in inspected)
            {
                if (asset != null && !loaded.Contains(asset) && EditorUtility.IsPersistent(asset))
                {
                    string path = AssetDatabase.GetAssetPath(asset);
                    try
                    {
                        Resources.UnloadAsset(asset);
                    }
                    catch (Exception error)
                    {
                        result.AddIncomplete(path, error.Message);
                    }
                }
            }
            return result;
        }

        private static (int count, long? truncatedId) CountCueDocuments(string path, string cueGuid)
        {
            using StreamReader reader = File.OpenText(FileUtil.GetPhysicalPath(path));
            // Terrain and lighting data can be large binary assets.
            if (reader.Peek() != '%' && HasReadableType(path))
            {
                return default;
            }

            string text = reader.ReadToEnd();
            const string ScriptIdentity = @"(?m)^  (?:m_Script:(?:.*guid: *[a-fA-F0-9]{32}\b| *\{fileID: 0\})"
                + @"|m_EditorClassIdentifier:[ \t]*\S)";
            // If neither Unity nor the file identifies the script, a cue is still possible.
            if (!Regex.IsMatch(text, ScriptIdentity) && !HasReadableType(path))
            {
                return (1, null);
            }

            string cueScript = $@"(?m)^  m_Script:.*guid: *(?i:{cueGuid})\b";
            const string CueIdentifier = @"(?m)^  m_EditorClassIdentifier:[ \t]*"
                + @"Blanketmen\.Hypnos\.Audio::Blanketmen\.Hypnos\.Audio\.AudioCue[ \t]*\r?$";
            string[] documents = Regex.Split(text, @"(?m)^--- !u!\d+ &");
            int count = 0;
            long? truncatedId = null;
            for (int i = 0; i < documents.Length; i++)
            {
                string document = documents[i];
                // Conflicts and missing headers can leave several script lines in one document.
                bool hasCueGuid = !string.IsNullOrEmpty(cueGuid) && Regex.IsMatch(document, cueScript);
                if (!hasCueGuid && !Regex.IsMatch(document, CueIdentifier))
                {
                    continue;
                }
                count++;

                // Unity can return a default object for a cue cut off before its name.
                // The document starts with the local ID following the header's '&'.
                if (i == documents.Length - 1 && !Regex.IsMatch(document, @"(?m)^  m_Name:")
                    && long.TryParse(Regex.Match(document, @"^-?\d+").Value, out long id))
                {
                    truncatedId = id;
                }
            }

            return (count, truncatedId);
        }

        private static bool HasReadableType(string path)
        {
            Type type = AssetDatabase.GetMainAssetTypeAtPath(path);
            return type != null && type != typeof(DefaultAsset);
        }

        private static HashSet<string> CheckCategories(AudioConfig config, AudioCueCheckResult result)
        {
            string path = AssetDatabase.GetAssetPath(config);
            HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
            ReadOnlySpan<AudioCategory> categories = config.Categories;
            for (int i = 0; i < categories.Length; i++)
            {
                string name = categories[i].name;
                if (string.IsNullOrWhiteSpace(name))
                {
                    result.AddIssue(path, Issue.EmptyCategoryName, $"Categories[{i}]");
                }
                else if (!names.Add(name))
                {
                    result.AddIssue(path, Issue.DuplicateCategoryName, $"Categories[{i}] '{name}'");
                }
            }
            return names;
        }

        private static (int readable, bool hasUnreadable) CheckCues(
            string path, HashSet<string> names, HashSet<Object> inspected, long? truncatedId, AudioCueCheckResult result)
        {
            int readable = 0;
            bool hasUnreadable = false;

            // A prefab hierarchy cannot be unloaded with Resources.UnloadAsset.
            Object[] assets = AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(GameObject)
                ? AssetDatabase.LoadAllAssetRepresentationsAtPath(path)
                : AssetDatabase.LoadAllAssetsAtPath(path);
            inspected.UnionWith(assets);
            foreach (Object asset in assets)
            {
                if (asset == null)
                {
                    hasUnreadable = true;
                    continue;
                }
                if (!(asset is AudioCue cue))
                {
                    continue;
                }
                if (truncatedId.HasValue && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(cue, out string _, out long id)
                    && id == truncatedId.Value)
                {
                    continue;
                }
                foreach (AudioClip clip in cue.Clips)
                {
                    inspected.Add(clip);
                }
                CheckCue(path, cue, names, result);
                readable++;
            }
            return (readable, hasUnreadable);
        }

        private static void CheckCue(string path, AudioCue cue, HashSet<string> names, AudioCueCheckResult result)
        {
            if (cue.Clips.IsEmpty)
            {
                result.AddIssue(path, Issue.NoClips, cue.name);
            }
            else
            {
                for (int i = 0; i < cue.Clips.Length; i++)
                {
                    if (cue.Clips[i] == null)
                    {
                        result.AddIssue(path, Issue.MissingClip, $"{cue.name} Clips[{i}]");
                    }
                }
            }
            if (!names.Contains(cue.Category))
            {
                result.AddIssue(path, Issue.UnknownCategory, $"{cue.name} '{cue.Category}'");
            }
        }
    }
}
