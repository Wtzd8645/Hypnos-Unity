using Blanketmen.Hypnos.Gui;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Editor.Gui
{
    [CanEditMultipleObjects]
    [CustomEditor(typeof(GuiCollection), true)]
    public sealed class GuiCollectionInspector : UnityEditor.Editor
    {
        [MenuItem("GameObject/Blanketmen/Gui/List", false, 2)]
        public static void CreateList() => Create<GuiList>("List", new Vector2(320, 40));

        [MenuItem("GameObject/Blanketmen/Gui/Grid", false, 3)]
        public static void CreateGrid() => Create<GuiGrid>("Grid", new Vector2(80, 80));

        private static void Create<T>(string role, Vector2 size) where T : GuiCollection
        {
            GameObject root = CollectionMenu.CreateViewport(role);
            RectTransform template = CollectionMenu.CreateChild("Item_Template", root, size);
            template.gameObject.SetActive(false);
            template.gameObject.AddComponent<Image>();
            root.AddComponent<T>().ItemTemplate = template;
            CollectionMenu.Finish(root);
        }

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            if (targets.Length != 1)
            {
                return;
            }
            GuiCollection view = (GuiCollection)target;
            if (view.ItemTemplate == null || view.ItemTemplate == view.transform)
            {
                EditorGUILayout.HelpBox("Assign a separate item prefab or an inactive template.", MessageType.Error);
            }
            if (view is GuiGrid grid && (grid.CellSize.x <= 0 || grid.CellSize.y <= 0))
            {
                EditorGUILayout.HelpBox("Cell width and height must be positive.", MessageType.Error);
            }
            if (view is GuiGrid)
            {
                EditorGUILayout.HelpBox("Set Items Per Line to 0 to fit the viewport.", MessageType.Info);
            }
            else
            {
                EditorGUILayout.HelpBox("The bound rect sets the length. Use a Content Size Fitter for preferred sizes.", MessageType.Info);
            }
        }
    }
}
