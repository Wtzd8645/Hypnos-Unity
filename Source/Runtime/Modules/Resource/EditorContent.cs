using System.Threading;

namespace Blanketmen.Hypnos.Resource
{
#if UNITY_EDITOR
    internal interface IEditorContentServices
    {
        bool IsExitingPlayMode { get; }
        CancellationToken PlayModeEnded { get; }

        (IContentVersions versions, IContentProvider provider) CreateDirectContent();
        IInstallerContent CreateLatestBuildInstaller();
    }
#endif

    /// <summary>Play Mode content selection. Players always use installed content.</summary>
    public sealed class EditorContent
    {
        public static EditorContent Direct { get; } = new EditorContent();

        /// <summary>Uses the latest successful content build of the active Build Profile for the active build target.</summary>
        public static EditorContent LatestBuild { get; } = new EditorContent();

#if UNITY_EDITOR
        internal static IEditorContentServices Services { get; set; }
        internal static CancellationToken PlayModeEnded => Services?.PlayModeEnded ?? default;

        // The Editor can finish native operations without loading their scenes before OnApplicationQuit.
        internal static bool IsExitingPlayMode() => Services?.IsExitingPlayMode ?? false;
#else
        internal static CancellationToken PlayModeEnded => default;

        internal static bool IsExitingPlayMode() => false;
#endif

        private EditorContent()
        {
        }
    }
}
