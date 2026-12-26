using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Blanketmen.Hypnos.Resource;
using UnityEditor;
using UnityEditor.Build.Pipeline;
using UnityEditor.Build.Pipeline.Interfaces;
using UnityEditor.Build.Pipeline.Tasks;
using UnityEngine;
using UnityEngine.Build.Pipeline;

namespace Blanketmen.Hypnos.Editor.Build
{
    internal sealed class BundleCompiler
    {
        private static string BundleName(BundlingUnit unit)
        {
            string identity = unit.GroupName + "/" + unit.Key;
            return (unit.Kind == ContentKind.Scene ? "scene_" : "assets_") +
                ContentHash.Compute(System.Text.Encoding.UTF8.GetBytes(identity));
        }

        private static IBundleBuildResults Compile(BundleBuildParameters parameters, List<AssetBundleBuild> builds, IList<IBuildTask> tasks)
        {
            tasks.Insert(tasks.IndexOf(tasks.OfType<CalculateSceneDependencyData>().Single()) + 1, new SetBundleShaderUsage());
            ReturnCode code = ContentPipeline.BuildAssetBundles(parameters, new BundleBuildContent(builds),
                out IBundleBuildResults results, tasks);
            if (code < ReturnCode.Success)
            {
                throw new InvalidOperationException($"Bundle build for {parameters.Target} failed ({code}).");
            }
            return results;
        }

        private static IEnumerable<string> Dependencies(string name, Dictionary<string, BundleDetails> bundles)
        {
            HashSet<string> visited = new HashSet<string> { name };
            Stack<string> pending = new Stack<string>(bundles[name].Dependencies);
            while (pending.Count != 0)
            {
                string dependency = pending.Pop();
                if (visited.Add(dependency))
                {
                    yield return dependency;
                    foreach (string next in bundles[dependency].Dependencies)
                    {
                        pending.Push(next);
                    }
                }
            }
        }

        private readonly Dictionary<string, BundlingUnit> units;

        internal BundleCompiler(ContentPlan plan)
        {
            units = plan.Units.Where(unit => unit.Kind != ContentKind.RawFile).ToDictionary(BundleName);
        }

        internal void Build(BuildTarget platform, string staging, ContentOutput output,
            IReadOnlyDictionary<string, IBundleBuildProtection> providers)
        {
            if (units.Count == 0)
            {
                return;
            }
            string directory = Directory.CreateDirectory(Path.Combine(staging, "bundles")).FullName;
            BundleBuildParameters parameters = new BundleBuildParameters(platform, BuildPipeline.GetBuildTargetGroup(platform), directory)
            {
                UseCache = true,
                BundleCompression = BuildCompression.LZ4,
                WriteLinkXML = true
            };
            List<AssetBundleBuild> builds = units.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => new AssetBundleBuild
                {
                    assetBundleName = pair.Key,
                    assetNames = pair.Value.Assets.Select(asset => asset.Path).ToArray(),
                    addressableNames = pair.Value.Assets.Select(asset => asset.LoadName).ToArray()
                }).ToList();
            FindSharedAssets shared = new FindSharedAssets();
            if (builds.Count > 1)
            {
                List<IBuildTask> analysis = DefaultBuildTasks.Create(DefaultBuildTasks.Preset.AssetBundleCompatible)
                    .TakeWhile(task => !(task is PostDependencyCallback))
                    .Where(task => !(task is PostScriptsCallback)).ToList();
                analysis.Add(shared);
                Compile(parameters, builds, analysis);
            }

            // Explicit assets retain outbound bundle references when SBP generates the final layout.
            foreach (KeyValuePair<string, string> asset in shared.PathsByGuid)
            {
                builds.Add(new AssetBundleBuild
                {
                    assetBundleName = asset.Key,
                    assetNames = new[] { asset.Value },
                    addressableNames = new[] { asset.Key }
                });
            }

            IList<IBuildTask> tasks = DefaultBuildTasks.Create(DefaultBuildTasks.Preset.AssetBundleCompatible);
            int index = tasks.IndexOf(tasks.OfType<PostDependencyCallback>().Single());
            tasks.Insert(index, new AssignBuiltInObjects());
            tasks.Insert(index + 1, new CreateMonoScriptBundle("unity_scripts"));
            tasks.Insert(tasks.IndexOf(tasks.OfType<GenerateBundlePacking>().Single()) + 1, new UpdateBundleObjectLayout());
            IBundleBuildResults results = Compile(parameters, builds, tasks);
            Publish(results.BundleInfos, shared, staging, output, providers);
        }

        private void Publish(Dictionary<string, BundleDetails> bundles, FindSharedAssets shared, string staging,
            ContentOutput output, IReadOnlyDictionary<string, IBundleBuildProtection> providers)
        {
            Dictionary<string, string> paths = new Dictionary<string, string>();
            foreach (KeyValuePair<string, BundleDetails> pair in bundles)
            {
                string path = pair.Value.FileName;
                if (units.TryGetValue(pair.Key, out BundlingUnit unit) && unit.ProtectionId.Length != 0)
                {
                    string destination = Path.Combine(staging, pair.Key);
                    using FileStream input = File.OpenRead(path);
                    using FileStream protectedFile = File.Create(destination);
                    providers[unit.ProtectionId].Protect(input, protectedFile);
                    path = destination;
                }
                paths.Add(pair.Key, path);
            }

            Dictionary<string, string> hashes = paths.ToDictionary(pair => pair.Key, pair => ContentOutput.HashFile(pair.Value));
            ILookup<string, string> users = bundles.SelectMany(user => user.Value.Dependencies,
                (user, dependency) => (dependency, hash: hashes[user.Key])).ToLookup(pair => pair.dependency, pair => pair.hash);
            foreach (KeyValuePair<string, BundleDetails> pair in bundles)
            {
                units.TryGetValue(pair.Key, out BundlingUnit unit);
                string path = paths[pair.Key];
                ContentFile file = new ContentFile(hashes[pair.Key], new FileInfo(path).Length, ContentFileKind.Bundle,
                    pair.Value.Crc, unit?.ProtectionId ?? "", Dependencies(pair.Key, bundles).Select(name => hashes[name]), unit?.Tags);
                output.AddBundle(file, path, unit);
                if (unit == null)
                {
                    string assetPath = shared.PathsByGuid.TryGetValue(pair.Key, out string asset) ? asset : pair.Key;
                    output.SharedBundles.Add(new SharedBundle(file.Hash, assetPath, users[pair.Key]));
                }
            }
        }
    }
}
