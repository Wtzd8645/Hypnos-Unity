using System.Collections.Generic;
using System.IO;
using System.Linq;
using Blanketmen.Hypnos.Editor.Build;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine;

namespace Blanketmen.Hypnos.Tests.Editor.Resource
{
    [Category("Behavior")]
    public sealed class ShaderBuildTests : ContentBuildFixture, IPreprocessShaders
    {
        private const string ShaderSource = @"Shader ""Hypnos/Independent"" {
SubShader { Pass {
CGPROGRAM
#pragma vertex vert
#pragma fragment frag
#pragma multi_compile_fog
#pragma multi_compile _ LIGHTMAP_ON
#pragma multi_compile _ DIRLIGHTMAP_COMBINED
float4 vert(float4 pos : POSITION) : SV_POSITION { return pos; }
float4 frag() : SV_Target {
float4 color = 0;
#ifdef FOG_LINEAR
color.x = 1;
#elif defined(FOG_EXP)
color.x = 0.5;
#elif defined(FOG_EXP2)
color.x = 0.25;
#endif
#ifdef LIGHTMAP_ON
color.y = 1;
#endif
#ifdef DIRLIGHTMAP_COMBINED
color.z = 1;
#endif
return color;
}
ENDCG
} } }";

        private static HashSet<string> variants;

        private static string Hash(ContentBuildResult result, string id)
        {
            return result.AssetIdsByFile.Single(pair => pair.Value.Contains(id)).Key;
        }

        private static void CheckVariants(HashSet<string> compiled)
        {
            using SerializedObject settings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset").First());
            bool Keep(string family, string mode) => settings.FindProperty("m_" + family + "Stripping").intValue == 0 ||
                settings.FindProperty("m_" + family + "Keep" + mode).boolValue;

            List<string> fog = new List<string> { "" };
            if (Keep("Fog", "Linear")) fog.Add("FOG_LINEAR");
            if (Keep("Fog", "Exp")) fog.Add("FOG_EXP");
            if (Keep("Fog", "Exp2")) fog.Add("FOG_EXP2");
            List<string> maps = new List<string> { "" };
            if (Keep("Lightmap", "Plain")) maps.Add("plain");
            if (Keep("Lightmap", "DirCombined")) maps.Add("directional");
            CollectionAssert.AreEquivalent(fog.SelectMany(f => maps.Select(m => f + "/" + m)), compiled);
        }

        public int callbackOrder => int.MaxValue;

        public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
        {
            if (variants == null || shader.name != "Hypnos/Independent" || snippet.shaderType != ShaderType.Fragment)
            {
                return;
            }
            foreach (ShaderCompilerData variant in data)
            {
                string[] names = variant.shaderKeywordSet.GetShaderKeywords().Select(keyword => keyword.name).ToArray();
                string fog = names.FirstOrDefault(name => name.StartsWith("FOG_", System.StringComparison.Ordinal));
                string map = names.Contains("DIRLIGHTMAP_COMBINED") ? "directional" : names.Contains("LIGHTMAP_ON") ? "plain" : "";
                variants.Add(fog + "/" + map);
            }
        }

        [Test]
        public void SceneFogCannotChangeAnotherBundleOrStripVariantsNeededByLaterScenes()
        {
            Group("Fx");
            Group("Levels");
            Write("Fx/Independent.shader", ShaderSource);
            string scene = SaveSceneCopy("Levels/Map.unity");
            string original = File.ReadAllText(scene).Replace("m_Fog: 1", "m_Fog: 0");
            StringAssert.Contains("m_Fog: 0", original);
            Write("Levels/Map.unity", original);
            ContentBuilder builder = new ContentBuilder(releases);
            ContentBuildResult before;
            variants = new HashSet<string>();
            try
            {
                before = builder.Build(config, profileName, target);
                Assert.IsTrue(before.IsSuccess, string.Join("\n", before.Errors));
                CheckVariants(variants);
            }
            finally
            {
                variants = null;
            }

            Write("Levels/Map.unity", original.Replace("m_Fog: 0", "m_Fog: 1"));
            ContentBuildResult after = builder.Build(config, profileName, target);
            Assert.IsTrue(after.IsSuccess, string.Join("\n", after.Errors));
            Assert.AreNotEqual(Hash(before, "Levels/Map.unity"), Hash(after, "Levels/Map.unity"));
            Assert.AreEqual(Hash(before, "Fx/Independent.shader"), Hash(after, "Fx/Independent.shader"));
        }
    }
}
