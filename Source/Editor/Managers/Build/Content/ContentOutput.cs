using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Blanketmen.Hypnos.Resource;

namespace Blanketmen.Hypnos.Editor.Build
{
    internal sealed class ContentOutput
    {
        internal static string HashFile(string path)
        {
            using FileStream stream = File.OpenRead(path);
            return ContentHash.Compute(stream);
        }

        private readonly string directory;
        private readonly List<ManifestEntry> entries = new List<ManifestEntry>();
        private readonly Dictionary<string, ContentFile> files = new Dictionary<string, ContentFile>(StringComparer.Ordinal);

        internal List<SharedBundle> SharedBundles { get; } = new List<SharedBundle>();

        internal ContentOutput(string staging)
        {
            directory = Directory.CreateDirectory(Path.Combine(staging, "publish")).FullName;
        }

        internal void AddBundle(ContentFile file, string path, BundlingUnit unit)
        {
            File.Move(path, Path.Combine(directory, file.Hash));
            files.Add(file.Hash, file);
            if (unit != null)
            {
                foreach (PlannedAsset asset in unit.Assets)
                {
                    entries.Add(new ManifestEntry(asset.AssetId, unit.Kind, file.Hash, asset.LoadName));
                }
            }
        }

        internal void AddRawFile(BundlingUnit unit)
        {
            PlannedAsset asset = unit.Assets.Single();
            string copy = Path.Combine(directory, "raw");
            using (FileStream source = File.OpenRead(UnityEditor.FileUtil.GetPhysicalPath(asset.Path)))
            using (FileStream destination = File.Create(copy))
            {
                source.CopyTo(destination);
            }
            string hash = HashFile(copy);
            IEnumerable<string> tags = unit.Tags;
            if (files.TryGetValue(hash, out ContentFile existing))
            {
                if (existing.Kind != ContentFileKind.RawFile)
                {
                    throw new InvalidDataException($"Raw file '{asset.Path}' is identical to a published bundle.");
                }
                tags = existing.Tags.Concat(tags);
                File.Delete(copy);
            }
            else
            {
                File.Move(copy, Path.Combine(directory, hash));
            }
            files[hash] = new ContentFile(hash, new FileInfo(Path.Combine(directory, hash)).Length,
                ContentFileKind.RawFile, tags: tags);
            entries.Add(new ManifestEntry(asset.AssetId, ContentKind.RawFile, hash));
        }

        internal ContentBuildResult Publish(ContentPlan plan, string editionPath, UnityEditor.BuildTarget target)
        {
            ContentManifest manifest = new ContentManifest(files.Values, entries);
            File.WriteAllBytes(Path.Combine(directory, manifest.VersionId), manifest.Write());
            string staging = Path.GetDirectoryName(directory);
            InstallerBuild.WriteRecord(staging, target, manifest, plan);
            string parent = Directory.CreateDirectory(Path.Combine(editionPath, InstallerBuild.Releases)).FullName;
            string destination = Path.Combine(parent, manifest.VersionId);
            ContentBuildResult result = new ContentBuildResult(plan, manifest, destination, SharedBundles);
            bool isNew = !Directory.Exists(destination);
            if (isNew)
            {
                Directory.Move(directory, destination);
            }
            else
            {
                foreach (string hash in files.Keys.Append(manifest.VersionId))
                {
                    if (HashFile(Path.Combine(destination, hash)) != hash)
                    {
                        throw new InvalidDataException($"Existing release '{destination}' has a damaged file '{hash}'.");
                    }
                }
            }
            string record = Path.Combine(staging, InstallerBuild.Latest);
            string latest = Path.Combine(editionPath, InstallerBuild.Latest);
            try
            {
                StorageFiles.ReplaceOrMove(record, latest);
            }
            catch (Exception failure) when (isNew)
            {
                try
                {
                    Directory.Move(destination, directory);
                }
                catch (Exception rollback)
                {
                    throw new AggregateException(failure, rollback);
                }
                throw;
            }
            return result;
        }
    }
}
