using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;

namespace Blanketmen.Hypnos.Resource
{
    public sealed class ResourceOptions
    {
        public string StorageDirectory { get; }
        public IContentSource ContentSource { get; }
        public int MaxConcurrentDownloads { get; }
        public int RetryCount { get; }
        public IReadOnlyDictionary<string, IBundleProtection> Protections { get; }

        /// <summary>Null uses StreamingAssets. Ignored outside the Editor.</summary>
        public EditorContent EditorContent { get; }
        public uint LogCategory { get; }

        /// <summary>
        /// Use a dedicated directory with one live module at a time. The caller owns
        /// the optional source and protection providers until the module has ended.
        /// </summary>
        public ResourceOptions(string storageDirectory, IContentSource contentSource = null,
            int maxConcurrentDownloads = 4, int retryCount = 3, IEnumerable<IBundleProtection> protections = null,
            EditorContent editorContent = null, uint logCategory = Logging.HypnosCategory)
        {
            if (string.IsNullOrWhiteSpace(storageDirectory))
            {
                throw new ArgumentException("A storage directory is required.", nameof(storageDirectory));
            }
            if (maxConcurrentDownloads < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(maxConcurrentDownloads), maxConcurrentDownloads, "Must be positive.");
            }
            if (retryCount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(retryCount), retryCount, "Cannot be negative.");
            }

            Logging.ValidateCategory(logCategory);

            StorageDirectory = Path.GetFullPath(storageDirectory);
            ContentSource = contentSource;
            EditorContent = editorContent;
            LogCategory = logCategory;
            MaxConcurrentDownloads = maxConcurrentDownloads;
            RetryCount = retryCount;
            Dictionary<string, IBundleProtection> providers = new Dictionary<string, IBundleProtection>(StringComparer.Ordinal);
            foreach (IBundleProtection provider in protections ?? Array.Empty<IBundleProtection>())
            {
                string id = provider?.Id;
                if (string.IsNullOrWhiteSpace(id) || !providers.TryAdd(id, provider))
                {
                    throw new ArgumentException($"Invalid or duplicate protection ID '{id}'.", nameof(protections));
                }
            }
            Protections = new ReadOnlyDictionary<string, IBundleProtection>(providers);
        }
    }
}
