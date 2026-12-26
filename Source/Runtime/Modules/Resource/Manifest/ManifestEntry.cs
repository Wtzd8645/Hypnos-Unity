namespace Blanketmen.Hypnos.Resource
{
    public enum ContentKind : byte
    {
        Asset,
        Scene,
        RawFile
    }

    internal sealed class ManifestEntry
    {
        public string AssetId { get; }
        public ContentKind Kind { get; }
        public string FileHash { get; }
        public string LoadName { get; }

        public ManifestEntry(string assetId, ContentKind kind, string fileHash, string loadName = "")
        {
            AssetId = assetId;
            Kind = kind;
            FileHash = fileHash;
            LoadName = loadName;
        }
    }
}
