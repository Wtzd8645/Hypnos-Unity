using System.Collections;
using System.Collections.Generic;
using Blanketmen.Hypnos.Gui;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Tests.Gui
{
    [Category("Behavior")]
    public sealed class GuiButtonTests : GuiFixture
    {
        private Mouse mouse;
        private Keyboard keyboard;
        private Gamepad gamepad;

        private GameObject root;
        private GuiButton button;

        [SetUp]
        public void PrepareButton()
        {
            mouse = AddDevice<Mouse>();
            keyboard = AddDevice<Keyboard>();
            gamepad = AddDevice<Gamepad>();

            root = new GameObject("Canvas_ButtonTest", typeof(Canvas), typeof(GraphicRaycaster));
            root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            GameObject control = new GameObject("Button_Confirm", typeof(RectTransform), typeof(GuiNonDrawingGraphic));
            control.transform.SetParent(root.transform, false);
            button = control.AddComponent<GuiButton>();
        }

        [TearDown]
        public void RemoveButton() => Object.DestroyImmediate(root);

        [UnityTest]
        public IEnumerator PointerKeyboardAndGamepadEachClickOnceOnlyWhenInteractable()
        {
            int clicks = 0;
            button.onClick.AddListener(() => ++clicks);

            foreach (bool isInteractable in new[] { true, false })
            {
                button.interactable = isInteractable;
                int before = clicks;
                yield return Click(mouse);
                Assert.That(clicks, Is.EqualTo(before + (isInteractable ? 1 : 0)), "Pointer");

                // Disabling interaction clears selection. Still send submit to the same control.
                Events.SetSelectedGameObject(button.gameObject);
                yield return Press(keyboard, Key.Enter);
                Assert.That(clicks, Is.EqualTo(before + (isInteractable ? 2 : 0)), "Keyboard");

                yield return Press(gamepad, GamepadButton.South);
                Assert.That(clicks, Is.EqualTo(before + (isInteractable ? 3 : 0)), "Gamepad");
            }
        }

        private static int VertexCount(GameObject target)
        {
            Mesh mesh = target.GetComponent<CanvasRenderer>().GetMesh();
            return mesh == null ? 0 : mesh.vertexCount;
        }

        [UnityTest]
        public IEnumerator TransparentTargetReceivesRaycastsWithoutGeneratingVertices()
        {
            GameObject background = new GameObject("Background", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            background.transform.SetParent(root.transform, false);
            background.transform.SetAsFirstSibling();
            yield return null;
            Canvas.ForceUpdateCanvases();
            PointerEventData pointer = new PointerEventData(Events) { position = new Vector2(Screen.width, Screen.height) * 0.5f };
            List<RaycastResult> hits = new List<RaycastResult>();
            Events.RaycastAll(pointer, hits);
            Assert.That(hits, Is.Not.Empty);
            Assert.That(hits[0].gameObject, Is.SameAs(button.gameObject));
            Assert.That(VertexCount(background), Is.Positive);
            Assert.That(VertexCount(button.gameObject), Is.Zero);
        }
    }
}
