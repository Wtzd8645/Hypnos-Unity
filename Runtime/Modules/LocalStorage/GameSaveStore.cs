using System;
using System.Collections.Generic;
using System.IO;
using Cysharp.Threading.Tasks;

namespace Blanketmen.Hypnos.LocalStorage
{
    internal sealed class GameSaveStore : IGameSaveStore
    {
        private readonly string directory;
        private readonly ContentFormat format;
        private UniTask tail = UniTask.CompletedTask;

        internal GameSaveStore(string directory, ContentFormat format)
        {
            this.directory = directory;
            this.format = format;
        }

        public async UniTask<(StoredDataStatus Status, T Value)> ReadAsync<T>(string name)
        {
            string path = Path.Combine(directory, StorageNames.EncodeName(name));
            format.Validate<T>();
            return await RunInOrder(() => ReadValue<T>(path));
        }

        private async UniTask<(StoredDataStatus, T)> ReadValue<T>(string path)
        {
            (StoredDataStatus status, byte version, byte[] content) = await UniTask.RunOnThreadPool(() =>
            {
                StoredDataStatus result = StorageFiles.Read(path, out byte[] bytes);
                if (result != StoredDataStatus.Found)
                    return (result, default(byte), null);

                if (!GameSaveRecord.TryRead(bytes, out GameSaveRecord record) ||
                    !record.TryDecompress(out byte[] data))
                    return (StoredDataStatus.Unreadable, default(byte), null);

                return (StoredDataStatus.Found, record.FormatVersion, data);
            });

            if (status != StoredDataStatus.Found)
                return (status, default);
            if (!format.TryDeserialize(version, content, out T value))
                return (StoredDataStatus.Unreadable, default);
            return (StoredDataStatus.Found, value);
        }

        public async UniTask<StoredDataWriteStatus> WriteAsync<T>(string name, T value)
        {
            string path = Path.Combine(directory, StorageNames.EncodeName(name));
            DateTime writtenAtUtc = DeviceTime.UtcNow;
            return await WriteRecord(path, writtenAtUtc, Capture(value), null);
        }

        public async UniTask<StoredDataWriteStatus> WriteAsync<T, TSummary>(string name, T value, TSummary summary)
        {
            string path = Path.Combine(directory, StorageNames.EncodeName(name));
            DateTime writtenAtUtc = DeviceTime.UtcNow;
            if (summary == null)
                throw new ArgumentNullException(nameof(summary));

            return await WriteRecord(path, writtenAtUtc, Capture(value), Capture(summary));
        }

        private byte[] Capture<T>(T value)
        {
            byte[] bytes = format.Serialize(value);
            // A custom serializer can return its input or reuse the same buffer for the next value.
            return format.Version == ContentFormat.CustomVersion ? (byte[])bytes.Clone() : bytes;
        }

        private UniTask<StoredDataWriteStatus> WriteRecord(string path, DateTime writtenAtUtc, byte[] content, byte[] summary)
        {
            byte version = format.Version;
            return RunInOrder(() => UniTask.RunOnThreadPool(() =>
                StorageFiles.Write(path, GameSaveRecord.Encode(version, content, writtenAtUtc, summary))));
        }

        public async UniTask<StoredDataWriteStatus> DeleteAsync(string name)
        {
            string path = Path.Combine(directory, StorageNames.EncodeName(name));
            return await RunInOrder(() => UniTask.RunOnThreadPool(() => StorageFiles.Delete(path)));
        }

        public async UniTask<IReadOnlyList<GameSaveEntry<TSummary>>> ListAsync<TSummary>()
        {
            format.Validate<TSummary>();
            return await RunInOrder(ListEntries<TSummary>);
        }

        private async UniTask<IReadOnlyList<GameSaveEntry<TSummary>>> ListEntries<TSummary>()
        {
            List<(string Name, byte Version, DateTime? WrittenAtUtc, byte[] Summary)> records =
                await UniTask.RunOnThreadPool(ReadSummaries);
            List<GameSaveEntry<TSummary>> entries = new List<GameSaveEntry<TSummary>>(records.Count);
            foreach ((string name, byte version, DateTime? writtenAtUtc, byte[] bytes) in records)
            {
                TSummary summary = default;
                StoredDataStatus summaryStatus;
                if (!writtenAtUtc.HasValue)
                    summaryStatus = StoredDataStatus.Unreadable;
                else if (bytes == null)
                    summaryStatus = StoredDataStatus.NotFound;
                else
                    summaryStatus = format.TryDeserialize(version, bytes, out summary)
                        ? StoredDataStatus.Found
                        : StoredDataStatus.Unreadable;
                entries.Add(new GameSaveEntry<TSummary>(name, writtenAtUtc, summaryStatus, summary));
            }
            return entries;
        }

        private List<(string, byte, DateTime?, byte[])> ReadSummaries()
        {
            List<(string, byte, DateTime?, byte[])> records = new List<(string, byte, DateTime?, byte[])>();
            foreach ((string name, byte[] bytes) in StorageFiles.ReadSaves(directory))
            {
                if (GameSaveRecord.TryRead(bytes, out GameSaveRecord record))
                    records.Add((name, record.FormatVersion, record.WrittenAtUtc, record.Summary));
                else
                    records.Add((name, default, null, null));
            }
            return records;
        }

        private async UniTask<T> RunInOrder<T>(Func<UniTask<T>> operation)
        {
            // Only the next operation waits for this signal. The caller owns the result and any error.
            UniTask previous = tail;
            UniTaskCompletionSource completed = new UniTaskCompletionSource();
            tail = completed.Task;
            await previous;
            try
            {
                return await operation();
            }
            finally
            {
                completed.TrySetResult();
            }
        }
    }
}