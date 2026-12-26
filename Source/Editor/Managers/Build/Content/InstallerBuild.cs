using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Blanketmen.Hypnos.Resource;
using UnityEditor;

namespace Blanketmen.Hypnos.Editor.Build
{
    internal static class InstallerBuild
    {
        internal const string Latest = "latest.content";
        internal const string LinkFile = "link.xml";
        internal const string Releases = "AssetBundles";

        // The same manifest can be packaged with different built-in groups. Commit both
        // the selection and the matching linker input in a single replaceable record.
        internal static void WriteRecord(string staging, BuildTarget target, ContentManifest manifest, ContentPlan plan)
        {
            IEnumerable<string> selected = plan.Assets.Where(asset => asset.IsBuiltIn)
                .Select(asset => manifest.Entries[asset.AssetId].FileHash).Distinct();
            IEnumerable<string> hashes = selected.SelectMany(hash => manifest.Files[hash].Dependencies.Append(hash));
            string link = manifest.Files.Values.Any(file => file.Kind == ContentFileKind.Bundle)
                ? File.ReadAllText(Path.Combine(staging, "bundles", LinkFile))
                : "<linker />";
            string body = string.Join("\n", target.ToString(), manifest.VersionId,
                Convert.ToBase64String(InstallerLayout.WriteFileList(hashes)), link);
            string checksum = ContentHash.Compute(System.Text.Encoding.UTF8.GetBytes(body));
            File.WriteAllText(Path.Combine(staging, Latest), checksum + "\n" + body);
        }

        internal static (byte[] manifest, byte[] fileList, string release, string link) Read(string editionPath, BuildTarget target)
        {
            string record = File.ReadAllText(Path.Combine(editionPath, Latest));
            string[] fields = record.Split(new[] { '\n' }, 5);
            if (fields.Length != 5 || !ContentHash.IsValid(fields[2]) || fields[1] != target.ToString() ||
                ContentHash.Compute(System.Text.Encoding.UTF8.GetBytes(record.Substring(record.IndexOf('\n') + 1))) != fields[0])
            {
                throw new InvalidDataException($"Missing or damaged content record for {target} at '{editionPath}'.");
            }
            string version = fields[2];
            string release = Path.Combine(editionPath, Releases, version);
            byte[] bytes = File.ReadAllBytes(Path.Combine(release, version));
            ResourceResult<ContentManifest> result = ContentManifest.Read(bytes);
            if (!result.IsSuccess || result.Value.VersionId != version)
            {
                throw new InvalidDataException($"Invalid manifest '{version}' at '{release}'.");
            }
            byte[] list = Convert.FromBase64String(fields[3]);
            foreach (string hash in InstallerLayout.ReadFileList(list))
            {
                if (!result.Value.Files.ContainsKey(hash))
                {
                    throw new InvalidDataException($"Unknown file '{hash}' in installer for '{version}'.");
                }
            }
            return (bytes, list, release, fields[4]);
        }

        internal static void Prepare(string editionPath, BuildTarget target, string destination)
        {
            (byte[] bytes, byte[] list, string release, string link) = Read(editionPath, target);
            string directory = Directory.CreateDirectory(Path.Combine(destination, InstallerLayout.DirectoryName)).FullName;
            foreach (string hash in InstallerLayout.ReadFileList(list))
            {
                string path = Path.Combine(directory, InstallerLayout.FileName(hash));
                File.Copy(Path.Combine(release, hash), path);
                if (ContentOutput.HashFile(path) != hash)
                {
                    throw new InvalidDataException($"Damaged file '{hash}' in '{release}'.");
                }
            }
            File.WriteAllBytes(Path.Combine(directory, InstallerLayout.ManifestName), bytes);
            File.WriteAllBytes(Path.Combine(directory, InstallerLayout.FileListName), list);
            File.WriteAllText(Path.Combine(destination, LinkFile), link);
        }
    }
}
