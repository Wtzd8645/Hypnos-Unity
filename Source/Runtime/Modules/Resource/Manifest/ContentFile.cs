using System;
using System.Collections.Generic;
using System.Linq;

namespace Blanketmen.Hypnos.Resource
{
    internal enum ContentFileKind : byte
    {
        Bundle,
        RawFile
    }

    internal sealed class ContentFile
    {
        private static IReadOnlyList<string> SortedSet(IEnumerable<string> values)
        {
            return Array.AsReadOnly((values ?? Array.Empty<string>()).Distinct(StringComparer.Ordinal)
                .OrderBy(value => value, StringComparer.Ordinal).ToArray());
        }

        public string Hash { get; }
        public long Size { get; }
        public ContentFileKind Kind { get; }
        public uint? Crc { get; }
        public string ProtectionId { get; }
        public IReadOnlyList<string> Dependencies { get; }
        public IReadOnlyList<string> Tags { get; }

        public ContentFile(string hash, long size, ContentFileKind kind, uint? crc = null,
            string protectionId = "", IEnumerable<string> dependencies = null, IEnumerable<string> tags = null)
        {
            Hash = hash;
            Size = size;
            Kind = kind;
            Crc = crc;
            ProtectionId = protectionId;
            Dependencies = SortedSet(dependencies);
            Tags = SortedSet(tags);
        }
    }
}
