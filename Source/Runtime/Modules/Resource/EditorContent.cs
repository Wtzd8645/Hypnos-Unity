using System.Threading;

namespace Blanketmen.Hypnos.Resource
{
#if UNITY_EDITOR
    internal interface IEditorContentServices
    {
        bool IsExitingPlayMode { get; }
        CancellationToken PlayModeEnded { get; }

        (IContentVersions versions, IContentProvider provider) CreateDirectContent();
        IInstallerContent CreateInstaller(EditorContent content);
    }
#endif

    /// <summary>Play Mode content selection. Players always use installed content.</summary>
    public sealed class EditorContent
    {
        public static EditorContent Direct { get; } = new EditorContent();

#if UNITY_EDITOR
        internal static IEditorContentServices Services { get; set; }
        internal static CancellationToken PlayModeEnded => Services?.PlayModeEnded ?? default;

        // The Editor can finish native operations without loading their scenes before OnApplicationQuit.
        internal static bool IsExitingPlayMode() => Services?.IsExitingPlayMode ?? false;
#else
        internal static CancellationToken PlayModeEnded => default;

        internal static bool IsExitingPlayMode() => false;
#endif

        /// <summary>Uses the latest installer content for this edition and the active build target.</summary>
        public static EditorContent LatestBuild(int editionId, string editionName) =>
            new EditorContent(editionId, editionName);

        internal int EditionId { get; }
        internal string EditionName { get; }

        private EditorContent(int editionId = 0, string editionName = null)
        {
            EditionId = editionId;
            EditionName = editionName;
        }
    }
}
