using System.Threading;
using Blanketmen.Hypnos.Resource;
using UnityEditor;

namespace Blanketmen.Hypnos.Editor.Build
{
    internal sealed class ResourceEditor : IResourceEditor
    {
        [InitializeOnLoadMethod]
        private static void Register()
        {
            ResourceEditor editor = new ResourceEditor();
            EditorContent.Services = editor;
            EditorApplication.playModeStateChanged += editor.OnPlayModeStateChanged;
        }

        private CancellationTokenSource session = new CancellationTokenSource();

        public bool IsExitingPlayMode => EditorApplication.isPlaying && !EditorApplication.isPlayingOrWillChangePlaymode;
        public CancellationToken PlayModeEnded => session.Token;

        private void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                using CancellationTokenSource ended = session;
                session = new CancellationTokenSource();
                ended.Cancel();
            }
        }

        public (IContentVersions versions, IContentProvider provider) CreateDirectContent()
        {
            DirectContent provider = new DirectContent();
            return (provider, provider);
        }

        public IInstallerContent CreateInstaller(EditorContent content) => new LatestBuildInstaller(content);
    }
}
