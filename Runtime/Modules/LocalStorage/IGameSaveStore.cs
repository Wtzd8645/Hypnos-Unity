using System.Collections.Generic;
using Cysharp.Threading.Tasks;

namespace Blanketmen.Hypnos.LocalStorage
{
    /// <summary>
    /// Call on Unity's main thread. Operations run in call order, cannot be cancelled and
    /// resume on the main thread. The game keeps running while files are read and written, but
    /// values are converted to and from their stored format on the main thread, so large saves
    /// can still cause a hitch. Await each result once to observe failures. Names are
    /// case-sensitive and contain 1 to 64 ASCII letters, digits, periods, underscores or
    /// hyphens. See <see cref="LocalStorageManager"/> for supported types.
    /// </summary>
    public interface IGameSaveStore
    {
        /// <summary>Returns the default value of T unless the status is <see cref="StoredDataStatus.Found"/>.</summary>
        UniTask<(StoredDataStatus Status, T Value)> ReadAsync<T>(string name);

        /// <summary>Captures the non-null value immediately and replaces the save without a summary.</summary>
        UniTask<StoredDataWriteStatus> WriteAsync<T>(string name, T value);

        /// <summary>Captures both non-null values immediately and commits them together.</summary>
        UniTask<StoredDataWriteStatus> WriteAsync<T, TSummary>(string name, T value, TSummary summary);

        /// <summary>Deleting a missing save also succeeds.</summary>
        UniTask<StoredDataWriteStatus> DeleteAsync(string name);

        /// <summary>
        /// Includes unreadable saves in unspecified order. A file access error fails the whole list.
        /// </summary>
        UniTask<IReadOnlyList<GameSaveEntry<TSummary>>> ListAsync<TSummary>();
    }
}