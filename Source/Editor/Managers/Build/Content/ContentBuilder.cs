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
        private readonly string releases;

        private readonly Dictionary<string, IBundleBuildProtection> providers = new Dictionary<string, IBundleBuildProtection>(StringComparer.Ordinal);
        private readonly List<ContentIssue> discoveryErrors = new List<ContentIssue>();

        public ContentBuilder(string releases = EditionConfig.ReleaseDirectoryName, IEnumerable<IBundleBuildProtection> protections = null)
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

        public ContentPlan Check(EditionConfig edition)
        {
            ContentPlan plan = AssetGroupRules.Calculate(edition.groupGuids, edition.name, edition.platform,
                shouldCheckFolderOverlap: true, isProtectionSupported: providers.ContainsKey);
            plan.errors.AddRange(discoveryErrors);
            return plan;
        }

        public ContentBuildResult Build(EditionConfig edition)
        {
            ContentPlan plan = Check(edition);
            if (plan.Errors.Count != 0)
            {
                return new ContentBuildResult(plan);
            }

            string editionPath = GetEditionPath(edition);
            string staging = Path.Combine(editionPath, ".build-" + Guid.NewGuid().ToString("N"));
            try
            {
                ContentOutput output = new ContentOutput(staging);
                new BundleCompiler(plan).Build(edition.platform, staging, output, providers);
                foreach (BundlingUnit unit in plan.Units.Where(unit => unit.Kind == ContentKind.RawFile))
                {
                    output.AddRawFile(unit);
                }
                return output.Publish(plan, editionPath, edition.platform);
            }
            catch (Exception error)
            {
                plan.errors.Add(new ContentIssue(editionPath, error.ToString()));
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

        internal string GetEditionPath(EditionConfig edition)
        {
            if (string.IsNullOrWhiteSpace(edition.name) || edition.name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                edition.name.Contains('\\'))
            {
                throw new ArgumentException($"Invalid edition name '{edition.name}'.", nameof(edition));
            }
            return edition.GetDirectoryPath(releases);
        }

        /// <summary>Creates a new directory with Hypnos streaming assets and a sibling link.xml.</summary>
        public bool TryPrepareInstaller(EditionConfig edition, string destination, out string error)
        {
            string editionPath = GetEditionPath(edition);
            destination = Path.GetFullPath(destination);
            string staging = destination + "." + Guid.NewGuid().ToString("N");
            try
            {
                InstallerBuild.Prepare(editionPath, edition.platform, staging);
                Directory.Move(staging, destination);
                error = null;
                return true;
            }
            catch (Exception failure)
            {
                error = $"Cannot prepare installer for '{editionPath}': {failure}";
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
