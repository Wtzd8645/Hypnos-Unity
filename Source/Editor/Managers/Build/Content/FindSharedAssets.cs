using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Content;
using UnityEditor.Build.Pipeline;
using UnityEditor.Build.Pipeline.Injector;
using UnityEditor.Build.Pipeline.Interfaces;
using UnityEngine;

namespace Blanketmen.Hypnos.Editor.Build
{
    internal sealed class FindSharedAssets : IBuildTask
    {
        [InjectContext(ContextUsage.In)] private IDependencyData dependencies = null;
        [InjectContext(ContextUsage.In)] private IBundleBuildContent content = null;

        public int Version => 1;
        internal SortedDictionary<string, string> PathsByGuid { get; } = new SortedDictionary<string, string>(StringComparer.Ordinal);

        public ReturnCode Run()
        {
            HashSet<GUID> explicitAssets = new HashSet<GUID>(content.BundleLayout.Values.SelectMany(assets => assets));
            HashSet<GUID> seen = new HashSet<GUID>();
            foreach (List<GUID> bundle in content.BundleLayout.Values)
            {
                IEnumerable<GUID> references = bundle.SelectMany(References).Select(item => item.guid).Distinct();
                foreach (GUID guid in references)
                {
                    if (explicitAssets.Contains(guid) || seen.Add(guid))
                    {
                        continue;
                    }
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if ((path.StartsWith("Assets/", StringComparison.Ordinal) || path.StartsWith("Packages/", StringComparison.Ordinal)) &&
                        AssetDatabase.GetMainAssetTypeAtPath(path) != typeof(MonoScript) &&
                        !path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                    {
                        PathsByGuid[guid.ToString()] = path;
                    }
                }
            }
            return ReturnCode.Success;
        }

        private IEnumerable<ObjectIdentifier> References(GUID asset)
        {
            if (dependencies.AssetInfo.TryGetValue(asset, out AssetLoadInfo info))
            {
                return info.referencedObjects;
            }
            return dependencies.SceneInfo[asset].referencedObjects;
        }
    }
}
