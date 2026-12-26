using System.Collections;
using System.Threading;
using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.Gui
{
    [Category("Behavior")]
    public sealed class GuiScreenTests : GuiFixture
    {
        [UnityTest]
        public IEnumerator DelayedScreenLeavesCurrentClickableUntilSuccessAndDoesNotDelayDialog()
        {
            Mouse mouse = AddDevice<Mouse>();
            Button(Prefab<HomeScreen>("home"));
            Prefab<PromptDialog>("prompt");
            ControlledLoader loader = new ControlledLoader();
            StartGui(loader);
            HomeScreen home = Success(Gui.OpenScreenAsync<HomeScreen, int>(1));
            int clicks = 0;
            home.GetComponentInChildren<UnityEngine.UI.Button>().onClick.AddListener(() => ++clicks);

            UniTask<GuiResult<MapScreen>> failed = Gui.OpenScreenAsync<MapScreen, int>(1);
            yield return Click(mouse);
            Assert.AreEqual(1, clicks);
            loader.Loads[0].Fail("offline", null);
            Assert.AreEqual(GuiStatus.Failed, failed.GetAwaiter().GetResult().Status);
            Assert.IsTrue(home.GetComponent<Canvas>().enabled);

            using CancellationTokenSource cancellation = new();
            UniTask<GuiResult<MapScreen>> canceled = Gui.OpenScreenAsync<MapScreen, int>(2, cancellation.Token);
            cancellation.Cancel();
            Assert.AreEqual(GuiStatus.Canceled, canceled.GetAwaiter().GetResult().Status);
            loader.Loads[1].Cancel();
            Assert.IsTrue(home.GetComponent<Canvas>().enabled);

            UniTask<GuiResult<MapScreen>> opening = Gui.OpenScreenAsync<MapScreen, int>(3);
            yield return Click(mouse);
            Assert.AreEqual(2, clicks);
            PromptDialog prompt = Success(Gui.OpenDialogAsync<PromptDialog, int>(Gui));
            Assert.IsTrue(prompt.GetComponent<Canvas>().enabled);
            loader.Loads[2].Succeed(Prefab<MapScreen>());
            MapScreen map = Success(opening);
            Assert.IsTrue(prompt.GetComponent<Canvas>().enabled);
            Assert.Greater(prompt.GetComponent<Canvas>().sortingOrder, map.GetComponent<Canvas>().sortingOrder);
            Assert.IsFalse(home.GetComponent<Canvas>().enabled);
            Assert.IsTrue(map.GetComponent<Canvas>().enabled);
            Assert.AreEqual(1, home.Shows);
        }

        [UnityTest]
        public IEnumerator AdjacentRequestsMergeButInterveningScreensAndCloseRunInOrder()
        {
            Prefab<PageScreen>("page");
            Prefab<HomeScreen>("home");
            ControlledLoader loader = new ControlledLoader();
            StartGui(loader);
            HomeScreen home = Success(Gui.OpenScreenAsync<HomeScreen, int>(1));
            UniTask<GuiResult<MapScreen>> first = Gui.OpenScreenAsync<MapScreen, int>(1);
            UniTask<GuiResult<MapScreen>> same = Gui.OpenScreenAsync<MapScreen, int>(2);
            using CancellationTokenSource cancellation = new();
            UniTask<GuiResult<HomeScreen>> canceled = Gui.OpenScreenAsync<HomeScreen, int>(9, cancellation.Token);
            UniTask<GuiResult<PageScreen>> page = Gui.OpenScreenAsync<PageScreen, int>(4);
            UniTask closing = home.CloseAsync();
            UniTask<GuiResult<MapScreen>> back = Gui.OpenScreenAsync<MapScreen, int>(5);
            cancellation.Cancel();
            Assert.AreEqual(GuiStatus.Canceled, canceled.GetAwaiter().GetResult().Status);
            Assert.IsFalse(page.Status.IsCompleted());
            Assert.IsFalse(closing.Status.IsCompleted());
            Assert.AreEqual(1, home.Parameter);

            loader.Loads[0].Succeed(Prefab<MapScreen>());
            MapScreen map = Success(first);
            Assert.AreSame(map, Success(same));
            Assert.AreEqual(2, map.Parameter);
            Assert.IsTrue(Success(page).GetComponent<Canvas>().enabled);
            Assert.IsFalse(map.GetComponent<Canvas>().enabled);
            yield return Until(() => back.Status.IsCompleted());
            Assert.IsTrue(closing.Status.IsCompleted());
            Assert.IsTrue(home == null);
            Assert.AreSame(map, Success(back));
            Assert.AreEqual(5, map.Parameter);
            Assert.IsTrue(map.GetComponent<Canvas>().enabled);
            yield return Until(() => Instances<PageScreen>().Length == 0);
            Assert.AreEqual(1, loader.Loads.Count);
        }

        [UnityTest]
        public IEnumerator ReopeningBottomClosesAllAboveAndLastCloseRestoresHud()
        {
            Prefab<HomeScreen>("home");
            Prefab<PageScreen>("page");
            Prefab<StatusHud>("status");
            Button(Prefab<MeterHud>("meter"));
            Mouse mouse = AddDevice<Mouse>();
            StartGui();
            MeterHud meter = Success(Gui.OpenHudAsync<MeterHud, int>(Gui, 0));
            int clicks = 0;
            meter.GetComponentInChildren<UnityEngine.UI.Button>().onClick.AddListener(() => ++clicks);
            yield return Click(mouse);
            Assert.AreEqual(1, clicks);
            HomeScreen home = Success(Gui.OpenScreenAsync<HomeScreen, int>(1));
            Assert.AreSame(home, Success(Gui.OpenScreenAsync<HomeScreen, int>(2)));
            Assert.AreEqual(2, home.Parameter);
            Assert.AreEqual(1, home.Shows);
            StatusHud hud = Success(Gui.OpenHudAsync<StatusHud, int>(Gui, 2));
            Assert.IsFalse(hud.GetComponent<Canvas>().enabled);
            Assert.IsTrue(meter.GetComponent<Canvas>().enabled);
            yield return Click(mouse);
            Assert.AreEqual(1, clicks);
            PageScreen middle = Success(Gui.OpenScreenAsync<PageScreen, int>(1));
            PageScreen top = Success(Gui.OpenScreenAsync<PageScreen, int>(2));
            Assert.IsFalse(middle.GetComponent<Canvas>().enabled);
            Assert.IsTrue(top.GetComponent<Canvas>().enabled);
            UniTask<GuiResult<HomeScreen>> back = Gui.OpenScreenAsync<HomeScreen, int>(3);
            yield return Until(() => back.Status.IsCompleted());
            Assert.AreSame(home, Success(back));
            yield return Until(() => top == null && middle == null);
            Assert.AreEqual(3, home.Parameter);
            Assert.AreEqual(2, home.Shows);
            Assert.IsTrue(Gui.IsBlocking);
            UniTask close = home.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsTrue(hud.GetComponent<Canvas>().enabled);
            Assert.IsFalse(Gui.IsBlocking);
            yield return Click(mouse);
            Assert.AreEqual(2, clicks);
        }
    }

    [GuiContent("home")]
    public sealed class HomeScreen : ScreenBase<int>
    {
        public int Parameter { get; private set; }
        public int Shows { get; private set; }

        protected override void OnParameters(int parameter) => Parameter = parameter;
        protected override void OnShow() => ++Shows;
    }

    [GuiContent("map")]
    public sealed class MapScreen : ScreenBase<int>
    {
        public int Parameter { get; private set; }

        protected override void OnParameters(int parameter) => Parameter = parameter;
    }

    [GuiContent("page", AllowsMultiple = true)]
    public sealed class PageScreen : ScreenBase<int> { }
}
