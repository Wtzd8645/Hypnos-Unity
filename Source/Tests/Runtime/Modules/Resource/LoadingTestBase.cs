using System;
using System.Collections;
using System.IO;
using System.Linq;
using Blanketmen.Hypnos.Resource;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

namespace Blanketmen.Hypnos.Tests.Resource
{
    public abstract class LoadingTestBase : UpdateTestBase
    {
        private protected const string Output = "Temp/HypnosPlayModeContent";
        private protected const string Map = "Levels/Map.unity";
        private protected const string First = "First/item.prefab";
        private protected const string Second = "Second/item.prefab";

        private protected static AssetBundle[] GetOpenBundles() => AssetBundle.GetAllLoadedAssetBundles().ToArray();

        private protected static void CheckReferences(GameObject prefab)
        {
            Assert.IsTrue(prefab != null);
            Material material = prefab.GetComponent<MeshRenderer>().sharedMaterial;
            Assert.IsTrue(material != null);
            Assert.IsTrue(material.mainTexture != null);
            Assert.AreEqual("Unlit/Texture", material.shader.name);
        }

        private protected ResourceManager manager;
        private protected string installer;

        private protected IEnumerator Run(Func<UniTask> body) => UniTask.ToCoroutine(async () =>
        {
            try
            {
                await body();
            }
            finally
            {
                await manager.EndAsync();
            }
        });

        [SetUp]
        public void PrepareContent()
        {
            installer = Directory.CreateDirectory(Path.Combine(directory, "installer")).FullName;
            foreach (string path in Directory.GetFiles(Path.Combine(Output, "installer", "Hypnos")))
            {
                File.Copy(path, Path.Combine(installer, Path.GetFileName(path)));
            }
            source.respond = (hash, offset, receiver, token) =>
                UniTask.FromResult(Send(receiver, File.ReadAllBytes(Path.Combine(Output, "release", hash)), offset));
            manager = new ResourceManager(new ResourceOptions(directory, source), storage);
        }
    }
}
