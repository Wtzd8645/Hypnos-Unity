using System.IO;
using UnityEditor;
using UnityEngine;

namespace Blanketmen.Hypnos.Editor
{
    // NOTE: There will have gap when priority have difference of 11.
    public enum EditorId
    {
        Build,
        ScriptableObjectFactory
    }

    public class HypnosEditorConfig : ScriptableObject
    {
        public const string RootDir = "Assets/Editor Default Resources/";
        public const string ProjectDir = "Blanketmen/Hypnos/";
        public const string EditorResourceDir = RootDir + ProjectDir;

        public const string ConfigurationFileName = nameof(HypnosEditorConfig) + ScriptableObjectExt;

        public const string UnityEditorAssemblyName = "Assembly-CSharp-Editor";
        public const string FrameworkEditorAssemblyName = "Blanketmen.Hypnos.Editor";

        public const string ScriptableObjectExt = ".asset";

        private static HypnosEditorConfig instance;

        public static HypnosEditorConfig Instance
        { 
            get
            {
                if (instance == null)
                {
                    instance = EditorGUIUtility.Load(ProjectDir + ConfigurationFileName) as HypnosEditorConfig;
                }

                if (instance == null)
                {
                    instance = CreateInstance<HypnosEditorConfig>();
                    Directory.CreateDirectory(EditorResourceDir);
                    AssetDatabase.CreateAsset(instance, EditorResourceDir + ConfigurationFileName);
                    AssetDatabase.Refresh();
                }
                return instance;
            }
        }

        public string[] usedAssamblyNames;
        
        private void OnEnable()
        {
            usedAssamblyNames ??= new string[]
            {
                EnvironmentManager.UnityEngineAssemblyName,
                UnityEditorAssemblyName,
                EnvironmentManager.FrameworkAssemblyName,
                "Blanketmen.Hypnos.Foundation",
                FrameworkEditorAssemblyName
            };
        }
    }
}