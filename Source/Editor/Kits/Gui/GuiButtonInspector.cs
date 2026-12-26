using Blanketmen.Hypnos.Gui;
using UnityEditor;
using UnityEditor.UI;
using UnityEngine;

namespace Blanketmen.Hypnos.Editor.Gui
{
    [CanEditMultipleObjects]
    [CustomEditor(typeof(GuiButton))]
    public class GuiButtonInspector : ButtonEditor
    {
        [MenuItem("GameObject/Blanketmen/Gui/Button", false, 1)]
        public static void CreateGameObject()
        {
            Transform parent = Selection.activeTransform;
            int index = 1;
            while (parent != null && parent.Find($"Button_{index}") != null)
            {
                ++index;
            }

            GameObject button = new GameObject($"Button_{index}", typeof(RectTransform));
            GameObjectUtility.SetParentAndAlign(button, Selection.activeGameObject);
            GameObject background = new GameObject("Background", typeof(RectTransform));
            GameObjectUtility.SetParentAndAlign(background, button);
            RectTransform rect = (RectTransform)background.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.sizeDelta = Vector2.zero;
            button.AddComponent<GuiButton>().targetGraphic = background.AddComponent<UnityEngine.UI.Image>();

            Undo.RegisterCreatedObjectUndo(button, "Create GuiButton");
            Selection.activeObject = button;
        }
    }
}
