using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Blanketmen.Hypnos.Editor.Build
{
    /// <summary>The asset groups included in a content build. Build Profiles reference it as a component.</summary>
    [CreateAssetMenu(menuName = "Hypnos/Content Build Config")]
    public sealed class ContentBuildConfig : ScriptableObject
    {
        // Lazy references let a check inspect unloaded groups without keeping them loaded.
        [SerializeField] private List<LazyLoadReference<AssetGroupConfig>> groups = new List<LazyLoadReference<AssetGroupConfig>>();

        /// <summary>
        /// Groups in build order, as a copy. Assigned groups must be saved assets. An entry is null when it is unassigned
        /// or its asset no longer exists.
        /// </summary>
        public IReadOnlyList<AssetGroupConfig> Groups
        {
            get => groups.Select(group => group.asset).ToArray();
            set => groups = value.Select(group => new LazyLoadReference<AssetGroupConfig> { asset = group }).ToList();
        }

        internal IEnumerable<string> GroupGuids =>
            groups.Select(group => AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(group.entityId)));
    }
}
