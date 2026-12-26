using Blanketmen.Hypnos.Gui;
using UnityEditor;
using UnityEngine;

namespace Blanketmen.Hypnos.Editor.Gui
{
    public sealed class GuiGraphicShaderInspector : ShaderGUI
    {
        public override void OnGUI(MaterialEditor editor, MaterialProperty[] properties)
        {
            MaterialProperty mode = FindProperty("_Mode", properties);
            EditorGUI.showMixedValue = mode.hasMixedValue;
            EditorGUI.BeginChangeCheck();
            GuiBlendMode value = (GuiBlendMode)EditorGUILayout.EnumPopup("Blend", (GuiBlendMode)mode.floatValue);
            if (EditorGUI.EndChangeCheck())
            {
                editor.RegisterPropertyChangeUndo("Blend");
                foreach (Material material in editor.targets)
                {
                    GuiGraphicShader.SetBlendMode(material, value);
                }
            }
            EditorGUI.showMixedValue = false;
            base.OnGUI(editor, properties);
            EditorGUILayout.HelpBox("Use GuiSpriteCrop for atlas images. Premultiplied expects premultiplied RGB.", MessageType.Info);
        }
    }
}
