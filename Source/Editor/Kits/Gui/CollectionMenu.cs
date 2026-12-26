using Blanketmen.Hypnos.Gui;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Editor.Gui
{
    internal static class CollectionMenu
    {
        internal static RectTransform CreateChild(string name, GameObject parent, Vector2 size)
        {
            GameObject child = new GameObject(name, typeof(RectTransform));
            GameObjectUtility.SetParentAndAlign(child, parent);
            RectTransform rect = (RectTransform)child.transform;
            rect.sizeDelta = size;
            return rect;
        }

        internal static GameObject CreateRoot(string role, Vector2 size)
        {
            Transform parent = Selection.activeTransform;
            int index = 1;
            while (parent != null && parent.Find($"{role}_{index}") != null)
            {
                ++index;
            }
            return CreateChild($"{role}_{index}", Selection.activeGameObject, size).gameObject;
        }

        internal static GameObject CreateViewport(string role)
        {
            GameObject root = CreateRoot(role, new Vector2(320, 240));
            root.AddComponent<GuiNonDrawingGraphic>();
            root.AddComponent<RectMask2D>();
            return root;
        }

        internal static void Finish(GameObject root)
        {
            Undo.RegisterCreatedObjectUndo(root, $"Create {root.name}");
            Selection.activeObject = root;
        }
    }
}
