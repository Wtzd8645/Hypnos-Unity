using System;
using Cysharp.Threading.Tasks;
using UnityEngine.SceneManagement;

namespace Blanketmen.Hypnos.Resource
{
    internal interface IContentProvider
    {
        ResourceResult<IContentLocation> Locate(string assetId, ContentKind kind);
    }

    // One location per admitted load. Dispose after the last user and all Unity operations finish.
    internal interface IContentLocation : IDisposable
    {
        // Check before starting another operation. New users may join while an operation is running.
        UniTask<ResourceResult<Scene>> LoadSceneAsync(Func<bool> isNeeded);
        UniTask<ResourceResult<string>> GetFilePathAsync();
        UniTask<ResourceResult<UnityEngine.Object>> LoadAssetAsync(Type type, Func<bool> isNeeded);
    }
}
