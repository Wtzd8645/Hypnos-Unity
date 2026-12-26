namespace Blanketmen.Hypnos.LocalStorage
{
    /// <summary>
    /// Use on Unity's main thread. Keys are case-sensitive and contain 1 to 128 ASCII letters,
    /// digits, periods, underscores or hyphens. See <see cref="LocalStorageManager"/> for supported types.
    /// Windows (including the Editor) protects data for the current user. Android requires API 23 or later.
    /// On iOS, retry unavailable operations after the first unlock following a restart.
    /// Other platforms, including macOS and Linux and their Editors, store unencrypted files.
    /// </summary>
    public interface IProtectedDataStore
    {
        /// <summary>Returns the default value of T unless the status is <see cref="StoredDataStatus.Found"/>.</summary>
        StoredDataStatus Read<T>(string key, out T value);

        /// <summary>Replaces the entire record. The value must not be null.</summary>
        StoredDataWriteStatus Write<T>(string key, T value);

        /// <summary>Deleting a missing key also succeeds.</summary>
        StoredDataWriteStatus Delete(string key);
    }
}