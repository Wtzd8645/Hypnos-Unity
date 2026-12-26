namespace Blanketmen.Hypnos.LocalStorage
{
    public enum StoredDataStatus
    {
        /// <summary>The requested value was restored.</summary>
        Found,
        /// <summary>No record exists for the key.</summary>
        NotFound,
        /// <summary>Access is temporarily blocked. Retry later without assuming the record is missing.</summary>
        Unavailable,
        /// <summary>The record is corrupt, cannot be decrypted or has an incompatible format or type.</summary>
        Unreadable
    }
}