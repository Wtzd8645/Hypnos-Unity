using System;
using System.Collections.Generic;
using System.Linq;

namespace Blanketmen.Hypnos.Resource
{
    /// <summary>The union of the selected IDs and tags including all bundle dependencies.</summary>
    public sealed class DownloadScope
    {
        private static IReadOnlyList<string> Snapshot(IEnumerable<string> values, string parameter)
        {
            string[] items = values?.Distinct(StringComparer.Ordinal).ToArray() ?? Array.Empty<string>();
            foreach (string item in items)
            {
                if (string.IsNullOrWhiteSpace(item))
                {
                    throw new ArgumentException($"Invalid selector '{item}'.", parameter);
                }
            }
            return Array.AsReadOnly(items);
        }

        public IReadOnlyList<string> AssetIds { get; }
        public IReadOnlyList<string> Tags { get; }

        public DownloadScope(IEnumerable<string> assetIds = null, IEnumerable<string> tags = null)
        {
            AssetIds = Snapshot(assetIds, nameof(assetIds));
            Tags = Snapshot(tags, nameof(tags));
            if (AssetIds.Count + Tags.Count == 0)
            {
                throw new ArgumentException("Select at least one asset ID or tag.");
            }
        }
    }

    public readonly struct DownloadProgress
    {
        /// <summary>May decrease if a transfer restarts.</summary>
        public long CompletedBytes { get; }
        public long TotalBytes { get; }

        internal DownloadProgress(long completedBytes, long totalBytes)
        {
            CompletedBytes = completedBytes;
            TotalBytes = totalBytes;
        }
    }
}
