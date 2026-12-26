using System;
using System.Collections.Generic;
using System.IO;
using System.Security;

namespace Blanketmen.Hypnos.LocalStorage
{
    internal static class StorageFiles
    {
        internal static StoredDataStatus Read(string path, out byte[] bytes)
        {
            try
            {
                bytes = File.ReadAllBytes(path);
                return StoredDataStatus.Found;
            }
            catch (IOException error) when (error is FileNotFoundException || error is DirectoryNotFoundException)
            {
                bytes = null;
                return StoredDataStatus.NotFound;
            }
        }

        internal static IEnumerable<(string Name, byte[] Bytes)> ReadSaves(string directory)
        {
            string[] paths;
            try
            {
                paths = Directory.GetFileSystemEntries(directory);
            }
            catch (DirectoryNotFoundException)
            {
                yield break;
            }

            foreach (string path in paths)
            {
                // Once a save is listed, even a disappearance is a read error.
                if (StorageNames.TryDecodeName(Path.GetFileName(path), out string name))
                    yield return (name, File.ReadAllBytes(path));
            }
        }

        internal static StoredDataWriteStatus Write(string path, byte[] bytes)
        {
            string temporary = path + ".tmp";
            bool isCommitted = false;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using (FileStream stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    StorageFileSystem.Flush(stream);
                }

                StorageFileSystem.Replace(temporary, path);
                isCommitted = true;
                return StoredDataWriteStatus.Done;
            }
            catch (IOException error) when (StorageFileSystem.IsInsufficientSpace(error))
            {
                return StoredDataWriteStatus.InsufficientSpace;
            }
            finally
            {
                if (!isCommitted)
                    TryDiscardTemporaryFile(temporary);
            }
        }

        private static void TryDiscardTemporaryFile(string path)
        {
            // A failed cleanup must not hide the write failure. The next write reuses this path.
            try
            {
                File.Delete(path);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (SecurityException) { }
        }

        internal static StoredDataWriteStatus Delete(string path)
        {
            try
            {
                // Delete the committed record last so a cleanup failure leaves it intact.
                File.Delete(path + ".tmp");
                File.Delete(path);
            }
            catch (DirectoryNotFoundException) { }

            return StoredDataWriteStatus.Done;
        }
    }
}