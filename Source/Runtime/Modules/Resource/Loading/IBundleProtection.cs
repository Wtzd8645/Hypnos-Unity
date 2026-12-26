using System;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Blanketmen.Hypnos.Resource
{
    /// <summary>Opens bundles protected by the build provider with the same nonempty, case-sensitive ID.</summary>
    /// <remarks>
    /// The module calls on the main thread, possibly concurrently for different bundles.
    /// Do not unload the bundle or modify the input. The module waits for the open to
    /// finish even on cancellation and owns unloading and subsequent release.
    /// </remarks>
    public interface IBundleProtection
    {
        string Id { get; }

        /// <summary>
        /// Whether OpenAsync accepts Unity installer locations that cannot be read by
        /// ordinary file APIs. If false the module first copies such files to local storage.
        /// </summary>
        bool CanOpenPackagedFile { get; }

        /// <summary>
        /// Restore the file at location and open it asynchronously, passing crc to Unity
        /// to check the full restored bundle. Complete on the main thread. Return null
        /// when Unity cannot open it (including a CRC mismatch). On failure release
        /// everything acquired by the attempt and propagate unexpected errors.
        /// On success transfer the bundle and any retained resources to the module.
        /// </summary>
        UniTask<ProtectedBundle> OpenAsync(string location, uint crc);
    }

    public sealed class ProtectedBundle : IDisposable
    {
        private IDisposable retainedResources;

        public AssetBundle Bundle { get; }

        public ProtectedBundle(AssetBundle bundle, IDisposable retainedResources = null)
        {
            Bundle = bundle != null ? bundle : throw new ArgumentNullException(nameof(bundle));
            this.retainedResources = retainedResources;
        }

        /// <summary>Called by the module only after unload to release retained resources such as streams.</summary>
        public void Dispose()
        {
            IDisposable resources = retainedResources;
            retainedResources = null;
            resources?.Dispose();
        }
    }
}
