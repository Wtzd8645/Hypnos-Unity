#if UNITY_EDITOR
using System.Collections;
using Blanketmen.Hypnos.Gui.Effects;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Tests.GuiEffects
{
    [Category("Behavior")]
    public sealed class EffectMaterialTests
    {
        private static GameObject Child(Transform parent, string name)
        {
            GameObject child = new GameObject(name, typeof(RectTransform));
            child.transform.SetParent(parent, false);
            return child;
        }

        private GameObject root;
        private Material original;
        private Sprite shape;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("Canvas_Materials", typeof(Canvas));
            root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            original = new Material(Graphic.defaultGraphicMaterial) { color = Color.cyan };
            shape = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), Vector2.zero);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(original);
            Object.DestroyImmediate(shape);
        }

        [UnityTest]
        public IEnumerator MatchingGraphicsShareOnlyWhileMaskedAndReleaseTheLastReference()
        {
            UiSoftMask mask = EffectTemplates.Create<UiSoftMask>(root.transform);
            mask.Shape = shape;
            GameObject parent = mask.gameObject;
            Image first = Child(parent.transform, "Image_First").AddComponent<Image>();
            first.material = original;
            Canvas.ForceUpdateCanvases();
            Material shared = first.canvasRenderer.GetMaterial();
            Assert.That(shared, Is.Not.Null.And.Not.SameAs(original));

            RawImage second = Child(parent.transform, "Image_Second").AddComponent<RawImage>();
            second.material = original;
            Canvas.ForceUpdateCanvases();
            Assert.That(second.canvasRenderer.GetMaterial(), Is.SameAs(shared));
            parent.transform.localPosition = Vector3.right;
            first.transform.SetParent(root.transform, false);
            Canvas.ForceUpdateCanvases();
            Assert.That(first.canvasRenderer.GetMaterial(), Is.SameAs(original));
            Assert.That(second.canvasRenderer.GetMaterial(), Is.SameAs(shared));

            Object.Destroy(second);
            yield return null;
            yield return null;
            Assert.That(shared == null, Is.True);
        }

        [UnityTest]
        public IEnumerator MaskAndParticleCyclesPreserveSourceAndReleaseMaterialsAndTextures()
        {
            Image image = Child(root.transform, "Image_Source").AddComponent<Image>();
            image.material = original;
            Shader shader = original.shader;
            Texture texture = original.mainTexture;
            // Load Unity's particle defaults and the package's shared resources before counting live instances.
            yield return Cycle(image);
            int materials = Resources.FindObjectsOfTypeAll<Material>().Length;
            int textures = Resources.FindObjectsOfTypeAll<Texture>().Length;
            for (int i = 0; i < 3; ++i)
            {
                yield return Cycle(image);
            }
            Assert.That(Resources.FindObjectsOfTypeAll<Material>().Length, Is.LessThanOrEqualTo(materials));
            Assert.That(Resources.FindObjectsOfTypeAll<Texture>().Length, Is.LessThanOrEqualTo(textures));
            Assert.That(original.shader, Is.SameAs(shader));
            Assert.That(original.color, Is.EqualTo(Color.cyan));
            Assert.That(original.mainTexture, Is.SameAs(texture));
            Assert.That(image.material, Is.SameAs(original));
        }

        private IEnumerator Cycle(Image image)
        {
            UiSoftMask soft = EffectTemplates.Create<UiSoftMask>(root.transform);
            UiInverseMask inverse = EffectTemplates.Create<UiInverseMask>(root.transform);
            GameObject first = soft.gameObject;
            GameObject second = inverse.gameObject;
            soft.Shape = inverse.Shape = shape;
            UiParticle particle = EffectTemplates.Create<UiParticle>(image.transform);
            GameObject child = particle.gameObject;
            child.GetComponent<ParticleSystem>().Emit(2);
            image.transform.SetParent(first.transform, false);
            Canvas.ForceUpdateCanvases();
            Assert.That(image.canvasRenderer.GetMaterial(), Is.Not.SameAs(original));
            soft.enabled = particle.enabled = false;
            Canvas.ForceUpdateCanvases();
            Assert.That(image.canvasRenderer.GetMaterial(), Is.SameAs(original));
            soft.enabled = particle.enabled = true;
            Canvas.ForceUpdateCanvases();
            image.transform.SetParent(second.transform, false);
            Canvas.ForceUpdateCanvases();
            Assert.That(image.canvasRenderer.GetMaterial(), Is.Not.SameAs(original));
            Object.Destroy(inverse);
            Object.Destroy(child);
            Object.Destroy(first);
            yield return null;
            Canvas.ForceUpdateCanvases();
            Assert.That(image.canvasRenderer.GetMaterial(), Is.SameAs(original));
            image.transform.SetParent(root.transform, false);
            Object.Destroy(second);
            yield return null;
            yield return null;
        }
    }
}
#endif
