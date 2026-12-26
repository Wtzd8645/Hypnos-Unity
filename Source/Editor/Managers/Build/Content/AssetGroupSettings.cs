using System;
using UnityEditor;
using UnityEngine;

namespace Blanketmen.Hypnos.Editor.Build
{
    public enum BundlingMode
    {
        Together,
        BySubfolder,
        PerFile,
        RawFile
    }

    [CreateAssetMenu(menuName = "Hypnos/Asset Group")]
    public sealed class AssetGroupSettings : ScriptableObject
    {
        [SerializeField] private LazyLoadReference<DefaultAsset> folder;

        [field: SerializeField] public string GroupName { get; set; }
        [field: SerializeField] public BundlingMode Mode { get; set; }
        [field: SerializeField] public string[] Tags { get; set; } = Array.Empty<string>();
        [field: SerializeField] public bool IsBuiltIn { get; set; }
        [field: SerializeField] public string ProtectionId { get; set; } = "";

        public DefaultAsset Folder
        {
            get => folder.asset;
            set => folder.asset = value;
        }

#if UNITY_6000_3_OR_NEWER
        internal string FolderPath => AssetDatabase.GetAssetPath(folder.entityId);
#else
        internal string FolderPath => AssetDatabase.GetAssetPath(folder.instanceID);
#endif
    }
}
