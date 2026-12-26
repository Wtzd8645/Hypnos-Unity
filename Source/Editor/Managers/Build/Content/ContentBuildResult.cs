using System.Collections.Generic;
using System.Linq;
using Blanketmen.Hypnos.Resource;

namespace Blanketmen.Hypnos.Editor.Build
{
    public sealed class SharedBundle
    {
        public string Hash { get; }
        public string AssetPath { get; }
        public IReadOnlyList<string> UserHashes { get; }

        internal SharedBundle(string hash, string assetPath, IEnumerable<string> users)
        {
            Hash = hash;
            AssetPath = assetPath;
            UserHashes = users.ToArray();
        }
    }

    public sealed class ContentBuildResult
    {
        public bool IsSuccess => Errors.Count == 0;
        public string VersionId { get; }
        public string DirectoryPath { get; }
        public IReadOnlyList<ContentIssue> Errors { get; }
        public IReadOnlyList<ContentIssue> Warnings { get; }

        public IReadOnlyDictionary<string, string[]> AssetIdsByFile { get; }
        public IReadOnlyList<SharedBundle> SharedBundles { get; }

        internal ContentBuildResult(ContentPlan plan, ContentManifest manifest = null, string directoryPath = null,
            IReadOnlyList<SharedBundle> sharedBundles = null)
        {
            SharedBundles = sharedBundles ?? System.Array.Empty<SharedBundle>();
            VersionId = manifest?.VersionId;
            DirectoryPath = directoryPath;
            ILookup<string, string> ids = manifest?.Entries.Values.ToLookup(entry => entry.FileHash, entry => entry.AssetId);
            AssetIdsByFile = manifest?.Files.Keys.ToDictionary(hash => hash, hash => ids[hash].ToArray())
                ?? new Dictionary<string, string[]>();
            Errors = plan.Errors;
            Warnings = plan.Warnings;
        }
    }
}
