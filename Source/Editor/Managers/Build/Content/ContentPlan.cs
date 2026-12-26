using System;
using System.Collections.Generic;
using System.Linq;
using Blanketmen.Hypnos.Resource;

namespace Blanketmen.Hypnos.Editor.Build
{
    public sealed class PlannedAsset
    {
        public string AssetId { get; }
        public string Path { get; }
        public ContentKind Kind { get; }
        public bool IsBuiltIn { get; }
        public IReadOnlyList<string> Tags { get; }
        internal string LoadName => Kind == ContentKind.Scene ? Path : AssetId;

        internal PlannedAsset(string assetId, string path, BundlingUnit unit)
        {
            AssetId = assetId;
            Path = path;
            Kind = unit.Kind;
            IsBuiltIn = unit.IsBuiltIn;
            Tags = unit.Tags;
        }
    }

    internal sealed class BundlingUnit
    {
        public string GroupName { get; }
        public string Key { get; }
        public ContentKind Kind { get; }
        public bool IsBuiltIn { get; }
        public string ProtectionId { get; }
        public IReadOnlyList<string> Tags { get; }
        public List<PlannedAsset> Assets { get; } = new List<PlannedAsset>();

        public BundlingUnit(AssetGroupSettings group, string key, ContentKind kind)
        {
            GroupName = group.GroupName;
            Key = key;
            Kind = kind;
            IsBuiltIn = group.IsBuiltIn;
            ProtectionId = group.ProtectionId ?? "";
            Tags = Array.AsReadOnly(group.Tags?.ToArray() ?? Array.Empty<string>());
        }
    }

    public sealed class ContentPlan
    {
        internal readonly List<ContentIssue> errors = new List<ContentIssue>();
        internal readonly List<ContentIssue> warnings = new List<ContentIssue>();
        private IReadOnlyList<PlannedAsset> assets;

        public IReadOnlyList<PlannedAsset> Assets => assets ??= Array.AsReadOnly(Units.SelectMany(unit => unit.Assets).ToArray());
        public IReadOnlyList<ContentIssue> Errors => errors;
        public IReadOnlyList<ContentIssue> Warnings => warnings;
        internal List<BundlingUnit> Units { get; } = new List<BundlingUnit>();
    }
}
