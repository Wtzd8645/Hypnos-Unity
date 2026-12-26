using System.IO;

namespace Blanketmen.Hypnos.Editor.Build
{
    /// <summary>
    /// When no providers are supplied, ContentBuilder uses Unity's TypeCache to instantiate
    /// each concrete implementation with a public parameterless constructor. This includes
    /// builds started from the Editor window. An explicit collection, even an empty one,
    /// replaces discovery. Invalid or duplicate discovered IDs are reported by Check.
    /// </summary>
    public interface IBundleBuildProtection
    {
        /// <summary>Use a unique, nonblank, case-sensitive ID matching the runtime protection provider.</summary>
        string Id { get; }

        /// <summary>Write deterministic output for identical input. The builder owns both streams.</summary>
        void Protect(Stream bundle, Stream destination);
    }
}
