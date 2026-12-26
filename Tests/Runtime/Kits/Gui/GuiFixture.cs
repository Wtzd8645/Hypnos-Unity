using System;
using System.Collections;
using System.Collections.Generic;
using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Blanketmen.Hypnos.Tests.Gui
{
    public abstract class GuiFixture
    {
        protected static IEnumerator Until(Func<bool> condition)
        {
            float deadline = Time.realtimeSinceStartup + 4f;
            while (!condition())
            {
                Assert.Less(Time.realtimeSinceStartup, deadline, "Timed out waiting for GUI.");
                yield return null;
            }
        }

        protected static T Success<T>(UniTask<GuiResult<T>> task)
        {
            Assert.IsTrue(task.Status.IsCompleted(), "Request still pending.");
            GuiResult<T> result = task.GetAwaiter().GetResult();
            Assert.AreEqual(GuiStatus.Succeeded, result.Status);
            return result.Value;
        }

        protected static T[] Instances<T>() where T : Object
        {
#if UNITY_2023_1_OR_NEWER
            return Object.FindObjectsByType<T>(FindObjectsSortMode.None);
#else
            return Object.FindObjectsOfType<T>();
#endif
        }

        protected static T Child<T>(Component parent, string name) where T : Component
        {
            GameObject child = new GameObject(name, typeof(RectTransform));
            child.transform.SetParent(parent.transform, false);
            return child.TryGetComponent(out T existing) ? existing : child.AddComponent<T>();
        }

        protected static UnityEngine.UI.Button Button(Component parent, string name = "Button_Test", Vector2 offset = default)
        {
            UnityEngine.UI.Image image = Child<UnityEngine.UI.Image>(parent, name);
            image.rectTransform.anchoredPosition = offset;
            UnityEngine.UI.Button button = image.gameObject.AddComponent<UnityEngine.UI.Button>();
            button.targetGraphic = image;
            return button;
        }

        protected static TMP_InputField InputField(Component parent)
        {
            TMP_InputField input = Child<TMP_InputField>(parent, "Input_Name");
            input.textViewport = (RectTransform)input.transform;
            input.textComponent = Child<TextMeshProUGUI>(input, "Value_Name");
            input.targetGraphic = input.gameObject.AddComponent<UnityEngine.UI.Image>();
            return input;
        }

        protected static UnityEngine.UI.ScrollRect ScrollView(Component parent)
        {
            UnityEngine.UI.ScrollRect scroll = Child<UnityEngine.UI.ScrollRect>(parent, "ScrollView_Items");
            scroll.content = Child<RectTransform>(scroll, "Container_Items");
            scroll.content.sizeDelta = new Vector2(100, 600);
            return scroll;
        }

        protected static IEnumerator Click(Mouse mouse)
        {
            MouseState state = new MouseState { position = new Vector2(Screen.width, Screen.height) * 0.5f };
            InputSystem.QueueStateEvent(mouse, state);
            yield return null;
            InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left));
            yield return null;
            InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left, false));
            yield return null;
        }

        protected static IEnumerator Press(Gamepad pad, GamepadButton button)
        {
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(button));
            yield return null;
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return null;
        }

        protected static IEnumerator Press(Keyboard keyboard, Key key)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
        }

        private readonly List<InputDevice> disabledDevices = new();
        private readonly List<InputDevice> virtualDevices = new();
        private readonly List<GuiContentReference> references = new();
        private GameObject templates;
        private float timeScale;
        private InputSettings.BackgroundBehavior background;
#if UNITY_EDITOR
        private InputSettings.EditorInputBehaviorInPlayMode editorInput;
#endif

        protected GuiManager Gui { get; private set; }
        protected GuiConfig Config { get; private set; }
        protected GuiEventSystem Events { get; private set; }

        [SetUp]
        public void SetUp()
        {
            timeScale = Time.timeScale;
            background = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            editorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            foreach (InputDevice device in InputSystem.devices)
            {
                if (device.enabled)
                {
                    disabledDevices.Add(device);
                    InputSystem.DisableDevice(device);
                }
            }

            templates = new GameObject("Group_Templates");
            templates.SetActive(false);
            Config = ScriptableObject.CreateInstance<GuiConfig>();
            Events = new GameObject("EventSystem_Test", typeof(GuiEventSystem),
                typeof(InputSystemUIInputModule)).GetComponent<GuiEventSystem>();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            try
            {
                Gui?.Dispose();
            }
            finally
            {
                Gui = null;
                // Release UI actions before device removal triggers binding resolution.
                Events.gameObject.SetActive(false);
                Object.Destroy(Events.gameObject);
                Object.Destroy(templates);
                Object.Destroy(Config);
                references.Clear();
                foreach (InputDevice device in virtualDevices)
                {
                    InputSystem.DisableDevice(device);
                }
                foreach (InputDevice device in virtualDevices)
                {
                    InputSystem.RemoveDevice(device);
                }
                virtualDevices.Clear();
                foreach (InputDevice device in disabledDevices)
                {
                    InputSystem.EnableDevice(device);
                }
                disabledDevices.Clear();
                InputSystem.settings.backgroundBehavior = background;
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode = editorInput;
#endif
                Time.timeScale = timeScale;
            }
            yield return null;
        }

        protected T AddDevice<T>() where T : InputDevice
        {
            T device = InputSystem.AddDevice<T>();
            virtualDevices.Add(device);
            return device;
        }

        protected T Prefab<T>(string id = null) where T : GuiInterface
        {
            string name = System.Text.RegularExpressions.Regex.Replace(typeof(T).Name, "^(Screen|Hud|Dialog|Window|Popup|Toast|Snackbar|Callout|Tooltip)", "$1_");
            GameObject template = new GameObject(name, typeof(RectTransform));
            template.transform.SetParent(templates.transform, false);
            T component = template.AddComponent<T>();
            if (id != null)
            {
                references.Add(new GuiContentReference { id = id, prefab = component });
            }
            return component;
        }

        protected void StartGui(IGuiContentLoader loader = null)
        {
            Config.DirectReferences = references.ToArray();
            Gui = new GuiManager(Config, Events, loader);
        }
    }
}
