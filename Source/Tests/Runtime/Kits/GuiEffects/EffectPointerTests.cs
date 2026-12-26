#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using Blanketmen.Hypnos.Gui.Effects;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Tests.GuiEffects
{
    [Category("Behavior")]
    public sealed class EffectPointerTests
    {
        private readonly List<InputDevice> disabledDevices = new();
        private InputSettings.BackgroundBehavior backgroundBehavior;
        private InputSettings.EditorInputBehaviorInPlayMode editorInputBehavior;
        private Mouse mouse;

        private GameObject root;
        private Texture2D transparent;
        private Sprite shape;
        private readonly List<Button> clicks = new();

        [SetUp]
        public void SetUp()
        {
            backgroundBehavior = InputSystem.settings.backgroundBehavior;
            editorInputBehavior = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            foreach (InputDevice device in InputSystem.devices)
            {
                if (device.enabled)
                {
                    disabledDevices.Add(device);
                    InputSystem.DisableDevice(device);
                }
            }
            mouse = InputSystem.AddDevice<Mouse>();
            root = new GameObject("Canvas_Pointer", typeof(Canvas), typeof(GraphicRaycaster));
            root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            root.AddComponent<EventSystem>();
            root.AddComponent<InputSystemUIInputModule>();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(shape);
            Object.DestroyImmediate(transparent);
            clicks.Clear();
            InputSystem.RemoveDevice(mouse);
            foreach (InputDevice device in disabledDevices)
            {
                if (device.added)
                {
                    InputSystem.EnableDevice(device);
                }
            }
            disabledDevices.Clear();
            InputSystem.settings.editorInputBehaviorInPlayMode = editorInputBehavior;
            InputSystem.settings.backgroundBehavior = backgroundBehavior;
        }

        [UnityTest]
        public IEnumerator SoftMaskPassesOutsideClicksToTheButtonBehind()
        {
            yield return CheckMask(false);
        }

        [UnityTest]
        public IEnumerator InverseMaskPassesInsideClicksToTheButtonBehind()
        {
            yield return CheckMask(true);
        }

        [UnityTest]
        public IEnumerator PlayingParticlesLetTheButtonBehindHandleClicks()
        {
            Button button = AddButton(root.transform, "Button_Back");
            UiParticle particle = EffectTemplates.Create<UiParticle>(root.transform);
            particle.raycastTarget = true;
            ParticleSystem system = particle.GetComponent<ParticleSystem>();
            system.Play();
            system.Emit(3);
            yield return Click(Vector2.zero, button);
        }

        private IEnumerator CheckMask(bool isInverse)
        {
            Button back = AddButton(root.transform, "Button_Back");
            UiShapeMask effect = isInverse ? EffectTemplates.Create<UiInverseMask>(root.transform)
                : EffectTemplates.Create<UiSoftMask>(root.transform);
            RectTransform mask = (RectTransform)effect.transform;
            mask.sizeDelta = new Vector2(60, 30);
            mask.localScale = new Vector3(2, 1, 1);
            mask.localRotation = Quaternion.Euler(0, 0, 90);
            transparent = new Texture2D(1, 1);
            transparent.SetPixel(0, 0, Color.clear);
            transparent.Apply();
            shape = Sprite.Create(transparent, new Rect(0, 0, 1, 1), Vector2.zero);
            effect.Shape = shape;
            Button front = AddButton(mask, "Button_Front");
            yield return Click(new Vector2(0, 45), isInverse ? back : front);
            yield return Click(new Vector2(22, 0), isInverse ? front : back);
        }

        private Button AddButton(Transform parent, string name)
        {
            GameObject control = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            control.transform.SetParent(parent, false);
            Button button = control.GetComponent<Button>();
            button.onClick.AddListener(() => clicks.Add(button));
            return button;
        }

        private IEnumerator Click(Vector2 offset, Button expected)
        {
            clicks.Clear();
            MouseState state = new MouseState { position = new Vector2(Screen.width, Screen.height) * 0.5f + offset };
            InputSystem.QueueStateEvent(mouse, state);
            yield return null;
            InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left));
            yield return null;
            InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left, false));
            yield return null;
            Assert.That(clicks, Is.EqualTo(new[] { expected }));
        }
    }
}
#endif
