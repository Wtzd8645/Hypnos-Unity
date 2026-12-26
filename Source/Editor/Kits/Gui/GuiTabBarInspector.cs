using Blanketmen.Hypnos.Gui;
using UnityEditor;
using UnityEngine;

namespace Blanketmen.Hypnos.Editor.Gui
{
    [CanEditMultipleObjects]
    [CustomEditor(typeof(GuiTabBar))]
    public sealed class GuiTabBarInspector : UnityEditor.Editor
    {
        [MenuItem("GameObject/Blanketmen/Gui/Tab Bar", false, 5)]
        public static void CreateGameObject()
        {
            GameObject root = CollectionMenu.CreateRoot("TabBar", new Vector2(240, 200));
            root.SetActive(false);
            GuiTabBar bar = root.AddComponent<GuiTabBar>();
            Selection.activeObject = root;
            GuiTabPage[] pairs = new GuiTabPage[2];
            for (int i = 0; i < pairs.Length; ++i)
            {
                GuiTab tab = GuiTabInspector.CreateTab();
                ((RectTransform)tab.transform).anchoredPosition = new Vector2(i * 120 - 60, 80);
                RectTransform page = CollectionMenu.CreateChild($"Page_{i + 1}", root, new Vector2(240, 160));
                page.anchoredPosition = Vector2.down * 20;
                page.gameObject.SetActive(i == 0);
                pairs[i] = new GuiTabPage { tab = tab, page = page.gameObject };
            }
            bar.Configure(pairs);
            root.SetActive(true);
            CollectionMenu.Finish(root);
        }

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            EditorGUILayout.HelpBox("Use -1 for the first available tab. Each tab needs a distinct page.", MessageType.Info);
            if (targets.Length != 1)
            {
                return;
            }
            SerializedProperty pairs = serializedObject.FindProperty("pages");
            if (serializedObject.FindProperty("initialIndex").intValue >= pairs.arraySize)
            {
                EditorGUILayout.HelpBox("Initial Index is outside the tab range.", MessageType.Error);
            }
            for (int i = 0; i < pairs.arraySize; ++i)
            {
                SerializedProperty pair = pairs.GetArrayElementAtIndex(i);
                if (pair.FindPropertyRelative("tab").objectReferenceValue == null ||
                    pair.FindPropertyRelative("page").objectReferenceValue == null)
                {
                    EditorGUILayout.HelpBox($"Assign both a tab and a page at index {i}.", MessageType.Error);
                }
            }
        }
    }
}
