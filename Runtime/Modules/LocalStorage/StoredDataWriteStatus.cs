namespace Blanketmen.Hypnos.LocalStorage
{
    public enum StoredDataWriteStatus
    {
        /// <summary>The change is on disk or the deleted key was already absent.</summary>
        Done,
        /// <summary>Access is temporarily blocked. The previous record is unchanged.</summary>
        Unavailable,
        /// <summary>The device lacks space for the write. The previous record is unchanged.</summary>
        InsufficientSpace
    }
}