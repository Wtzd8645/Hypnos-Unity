using System.IO;

namespace Blanketmen.Hypnos.LocalStorage
{
    internal sealed class FileRecordStore : IRecordStore
    {
        private readonly string directory;

        internal FileRecordStore(string directory)
        {
            this.directory = directory;
        }

        public StoredDataStatus Read(string key, out byte[] bytes)
        {
            return StorageFiles.Read(Path.Combine(directory, StorageNames.KeyFileName(key)), out bytes);
        }

        public StoredDataWriteStatus Write(string key, byte[] bytes)
        {
            return StorageFiles.Write(Path.Combine(directory, StorageNames.KeyFileName(key)), bytes);
        }

        public StoredDataWriteStatus Delete(string key)
        {
            return StorageFiles.Delete(Path.Combine(directory, StorageNames.KeyFileName(key)));
        }
    }
}