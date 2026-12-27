using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;

namespace Blanketmen.Hypnos.Resource
{
    internal sealed class ContentManifest
    {
        internal const int FormatVersion = 1;
        private static readonly System.Text.Encoding TextEncoding = new UTF8Encoding(false, true);

        public static ResourceResult<ContentManifest> Read(byte[] bytes)
        {
            using BinaryReader reader = new BinaryReader(new MemoryStream(bytes, false), TextEncoding);
            try
            {
                if (reader.ReadInt32() != FormatVersion)
                {
                    return new ResourceResult<ContentManifest>(ResourceFailureReason.UnsupportedManifestFormat);
                }

                ContentManifest manifest = ReadBody(reader);
                if (bytes.SequenceEqual(manifest.bytes))
                {
                    return new ResourceResult<ContentManifest>(manifest);
                }
            }
            catch (Exception error) when (error is IOException || error is ArgumentException || error is FormatException)
            {
                // The only input is an in-memory payload. Invalid lengths, encoding and duplicate keys are damage.
                return new ResourceResult<ContentManifest>(ResourceFailureReason.FileDamaged);
            }
            return new ResourceResult<ContentManifest>(ResourceFailureReason.FileDamaged);
        }

        internal static bool IsValidAssetId(string id)
        {
            return id.IndexOf('/') > 0 && !id.EndsWith("/", StringComparison.Ordinal) &&
                !id.Contains("//") && !id.Contains('\\');
        }

        internal static bool IsScenePath(string path)
        {
            return (path.StartsWith("Assets/", StringComparison.Ordinal) || path.StartsWith("Packages/", StringComparison.Ordinal)) &&
                path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase) && !path.Contains('\\') &&
                !path.Split('/').Any(part => part.Length == 0 || part == "." || part == "..");
        }

        private static ContentManifest ReadBody(BinaryReader reader)
        {
            List<ContentFile> files = new List<ContentFile>();
            int fileCount = reader.ReadInt32();
            for (int i = 0; i < fileCount; i++)
            {
                string hash = reader.ReadString();
                long size = reader.ReadInt64();
                ContentFileKind kind = (ContentFileKind)reader.ReadByte();
                uint? crc = kind == ContentFileKind.Bundle ? reader.ReadUInt32() : null;
                files.Add(new ContentFile(hash, size, kind, crc, reader.ReadString(), ReadStrings(reader), ReadStrings(reader)));
            }
            List<ManifestEntry> entries = new List<ManifestEntry>();
            int entryCount = reader.ReadInt32();
            for (int i = 0; i < entryCount; i++)
            {
                entries.Add(new ManifestEntry(reader.ReadString(), (ContentKind)reader.ReadByte(),
                    reader.ReadString(), reader.ReadString()));
            }
            return new ContentManifest(files, entries);
        }

