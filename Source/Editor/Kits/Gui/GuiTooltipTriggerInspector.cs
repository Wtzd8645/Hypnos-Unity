using Blanketmen.Hypnos.Gui;
using UnityEditor;
using UnityEngine;

namespace Blanketmen.Hypnos.Editor.Gui
{
    [CustomEditor(typeof(GuiTooltipTrigger))]
    public sealed class GuiTooltipTriggerInspector : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            TooltipBase tooltip = (TooltipBase)serializedObject.FindProperty("tooltip").objectReferenceValue;
            if (!tooltip)
            {
                EditorGUILayout.HelpBox("Assign a tooltip prefab or call Configure on the control at runtime.", MessageType.Info);
            }
            else if (System.Attribute.GetCustomAttribute(tooltip.GetType(), typeof(GuiContentAttribute))
                is not GuiContentAttribute content || string.IsNullOrWhiteSpace(content.Id))
            {
                EditorGUILayout.HelpBox("The tooltip type needs a GuiContent identifier.", MessageType.Error);
            }
            else
            {
                EditorGUILayout.HelpBox($"Provide '{content.Id}' through the GUI content loader.", MessageType.Info);
            }
        }
    }
}
