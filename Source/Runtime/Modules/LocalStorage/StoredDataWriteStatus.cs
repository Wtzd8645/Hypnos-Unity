namespace Blanketmen.Hypnos.LocalStorage
{
    public enum StoredDataWriteStatus
    {
        /// <summary>
        /// The change survives the app closing, or the deleted key was already absent.
        /// A power loss right afterward may still undo the change.
        /// </summary>
        Done,
        /// <summary>Access is temporarily blocked. The previous record is unchanged.</summary>
        Unavailable,
        /// <summary>The device lacks space for the write. The previous record is unchanged.</summary>
        InsufficientSpace
    }
}