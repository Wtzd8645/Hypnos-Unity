using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Content;
using UnityEditor.Compilation;
using UnityEngine;

namespace Blanketmen.Hypnos.Editor.Build
{
    internal sealed class PlayerAssetRules
    {
        [Serializable]
        private sealed class AssemblyDefinition
        {
            public string[] includePlatforms = Array.Empty<string>();
            public string[] excludePlatforms = Array.Empty<string>();
        }

        private readonly BuildTarget target;
        private readonly Dictionary<string, bool> supportedAssemblies = new Dictionary<string, bool>(StringComparer.Ordinal);
        private string platform;

        internal PlayerAssetRules(BuildTarget target)
        {
            this.target = target;
        }

        internal bool CanLoad(GUID guid, Type mainType)
        {
            if (mainType == typeof(SceneAsset))
            {
                return true;
            }
            if (mainType == null)
            {
                return false;
            }

            // Unity reports editor types even for player objects such as controllers.
            // An unrelated serializable subasset does not make the main asset loadable.
            foreach (ObjectIdentifier id in ContentBuildInterface.GetPlayerObjectIdentifiersInAsset(guid, target))
            {
                if (ContentBuildInterface.GetTypeForObject(id) == mainType)
                {
                    return target == BuildTarget.NoTarget || !typeof(ScriptableObject).IsAssignableFrom(mainType) ||
                        SupportsTarget(mainType.Assembly.GetName().Name);
                }
            }
            return false;
        }

        private bool SupportsTarget(string assembly)
        {
            if (supportedAssemblies.TryGetValue(assembly, out bool supported))
            {
                return supported;
            }

            // Unity can return a script object for a target excluded by its assembly definition.
            string path = CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(assembly);
            supported = string.IsNullOrEmpty(path) || IncludesPlatform(path);
            supportedAssemblies.Add(assembly, supported);
            return supported;
        }

        private bool IncludesPlatform(string path)
        {
            platform ??= CompilationPipeline.GetAssemblyDefinitionPlatforms()
                .First(item => item.BuildTarget == target && !item.Name.EndsWith("Server", StringComparison.Ordinal)).Name;
            string json = File.ReadAllText(FileUtil.GetPhysicalPath(path));
            AssemblyDefinition definition = JsonUtility.FromJson<AssemblyDefinition>(json);
            return (definition.includePlatforms == null || definition.includePlatforms.Length == 0 ||
                    definition.includePlatforms.Contains(platform, StringComparer.OrdinalIgnoreCase)) &&
                !(definition.excludePlatforms?.Contains(platform, StringComparer.OrdinalIgnoreCase) ?? false);
        }
    }
}