        private static List<string> ReadStrings(BinaryReader reader)
        {
            List<string> values = new List<string>();
            int count = reader.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                values.Add(reader.ReadString());
            }
            return values;
        }

        private static void WriteStrings(BinaryWriter writer, IReadOnlyList<string> values)
        {
            writer.Write(values.Count);
            foreach (string value in values)
            {
                writer.Write(value);
            }
        }

        private readonly Dictionary<string, IReadOnlyList<ContentFile>> filesByTag;
        private readonly byte[] bytes;

        public string VersionId { get; }
        public IReadOnlyDictionary<string, ContentFile> Files { get; }
        public IReadOnlyDictionary<string, ManifestEntry> Entries { get; }

        public ContentManifest(IEnumerable<ContentFile> files, IEnumerable<ManifestEntry> entries)
        {
            Files = new ReadOnlyDictionary<string, ContentFile>(files.ToDictionary(file => file.Hash, StringComparer.Ordinal));
            Entries = new ReadOnlyDictionary<string, ManifestEntry>(entries.ToDictionary(entry => entry.AssetId, StringComparer.Ordinal));
            Validate();
            filesByTag = Files.Values.SelectMany(file => file.Tags, (file, tag) => (file, tag))
                .GroupBy(pair => pair.tag, pair => pair.file, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => (IReadOnlyList<ContentFile>)Array.AsReadOnly(group.ToArray()),
                    StringComparer.Ordinal);
            bytes = Serialize();
            VersionId = ContentHash.Compute(bytes);
        }

        public IReadOnlyList<ContentFile> GetFilesByTag(string tag)
        {
            return filesByTag.TryGetValue(tag, out IReadOnlyList<ContentFile> files) ? files : Array.Empty<ContentFile>();
        }

        public byte[] Write() => (byte[])bytes.Clone();

        private void Validate()
        {
            foreach (ContentFile file in Files.Values)
            {
                bool isBundle = file.Kind == ContentFileKind.Bundle;
                if (!ContentHash.IsValid(file.Hash) || file.Size < 0 ||
                    (!isBundle && file.Kind != ContentFileKind.RawFile) ||
                    isBundle != file.Crc.HasValue || file.ProtectionId == null ||
                    (!isBundle && (file.ProtectionId.Length != 0 || file.Dependencies.Count != 0)) ||
                    file.Tags.Any(string.IsNullOrWhiteSpace))
                {
                    throw new ArgumentException($"Invalid file '{file.Hash}'.");
                }
                HashSet<string> dependencies = new HashSet<string>(file.Dependencies, StringComparer.Ordinal);
                foreach (string hash in file.Dependencies)
                {
                    if (!Files.TryGetValue(hash, out ContentFile dependency) || dependency.Kind != ContentFileKind.Bundle ||
                        hash == file.Hash || dependency.Dependencies.Any(id => id != file.Hash && !dependencies.Contains(id)))
                    {
                        throw new ArgumentException($"Invalid dependency '{hash}' of '{file.Hash}'.");
                    }
                }
            }

            foreach (ManifestEntry entry in Entries.Values)
            {
                bool isRaw = entry.Kind == ContentKind.RawFile;
                if (!IsValidAssetId(entry.AssetId) ||
                    (!isRaw && entry.Kind != ContentKind.Asset && entry.Kind != ContentKind.Scene) ||
                    !Files.TryGetValue(entry.FileHash, out ContentFile file) || isRaw != (file.Kind == ContentFileKind.RawFile) ||
                    entry.LoadName == null || (!isRaw && entry.LoadName.Length == 0) ||
                    (entry.Kind == ContentKind.Scene && !IsScenePath(entry.LoadName)))
                {
                    throw new ArgumentException($"Invalid entry '{entry.AssetId}' in '{entry.FileHash}'.");
                }
            }
        }

        private byte[] Serialize()
        {
            using MemoryStream stream = new MemoryStream();
            using BinaryWriter writer = new BinaryWriter(stream, TextEncoding);
            writer.Write(FormatVersion);
            writer.Write(Files.Count);
            foreach (ContentFile file in Files.Values.OrderBy(item => item.Hash, StringComparer.Ordinal))
            {
                writer.Write(file.Hash);
                writer.Write(file.Size);
                writer.Write((byte)file.Kind);
                if (file.Kind == ContentFileKind.Bundle)
                {
                    writer.Write(file.Crc.Value);
                }
                writer.Write(file.ProtectionId);
                WriteStrings(writer, file.Dependencies);
                WriteStrings(writer, file.Tags);
            }
            writer.Write(Entries.Count);
            foreach (ManifestEntry entry in Entries.Values.OrderBy(item => item.AssetId, StringComparer.Ordinal))
            {
                writer.Write(entry.AssetId);
                writer.Write((byte)entry.Kind);
                writer.Write(entry.FileHash);
                writer.Write(entry.LoadName);
            }
            return stream.ToArray();
        }
    }
}
