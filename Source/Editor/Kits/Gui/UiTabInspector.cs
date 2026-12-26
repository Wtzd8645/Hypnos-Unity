using Blanketmen.Hypnos.Gui;
using UnityEditor;
using UnityEditor.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Editor.Gui
{
    [CanEditMultipleObjects]
    [CustomEditor(typeof(UiTab))]
    public sealed class UiTabInspector : SelectableEditor
    {
        [MenuItem("GameObject/Blanketmen/UI/Tab", false, 6)]
        public static void CreateGameObject()
        {
            CollectionMenu.Finish(CreateTab().gameObject);
        }

        internal static UiTab CreateTab()
        {
            GameObject root = CollectionMenu.CreateRoot("Tab", new Vector2(120, 40));
            UiTab tab = root.AddComponent<UiTab>();
            tab.targetGraphic = root.AddComponent<Image>();
            return tab;
        }
    }
}
