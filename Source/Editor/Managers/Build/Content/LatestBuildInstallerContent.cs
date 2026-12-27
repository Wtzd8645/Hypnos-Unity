using System;
using System.IO;
using Blanketmen.Hypnos.Resource;
using Cysharp.Threading.Tasks;
using UnityEditor;
using UnityEditor.Build.Profile;

namespace Blanketmen.Hypnos.Editor.Build
{
    internal sealed class LatestBuildInstallerContent : IInstallerContent
    {
        private readonly string outputPath;
        private readonly string unavailableReason;

        private byte[] manifest;
        private byte[] fileList;
        private string release;

        public LatestBuildInstallerContent()
        {
            BuildProfile profile = BuildProfile.GetActiveBuildProfile();
            BuildProfileContent content = BuildProfileContent.Resolve(profile);
            if (!content.HasConfig)
            {
                unavailableReason = profile == null ? "No Build Profile is active." :
                    $"The active Build Profile '{AssetDatabase.GetAssetPath(profile)}' has no content build config.";
                return;
            }
            unavailableReason = content.Error;
            ContentBuilder builder = new ContentBuilder(protections: Array.Empty<IBundleBuildProtection>());
            outputPath = builder.GetOutputPath(content.ProfileName);
        }

        public UniTask<byte[]> ReadManifestAsync()
        {
            if (unavailableReason != null)
            {
                string location = outputPath == null ? "" : $" Output directory: '{outputPath}'.";
                throw new InvalidOperationException($"Cannot read the latest content build. {unavailableReason}{location}");
            }
            if (manifest == null)
            {
                // Resolve once, so rebuilding during play cannot mix two content versions.
                (manifest, fileList, release, _) = InstallerBuild.Read(outputPath, EditorUserBuildSettings.activeBuildTarget);
            }
            return UniTask.FromResult(manifest);
        }

        public UniTask<byte[]> ReadFileListAsync() => UniTask.FromResult(fileList);

        public string GetLocation(string hash) => Path.Combine(release, hash);
    }
}
