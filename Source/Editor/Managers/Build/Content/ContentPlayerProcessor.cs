using System;
using System.IO;
using Blanketmen.Hypnos.Resource;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.UnityLinker;

namespace Blanketmen.Hypnos.Editor.Build
{
    internal sealed class ContentPlayerProcessor : BuildPlayerProcessor, IUnityLinkerProcessor
    {
        private static string activeDirectory;

        internal static bool Build(EditionConfig edition, BuildPlayerOptions options)
        {
            if (activeDirectory != null)
            {
                throw new InvalidOperationException("A content player build is already active.");
            }
            string staging = Path.GetFullPath(Path.Combine("Library", "Hypnos", Guid.NewGuid().ToString("N")));
            if (!new ContentBuilder().TryPrepareInstaller(edition, staging, out string error))
            {
                Logging.Record(LogLevel.Error, Logging.HypnosCategory, nameof(ContentPlayerProcessor), error);
                return false;
            }
            activeDirectory = staging;
            try
            {
                BuildReport report = BuildPipeline.BuildPlayer(options);
                return report != null && report.summary.result == BuildResult.Succeeded;
            }
            finally
            {
                activeDirectory = null;
                try
                {
                    Directory.Delete(staging, true);
                }
                catch (Exception errorDuringCleanup)
                {
                    Logging.Record(LogLevel.Warning, Logging.HypnosCategory, nameof(ContentPlayerProcessor), $"Failed to remove '{staging}': {errorDuringCleanup}");
                }
            }
        }

        public override int callbackOrder => 0;

        public override void PrepareForBuild(BuildPlayerContext context)
        {
            if (activeDirectory != null)
            {
                context.AddAdditionalPathToStreamingAssets(Path.Combine(activeDirectory, InstallerLayout.DirectoryName),
                    InstallerLayout.DirectoryName);
            }
        }

        public string GenerateAdditionalLinkXmlFile(BuildReport report, UnityLinkerBuildPipelineData data)
        {
            return activeDirectory == null ? null : Path.Combine(activeDirectory, InstallerBuild.LinkFile);
        }
    }
}
