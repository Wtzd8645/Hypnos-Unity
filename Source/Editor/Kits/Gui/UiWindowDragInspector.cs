using Blanketmen.Hypnos.Gui;
using UnityEditor;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Editor.Gui
{
    [CustomEditor(typeof(UiWindowDrag))]
    public sealed class UiWindowDragInspector : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            UiWindowDrag handle = (UiWindowDrag)target;
            Graphic graphic = handle.GetComponentInChildren<Graphic>(true);
            if (!graphic || !graphic.raycastTarget)
            {
                EditorGUILayout.HelpBox("Use a raycastable Graphic on the window handle.", MessageType.Warning);
            }
            EditorGUILayout.HelpBox("Drag moves the window root. Up to 32 canvas units of the handle remain reachable on each axis.", MessageType.Info);
        }
    }
}
