using System.Collections.Generic;
using System.IO;
using UnityEditor;

namespace Blanketmen.Hypnos.Editor.Build
{
    /// <summary>The readable report of the latest successful build, stored in its output directory.</summary>
    internal static class ContentBuildReport
    {
        private const string FileName = "content-build-report.txt";

        private static IEnumerable<string> GetLines(string profileName, BuildTarget target, ContentBuildResult result)
        {
            yield return $"{profileName} · {target}";
            yield return $"Version: {result.VersionId}";
            yield return result.DirectoryPath;
            foreach (ContentIssue issue in result.Warnings)
            {
                yield return $"Warning: {issue}";
            }
            yield return $"Shared bundles ({result.SharedBundles.Count})";
            foreach (SharedBundle bundle in result.SharedBundles)
            {
                yield return $"{bundle.AssetPath} · {bundle.Hash}";
                foreach (string user in bundle.UserHashes)
                {
                    yield return $"    Used by {user}";
                }
            }
            yield return $"Published files ({result.AssetIdsByFile.Count})";
            foreach (KeyValuePair<string, string[]> file in result.AssetIdsByFile)
            {
                yield return file.Key;
                foreach (string id in file.Value)
                {
                    yield return $"    {id}";
                }
            }
        }

        internal static void Write(string outputPath, string profileName, BuildTarget target, ContentBuildResult result) =>
            File.WriteAllLines(Path.Combine(outputPath, FileName), GetLines(profileName, target, result));

        /// <summary>Returns null when no report exists.</summary>
        internal static string[] Read(string outputPath)
        {
            string path = Path.Combine(outputPath, FileName);
            return File.Exists(path) ? File.ReadAllLines(path) : null;
        }
    }
}
