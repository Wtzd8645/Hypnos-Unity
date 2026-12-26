using Blanketmen.Hypnos.Gui;
using TMPro.EditorUtilities;
using UnityEditor;
using UnityEngine;

namespace Blanketmen.Hypnos.Editor.Gui
{
    [CanEditMultipleObjects]
    [CustomEditor(typeof(UiText))]
    public class UiTextInspector : TMP_EditorPanelUI
    {
        [MenuItem("GameObject/Blanketmen/UI/Text", false, 0)]
        public static void CreateGameObject()
        {
            GameObject parent = Selection.activeGameObject;
            int index = 1;
            while (parent != null && parent.transform.Find($"Label_{index}") != null)
            {
                index++;
            }
            GameObject label = new GameObject($"Label_{index}", typeof(RectTransform), typeof(UiText));
            GameObjectUtility.SetParentAndAlign(label, parent);
            Undo.RegisterCreatedObjectUndo(label, "Create UiText");
            Selection.activeObject = label;
        }

        private SerializedProperty i18nTextId;

        protected override void OnEnable()
        {
            base.OnEnable();
            i18nTextId = serializedObject.FindProperty("i18nTextId");
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUILayout.PropertyField(i18nTextId);
            serializedObject.ApplyModifiedProperties();
            base.OnInspectorGUI();
        }
    }
}
