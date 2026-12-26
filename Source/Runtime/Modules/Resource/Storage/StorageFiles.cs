using System.IO;

namespace Blanketmen.Hypnos.Resource
{
    internal interface IStorageFiles
    {
        FileStream OpenWrite(string path, FileMode mode);
        void Replace(string source, string destination);
    }

    internal sealed class StorageFiles : IStorageFiles
    {
        internal static void ReplaceOrMove(string source, string destination)
        {
            if (File.Exists(destination))
            {
                File.Replace(source, destination, null);
            }
            else
            {
                File.Move(source, destination);
            }
        }

        public FileStream OpenWrite(string path, FileMode mode)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            return new FileStream(path, mode, FileAccess.Write, FileShare.Read);
        }

        public void Replace(string source, string destination)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            ReplaceOrMove(source, destination);
        }
    }
}
