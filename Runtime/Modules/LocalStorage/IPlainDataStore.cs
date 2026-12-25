namespace Blanketmen.Hypnos.LocalStorage
{
    /// <summary>
    /// Use on Unity's main thread. Keys are case-sensitive and contain 1 to 128 ASCII letters,
    /// digits, periods, underscores or hyphens. See <see cref="LocalStorageManager"/> for supported types.
    /// </summary>
    public interface IPlainDataStore
    {
        /// <summary>Returns the default value of T unless the status is <see cref="StoredDataStatus.Found"/>.</summary>
        StoredDataStatus Read<T>(string key, out T value);

        /// <summary>Replaces the entire record. The value must not be null.</summary>
        StoredDataWriteStatus Write<T>(string key, T value);

        /// <summary>Deleting a missing key also succeeds.</summary>
        StoredDataWriteStatus Delete(string key);
    }
}