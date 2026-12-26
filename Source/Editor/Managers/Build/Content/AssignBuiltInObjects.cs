using System.Linq;
using UnityEditor;
using UnityEditor.Build.Content;
using UnityEditor.Build.Pipeline;
using UnityEditor.Build.Pipeline.Injector;
using UnityEditor.Build.Pipeline.Interfaces;
using UnityEngine;

namespace Blanketmen.Hypnos.Editor.Build
{
    // Older SBP versions only extract shaders. Unity reserves this GUID for unity_builtin_extra.
    internal sealed class AssignBuiltInObjects : IBuildTask
    {
        private static readonly GUID BuiltInExtras = new GUID("0000000000000000f000000000000000");

        [InjectContext(ContextUsage.In)] private IDependencyData dependencies = null;
        [InjectContext(ContextUsage.InOut, true)] private IBundleExplictObjectLayout layout = null;

        public int Version => 1;

        public ReturnCode Run()
        {
            foreach (ObjectIdentifier item in dependencies.AssetInfo.Values.SelectMany(info => info.referencedObjects)
                .Concat(dependencies.SceneInfo.Values.SelectMany(info => info.referencedObjects)))
            {
                if (item.guid == BuiltInExtras)
                {
                    layout ??= new BundleExplictObjectLayout();
                    layout.ExplicitObjectLocation[item] = "unity_builtin";
                }
            }
            return ReturnCode.Success;
        }
    }
}
