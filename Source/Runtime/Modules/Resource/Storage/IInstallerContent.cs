using System.IO;
using Cysharp.Threading.Tasks;

namespace Blanketmen.Hypnos.Resource
{
    internal interface IInstallerContent
    {
        UniTask<byte[]> ReadManifestAsync();
        UniTask<byte[]> ReadFileListAsync();
        string GetLocation(string hash);
    }

    internal interface IPackagedInstallerContent : IInstallerContent
    {
        UniTask CopyToAsync(string hash, Stream destination);
    }
}
