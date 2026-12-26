using System.Collections;
using System.Collections.Generic;
using Blanketmen.Hypnos.Gui;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Tests.Gui
{
    public abstract class CollectionFixture : GuiFixture
    {
        protected readonly Dictionary<int, RectTransform> Items = new();
        protected Canvas Canvas { get; private set; }
        protected Gamepad Pad { get; private set; }
        protected Mouse Pointer { get; private set; }
        protected Vector2 Center => new Vector2(Screen.width, Screen.height) * 0.5f;

        [SetUp]
        public void CreateCanvas()
        {
            Items.Clear();
            Events.pixelDragThreshold = 5;
            Canvas = Child<Canvas>(Events, "Canvas_Test");
            Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            Canvas.gameObject.AddComponent<GraphicRaycaster>();
            Pointer = AddDevice<Mouse>();
            Pad = AddDevice<Gamepad>();
        }

        protected RectTransform Viewport(string name, float width = 200, float height = 200)
        {
            RectTransform view = Child<RectTransform>(Canvas, name);
            view.sizeDelta = new Vector2(width, height);
            view.gameObject.AddComponent<Image>();
            view.gameObject.AddComponent<RectMask2D>();
            return view;
        }

        protected T Collection<T>(bool isHorizontal = false, int columns = 1) where T : GuiCollection
        {
            RectTransform view = Viewport(typeof(T) == typeof(GuiList) ? "List_Test" : "Grid_Test");
            T collection = view.gameObject.AddComponent<T>();
            RectTransform template = Child<RectTransform>(Canvas, "Item_Template");
            template.gameObject.SetActive(false);
            template.sizeDelta = new Vector2(40, 40);
            collection.ItemTemplate = template;
            collection.IsHorizontal = isHorizontal;
            if (collection is GuiGrid grid)
            {
                grid.CellSize = new Vector2(40, 40);
                grid.ItemsPerLine = columns;
            }
            collection.Binding += OnBinding;
            collection.Unbinding += OnUnbinding;
            return collection;
        }

        private void OnBinding(int index, RectTransform item)
        {
            Assert.IsFalse(Items.ContainsValue(item), "Reused before release.");
            Items.Add(index, item);
        }

        private void OnUnbinding(int index, RectTransform item)
        {
            Assert.AreSame(Items[index], item);
            Items.Remove(index);
        }

        protected float Start(int index, bool isHorizontal = false)
        {
            RectTransform item = Items[index];
            Vector2 corner = RectTransformUtility.WorldToScreenPoint(null, item.TransformPoint(item.rect.min.x, item.rect.max.y, 0));
            return 100 + (isHorizontal ? corner.x - Center.x : Center.y - corner.y);
        }

        protected IEnumerator Press(GamepadButton button)
        {
            InputSystem.QueueStateEvent(Pad, new GamepadState().WithButton(button));
            yield return null;
            InputSystem.QueueStateEvent(Pad, new GamepadState());
            yield return null;
        }

        private void QueuePoint(Vector2 offset, bool isPressed, float wheel)
        {
            MouseState state = new MouseState { position = Center + offset, scroll = Vector2.up * wheel };
            InputSystem.QueueStateEvent(Pointer, state.WithButton(MouseButton.Left, isPressed));
        }

        protected IEnumerator Point(Vector2 offset, bool isPressed = false, float wheel = 0)
        {
            QueuePoint(offset, isPressed, wheel);
            yield return null;
        }

        // Process the queued pointer event before LateUpdate can advance motion or age the last drag sample.
        protected void ProcessPointerNow()
        {
            InputSystem.Update();
            Events.GetComponent<InputSystemUIInputModule>().Process();
        }

        protected void PointNow(Vector2 offset, bool isPressed = false)
        {
            QueuePoint(offset, isPressed, 0);
            ProcessPointerNow();
        }

        protected IEnumerator BeginDrag(Vector2 offset)
        {
            yield return Point(Vector2.zero);
            yield return Point(Vector2.zero, true);
            yield return Point(offset, true);
        }
    }
}
