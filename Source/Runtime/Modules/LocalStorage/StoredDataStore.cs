using System;

namespace Blanketmen.Hypnos.LocalStorage
{
    internal sealed class StoredDataStore : IPlainDataStore, IProtectedDataStore
    {
        private readonly IRecordStore records;
        private readonly ContentFormat format;

        internal StoredDataStore(IRecordStore records, ContentFormat format)
        {
            this.records = records;
            this.format = format;
        }

        public StoredDataStatus Read<T>(string key, out T value)
        {
            StorageNames.ValidateKey(key);
            format.Validate<T>();
            value = default;
            StoredDataStatus status = records.Read(key, out byte[] bytes);
            if (status != StoredDataStatus.Found)
                return status;

            if (!StorageRecord.TryRead(bytes, StorageRecord.Uncompressed, out byte version, out ArraySegment<byte> content) ||
                !format.TryDeserialize(version, content.ToArray(), out value))
                return StoredDataStatus.Unreadable;

            return StoredDataStatus.Found;
        }

        public StoredDataWriteStatus Write<T>(string key, T value)
        {
            StorageNames.ValidateKey(key);
            byte[] content = format.Serialize(value);
            return records.Write(key, StorageRecord.Encode(format.Version, StorageRecord.Uncompressed, content));
        }

        public StoredDataWriteStatus Delete(string key)
        {
            StorageNames.ValidateKey(key);
            return records.Delete(key);
        }
    }
}