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
    public sealed class GuiDialogTests : GuiFixture
    {
        private static readonly bool[] Choices = { false, true };

        [UnityTest]
        public IEnumerator BackSucceedsForCloseButCancelsChoiceAndRejectsLateResponse()
        {
            Keyboard keyboard = AddDevice<Keyboard>();
            Prefab<DialogConfirm>("confirm").gameObject.AddComponent<ControlledTransition>().shouldHoldExit = true;
            StartGui();
            UniTask<GuiResult<DialogConfirm>> opening = Gui.OpenDialogAsync<DialogConfirm, bool>(Gui, true);
            yield return Until(() => opening.Status.IsCompleted());
            DialogConfirm dialog = Success(opening);
            UniTask<GuiResult> close = dialog.WaitForCloseAsync();
            UniTask<GuiResult<bool>> choice = dialog.WaitAsync();
            yield return Press(keyboard, Key.Escape);
            ControlledTransition exit = dialog.GetComponent<ControlledTransition>();
            Assert.IsTrue(exit.IsExiting);
            dialog.Confirm();
            Assert.IsFalse(close.Status.IsCompleted() || choice.Status.IsCompleted());
            exit.Complete();
            yield return Until(() => close.Status.IsCompleted() && choice.Status.IsCompleted());
            Assert.IsTrue(!dialog);
            Assert.AreEqual(GuiStatus.Succeeded, close.GetAwaiter().GetResult().Status);
            Assert.AreEqual(GuiStatus.Canceled, choice.GetAwaiter().GetResult().Status);
        }

        [UnityTest]
        public IEnumerator CancelingCombinedRequestInterruptsCloseUnlessChoiceWasCommitted(
            [ValueSource(nameof(Choices))] bool hasChoice)
        {
            Prefab<DialogPrompt>("prompt").gameObject.AddComponent<ControlledTransition>().shouldHoldExit = true;
            StartGui();
            using CancellationTokenSource token = new();
            UniTask<GuiResult<int>> combined = Gui.OpenAndWaitAsync<DialogPrompt, int>(Gui, cancellationToken: token.Token);
            yield return Until(() => Gui.FocusedInterface is DialogPrompt);
            DialogPrompt dialog = (DialogPrompt)Gui.FocusedInterface;
            UniTask<GuiResult> close = dialog.WaitForCloseAsync();
            if (hasChoice)
            {
                dialog.Submit(7);
            }
            token.Cancel();
            ControlledTransition exit = dialog.GetComponent<ControlledTransition>();
            Assert.IsTrue(exit.IsExiting);
            Assert.IsFalse(close.Status.IsCompleted() || combined.Status.IsCompleted());
            exit.Complete();
            yield return Until(() => close.Status.IsCompleted() && combined.Status.IsCompleted());
            Assert.IsTrue(!dialog);
            Assert.AreEqual(hasChoice ? GuiStatus.Succeeded : GuiStatus.Canceled, close.GetAwaiter().GetResult().Status);
            if (hasChoice)
            {
                Assert.AreEqual(7, Success(combined));
            }
            else
            {
                Assert.AreEqual(GuiStatus.Canceled, combined.GetAwaiter().GetResult().Status);
            }
        }

        [UnityTest]
        public IEnumerator ParameterlessInterfacesSupportOwnershipAndBothChoiceOperations()
        {
            Prefab<HudHints>("hints");
            Prefab<ScreenMenu>("menu");
            Prefab<DialogConfirm>("confirm");
            StartGui();
            HudHints hints = Success(Gui.OpenHudAsync<HudHints>(Gui));
            ScreenMenu menu = Success(Gui.OpenScreenAsync<ScreenMenu>());
            Assert.IsFalse(hints.GetComponent<Canvas>().enabled);
            DialogConfirm first = Success(Gui.OpenDialogAsync<DialogConfirm, bool>(menu));
            UniTask<GuiResult<bool>> wait = first.WaitAsync();
            first.Confirm();
            yield return Until(() => wait.Status.IsCompleted());
            Assert.IsTrue(Success(wait));
            UniTask<GuiResult<bool>> combined = Gui.OpenAndWaitAsync<DialogConfirm, bool>(menu);
            UniTask close = menu.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Canceled, combined.GetAwaiter().GetResult().Status);
            Assert.IsTrue(hints.GetComponent<Canvas>().enabled);
        }

        [UnityTest]
        public IEnumerator LaterDialogsStayInFrontAndIndependentWaitersSeeCommittedChoiceAfterClose()
        {
            Prefab<HudMeter>("meter");
            Prefab<DialogPrompt>("prompt");
            StartGui();
            HudMeter hud = Success(Gui.OpenHudAsync<HudMeter, int>(Gui, 1));
            DialogPrompt first = Success(Gui.OpenDialogAsync<DialogPrompt, int>(Gui));
            DialogPrompt second = Success(Gui.OpenDialogAsync<DialogPrompt, int>(hud, true));
            DialogPrompt third = Success(Gui.OpenDialogAsync<DialogPrompt, int>(Gui));
            DialogPrompt fourth = Success(Gui.OpenDialogAsync<DialogPrompt, int>(hud));
            Assert.IsFalse(first.CanCloseOnBack);
            Assert.IsTrue(second.CanCloseOnBack);
            Assert.Greater(second.GetComponent<Canvas>().sortingOrder, first.GetComponent<Canvas>().sortingOrder);
            Assert.Greater(third.GetComponent<Canvas>().sortingOrder, second.GetComponent<Canvas>().sortingOrder);
            Assert.Greater(fourth.GetComponent<Canvas>().sortingOrder, third.GetComponent<Canvas>().sortingOrder);
            using CancellationTokenSource cancellation = new();
            UniTask<GuiResult<int>> canceled = third.WaitAsync(cancellation.Token);
            UniTask<GuiResult<int>> choice = third.WaitAsync();
            UniTask<GuiResult<int>> other = third.WaitAsync();
            cancellation.Cancel();
            Assert.AreEqual(GuiStatus.Canceled, canceled.GetAwaiter().GetResult().Status);
            Assert.IsTrue(third.GetComponent<Canvas>().enabled);
            third.Submit(42);
            third.Submit(99);
            UniTask close = third.CloseAsync();
            yield return Until(() => choice.Status.IsCompleted());
            Assert.IsTrue(close.Status.IsCompleted());
            Assert.IsTrue(third == null);
            Assert.AreEqual(42, Success(choice));
            Assert.AreEqual(42, Success(other));
            Assert.AreEqual(42, Success(third.WaitAsync()));
            close = first.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Canceled, first.WaitAsync().GetAwaiter().GetResult().Status);
        }

        [UnityTest]
        public IEnumerator CancelingDuringEntranceAfterCloseWithoutChoiceDoesNotWaitForExit()
        {
            ControlledTransition template = Prefab<DialogPrompt>("prompt").gameObject.AddComponent<ControlledTransition>();
            template.shouldHoldEntrance = template.shouldHoldExit = true;
            StartGui();
            using CancellationTokenSource token = new();
            UniTask<GuiResult<int>> combined = Gui.OpenAndWaitAsync<DialogPrompt, int>(Gui, cancellationToken: token.Token);
            DialogPrompt dialog = Instances<DialogPrompt>()[0];
            ControlledTransition motion = dialog.GetComponent<ControlledTransition>();
            Assert.AreEqual(1, motion.Entrances);
            UniTask close = dialog.CloseAsync();
            Assert.IsTrue(motion.IsExiting);
            token.Cancel();
            Assert.IsTrue(combined.Status.IsCompleted(), "Cancellation must finish before exit.");
            Assert.AreEqual(GuiStatus.Canceled, combined.GetAwaiter().GetResult().Status);
            motion.Complete();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsTrue(!dialog);
        }

        [UnityTest]
        public IEnumerator ChoosingDuringEntranceSurvivesCombinedCancellation()
        {
            Prefab<DialogPrompt>("prompt").gameObject.AddComponent<ControlledTransition>().shouldHoldEntrance = true;
            StartGui();
            using CancellationTokenSource token = new();
            UniTask<GuiResult<int>> combined = Gui.OpenAndWaitAsync<DialogPrompt, int>(Gui, false, token.Token);
            DialogPrompt instance = Instances<DialogPrompt>()[0];
            instance.Submit(37);
            token.Cancel();
            yield return Until(() => combined.Status.IsCompleted());
            Assert.AreEqual(37, Success(combined));
            Assert.IsTrue(instance == null);
        }

        [UnityTest]
        public IEnumerator CombinedRequestPropagatesFailureAndCancellationClosesOnlyUnchosenDialog()
        {
            ControlledLoader loader = new ControlledLoader();
            StartGui(loader);
            UniTask<GuiResult<int>> failed = Gui.OpenAndWaitAsync<DialogPrompt, int>(Gui);
            loader.Loads[0].Fail("missing", 17);
            GuiFailure failure = failed.GetAwaiter().GetResult().Failure;
            Assert.AreEqual(typeof(DialogPrompt), failure.InterfaceType);
            Assert.AreEqual("prompt", failure.ContentId);
            Assert.AreEqual(17, failure.LoaderReason);

            using CancellationTokenSource first = new();
            UniTask<GuiResult<int>> canceled = Gui.OpenAndWaitAsync<DialogPrompt, int>(Gui, false, first.Token);
            loader.Loads[1].Succeed(Prefab<DialogPrompt>());
            Assert.AreEqual(1, Instances<DialogPrompt>().Length);
            first.Cancel();
            yield return Until(() => canceled.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Canceled, canceled.GetAwaiter().GetResult().Status);
            Assert.IsEmpty(Instances<DialogPrompt>());

            using CancellationTokenSource second = new();
            UniTask<GuiResult<int>> chosen = Gui.OpenAndWaitAsync<DialogPrompt, int>(Gui, true, second.Token);
            Instances<DialogPrompt>()[0].Submit(12);
            second.Cancel();
            yield return Until(() => chosen.Status.IsCompleted());
            Assert.AreEqual(12, Success(chosen));
        }

        [UnityTest]
        public IEnumerator EitherOpeningOperationDeliversTheParameterToTheDialog()
        {
            Prefab<DialogEcho>("echo");
            StartGui();
            UniTask<GuiResult<DialogEcho>> opening = Gui.OpenDialogAsync<DialogEcho, int, int>(Gui, 3);
            yield return Until(() => opening.Status.IsCompleted());
            DialogEcho dialog = Success(opening);
            UniTask<GuiResult<int>> choice = dialog.WaitAsync();
            dialog.Reply();
            yield return Until(() => choice.Status.IsCompleted());
            Assert.AreEqual(3, Success(choice));

            UniTask<GuiResult<int>> combined = Gui.OpenAndWaitAsync<DialogEcho, int, int>(Gui, 5);
            yield return Until(() => Instances<DialogEcho>().Length == 1);
            Instances<DialogEcho>()[0].Reply();
            yield return Until(() => combined.Status.IsCompleted());
            Assert.AreEqual(5, Success(combined));
        }
    }

    [GuiContent("prompt")]
    public sealed class DialogPrompt : DialogBase<int>
    {
        public void Submit(int choice) => Choose(choice);
    }

    [GuiContent("echo")]
    public sealed class DialogEcho : DialogBase<int, int>
    {
        private int parameter;

        protected override void OnParameters(int parameter) => this.parameter = parameter;

        public void Reply() => Choose(parameter);
    }

    [GuiContent("hints")]
    public sealed class HudHints : HudBase { }

    [GuiContent("menu")]
    public sealed class ScreenMenu : ScreenBase { }

    [GuiContent("confirm")]
    public sealed class DialogConfirm : DialogBase<bool>
    {
        public void Confirm() => Choose(true);
    }
}
