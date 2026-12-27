using System;
using System.IO;
using Blanketmen.Hypnos.Resource;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.UnityLinker;

namespace Blanketmen.Hypnos.Editor.Build
{
    /// <summary>Builds the content of the active Build Profile and adds the built-in content to each player build.</summary>
    internal sealed class ContentPlayerProcessor : BuildPlayerProcessor, IUnityLinkerProcessor
    {
        private const string StagingRoot = "Library/Hypnos";

        // Unity uses separate processor instances for the callbacks of a player build.
        private static string activeDirectory;

        private static void DeleteStaging()
        {
            activeDirectory = null;
            if (!Directory.Exists(StagingRoot))
            {
                return;
            }
            foreach (string directory in Directory.GetDirectories(StagingRoot))
            {
                try
                {
                    Directory.Delete(directory, true);
                }
                catch (Exception error)
                {
                    LogWarning($"Failed to remove '{directory}': {error}");
                }
            }
        }

        private static void BuildContent(ContentBuilder builder, BuildProfileContent content, BuildTarget target)
        {
            ContentBuildResult result;
            try
            {
                result = builder.Build(content.Config, content.ProfileName, target);
            }
            catch (ArgumentException error)
            {
                throw new BuildFailedException(error.Message);
            }
            foreach (ContentIssue warning in result.Warnings)
            {
                LogWarning(warning.ToString());
            }
            if (!result.IsSuccess)
            {
                // The Console lists only the first line of an exception message.
                throw new BuildFailedException($"Content build for '{content.ProfileName}' failed. " +
                    string.Join("\n", result.Errors));
            }
        }

        private static void LogWarning(string message) =>
            Logging.Record(LogLevel.Warning, Logging.HypnosCategory, nameof(ContentPlayerProcessor), message);

        public override int callbackOrder => 0;

        public override void PrepareForBuild(BuildPlayerContext context)
        {
            DeleteStaging();
            BuildProfileContent content = BuildProfileContent.ResolveActive();
            if (!content.HasConfig)
            {
                return;
            }
            if (content.Error != null)
            {
                throw new BuildFailedException(content.Error);
            }

            BuildTarget target = context.BuildPlayerOptions.target;
            ContentBuilder builder = new ContentBuilder();
            BuildContent(builder, content, target);

            string staging = Path.GetFullPath(Path.Combine(StagingRoot, Guid.NewGuid().ToString("N")));
            if (!builder.TryPrepareInstaller(content.ProfileName, target, staging, out string error))
            {
                throw new BuildFailedException(error);
            }
            // Player builds block the editor loop, so this runs only after the build ends, however it ends.
            EditorApplication.delayCall += DeleteStaging;
            context.AddAdditionalPathToStreamingAssets(Path.Combine(staging, InstallerLayout.DirectoryName),
                InstallerLayout.DirectoryName);
            activeDirectory = staging;
        }

        public string GenerateAdditionalLinkXmlFile(BuildReport report, UnityLinkerBuildPipelineData data)
        {
            return activeDirectory == null ? null : Path.Combine(activeDirectory, InstallerBuild.LinkFile);
        }
    }
}
