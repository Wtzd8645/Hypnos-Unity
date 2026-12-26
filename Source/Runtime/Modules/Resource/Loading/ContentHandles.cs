using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Blanketmen.Hypnos.Resource
{
    /// <summary>Release on the main thread after all objects created from the asset are gone.</summary>
    public interface IAssetHandle<out T> where T : Object
    {
        /// <summary>Throws after release. Repeated releases have no additional effect.</summary>
        T Asset { get; }
        void Release();
    }

    /// <summary>The local file is read-only and available until release.</summary>
    public interface IRawFileHandle
    {
        /// <summary>Throws after release. Repeated releases have no additional effect.</summary>
        string Path { get; }
        void Release();
    }

    /// <summary>Owns one additive instance. ReleaseAsync completes after unload.</summary>
    public interface ISceneHandle
    {
        /// <summary>Throws after release. Repeated releases wait for the same unload.</summary>
        Scene Scene { get; }
        UniTask ReleaseAsync();
    }
}
