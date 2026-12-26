using System;
using System.IO;
using System.Reflection;
using Blanketmen.Hypnos.LogManagement;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEngine;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;
#if UNITY_6000_3_OR_NEWER
using AssetId = UnityEngine.EntityId;
#else
using AssetId = System.Int32;
#endif

namespace Blanketmen.Hypnos.Editor
{
    [InitializeOnLoad]
    internal static class LoggingEditor
    {
        static LoggingEditor()
        {
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            AssemblyReloadEvents.beforeAssemblyReload += OnBeforeAssemblyReload;
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredEditMode)
            {
                LogManager.Active?.Dispose();
            }
        }

        private static void OnBeforeAssemblyReload() => LogManager.Active?.Dispose();

        [OnOpenAsset(0)]
        private static bool OnOpenAsset(AssetId id, int line)
        {
            try
            {
                EditorWindow window = EditorWindow.focusedWindow;
                if (window == null || window.GetType().FullName != "UnityEditor.ConsoleWindow")
                {
                    return false;
                }

                MonoScript script = AssetDatabase.LoadAssetAtPath<MonoScript>(AssetDatabase.GetAssetPath(id));
                if (script == null || script.GetClass() != typeof(Logging))
                {
                    return false;
                }

                string stack = GetCallstack(window);
                if (stack == null || !TryGetCaller(stack, out string path, out int number))
                {
                    return false;
                }
                MonoScript caller = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
                return caller != null && caller != script && AssetDatabase.OpenAsset(caller, number);
            }
            catch (Exception)
            {
                // Unity owns the Console internals and the default open action.
                return false;
            }
        }

        private static string GetCallstack(EditorWindow window)
        {
            const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            Type type = window.GetType();
            string text = type.GetField("m_ActiveText", Flags)?.GetValue(window) as string;
            if (text == null || !(type.GetField("m_CallstackTextStart", Flags)?.GetValue(window) is int start) ||
                start < 0 || start >= text.Length)
            {
                return null;
            }
            return text.Substring(start);
        }

        private static bool TryGetCaller(string stack, out string path, out int number)
        {
            path = null;
            number = 0;
            foreach (string frame in stack.Split('\n'))
            {
                string line = frame.Trim();
                if (line.StartsWith("UnityEngine.", StringComparison.Ordinal) ||
                    line.StartsWith("UnityEditor.", StringComparison.Ordinal) ||
                    line.StartsWith(typeof(Logging).FullName + ":", StringComparison.Ordinal) ||
                    line.StartsWith(typeof(LogManager).Namespace + ".", StringComparison.Ordinal))
                {
                    continue;
                }

                int start = line.LastIndexOf(" (at ", StringComparison.Ordinal);
                if (start < 0)
                {
                    continue;
                }
                start += 5;
                int colon = line.LastIndexOf(':');
                if (colon <= start || !line.EndsWith(")", StringComparison.Ordinal) ||
                    !int.TryParse(line.Substring(colon + 1, line.Length - colon - 2), out number) || number <= 0)
                {
                    return false;
                }

                path = GetAssetPath(line.Substring(start, colon - start).Replace('\\', '/'));
                return path != null && path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase);
            }
            return false;
        }

        private static string GetAssetPath(string path)
        {
            if (!Path.IsPathRooted(path))
            {
                return path;
            }
            if (path.StartsWith(EnvironmentManager.DataPath + "/", StringComparison.OrdinalIgnoreCase))
            {
                return "Assets" + path.Substring(EnvironmentManager.DataPath.Length);
            }
            foreach (PackageInfo package in PackageInfo.GetAllRegisteredPackages())
            {
                string root = package.resolvedPath.Replace('\\', '/');
                if (path.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase))
                {
                    return package.assetPath + path.Substring(root.Length);
                }
            }
            return null;
        }
    }
}
