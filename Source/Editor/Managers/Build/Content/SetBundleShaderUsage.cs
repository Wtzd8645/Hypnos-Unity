using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build.Content;
using UnityEditor.Build.Pipeline;
using UnityEditor.Build.Pipeline.Injector;
using UnityEditor.Build.Pipeline.Interfaces;
using UnityEngine;

namespace Blanketmen.Hypnos.Editor.Build
{
    internal sealed class SetBundleShaderUsage : IBuildTask
    {
        private const BindingFlags Fields = BindingFlags.NonPublic | BindingFlags.Instance;

        private static FieldInfo RequireField(Type type, string name, Type expected)
        {
            FieldInfo field = type.GetField(name, Fields);
            if (field == null || field.FieldType != expected)
            {
                throw new InvalidOperationException($"Cannot configure bundle shader variants. Expected {type.FullName}.{name} ({expected.Name}) in Unity {UnityEngine.Application.unityVersion}.");
            }
            return field;
        }

        private static bool IsAutomatic(SerializedObject settings, string name)
        {
            SerializedProperty mode = settings.FindProperty(name);
            if (mode == null)
            {
                throw new InvalidOperationException($"Missing GraphicsSettings.{name} in Unity {UnityEngine.Application.unityVersion}.");
            }
            return mode.intValue == 0;
        }

        private static BuildUsageTagGlobal ProjectUsage()
        {
            UnityEngine.Object graphics = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset").FirstOrDefault();
            if (graphics == null)
            {
                throw new InvalidOperationException("Cannot read ProjectSettings/GraphicsSettings.asset for bundle shader stripping.");
            }
            using SerializedObject settings = new SerializedObject(graphics);
            Type type = typeof(BuildUsageTagGlobal);
            object usage = ContentBuildInterface.GetGlobalUsageFromGraphicsSettings();
            void Set<T>(string name, T value) => RequireField(type, name, typeof(T)).SetValue(usage, value);

            // Custom stripping is already encoded by Unity. Automatic stripping must also
            // support scenes delivered after the shader, including every lighting mode.
            if (IsAutomatic(settings, "m_FogStripping"))
            {
                Set("m_FogModesUsed", 0b1110u); // Linear, exponential and exponential squared.
            }
            if (IsAutomatic(settings, "m_LightmapStripping"))
            {
                // Plain and directional use bits 0 and 2 in the legacy mask.
                Set("m_LightmapModesUsed", 0b11u);
                Set("m_LegacyLightmapModesUsed", 0b101u);
                Set("m_DynamicLightmapsUsed", 0b11u);
                if (type.GetField("m_ShadowMasksUsed", Fields) != null)
                {
                    Set("m_ShadowMasksUsed", true);
                    Set("m_SubtractiveUsed", true);
                }
                else
                {
                    Set("m_HasBakedLightingData", true);
                    Set("m_HasBakedShadowMaskLight", true);
                    Set("m_HasBakedSubtractiveLight", true);
                }
            }
            return (BuildUsageTagGlobal)usage;
        }

        // Resolve Unity's internal layout before SBP can turn a field error into a generic return code.
        private readonly FieldInfo sceneUsage = RequireField(typeof(SceneDependencyInfo), "m_GlobalUsage", typeof(BuildUsageTagGlobal));
        private readonly BuildUsageTagGlobal projectUsage = ProjectUsage();
        [InjectContext(ContextUsage.InOut)] private IDependencyData dependencies = null;

        public int Version => 1;

        public ReturnCode Run()
        {
            dependencies.GlobalUsage = projectUsage;
            // Both dependency calculation and serialization union every scene's usage.
            foreach (GUID guid in dependencies.SceneInfo.Keys.ToArray())
            {
                object scene = dependencies.SceneInfo[guid];
                sceneUsage.SetValue(scene, default(BuildUsageTagGlobal));
                dependencies.SceneInfo[guid] = (SceneDependencyInfo)scene;
            }
            return ReturnCode.Success;
        }
    }
}
