using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Blanketmen.Hypnos.Resource;
using UnityEditor;

namespace Blanketmen.Hypnos.Editor.Build
{
    public sealed class ContentBuilder
    {
        internal const string ReleaseDirectoryName = "Releases";

        private readonly string releases;

        private readonly Dictionary<string, IBundleBuildProtection> providers = new Dictionary<string, IBundleBuildProtection>(StringComparer.Ordinal);
        private readonly List<ContentIssue> discoveryErrors = new List<ContentIssue>();

        public ContentBuilder(string releases = ReleaseDirectoryName, IEnumerable<IBundleBuildProtection> protections = null)
        {
            this.releases = Path.GetFullPath(releases);
            if (protections == null)
            {
                DiscoverProtections();
                return;
            }
            foreach (IBundleBuildProtection provider in protections)
            {
                if (!TryRegister(provider, out string error))
                {
                    throw new ArgumentException(error, nameof(protections));
                }
            }
        }

        private void DiscoverProtections()
        {
            foreach (Type type in TypeCache.GetTypesDerivedFrom<IBundleBuildProtection>()
                .OrderBy(type => type.FullName, StringComparer.Ordinal))
            {
                if (type.IsAbstract || type.ContainsGenericParameters ||
                    (!type.IsValueType && type.GetConstructor(Type.EmptyTypes) == null))
                {
                    continue;
                }
                try
                {
                    IBundleBuildProtection provider = (IBundleBuildProtection)Activator.CreateInstance(type);
                    if (!TryRegister(provider, out string error))
                    {
                        discoveryErrors.Add(new ContentIssue(type.FullName, error));
                    }
                }
                catch (Exception error)
                {
                    discoveryErrors.Add(new ContentIssue(type.FullName, $"Cannot initialize protection provider: {error.GetBaseException().Message}"));
                }
            }
        }

        private bool TryRegister(IBundleBuildProtection provider, out string error)
        {
            string id = provider?.Id;
            if (string.IsNullOrWhiteSpace(id))
            {
                error = "A protection provider must have a nonblank ID.";
                return false;
            }
            if (!providers.TryAdd(id, provider))
            {
                error = $"Duplicate protection ID '{id}' already registered by '{providers[id].GetType().FullName}'.";
                return false;
            }
            error = null;
            return true;
        }

        /// <summary>Plans a build without writing files or changing assets.</summary>
        public ContentPlan Check(ContentBuildConfig config, BuildTarget target)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }
            ContentPlan plan = AssetGroupRules.Calculate(config.GroupGuids, config.name, target,
                shouldCheckFolderOverlap: true, isProtectionSupported: providers.ContainsKey);
            plan.errors.AddRange(discoveryErrors);
            return plan;
        }

        /// <summary>
        /// Builds and publishes content to the output directory for the Build Profile name. The caller ensures
        /// that no other Build Profile uses the same name.
        /// </summary>
        public ContentBuildResult Build(ContentBuildConfig config, string profileName, BuildTarget target)
        {
            ContentPlan plan = Check(config, target);
            if (plan.Errors.Count != 0)
            {
                return new ContentBuildResult(plan);
            }

            string outputPath = GetOutputPath(profileName);
            ContentBuildResult result = BuildOutput(plan, outputPath, target);
            if (result.IsSuccess)
            {
                try
                {
                    ContentBuildReport.Write(outputPath, profileName, target, result);
                }
                catch (Exception error)
                {
                    plan.warnings.Add(new ContentIssue(outputPath, $"Content was published, but the report could not be saved: {error}"));
                }
            }
            return result;
        }

        private ContentBuildResult BuildOutput(ContentPlan plan, string outputPath, BuildTarget target)
        {
            string staging = Path.Combine(outputPath, ".build-" + Guid.NewGuid().ToString("N"));
            try
            {
                ContentOutput output = new ContentOutput(staging);
                new BundleCompiler(plan).Build(target, staging, output, providers);
                foreach (BundlingUnit unit in plan.Units.Where(unit => unit.Kind == ContentKind.RawFile))
                {
                    output.AddRawFile(unit);
                }
                return output.Publish(plan, outputPath, target);
            }
            catch (Exception error)
            {
                plan.errors.Add(new ContentIssue(outputPath, error.ToString()));
                return new ContentBuildResult(plan);
            }
            finally
            {
                try
                {
                    if (Directory.Exists(staging))
                    {
                        Directory.Delete(staging, true);
                    }
                }
                catch (Exception error)
                {
                    plan.warnings.Add(new ContentIssue(staging, error.ToString()));
                }
            }
        }

        internal string GetOutputPath(string profileName)
        {
            // Relative segments are valid file name characters but would leave the output directory.
            if (string.IsNullOrWhiteSpace(profileName) || profileName is "." or ".." ||
                profileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || profileName.Contains('\\'))
            {
                throw new ArgumentException($"Invalid Build Profile name '{profileName}'.", nameof(profileName));
            }
            return Path.Combine(releases, profileName);
        }

        /// <summary>
        /// Creates a new directory with Hypnos streaming assets and a sibling link.xml from the latest successful
        /// build for the Build Profile name and target.
        /// </summary>
        public bool TryPrepareInstaller(string profileName, BuildTarget target, string destination, out string error)
        {
            string outputPath = GetOutputPath(profileName);
            destination = Path.GetFullPath(destination);
            string staging = destination + "." + Guid.NewGuid().ToString("N");
            try
            {
                InstallerBuild.Prepare(outputPath, target, staging);
                Directory.Move(staging, destination);
                error = null;
                return true;
            }
            catch (Exception failure)
            {
                error = $"Cannot prepare installer for '{outputPath}': {failure}";
                try
                {
                    if (Directory.Exists(staging))
                    {
                        Directory.Delete(staging, true);
                    }
                }
                catch (Exception cleanup)
                {
                    error += Environment.NewLine + cleanup;
                }
                return false;
            }
        }
    }
}
