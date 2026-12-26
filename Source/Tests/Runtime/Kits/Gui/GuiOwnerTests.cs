using System.Collections;
using System.Threading;
using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Tests.Gui
{
    [Category("Behavior")]
    public sealed class GuiOwnerTests : GuiFixture
    {
        [UnityTest]
        public IEnumerator DescendantsPreserveStateAcrossHidingAndCloseTogether()
        {
            Prefab<HomeScreen>("home");
            Prefab<PageScreen>("page");
            PromptDialog template = Prefab<PromptDialog>("prompt");
            InputField(template);
            ScrollView(template);
            StartGui();
            HomeScreen home = Success(Gui.OpenScreenAsync<HomeScreen, int>(1));
            PromptDialog child = Success(Gui.OpenDialogAsync<PromptDialog, int>(home));
            PromptDialog leaf = Success(Gui.OpenDialogAsync<PromptDialog, int>(child));
            UniTask<GuiResult<int>> choice = leaf.WaitAsync();
            leaf.GetComponentInChildren<TMP_InputField>().text = "saved";
            Canvas.ForceUpdateCanvases();
            leaf.GetComponentInChildren<ScrollRect>().verticalNormalizedPosition = 0.3f;
            PageScreen page = Success(Gui.OpenScreenAsync<PageScreen, int>(0));
            PromptDialog hidden = Success(Gui.OpenDialogAsync<PromptDialog, int>(leaf));
            PromptDialog[] descendants = { child, leaf, hidden };
            foreach (PromptDialog dialog in descendants)
            {
                Assert.IsFalse(dialog.GetComponent<Canvas>().enabled);
                Assert.IsTrue(dialog.gameObject.activeInHierarchy);
            }
            UniTask back = page.CloseAsync();
            yield return Until(() => back.Status.IsCompleted());
            foreach (PromptDialog dialog in descendants)
            {
                Assert.IsTrue(dialog.GetComponent<Canvas>().enabled);
            }
            Assert.AreEqual("saved", leaf.GetComponentInChildren<TMP_InputField>().text);
            Assert.AreEqual(0.3f, leaf.GetComponentInChildren<ScrollRect>().verticalNormalizedPosition, 0.01f);
            Assert.IsFalse(choice.Status.IsCompleted());
            UniTask close = home.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsEmpty(Instances<PromptDialog>());
            Assert.AreEqual(GuiStatus.Canceled, choice.GetAwaiter().GetResult().Status);
        }

        [UnityTest]
        public IEnumerator EarlierOwnerClosingDuringSharedEntranceInvalidatesOnlyItsOwnRequest()
        {
            Prefab<MeterHud>("meter");
            Prefab<StatusHud>("status").gameObject.AddComponent<ControlledTransition>();
            StartGui();
            MeterHud earlier = Success(Gui.OpenHudAsync<MeterHud, int>(Gui, 1));
            MeterHud latest = Success(Gui.OpenHudAsync<MeterHud, int>(Gui, 2));
            UniTask<GuiResult<StatusHud>> first = Gui.OpenHudAsync<StatusHud, int>(earlier, 1);
            UniTask<GuiResult<StatusHud>> second = Gui.OpenHudAsync<StatusHud, int>(latest, 2);
            using CancellationTokenSource cancellation = new();
            UniTask<GuiResult<StatusHud>> third = Gui.OpenHudAsync<StatusHud, int>(Gui, 3, cancellation.Token);
            cancellation.Cancel();
            Assert.AreEqual(GuiStatus.Canceled, third.GetAwaiter().GetResult().Status);
            UniTask close = earlier.CloseAsync();
            yield return Until(() => close.Status.IsCompleted() && second.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Canceled, first.GetAwaiter().GetResult().Status);
            StatusHud hud = Success(second);
            Assert.AreEqual(2, hud.Parameter);
            close = latest.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsTrue(hud == null);
        }

        [UnityTest]
        public IEnumerator ClosingHiddenOwnerSkipsExitsAndLateCancellationCannotCloseAnOpenedInterface()
        {
            Prefab<HomeScreen>("home");
            Prefab<PageScreen>("page");
            ControlledTransition transition = Prefab<PromptDialog>("prompt").gameObject.AddComponent<ControlledTransition>();
            transition.shouldHoldExit = true;
            StartGui();
            using CancellationTokenSource token = new();
            HomeScreen home = Success(Gui.OpenScreenAsync<HomeScreen, int>(1, token.Token));
            token.Cancel();
            Assert.IsTrue(home.GetComponent<Canvas>().enabled);
            PageScreen page = Success(Gui.OpenScreenAsync<PageScreen, int>(1));
            using CancellationTokenSource late = new();
            PromptDialog dialog = Success(Gui.OpenDialogAsync<PromptDialog, int>(home, false, late.Token));
            late.Cancel();
            Assert.IsFalse(dialog.GetComponent<Canvas>().enabled);
            UniTask<GuiResult<int>> waiting = dialog.WaitAsync();
            UniTask close = home.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Canceled, waiting.GetAwaiter().GetResult().Status);
            Assert.IsTrue(dialog == null);
            Assert.IsTrue(page.GetComponent<Canvas>().enabled);
        }

        [UnityTest]
        public IEnumerator ClosingOwnerCancelsPendingAndRejectsNewChildren()
        {
            Prefab<StatusHud>("status");
            ControlledLoader loader = new ControlledLoader();
            StartGui(loader);
            StatusHud owner = Success(Gui.OpenHudAsync<StatusHud, int>(Gui, 1));
            UniTask<GuiResult<MeterHud>> pending = Gui.OpenHudAsync<MeterHud, int>(owner, 2);
            UniTask close = owner.CloseAsync();
            Assert.AreEqual(GuiStatus.Canceled, pending.GetAwaiter().GetResult().Status);
            Assert.AreEqual(GuiStatus.Canceled, Gui.OpenHudAsync<MeterHud, int>(owner, 3).GetAwaiter().GetResult().Status);
            yield return Until(() => close.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Canceled, Gui.OpenHudAsync<MeterHud, int>(owner, 4).GetAwaiter().GetResult().Status);
            loader.Loads[0].Succeed(Prefab<MeterHud>());
            Assert.AreEqual(1, loader.Loads[0].Releases);
            Assert.IsEmpty(Instances<MeterHud>());
        }

        [UnityTest]
        public IEnumerator ReopeningHudMovesItForwardChangesOwnerAndRejectsCycles()
        {
            Prefab<MeterHud>("meter");
            Prefab<StatusHud>("status");
            StartGui();
            MeterHud a = Success(Gui.OpenHudAsync<MeterHud, int>(Gui, 1));
            StatusHud hud = Success(Gui.OpenHudAsync<StatusHud, int>(a, 2));
            MeterHud b = Success(Gui.OpenHudAsync<MeterHud, int>(Gui, 3));
            Assert.Greater(b.GetComponent<Canvas>().sortingOrder, hud.GetComponent<Canvas>().sortingOrder);
            Assert.AreSame(hud, Success(Gui.OpenHudAsync<StatusHud, int>(b, 4)));
            Assert.Greater(hud.GetComponent<Canvas>().sortingOrder, b.GetComponent<Canvas>().sortingOrder);
            MeterHud child = Success(Gui.OpenHudAsync<MeterHud, int>(hud, 5));
            MeterHud leaf = Success(Gui.OpenHudAsync<MeterHud, int>(child, 6));
            Assert.AreSame(hud, Success(Gui.OpenHudAsync<StatusHud, int>(hud, 7)));
            Assert.AreSame(hud, Success(Gui.OpenHudAsync<StatusHud, int>(leaf, 8)));
            UniTask first = a.CloseAsync();
            yield return Until(() => first.Status.IsCompleted());
            Assert.AreEqual(8, hud.Parameter);
            Assert.IsTrue(hud.GetComponent<Canvas>().enabled);
            UniTask second = b.CloseAsync();
            yield return Until(() => second.Status.IsCompleted());
            Assert.IsTrue(hud == null && child == null && leaf == null);
        }
    }
}
