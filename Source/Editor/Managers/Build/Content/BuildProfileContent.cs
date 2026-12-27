using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Profile;

namespace Blanketmen.Hypnos.Editor.Build
{
    /// <summary>The content build config and output name that a Build Profile selects.</summary>
    internal sealed class BuildProfileContent
    {
        internal static BuildProfileContent ResolveActive() => Resolve(BuildProfile.GetActiveBuildProfile());

        /// <summary>Accepts null, which has no config.</summary>
        internal static BuildProfileContent Resolve(BuildProfile profile)
        {
            if (profile == null)
            {
                return new BuildProfileContent(null, null, null);
            }
            // The object name can differ when the asset file was copied or renamed outside Unity.
            string name = Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(profile));
            ContentBuildConfig config = profile.GetComponent<ContentBuildConfig>();
            if (config == null)
            {
                return new BuildProfileContent(null, name, null);
            }
            string[] paths = FindConfiguredPaths(name);
            string error = paths.Length < 2 ? null :
                $"Build Profiles with content must have unique names, ignoring case. Sharing '{name}': {string.Join(", ", paths)}";
            return new BuildProfileContent(config, name, error);
        }

        // Output directories can be case-insensitive, so names that differ only in case would share one.
        private static string[] FindConfiguredPaths(string name)
        {
            return AssetDatabase.FindAssets("t:BuildProfile").Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => string.Equals(Path.GetFileNameWithoutExtension(path), name, StringComparison.OrdinalIgnoreCase))
                .Where(path =>
                {
                    BuildProfile profile = AssetDatabase.LoadAssetAtPath<BuildProfile>(path);
                    return profile != null && profile.GetComponent<ContentBuildConfig>() != null;
                })
                .OrderBy(path => path, StringComparer.Ordinal).ToArray();
        }

        internal bool HasConfig => Config != null;

        /// <summary>Set even when the content is unavailable. Null when the Build Profile has no config.</summary>
        internal ContentBuildConfig Config { get; }

        /// <summary>The asset file name without its extension. Null only when there is no Build Profile.</summary>
        internal string ProfileName { get; }

        /// <summary>Why the config cannot be built or read. Null when it is available or there is no config.</summary>
        internal string Error { get; }

        private BuildProfileContent(ContentBuildConfig config, string profileName, string error)
        {
            Config = config;
            ProfileName = profileName;
            Error = error;
        }
    }
}
