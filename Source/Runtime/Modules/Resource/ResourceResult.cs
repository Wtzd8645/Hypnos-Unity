using System;
using System.Collections.Generic;

namespace Blanketmen.Hypnos.Resource
{
    public enum ResourceFailureReason
    {
        None,
        NoCurrentVersion,
        ManifestNotFound,
        ContentNotFound,
        TypeMismatch,
        NotDownloaded,
        DownloadFailed,
        InsufficientSpace,
        FileDamaged,
        UnsupportedManifestFormat,
        ContentHeld,
        Canceled
    }

    public class ResourceResult
    {
        public ResourceFailureReason Failure { get; }
        public bool IsSuccess => Failure == ResourceFailureReason.None;

        internal ResourceResult(ResourceFailureReason failure = ResourceFailureReason.None)
        {
            Failure = failure;
        }
    }

    public sealed class ResourceResult<T> : ResourceResult
    {
        /// <summary>Valid only on success.</summary>
        public T Value { get; }

        internal ResourceResult(T value)
        {
            Value = value;
        }

        internal ResourceResult(ResourceFailureReason failure) : base(failure)
        {
        }
    }

    public sealed class ActivationResult : ResourceResult
    {
        /// <summary>Changed content that blocks activation, including loads and unloads still in progress.</summary>
        public IReadOnlyList<string> HeldAssetIds { get; }

        /// <summary>May be set on success. The new version remains active.</summary>
        public Exception CleanupFailure { get; }

        internal ActivationResult(ResourceFailureReason failure = ResourceFailureReason.None,
            IReadOnlyList<string> heldAssetIds = null, Exception cleanupFailure = null) : base(failure)
        {
            HeldAssetIds = heldAssetIds ?? Array.Empty<string>();
            CleanupFailure = cleanupFailure;
        }
    }
}
