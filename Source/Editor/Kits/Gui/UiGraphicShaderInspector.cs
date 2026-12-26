using Blanketmen.Hypnos.Gui;
using UnityEditor;
using UnityEngine;

namespace Blanketmen.Hypnos.Editor.Gui
{
    public sealed class UiGraphicShaderInspector : ShaderGUI
    {
        public override void OnGUI(MaterialEditor editor, MaterialProperty[] properties)
        {
            MaterialProperty mode = FindProperty("_Mode", properties);
            EditorGUI.showMixedValue = mode.hasMixedValue;
            EditorGUI.BeginChangeCheck();
            UiBlendMode value = (UiBlendMode)EditorGUILayout.EnumPopup("Blend", (UiBlendMode)mode.floatValue);
            if (EditorGUI.EndChangeCheck())
            {
                editor.RegisterPropertyChangeUndo("Blend");
                foreach (Material material in editor.targets)
                {
                    UiGraphicShader.SetBlendMode(material, value);
                }
            }
            EditorGUI.showMixedValue = false;
            base.OnGUI(editor, properties);
            EditorGUILayout.HelpBox("Use UiSpriteCrop for atlas images. Premultiplied expects premultiplied RGB.", MessageType.Info);
        }
    }
}
