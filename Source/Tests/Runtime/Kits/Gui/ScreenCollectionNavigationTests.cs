using System.Collections;
using System.Collections.Generic;
using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Tests.Gui
{
    [Category("Behavior")]
    public sealed class ScreenCollectionNavigationTests : OverlayFixture
    {
        private static readonly string[] PageChanges = { "command", "swipe", "swipeWithHeldDirection" };
        private static readonly bool[] SubmitModes = { false, true };
        private static readonly int[] Columns = { 1, 2 };

        private static readonly (bool isHorizontal, int from, GamepadButton input, int? to, string setup)[] CrossAxisCases =
        {
            (false, 2, GamepadButton.DpadRight, 3, "scroll"),
            (false, 3, GamepadButton.DpadLeft, 2, "wheel"),
            (true, 2, GamepadButton.DpadDown, 3, "dialog"),
            (true, 3, GamepadButton.DpadUp, 2, "scroll"),
            (false, 2, GamepadButton.DpadLeft, 2, "scroll"),
            (true, 2, GamepadButton.DpadUp, 2, "scroll"),
            (false, 3, GamepadButton.DpadRight, 3, "scroll"),
            (true, 3, GamepadButton.DpadDown, 3, "scroll"),
            (false, 60, GamepadButton.DpadRight, 60, "scroll"),
            (true, 60, GamepadButton.DpadDown, 60, "visible"),
            (false, 2, GamepadButton.DpadRight, 3, "outside"),
            (false, 60, GamepadButton.DpadRight, null, "outside"),
            (false, 3, GamepadButton.DpadRight, null, "outside"),
            (true, 2, GamepadButton.DpadUp, null, "outside"),
            (false, 2, GamepadButton.DpadLeft, 2, "offscreenButton"),
            (true, 3, GamepadButton.DpadDown, 3, "clippedButton"),
            (false, 2, GamepadButton.DpadRight, 2, "list"),
            (true, 2, GamepadButton.DpadUp, 2, "list"),
            (false, 3, GamepadButton.DpadRight, 4, "resize"),
            (true, 2, GamepadButton.DpadDown, 2, "resize"),
            (false, 2, GamepadButton.DpadRight, 2, "inside"),
            (true, 2, GamepadButton.DpadDown, 2, "inside"),
            (false, 2, GamepadButton.DpadRight, 2, "insideAway"),
            (true, 2, GamepadButton.DpadDown, 2, "insideAway"),
            (false, 2, GamepadButton.DpadDown, 2, "insideAway"),
            (true, 2, GamepadButton.DpadRight, 2, "insideAway"),
            (false, 2, GamepadButton.DpadDown, 4, "explicitExit"),
            (true, 2, GamepadButton.DpadRight, 4, "explicitExit"),
            (false, 0, GamepadButton.DpadDown, 1, "pairedList"),
            (true, 0, GamepadButton.DpadRight, 1, "pairedList"),
            (false, 2, GamepadButton.DpadDown, 3, "horizontalList"),
            (false, 4, GamepadButton.DpadRight, 5, "noLinks"),
            (true, 4, GamepadButton.DpadDown, 5, "noLinks"),
            (false, 4, GamepadButton.DpadRight, 5, "verticalOnly"),
            (true, 2, GamepadButton.DpadRight, 2, "sliderList"),
            (false, 2, GamepadButton.DpadRight, 2, "sliderGrid"),
            (false, 4, GamepadButton.DpadDown, 4, "gap"),
            (false, 4, GamepadButton.DpadUp, 4, "gap"),
            (false, 4, GamepadButton.DpadDown, null, "boundEnd"),
            (false, 2, GamepadButton.South, 2, "scroll")
        };

        private static void CreateCollection(Component template, int columns)
        {
            RectTransform rect = Child<RectTransform>(template, columns == 1 ? "List_Menu" : "Grid_Menu");
            rect.sizeDelta = new Vector2(160, 120);
            rect.gameObject.AddComponent<RectMask2D>();
            GuiCollection view = columns == 1 ? rect.gameObject.AddComponent<GuiList>() : rect.gameObject.AddComponent<GuiGrid>();
            if (view is GuiGrid grid)
            {
                grid.CellSize = new Vector2(80, 40);
                grid.ItemsPerLine = columns;
            }
            view.ItemTemplate = (RectTransform)Button(rect, "Item_Template").transform;
            view.ItemTemplate.sizeDelta = new Vector2(80, 40);
            view.ItemTemplate.gameObject.SetActive(false);
        }

        private static IEnumerator ClickBackground(Mouse mouse) => ClickAt(mouse, new Vector2(20, 20));

        private static IEnumerator SwipeToLastPage(Mouse mouse, GuiPagedScrollView pages)
        {
            for (int index = 1; index <= 2; ++index)
            {
                Vector2 center = new Vector2(Screen.width, Screen.height) * .5f;
                MouseState start = new MouseState { position = center + Vector2.right * 75 };
                MouseState end = new MouseState { position = center - Vector2.right * 75 };
                InputSystem.QueueStateEvent(mouse, start.WithButton(MouseButton.Left));
                yield return null;
                InputSystem.QueueStateEvent(mouse, end.WithButton(MouseButton.Left));
                yield return null;
                InputSystem.QueueStateEvent(mouse, end.WithButton(MouseButton.Left, false));
                yield return null;
                Assert.AreEqual(index, pages.CurrentIndex);
                yield return Until(() => pages.CurrentPage.anchoredPosition == Vector2.zero);
            }
        }

        private readonly Dictionary<int, Button> items = new();
        private Gamepad pad;
        private MenuScreen screen;
        private Button behind;

        private GuiCollection OpenCollection(int columns = 1)
        {
            pad = AddDevice<Gamepad>();
            MenuScreen template = Prefab<MenuScreen>("menu");
            template.InitialSelection = Button(template, "Button_Menu", Vector2.down * 71);
            Button(Prefab<MeterHud>("meter"), "Button_Hud", Vector2.down * 68);
            Button(Prefab<ConfirmDialog>("confirm"));
            CreateCollection(template, columns);
            StartGui();
            behind = Success(Gui.OpenHudAsync<MeterHud, int>(Gui, 0)).GetComponentInChildren<Button>();
            screen = Success(Gui.OpenScreenAsync<MenuScreen>());
            return Populate(screen);
        }

        private GuiCollection Populate(Component owner)
        {
            items.Clear();
            GuiCollection view = owner.GetComponentInChildren<GuiCollection>();
            view.Binding += (index, item) => items.Add(index, item.GetComponent<Button>());
            view.Unbinding += (index, item) => items.Remove(index);
            view.ResetCount(10);
            Events.SetSelectedGameObject(items[0].gameObject);
            return view;
        }

        [UnityTest]
        public IEnumerator ScreenNavigationVisitsEveryItemAndReturnsPastCompetingButtons([ValueSource(nameof(Columns))] int columns)
        {
            GuiCollection view = OpenCollection(columns);
            yield return null;
            Assert.IsTrue(behind.isActiveAndEnabled);
            Assert.IsTrue(screen.InitialSelection.isActiveAndEnabled);
            Assert.AreSame(screen, Gui.FocusedInterface);
            // Traverse alternate rows in opposite directions, then reverse the same route.
            int[] route = columns == 1
                ? new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 }
                : new[] { 0, 1, 3, 2, 4, 5, 7, 6, 8, 9 };
            int previous = route[0];
            int last = route.Length - 1;
            for (int step = 1; step <= 2 * last; ++step)
            {
                int expected = route[step <= last ? step : 2 * last - step];
                GamepadButton direction = previous / columns == expected / columns
                    ? (expected > previous ? GamepadButton.DpadRight : GamepadButton.DpadLeft)
                    : (expected > previous ? GamepadButton.DpadDown : GamepadButton.DpadUp);
                yield return Press(pad, direction);
                previous = expected;
                Assert.AreSame(items[expected].gameObject, Events.currentSelectedGameObject);
                Assert.That(expected, Is.InRange(view.FirstVisible, view.LastVisible));
            }
        }

        private GuiCollection OpenCrossAxisView(bool isHorizontal, GamepadButton input, string setup)
        {
            Config.ScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            bool isList = setup == "list" || setup == "pairedList" || setup == "horizontalList" || setup == "sliderList";
            GuiCollection view = OpenCollection(isList ? 1 : 2);
            if (setup == "pairedList")
            {
                view.Binding += (_, item) =>
                {
                    if (item.childCount != 0)
                    {
                        return;
                    }
                    Button first = item.GetComponent<Button>();
                    Button second = Button(item, "Button_Second", (isHorizontal ? Vector2.down : Vector2.right) * 40);
                    ((RectTransform)second.transform).sizeDelta = Vector2.one * 20;
                    first.navigation = isHorizontal
                        ? new Navigation { mode = Navigation.Mode.Explicit, selectOnDown = second }
                        : new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = second };
                    second.navigation = isHorizontal
                        ? new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = first }
                        : new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = first };
                };
            }
            else if (setup == "horizontalList" || setup == "verticalOnly" || setup == "noLinks")
            {
                Navigation.Mode mode = setup == "horizontalList" ? Navigation.Mode.Horizontal :
                    setup == "verticalOnly" ? Navigation.Mode.Vertical : Navigation.Mode.Explicit;
                view.Binding += (_, item) => item.GetComponent<Button>().navigation = new Navigation { mode = mode };
            }
            RectTransform viewport = (RectTransform)view.transform;
            view.IsHorizontal = isHorizontal;
            if (isHorizontal)
            {
                viewport.sizeDelta = new Vector2(120, 160);
            }
            if (view is GuiList && isHorizontal)
            {
                view.Binding += (_, item) => item.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 40);
            }
            if (view is GuiGrid grid)
            {
                grid.CellSize = isHorizontal ? new Vector2(40, 80) : new Vector2(80, 40);
                grid.ItemsPerLine = setup == "resize" ? 0 : 2;
            }
            Button outside = (Button)screen.InitialSelection;
            outside.interactable = setup == "outside" || setup == "explicitExit" ||
                setup == "offscreenButton" || setup == "clippedButton";
            Vector2 across = isHorizontal ? Vector2.down : Vector2.right;
            int sign = input == GamepadButton.DpadUp || input == GamepadButton.DpadLeft ? -1 : 1;
            if (setup == "clippedButton")
            {
                RectMask2D mask = Child<RectMask2D>(screen, "Mask_Outside");
                outside.transform.SetParent(mask.transform, false);
            }
            ((RectTransform)outside.transform).anchoredPosition = across * sign * (setup == "offscreenButton" ? Screen.width : 140);
            view.ResetCount(61);
            return view;
        }

        private void PrepareGap(GuiCollection view, int from, bool isForward, bool isAtEnd)
        {
            if (isAtEnd)
            {
                view.Remove(8, view.Count - 8);
            }
            if (!isForward)
            {
                view.ScrollTo(from, GuiAlignment.Start, false).Forget();
            }
            int unavailable = from + (isForward ? 2 : -2);
            items[unavailable].interactable = items[unavailable + 1].interactable = false;
            screen.InitialSelection.interactable = true;
            ((RectTransform)screen.InitialSelection.transform).anchoredPosition =
                (isForward ? Vector2.down : Vector2.up) * 140;
        }

        [UnityTest]
        public IEnumerator CrossAxisNavigationFollowsTheSelectedRecordInItsCurrentLine(
            [ValueSource(nameof(CrossAxisCases))] (bool isHorizontal, int from, GamepadButton input, int? to, string setup) scenario)
        {
            (bool isHorizontal, int from, GamepadButton input, int? to, string setup) = scenario;
            Mouse mouse = AddDevice<Mouse>();
            GuiCollection view = OpenCrossAxisView(isHorizontal, input, setup);
            if (from == 60)
            {
                view.ScrollTo(from, GuiAlignment.End, false).Forget();
            }
            Button source = items[from];
            Selectable inner = null;
            bool hasGap = setup == "gap" || setup == "boundEnd";
            if (hasGap)
            {
                PrepareGap(view, from, input == GamepadButton.DpadDown, setup == "boundEnd");
            }
            else if (setup == "sliderList" || setup == "sliderGrid")
            {
                inner = Child<Slider>(source, "Slider_Value");
                ((RectTransform)inner.transform).sizeDelta = new Vector2(36, 24);
                view.Refresh(from, 1);
            }
            else if (setup == "inside" || setup == "insideAway")
            {
                Vector2 direction = input == GamepadButton.DpadRight ? Vector2.right : Vector2.down;
                bool isAlongScrollAxis = isHorizontal == (input == GamepadButton.DpadRight);
                Vector2 offset = direction * (isAlongScrollAxis ? 10 : 18);
                source.navigation = new Navigation { mode = Navigation.Mode.None };
                inner = Button(source, "Button_Inner", offset);
                source = Button(source, "Button_First", -offset);
                ((RectTransform)inner.transform).sizeDelta = ((RectTransform)source.transform).sizeDelta =
                    Vector2.one * (isAlongScrollAxis ? 12 : 20);
                view.Refresh(from, 1);
            }
            else if (setup == "explicitExit")
            {
                source.navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnDown = screen.InitialSelection,
                    selectOnRight = screen.InitialSelection
                };
            }
            int clicks = 0;
            source.onClick.AddListener(() => ++clicks);
            GameObject selected = inner is Slider ? inner.gameObject : source.gameObject;
            Events.SetSelectedGameObject(selected);
            yield return null;

            bool shouldScrollAway = !hasGap && setup != "visible" && setup != "inside" && setup != "pairedList";
            if (setup == "wheel")
            {
                MouseState wheel = new MouseState
                {
                    position = new Vector2(Screen.width, Screen.height) * .5f,
                    scroll = Vector2.down * 720
                };
                InputSystem.QueueStateEvent(mouse, wheel);
                yield return null;
            }
            else if (shouldScrollAway)
            {
                ConfirmDialog dialog = setup == "dialog" ? Success(Gui.OpenDialogAsync<ConfirmDialog, bool>(screen)) : null;
                view.ScrollTo(from == 60 ? 0 : 50, GuiAlignment.Start, false).Forget();
                if (dialog != null)
                {
                    UniTask close = dialog.CloseAsync();
                    yield return Until(() => close.Status.IsCompleted());
                }
                if (setup == "resize")
                {
                    ((RectTransform)view.transform).sizeDelta += isHorizontal ? Vector2.up * 80 : Vector2.right * 80;
                }
            }
            yield return null;
            Assert.AreSame(selected, Events.currentSelectedGameObject);
            if (setup == "gap")
            {
                Assert.IsFalse(items.ContainsKey(input == GamepadButton.DpadDown ? 8 : 1));
            }
            if (shouldScrollAway)
            {
                Assert.That(from, Is.Not.InRange(view.FirstVisible, view.LastVisible));
            }

            if (setup == "pairedList")
            {
                for (int index = to.Value; index < view.Count; ++index)
                {
                    yield return Press(pad, input);
                    Assert.That(index, Is.InRange(view.FirstVisible, view.LastVisible));
                    Assert.IsTrue(Events.currentSelectedGameObject.transform.IsChildOf(items[index].transform),
                        $"Expected a control in record {index}.");
                }
                yield break;
            }

            yield return Press(pad, input);
            Assert.AreEqual(input == GamepadButton.South ? 1 : 0, clicks);
            if (setup == "gap")
            {
                // Without sufficient buffer the next control need not be reachable yet.
                Assert.IsTrue(Events.currentSelectedGameObject.transform.IsChildOf(view.transform));
                yield break;
            }
            if (to == null)
            {
                Assert.AreSame(screen.InitialSelection.gameObject, Events.currentSelectedGameObject);
                yield break;
            }
            int expected = to.Value;
            if (input != GamepadButton.South)
            {
                Assert.That(expected, Is.InRange(view.FirstVisible, view.LastVisible));
            }
            Assert.AreSame(inner != null ? inner.gameObject : items[expected].gameObject, Events.currentSelectedGameObject);
        }

        [UnityTest]
        public IEnumerator HeldMovePreservesExplicitTargetAndRuntimeTintAfterRestrictedInput()
        {
            OpenCollection();
            Events.GetComponent<InputSystemUIInputModule>().moveRepeatDelay = 10;
            yield return null;
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.DpadDown));
            yield return null;
            Button current = items[1];
            Assert.AreSame(current.gameObject, Events.currentSelectedGameObject);
            Navigation links = new Navigation { mode = Navigation.Mode.Explicit, selectOnDown = behind };
            current.navigation = links;
            ColorBlock colors = current.colors;
            colors.fadeDuration = 0;
            current.colors = colors;
            current.targetGraphic.canvasRenderer.SetColor(Color.magenta);
            yield return null;
            Assert.AreSame(current.gameObject, Events.currentSelectedGameObject);
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return null;
            Assert.AreSame(behind, current.navigation.selectOnDown);
            Assert.AreEqual(links, current.navigation);
            Assert.AreEqual(Color.magenta, current.targetGraphic.canvasRenderer.GetColor());
        }

        [UnityTest]
        public IEnumerator ClosingDialogKeepsTheLastRowShownByItsHandler()
        {
            Mouse mouse = AddDevice<Mouse>();
            GuiCollection view = OpenCollection();
            Button row = items[1];
            ConfirmDialog dialog = null;
            row.onClick.AddListener(() => dialog = Success(Gui.OpenDialogAsync<ConfirmDialog, bool>(screen)));
            yield return Click(mouse);
            Assert.AreSame(dialog, Gui.FocusedInterface);
            dialog.GetComponentInChildren<Button>().onClick.AddListener(() =>
            {
                view.Insert(view.Count, 1);
                view.ScrollTo(view.Count - 1, GuiAlignment.End, false).Forget();
                dialog.Confirm();
            });
            yield return Click(mouse);
            yield return Until(() => Gui.FocusedInterface == screen);
            yield return null;
            Assert.AreSame(row.gameObject, Events.currentSelectedGameObject);
            Assert.AreEqual(11, view.Count);
            Assert.IsTrue(view.IsAtEnd);
            Assert.AreEqual(10, view.LastVisible);
        }

        [UnityTest]
        public IEnumerator NavigationAfterDialogContinuesFromTheOffscreenRecordUnlessRemoved()
        {
            GuiCollection view = OpenCollection();
            yield return null;
            yield return Press(pad, GamepadButton.DpadDown);
            Button remembered = items[1];
            Assert.AreSame(remembered.gameObject, Events.currentSelectedGameObject);
            ConfirmDialog dialog = Success(Gui.OpenDialogAsync<ConfirmDialog, bool>(screen));
            view.Insert(0, 2);
            view.ScrollTo(9, GuiAlignment.Start, false).Forget();
            Events.GetComponent<InputSystemUIInputModule>().moveRepeatDelay = 10;
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.DpadDown));
            yield return null;
            UniTask close = dialog.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsTrue(items.ContainsKey(3), "The selected record was recycled while covered.");
            Assert.AreSame(remembered, items[3]);
            Assert.AreSame(remembered.gameObject, Events.currentSelectedGameObject);
            yield return null;
            Assert.AreEqual(9, view.FirstVisible);
            Assert.IsFalse(items.ContainsKey(4));
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return null;
            yield return Press(pad, GamepadButton.DpadDown);
            Assert.AreSame(items[4].gameObject, Events.currentSelectedGameObject);
            Assert.That(4, Is.InRange(view.FirstVisible, view.LastVisible));

            dialog = Success(Gui.OpenDialogAsync<ConfirmDialog, bool>(screen));
            view.Remove(4, 1);
            view.ScrollTo(9, GuiAlignment.End, false).Forget();
            close = dialog.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.AreSame(screen.InitialSelection.gameObject, Events.currentSelectedGameObject);
            Assert.IsFalse(items.ContainsKey(4));
            yield return Press(pad, GamepadButton.DpadUp);
            Assert.IsTrue(Events.currentSelectedGameObject.transform.IsChildOf(view.transform));
        }

        [UnityTest]
        public IEnumerator NavigationAfterHudClickRevealsTheRememberedWindowRow()
        {
            Mouse mouse = AddDevice<Mouse>();
            pad = AddDevice<Gamepad>();
            Config.ScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            Button(Prefab<MeterHud>("meter"));
            PanelWindow template = Prefab<PanelWindow>("panel");
            ((RectTransform)template.transform).anchoredPosition = Vector2.right * 160;
            CreateCollection(template, 1);
            StartGui();
            Button hud = Success(Gui.OpenHudAsync<MeterHud, int>(Gui, 0)).GetComponentInChildren<Button>();
            hud.navigation = new Navigation { mode = Navigation.Mode.None };
            bool wasClicked = false;
            hud.onClick.AddListener(() => wasClicked = true);
            PanelWindow window = Success(Gui.OpenWindowAsync<PanelWindow>(Gui));
            GuiCollection list = Populate(window);
            yield return null;
            yield return Click(mouse);
            Assert.IsTrue(wasClicked);
            Assert.IsNull(Events.currentSelectedGameObject);
            list.ScrollTo(6, GuiAlignment.Start, false).Forget();
            yield return Press(pad, GamepadButton.DpadDown);
            Assert.AreSame(items[0].gameObject, Events.currentSelectedGameObject);
            Assert.AreEqual(0, list.FirstVisible);
        }

        [UnityTest]
        public IEnumerator PointerSelectionOfAPartialRowDoesNotScrollWithADirectionHeld()
        {
            Mouse mouse = AddDevice<Mouse>();
            Config.ScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            GuiCollection view = OpenCollection();
            ((RectTransform)view.transform).sizeDelta = new Vector2(160, 100);
            Events.GetComponent<InputSystemUIInputModule>().moveRepeatDelay = 10;
            yield return null;
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.DpadDown));
            yield return null;
            Assert.AreSame(items[1].gameObject, Events.currentSelectedGameObject);
            yield return ClickAt(mouse, new Vector2(Screen.width, Screen.height) * .5f + Vector2.down * 40);
            Assert.AreSame(items[2].gameObject, Events.currentSelectedGameObject);
            Assert.IsTrue(view.IsAtStart);
        }

        [UnityTest]
        public IEnumerator FirstInputRevealsTheRememberedRecordWithoutMovingOrSubmitting(
            [ValueSource(nameof(SubmitModes))] bool shouldSubmit)
        {
            Mouse mouse = AddDevice<Mouse>();
            GuiCollection view = OpenCollection();
            view.Insert(view.Count, 90);
            yield return Click(mouse);
            Button row = items[1];
            Assert.AreSame(row.gameObject, Events.currentSelectedGameObject);
            int clicks = 0;
            row.onClick.AddListener(() => ++clicks);
            yield return ClickBackground(mouse);
            Assert.IsNull(Events.currentSelectedGameObject);
            view.ScrollTo(60, GuiAlignment.Start, false).Forget();
            Assert.AreEqual(60, view.FirstVisible);
            Assert.IsFalse(items.ContainsKey(2));

            yield return Press(pad, shouldSubmit ? GamepadButton.South : GamepadButton.DpadDown);
            Assert.AreSame(row.gameObject, Events.currentSelectedGameObject);
            Assert.AreEqual(0, clicks);
            Assert.That(1, Is.InRange(view.FirstVisible, view.LastVisible));
            yield return Press(pad, GamepadButton.DpadDown);
            Assert.AreSame(items[2].gameObject, Events.currentSelectedGameObject);
        }

        [UnityTest]
        public IEnumerator RestoringTheNestedRowRevealsItsListAndPageOnly()
        {
            Mouse mouse = AddDevice<Mouse>();
            GuiCollection list = OpenCollection();
            GuiPagedScrollView pages = Child<GuiPagedScrollView>(screen, "ScrollView_Menu");
            ((RectTransform)pages.transform).sizeDelta = new Vector2(360, 160);
            pages.gameObject.AddComponent<RectMask2D>();
            RectTransform first = Child<RectTransform>(pages, "Page_First");
            list.transform.SetParent(first, false);
            ((RectTransform)list.transform).anchoredPosition = Vector2.left * 90;
            GuiList other = Child<GuiList>(first, "List_Other");
            ((RectTransform)other.transform).sizeDelta = new Vector2(160, 120);
            ((RectTransform)other.transform).anchoredPosition = Vector2.right * 90;
            other.ItemTemplate = list.ItemTemplate;
            other.ResetCount(100);
            Child<RectTransform>(pages, "Page_Second");
            yield return null;
            yield return ClickBackground(mouse);
            Assert.IsNull(Events.currentSelectedGameObject);
            list.ScrollTo(6, GuiAlignment.Start, false).Forget();
            other.ScrollTo(40, GuiAlignment.Start, false).Forget();
            pages.ShowPage(1, false);

            yield return Press(pad, GamepadButton.South);
            Assert.AreSame(items[0].gameObject, Events.currentSelectedGameObject);
            Assert.AreEqual(0, list.FirstVisible);
            Assert.AreEqual(0, pages.CurrentIndex);
            yield return Until(() => pages.CurrentPage.anchoredPosition == Vector2.zero);
            Assert.AreEqual(40, other.FirstVisible);
        }

        [UnityTest]
        public IEnumerator InputAfterRemovalRestoresTheFallbackWithoutFollowingTheReusedRow()
        {
            Mouse mouse = AddDevice<Mouse>();
            GuiCollection list = OpenCollection();
            yield return Click(mouse);
            yield return ClickBackground(mouse);
            list.Remove(1, 1);
            list.ScrollTo(6, GuiAlignment.Start, false).Forget();
            Assert.IsFalse(items.ContainsKey(1));
            yield return Press(pad, GamepadButton.DpadDown);
            Assert.AreSame(screen.InitialSelection.gameObject, Events.currentSelectedGameObject);
            Assert.AreEqual(6, list.FirstVisible);
        }

        [UnityTest]
        public IEnumerator ReenablingNavigationAndShowingTheScreenKeepTheScrollPositionWithAHeldDirection()
        {
            Mouse mouse = AddDevice<Mouse>();
            Button(Prefab<PageScreen>("page"));
            GuiCollection list = OpenCollection();
            Events.GetComponent<InputSystemUIInputModule>().moveRepeatDelay = 10;
            yield return null;
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.DpadDown));
            yield return null;
            Assert.AreSame(items[1].gameObject, Events.currentSelectedGameObject);
            Gui.IsNavigationEnabled = false;
            yield return ClickBackground(mouse);
            Assert.IsNull(Events.currentSelectedGameObject);
            list.ScrollTo(6, GuiAlignment.Start, false).Forget();
            Gui.IsNavigationEnabled = true;
            yield return null;
            yield return null;
            Assert.AreSame(items[1].gameObject, Events.currentSelectedGameObject);
            Assert.AreEqual(6, list.FirstVisible);

            PageScreen top = Success(Gui.OpenScreenAsync<PageScreen, int>(1));
            yield return null;
            UniTask close = top.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            yield return null;
            Assert.AreSame(items[1].gameObject, Events.currentSelectedGameObject);
            Assert.AreEqual(6, list.FirstVisible);
        }

        private GuiPagedScrollView OpenPages()
        {
            pad = AddDevice<Gamepad>();
            Config.ScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            MenuScreen template = Prefab<MenuScreen>("menu");
            GuiPagedScrollView pages = Child<GuiPagedScrollView>(template, "ScrollView_Menu");
            ((RectTransform)pages.transform).sizeDelta = new Vector2(200, 160);
            pages.gameObject.AddComponent<Image>();
            pages.gameObject.AddComponent<RectMask2D>();
            template.InitialSelection = Button(Child<RectTransform>(pages, "Page_1"));
            Button(Child<RectTransform>(pages, "Page_2"));
            Button(Child<RectTransform>(pages, "Page_3"));
            Button(Prefab<ConfirmDialog>("confirm"));
            StartGui();
            screen = Success(Gui.OpenScreenAsync<MenuScreen>());
            return screen.GetComponentInChildren<GuiPagedScrollView>();
        }

        [UnityTest]
        public IEnumerator FirstInputAfterSwipeReturnsToTheRememberedPageWithoutMovingOrSubmitting(
            [ValueSource(nameof(SubmitModes))] bool shouldSubmit)
        {
            Mouse mouse = AddDevice<Mouse>();
            GuiPagedScrollView pages = OpenPages();
            yield return Click(mouse);
            int clicks = 0;
            screen.InitialSelection.GetComponent<Button>().onClick.AddListener(() => ++clicks);
            yield return SwipeToLastPage(mouse, pages);
            Assert.IsNull(Events.currentSelectedGameObject);
            Assert.AreEqual(2, pages.CurrentIndex);

            yield return Press(pad, shouldSubmit ? GamepadButton.South : GamepadButton.DpadRight);
            Assert.AreSame(screen.InitialSelection.gameObject, Events.currentSelectedGameObject);
            Assert.AreEqual(0, clicks);
            Assert.AreEqual(0, pages.CurrentIndex);
            yield return Until(() => pages.CurrentPage.anchoredPosition == Vector2.zero);
        }

        [UnityTest]
        public IEnumerator DialogKeepsTheChosenPageUntilNavigationSelectsAnother([ValueSource(nameof(PageChanges))] string change)
        {
            Mouse mouse = AddDevice<Mouse>();
            GuiPagedScrollView pages = OpenPages();
            yield return Click(mouse);
            Assert.AreSame(screen.InitialSelection.gameObject, Events.currentSelectedGameObject);
            if (change != "command")
            {
                yield return SwipeToLastPage(mouse, pages);
            }

            ConfirmDialog dialog = Success(Gui.OpenDialogAsync<ConfirmDialog, bool>(screen));
            if (change == "command")
            {
                pages.ShowPage(2, false);
            }
            if (change == "swipeWithHeldDirection")
            {
                Events.GetComponent<InputSystemUIInputModule>().moveRepeatDelay = 10;
                InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.DpadRight));
            }
            yield return null;
            Assert.AreEqual(2, pages.CurrentIndex);
            UniTask close = dialog.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            yield return null;
            Assert.AreSame(screen.InitialSelection.gameObject, Events.currentSelectedGameObject);
            Assert.AreEqual(2, pages.CurrentIndex);
            Assert.AreEqual(Vector2.zero, pages.CurrentPage.anchoredPosition);
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return null;
            yield return Press(pad, GamepadButton.DpadRight);
            Assert.AreEqual(1, pages.CurrentIndex);
            Assert.IsTrue(Events.currentSelectedGameObject.transform.IsChildOf(pages.CurrentPage));
            yield return Until(() => pages.CurrentPage.anchoredPosition == Vector2.zero);
        }

        [UnityTest]
        public IEnumerator ScreenNavigationSwitchesPagesAndSubmitsTabs()
        {
            pad = AddDevice<Gamepad>();
            MenuScreen template = Prefab<MenuScreen>("menu");
            GuiPagedScrollView pages = Child<GuiPagedScrollView>(template, "ScrollView_Menu");
            pages.gameObject.AddComponent<RectMask2D>();
            template.InitialSelection = Button(Child<RectTransform>(pages, "Page_1"));
            Button(Child<RectTransform>(pages, "Page_2"));
            GuiTabBar bar = Child<GuiTabBar>(template, "TabBar_Menu");
            GuiTabPage[] pairs = new GuiTabPage[2];
            for (int i = 0; i < pairs.Length; ++i)
            {
                GuiTab tab = Child<GuiTab>(bar, $"Tab_{i}");
                ((RectTransform)tab.transform).anchoredPosition = new Vector2(i * 120, -180);
                pairs[i] = new GuiTabPage { tab = tab, page = Child<RectTransform>(bar, $"Page_{i}").gameObject };
            }
            bar.Configure(pairs);
            StartGui();
            screen = Success(Gui.OpenScreenAsync<MenuScreen>());
            pages = screen.GetComponentInChildren<GuiPagedScrollView>();
            bar = screen.GetComponentInChildren<GuiTabBar>();
            yield return null;
            yield return Press(pad, GamepadButton.DpadRight);
            Assert.AreEqual(1, pages.CurrentIndex);
            Assert.AreSame(pages.CurrentPage.GetComponentInChildren<Button>().gameObject, Events.currentSelectedGameObject);
            yield return Until(() => pages.CurrentPage.anchoredPosition == Vector2.zero);
            yield return Press(pad, GamepadButton.DpadDown);
            yield return Press(pad, GamepadButton.DpadRight);
            Assert.AreEqual(0, bar.CurrentIndex);
            yield return Press(pad, GamepadButton.South);
            Assert.AreEqual(1, bar.CurrentIndex);
            Assert.AreSame(screen, Gui.FocusedInterface);
        }
    }
}
