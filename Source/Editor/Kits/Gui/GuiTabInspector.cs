using Blanketmen.Hypnos.Gui;
using UnityEditor;
using UnityEditor.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Editor.Gui
{
    [CanEditMultipleObjects]
    [CustomEditor(typeof(GuiTab))]
    public sealed class GuiTabInspector : SelectableEditor
    {
        [MenuItem("GameObject/Blanketmen/Gui/Tab", false, 6)]
        public static void CreateGameObject()
        {
            CollectionMenu.Finish(CreateTab().gameObject);
        }

        internal static GuiTab CreateTab()
        {
            GameObject root = CollectionMenu.CreateRoot("Tab", new Vector2(120, 40));
            GuiTab tab = root.AddComponent<GuiTab>();
            tab.targetGraphic = root.AddComponent<Image>();
            return tab;
        }
    }
}
