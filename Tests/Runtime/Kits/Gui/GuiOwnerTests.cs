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
            Prefab<ScreenHome>("home");
            Prefab<ScreenPage>("page");
            DialogPrompt template = Prefab<DialogPrompt>("prompt");
            InputField(template);
            ScrollView(template);
            StartGui();
            ScreenHome home = Success(Gui.OpenScreenAsync<ScreenHome, int>(1));
            DialogPrompt child = Success(Gui.OpenDialogAsync<DialogPrompt, int>(home));
            DialogPrompt leaf = Success(Gui.OpenDialogAsync<DialogPrompt, int>(child));
            UniTask<GuiResult<int>> choice = leaf.WaitAsync();
            leaf.GetComponentInChildren<TMP_InputField>().text = "saved";
            Canvas.ForceUpdateCanvases();
            leaf.GetComponentInChildren<ScrollRect>().verticalNormalizedPosition = 0.3f;
            ScreenPage page = Success(Gui.OpenScreenAsync<ScreenPage, int>(0));
            DialogPrompt hidden = Success(Gui.OpenDialogAsync<DialogPrompt, int>(leaf));
            DialogPrompt[] descendants = { child, leaf, hidden };
            foreach (DialogPrompt dialog in descendants)
            {
                Assert.IsFalse(dialog.GetComponent<Canvas>().enabled);
                Assert.IsTrue(dialog.gameObject.activeInHierarchy);
            }
            UniTask back = page.CloseAsync();
            yield return Until(() => back.Status.IsCompleted());
            foreach (DialogPrompt dialog in descendants)
            {
                Assert.IsTrue(dialog.GetComponent<Canvas>().enabled);
            }
            Assert.AreEqual("saved", leaf.GetComponentInChildren<TMP_InputField>().text);
            Assert.AreEqual(0.3f, leaf.GetComponentInChildren<ScrollRect>().verticalNormalizedPosition, 0.01f);
            Assert.IsFalse(choice.Status.IsCompleted());
            UniTask close = home.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsEmpty(Instances<DialogPrompt>());
            Assert.AreEqual(GuiStatus.Canceled, choice.GetAwaiter().GetResult().Status);
        }

        [UnityTest]
        public IEnumerator EarlierOwnerClosingDuringSharedEntranceInvalidatesOnlyItsOwnRequest()
        {
            Prefab<HudMeter>("meter");
            Prefab<HudStatus>("status").gameObject.AddComponent<ControlledTransition>();
            StartGui();
            HudMeter earlier = Success(Gui.OpenHudAsync<HudMeter, int>(Gui, 1));
            HudMeter latest = Success(Gui.OpenHudAsync<HudMeter, int>(Gui, 2));
            UniTask<GuiResult<HudStatus>> first = Gui.OpenHudAsync<HudStatus, int>(earlier, 1);
            UniTask<GuiResult<HudStatus>> second = Gui.OpenHudAsync<HudStatus, int>(latest, 2);
            using CancellationTokenSource cancellation = new();
            UniTask<GuiResult<HudStatus>> third = Gui.OpenHudAsync<HudStatus, int>(Gui, 3, cancellation.Token);
            cancellation.Cancel();
            Assert.AreEqual(GuiStatus.Canceled, third.GetAwaiter().GetResult().Status);
            UniTask close = earlier.CloseAsync();
            yield return Until(() => close.Status.IsCompleted() && second.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Canceled, first.GetAwaiter().GetResult().Status);
            HudStatus hud = Success(second);
            Assert.AreEqual(2, hud.Parameter);
            close = latest.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsTrue(hud == null);
        }

        [UnityTest]
        public IEnumerator ClosingHiddenOwnerSkipsExitsAndLateCancellationCannotCloseAnOpenedInterface()
        {
            Prefab<ScreenHome>("home");
            Prefab<ScreenPage>("page");
            ControlledTransition transition = Prefab<DialogPrompt>("prompt").gameObject.AddComponent<ControlledTransition>();
            transition.shouldHoldExit = true;
            StartGui();
            using CancellationTokenSource token = new();
            ScreenHome home = Success(Gui.OpenScreenAsync<ScreenHome, int>(1, token.Token));
            token.Cancel();
            Assert.IsTrue(home.GetComponent<Canvas>().enabled);
            ScreenPage page = Success(Gui.OpenScreenAsync<ScreenPage, int>(1));
            using CancellationTokenSource late = new();
            DialogPrompt dialog = Success(Gui.OpenDialogAsync<DialogPrompt, int>(home, false, late.Token));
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
            Prefab<HudStatus>("status");
            ControlledLoader loader = new ControlledLoader();
            StartGui(loader);
            HudStatus owner = Success(Gui.OpenHudAsync<HudStatus, int>(Gui, 1));
            UniTask<GuiResult<HudMeter>> pending = Gui.OpenHudAsync<HudMeter, int>(owner, 2);
            UniTask close = owner.CloseAsync();
            Assert.AreEqual(GuiStatus.Canceled, pending.GetAwaiter().GetResult().Status);
            Assert.AreEqual(GuiStatus.Canceled, Gui.OpenHudAsync<HudMeter, int>(owner, 3).GetAwaiter().GetResult().Status);
            yield return Until(() => close.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Canceled, Gui.OpenHudAsync<HudMeter, int>(owner, 4).GetAwaiter().GetResult().Status);
            loader.Loads[0].Succeed(Prefab<HudMeter>());
            Assert.AreEqual(1, loader.Loads[0].Releases);
            Assert.IsEmpty(Instances<HudMeter>());
        }

        [UnityTest]
        public IEnumerator ReopeningHudMovesItForwardChangesOwnerAndRejectsCycles()
        {
            Prefab<HudMeter>("meter");
            Prefab<HudStatus>("status");
            StartGui();
            HudMeter a = Success(Gui.OpenHudAsync<HudMeter, int>(Gui, 1));
            HudStatus hud = Success(Gui.OpenHudAsync<HudStatus, int>(a, 2));
            HudMeter b = Success(Gui.OpenHudAsync<HudMeter, int>(Gui, 3));
            Assert.Greater(b.GetComponent<Canvas>().sortingOrder, hud.GetComponent<Canvas>().sortingOrder);
            Assert.AreSame(hud, Success(Gui.OpenHudAsync<HudStatus, int>(b, 4)));
            Assert.Greater(hud.GetComponent<Canvas>().sortingOrder, b.GetComponent<Canvas>().sortingOrder);
            HudMeter child = Success(Gui.OpenHudAsync<HudMeter, int>(hud, 5));
            HudMeter leaf = Success(Gui.OpenHudAsync<HudMeter, int>(child, 6));
            Assert.AreSame(hud, Success(Gui.OpenHudAsync<HudStatus, int>(hud, 7)));
            Assert.AreSame(hud, Success(Gui.OpenHudAsync<HudStatus, int>(leaf, 8)));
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
