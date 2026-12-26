using System;
using System.IO;
using Blanketmen.Hypnos.Resource;
using Cysharp.Threading.Tasks;
using UnityEditor;

namespace Blanketmen.Hypnos.Editor.Build
{
    internal sealed class LatestBuildInstallerContent : IInstallerContent
    {
        private readonly string editionPath;
        private string release;
        private byte[] fileList;

        public LatestBuildInstallerContent(EditorContent content)
        {
            EditionConfig edition = new EditionConfig { id = content.EditionId, name = content.EditionName };
            ContentBuilder builder = new ContentBuilder(protections: Array.Empty<IBundleBuildProtection>());
            editionPath = builder.GetEditionPath(edition);
        }

        public UniTask<byte[]> ReadManifestAsync()
        {
            // Resolve once, so rebuilding during play cannot mix two editions or versions.
            byte[] manifest;
            (manifest, fileList, release, _) = InstallerBuild.Read(editionPath, EditorUserBuildSettings.activeBuildTarget);
            return UniTask.FromResult(manifest);
        }

        public UniTask<byte[]> ReadFileListAsync() => UniTask.FromResult(fileList);

        public string GetLocation(string hash) => Path.Combine(release, hash);
    }
}
