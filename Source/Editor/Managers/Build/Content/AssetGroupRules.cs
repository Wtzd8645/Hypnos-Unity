using System;
using System.Collections.Generic;
using System.IO;
using Blanketmen.Hypnos.Resource;
using UnityEditor;
using UnityEngine;

namespace Blanketmen.Hypnos.Editor.Build
{
    internal static class AssetGroupRules
    {
        internal static ContentPlan Calculate(IEnumerable<string> groupGuids, string scope, BuildTarget target,
            bool shouldCheckFolderOverlap, Func<string, bool> isProtectionSupported)
        {
            ContentPlan plan = new ContentPlan();
            PlayerAssetRules playerAssets = new PlayerAssetRules(target);
            Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.Ordinal);
            List<(string path, string location)> folders = new List<(string, string)>();
            int index = 0;
            foreach (string guid in groupGuids)
            {
                string path = string.IsNullOrEmpty(guid) ? "" : AssetDatabase.GUIDToAssetPath(guid);
                string location = $"{scope} [{index++}] {guid} {path}".TrimEnd();
                if (string.IsNullOrEmpty(path) || AssetDatabase.GetMainAssetTypeAtPath(path) != typeof(AssetGroupConfig))
                {
                    plan.errors.Add(new ContentIssue(location, "Group settings asset is missing."));
                    continue;
                }
                bool wasLoaded = AssetDatabase.IsMainAssetAtPathLoaded(path);
                AssetGroupConfig group = AssetDatabase.LoadAssetAtPath<AssetGroupConfig>(path);
                if (group == null)
                {
                    plan.errors.Add(new ContentIssue(location, "Cannot load group settings."));
                    continue;
                }
                try
                {
                    string name = group.GroupName;
                    bool isValidName = !string.IsNullOrWhiteSpace(name) && !name.Contains('/') && !name.Contains('\\');
                    if (!isValidName)
                    {
                        plan.errors.Add(new ContentIssue(location, $"Invalid group name '{name}'. Use a nonblank name without path separators."));
                    }
                    if (name != null && !names.TryAdd(name, location))
                    {
                        plan.errors.Add(new ContentIssue(location, $"Duplicate group name '{name}' also used by {names[name]}."));
                    }
                    for (int i = 0; i < group.Tags?.Length; i++)
                    {
                        if (string.IsNullOrWhiteSpace(group.Tags[i]))
                        {
                            plan.errors.Add(new ContentIssue(location, $"Group '{name}' has a blank tag at index {i}."));
                        }
                    }
                    if (!string.IsNullOrEmpty(group.ProtectionId) && !isProtectionSupported(group.ProtectionId))
                    {
                        plan.errors.Add(new ContentIssue(location, $"No build protection provider for '{group.ProtectionId}'."));
                    }
                    string folder = group.FolderPath;
                    if (!AssetDatabase.IsValidFolder(folder) || !Directory.Exists(FileUtil.GetPhysicalPath(folder)))
                    {
                        plan.errors.Add(new ContentIssue(location, $"Missing group folder '{folder}'."));
                        continue;
                    }
                    if (shouldCheckFolderOverlap)
                    {
                        foreach ((string other, string owner) in folders)
                        {
                            if ((folder + "/").StartsWith(other + "/", StringComparison.Ordinal) ||
                                (other + "/").StartsWith(folder + "/", StringComparison.Ordinal))
                            {
                                plan.errors.Add(new ContentIssue(location, $"Folder '{folder}' overlaps '{other}' in {owner}."));
                            }
                        }
                        folders.Add((folder, location));
                    }
                    if (isValidName)
                    {
                        AddUnits(plan, group, folder, playerAssets);
                    }
                }
                finally
                {
                    if (!wasLoaded)
                    {
                        Resources.UnloadAsset(group);
                    }
                }
            }
            return plan;
        }

        private static void AddUnits(ContentPlan plan, AssetGroupConfig group, string folder, PlayerAssetRules playerAssets)
        {
            Dictionary<(string, ContentKind), BundlingUnit> units = new Dictionary<(string, ContentKind), BundlingUnit>();
            string[] guids = AssetDatabase.FindAssets(string.Empty, new[] { folder });
            string[] paths = Array.ConvertAll(guids, guid => AssetDatabase.GUIDToAssetPath(guid));
            Array.Sort(paths, guids, StringComparer.Ordinal);
            for (int i = 0; i < paths.Length; i++)
            {
                string path = paths[i];
                if (AssetDatabase.IsValidFolder(path))
                {
                    continue;
                }
                Type type = AssetDatabase.GetMainAssetTypeAtPath(path);
                if (type == typeof(AssetGroupConfig) || type == typeof(MonoScript) ||
                    Path.GetExtension(path).ToLowerInvariant() is ".cs" or ".dll" or ".asmdef" or ".asmref")
                {
                    continue;
                }
                // LightingDataAsset is generated input for scene serialization.
                if (group.Mode != BundlingMode.RawFile && type == typeof(LightingDataAsset))
                {
                    continue;
                }
                if (group.Mode != BundlingMode.RawFile && !playerAssets.CanLoad(new GUID(guids[i]), type))
                {
                    plan.warnings.Add(new ContentIssue(path, $"The player cannot load this file in group '{group.GroupName}'."));
                    continue;
                }
                string relative = path.Substring(folder.Length + 1);
                int slash = relative.IndexOf('/');
                string key = group.Mode switch
                {
                    BundlingMode.Together => "",
                    BundlingMode.BySubfolder => slash < 0 ? "" : relative.Substring(0, slash),
                    _ => relative
                };
                ContentKind kind = group.Mode == BundlingMode.RawFile ? ContentKind.RawFile :
                    type == typeof(SceneAsset) ? ContentKind.Scene : ContentKind.Asset;
                string assetId = group.GroupName + "/" + relative;
                if (!ContentManifest.IsValidAssetId(assetId) || (kind == ContentKind.Scene && !ContentManifest.IsScenePath(path)))
                {
                    plan.errors.Add(new ContentIssue(path, $"Invalid content path for '{assetId}'."));
                    continue;
                }
                if (!units.TryGetValue((key, kind), out BundlingUnit unit))
                {
                    unit = new BundlingUnit(group, key, kind);
                    units.Add((key, kind), unit);
                    plan.Units.Add(unit);
                }
                unit.Assets.Add(new PlannedAsset(assetId, path, unit));
            }
            if (units.Count == 0)
            {
                plan.warnings.Add(new ContentIssue(folder, $"Group '{group.GroupName}' has no content."));
            }
        }
    }
}
