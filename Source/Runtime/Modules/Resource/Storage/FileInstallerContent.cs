using System.IO;
using Cysharp.Threading.Tasks;

namespace Blanketmen.Hypnos.Resource
{
    internal sealed class FileInstallerContent : IInstallerContent
    {
        private readonly string directory;

        public FileInstallerContent(string directory)
        {
            this.directory = directory;
        }

        public UniTask<byte[]> ReadManifestAsync() => ReadAsync(InstallerLayout.ManifestName);
        public UniTask<byte[]> ReadFileListAsync() => ReadAsync(InstallerLayout.FileListName);

        private UniTask<byte[]> ReadAsync(string name)
        {
            string path = Path.Combine(directory, name);
            return UniTask.FromResult(File.Exists(path) ? File.ReadAllBytes(path) : null);
        }

        public string GetLocation(string hash) => Path.Combine(directory, InstallerLayout.FileName(hash));
    }
}
