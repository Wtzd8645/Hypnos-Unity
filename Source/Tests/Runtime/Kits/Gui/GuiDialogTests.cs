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
            Prefab<ConfirmDialog>("confirm").gameObject.AddComponent<ControlledTransition>().shouldHoldExit = true;
            StartGui();
            UniTask<GuiResult<ConfirmDialog>> opening = Gui.OpenDialogAsync<ConfirmDialog, bool>(Gui, true);
            yield return Until(() => opening.Status.IsCompleted());
            ConfirmDialog dialog = Success(opening);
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
            Prefab<PromptDialog>("prompt").gameObject.AddComponent<ControlledTransition>().shouldHoldExit = true;
            StartGui();
            using CancellationTokenSource token = new();
            UniTask<GuiResult<int>> combined = Gui.OpenAndWaitAsync<PromptDialog, int>(Gui, cancellationToken: token.Token);
            yield return Until(() => Gui.FocusedInterface is PromptDialog);
            PromptDialog dialog = (PromptDialog)Gui.FocusedInterface;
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
            Prefab<HintsHud>("hints");
            Prefab<MenuScreen>("menu");
            Prefab<ConfirmDialog>("confirm");
            StartGui();
            HintsHud hints = Success(Gui.OpenHudAsync<HintsHud>(Gui));
            MenuScreen menu = Success(Gui.OpenScreenAsync<MenuScreen>());
            Assert.IsFalse(hints.GetComponent<Canvas>().enabled);
            ConfirmDialog first = Success(Gui.OpenDialogAsync<ConfirmDialog, bool>(menu));
            UniTask<GuiResult<bool>> wait = first.WaitAsync();
            first.Confirm();
            yield return Until(() => wait.Status.IsCompleted());
            Assert.IsTrue(Success(wait));
            UniTask<GuiResult<bool>> combined = Gui.OpenAndWaitAsync<ConfirmDialog, bool>(menu);
            UniTask close = menu.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Canceled, combined.GetAwaiter().GetResult().Status);
            Assert.IsTrue(hints.GetComponent<Canvas>().enabled);
        }

        [UnityTest]
        public IEnumerator LaterDialogsStayInFrontAndIndependentWaitersSeeCommittedChoiceAfterClose()
        {
            Prefab<MeterHud>("meter");
            Prefab<PromptDialog>("prompt");
            StartGui();
            MeterHud hud = Success(Gui.OpenHudAsync<MeterHud, int>(Gui, 1));
            PromptDialog first = Success(Gui.OpenDialogAsync<PromptDialog, int>(Gui));
            PromptDialog second = Success(Gui.OpenDialogAsync<PromptDialog, int>(hud, true));
            PromptDialog third = Success(Gui.OpenDialogAsync<PromptDialog, int>(Gui));
            PromptDialog fourth = Success(Gui.OpenDialogAsync<PromptDialog, int>(hud));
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
            ControlledTransition template = Prefab<PromptDialog>("prompt").gameObject.AddComponent<ControlledTransition>();
            template.shouldHoldEntrance = template.shouldHoldExit = true;
            StartGui();
            using CancellationTokenSource token = new();
            UniTask<GuiResult<int>> combined = Gui.OpenAndWaitAsync<PromptDialog, int>(Gui, cancellationToken: token.Token);
            PromptDialog dialog = Instances<PromptDialog>()[0];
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
            Prefab<PromptDialog>("prompt").gameObject.AddComponent<ControlledTransition>().shouldHoldEntrance = true;
            StartGui();
            using CancellationTokenSource token = new();
            UniTask<GuiResult<int>> combined = Gui.OpenAndWaitAsync<PromptDialog, int>(Gui, false, token.Token);
            PromptDialog instance = Instances<PromptDialog>()[0];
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
            UniTask<GuiResult<int>> failed = Gui.OpenAndWaitAsync<PromptDialog, int>(Gui);
            loader.Loads[0].Fail("missing", 17);
            GuiFailure failure = failed.GetAwaiter().GetResult().Failure;
            Assert.AreEqual(typeof(PromptDialog), failure.InterfaceType);
            Assert.AreEqual("prompt", failure.ContentId);
            Assert.AreEqual(17, failure.LoaderReason);

            using CancellationTokenSource first = new();
            UniTask<GuiResult<int>> canceled = Gui.OpenAndWaitAsync<PromptDialog, int>(Gui, false, first.Token);
            loader.Loads[1].Succeed(Prefab<PromptDialog>());
            Assert.AreEqual(1, Instances<PromptDialog>().Length);
            first.Cancel();
            yield return Until(() => canceled.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Canceled, canceled.GetAwaiter().GetResult().Status);
            Assert.IsEmpty(Instances<PromptDialog>());

            using CancellationTokenSource second = new();
            UniTask<GuiResult<int>> chosen = Gui.OpenAndWaitAsync<PromptDialog, int>(Gui, true, second.Token);
            Instances<PromptDialog>()[0].Submit(12);
            second.Cancel();
            yield return Until(() => chosen.Status.IsCompleted());
            Assert.AreEqual(12, Success(chosen));
        }

        [UnityTest]
        public IEnumerator EitherOpeningOperationDeliversTheParameterToTheDialog()
        {
            Prefab<EchoDialog>("echo");
            StartGui();
            UniTask<GuiResult<EchoDialog>> opening = Gui.OpenDialogAsync<EchoDialog, int, int>(Gui, 3);
            yield return Until(() => opening.Status.IsCompleted());
            EchoDialog dialog = Success(opening);
            UniTask<GuiResult<int>> choice = dialog.WaitAsync();
            dialog.Reply();
            yield return Until(() => choice.Status.IsCompleted());
            Assert.AreEqual(3, Success(choice));

            UniTask<GuiResult<int>> combined = Gui.OpenAndWaitAsync<EchoDialog, int, int>(Gui, 5);
            yield return Until(() => Instances<EchoDialog>().Length == 1);
            Instances<EchoDialog>()[0].Reply();
            yield return Until(() => combined.Status.IsCompleted());
            Assert.AreEqual(5, Success(combined));
        }
    }

    [GuiContent("prompt")]
    public sealed class PromptDialog : DialogBase<int>
    {
        public void Submit(int choice) => Choose(choice);
    }

    [GuiContent("echo")]
    public sealed class EchoDialog : DialogBase<int, int>
    {
        private int parameter;

        protected override void OnParameters(int parameter) => this.parameter = parameter;

        public void Reply() => Choose(parameter);
    }

    [GuiContent("hints")]
    public sealed class HintsHud : HudBase { }

    [GuiContent("menu")]
    public sealed class MenuScreen : ScreenBase { }

    [GuiContent("confirm")]
    public sealed class ConfirmDialog : DialogBase<bool>
    {
        public void Confirm() => Choose(true);
    }
}
