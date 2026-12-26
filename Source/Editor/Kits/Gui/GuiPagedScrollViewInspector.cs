using Blanketmen.Hypnos.Gui;
using UnityEditor;
using UnityEngine;

namespace Blanketmen.Hypnos.Editor.Gui
{
    [CanEditMultipleObjects]
    [CustomEditor(typeof(GuiPagedScrollView))]
    public sealed class GuiPagedScrollViewInspector : UnityEditor.Editor
    {
        [MenuItem("GameObject/Blanketmen/Gui/Paged Scroll View", false, 4)]
        public static void CreateGameObject()
        {
            GameObject root = CollectionMenu.CreateViewport("ScrollView");
            root.AddComponent<GuiPagedScrollView>();
            CollectionMenu.CreateChild("Page_1", root, new Vector2(320, 240));
            CollectionMenu.CreateChild("Page_2", root, new Vector2(320, 240)).anchoredPosition = Vector2.right * 320;
            CollectionMenu.Finish(root);
        }

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            EditorGUILayout.HelpBox("Each active direct child is a page. Distance Threshold is a fraction of the page length.", MessageType.Info);
        }
    }
}
