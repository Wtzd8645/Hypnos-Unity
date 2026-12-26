using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.Gui
{
    [Category("Behavior")]
    public sealed class GuiTransitionTests : GuiFixture
    {
        [UnityTest]
        public IEnumerator ScreenSucceedsAtOwnEntranceWhilePreviousStillExits()
        {
            Prefab<ScreenHome>("home").gameObject.AddComponent<ControlledTransition>().shouldHoldExit = true;
            Prefab<ScreenPage>("page").gameObject.AddComponent<ControlledTransition>();
            StartGui();
            UniTask<GuiResult<ScreenHome>> first = Gui.OpenScreenAsync<ScreenHome, int>(0);
            yield return Until(() => first.Status.IsCompleted());
            ScreenHome home = Success(first);
            UniTask<GuiResult<ScreenPage>> second = Gui.OpenScreenAsync<ScreenPage, int>(0);
            Assert.IsFalse(second.Status.IsCompleted());
            yield return Until(() => second.Status.IsCompleted());
            Assert.AreEqual(Vector3.one, Success(second).transform.localScale);
            Assert.IsTrue(home.GetComponent<Canvas>().enabled);
            Assert.IsTrue(home.GetComponent<ControlledTransition>().IsExiting);
            UniTask<GuiResult<ScreenHome>> back = Gui.OpenScreenAsync<ScreenHome, int>(1);
            home.GetComponent<ControlledTransition>().Complete();
            yield return Until(() => back.Status.IsCompleted());
            Assert.AreSame(home, Success(back));
        }

        [UnityTest]
        public IEnumerator EntranceAndExitWaitForEveryRootTransition()
        {
            HudMeter template = Prefab<HudMeter>("meter");
            template.gameObject.AddComponent<ControlledTransition>();
            ControlledTransition slow = template.gameObject.AddComponent<ControlledTransition>();
            slow.shouldHoldEntrance = slow.shouldHoldExit = true;
            StartGui();
            UniTask<GuiResult<HudMeter>> open = Gui.OpenHudAsync<HudMeter, int>(Gui, 0);
            ControlledTransition[] motions = Instances<HudMeter>()[0].GetComponents<ControlledTransition>();
            foreach (ControlledTransition motion in motions)
            {
                Assert.AreEqual(1, motion.Entrances);
            }
            yield return Until(() => motions[0].HasFinished);
            Assert.IsFalse(open.Status.IsCompleted());
            motions[1].Complete();
            yield return Until(() => open.Status.IsCompleted());
            Assert.IsTrue(motions[1].HasFinished);
            UniTask close = Success(open).CloseAsync();
            Assert.IsTrue(motions[0].IsExiting && motions[1].IsExiting);
            yield return Until(() => motions[0].HasFinished);
            Assert.IsFalse(close.Status.IsCompleted());
            motions[1].Complete();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsTrue(motions[1].HasFinished);
        }

        [UnityTest]
        public IEnumerator DialogBlocksFullScreenAndBothButtonsDuringEntranceAndExit()
        {
            Mouse mouse = AddDevice<Mouse>();
            Button(Prefab<ScreenHome>("home"));
            DialogPrompt template = Prefab<DialogPrompt>("prompt");
            Button(template);
            ControlledTransition transition = template.gameObject.AddComponent<ControlledTransition>();
            transition.shouldHoldEntrance = transition.shouldHoldExit = true;
            StartGui();
            ScreenHome home = Success(Gui.OpenScreenAsync<ScreenHome, int>(1));
            int behind = 0;
            int front = 0;
            home.GetComponentInChildren<UnityEngine.UI.Button>().onClick.AddListener(() => ++behind);
            yield return Click(mouse);
            Assert.AreEqual(1, behind);
            UniTask<GuiResult<DialogPrompt>> opening = Gui.OpenDialogAsync<DialogPrompt, int>(home);
            Assert.IsFalse(opening.Status.IsCompleted());
            DialogPrompt dialog = Instances<DialogPrompt>()[0];
            dialog.GetComponentInChildren<UnityEngine.UI.Button>().onClick.AddListener(() => ++front);
            yield return Click(mouse);
            Assert.IsFalse(opening.Status.IsCompleted());
            Assert.AreEqual(0, front);
            Assert.AreEqual(1, behind);
            List<RaycastResult> hits = new();
            Events.RaycastAll(new PointerEventData(Events) { position = Vector2.one }, hits);
            Assert.IsNotEmpty(hits);
            Assert.Greater(hits[0].sortingOrder, home.GetComponent<Canvas>().sortingOrder);
            dialog.GetComponent<ControlledTransition>().Complete();
            yield return Until(() => opening.Status.IsCompleted());
            Assert.AreSame(dialog, Success(opening));
            yield return Click(mouse);
            Assert.AreEqual(1, front);
            UniTask close = dialog.CloseAsync();
            yield return Click(mouse);
            Assert.IsTrue(dialog.GetComponent<Canvas>().enabled);
            Assert.IsFalse(close.Status.IsCompleted());
            Assert.AreEqual(1, front);
            Assert.AreEqual(1, behind);
            dialog.GetComponent<ControlledTransition>().Complete();
            yield return Until(() => close.Status.IsCompleted());
            yield return Click(mouse);
            Assert.AreEqual(2, behind);
        }

        [UnityTest]
        public IEnumerator PointerCannotFocusInputBehindDialogEvenDuringTransitions()
        {
            Mouse mouse = AddDevice<Mouse>();
            InputField(Prefab<HudMeter>("meter"));
            ControlledTransition transition = Prefab<DialogPrompt>("prompt").gameObject.AddComponent<ControlledTransition>();
            transition.shouldHoldEntrance = transition.shouldHoldExit = true;
            StartGui();
            HudMeter hud = Success(Gui.OpenHudAsync<HudMeter, int>(Gui, 1));
            TMP_InputField field = hud.GetComponentInChildren<TMP_InputField>();
            UniTask<GuiResult<DialogPrompt>> opening = Gui.OpenDialogAsync<DialogPrompt, int>(Gui);
            Assert.IsTrue(Gui.IsBlocking);
            yield return Click(mouse);
            Assert.IsFalse(opening.Status.IsCompleted());
            Assert.IsFalse(field.isFocused);
            Instances<DialogPrompt>()[0].GetComponent<ControlledTransition>().Complete();
            yield return Until(() => opening.Status.IsCompleted());
            yield return Click(mouse);
            Assert.IsFalse(field.isFocused);
            UniTask close = Success(opening).CloseAsync();
            Assert.IsTrue(Gui.IsBlocking);
            yield return Click(mouse);
            Assert.IsFalse(close.Status.IsCompleted());
            Assert.IsFalse(field.isFocused);
            Instances<DialogPrompt>()[0].GetComponent<ControlledTransition>().Complete();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsFalse(Gui.IsBlocking);
            yield return Click(mouse);
            yield return Until(() => field.isFocused);
        }

        [UnityTest]
        public IEnumerator HidingDuringEntranceResetsAppearanceAndRestoresWithoutReplaying()
        {
            Prefab<ScreenHome>("home");
            Prefab<ScreenPage>("page");
            Prefab<DialogPrompt>("prompt").gameObject.AddComponent<ControlledTransition>().shouldHoldEntrance = true;
            StartGui();
            ScreenHome home = Success(Gui.OpenScreenAsync<ScreenHome, int>(1));
            UniTask<GuiResult<DialogPrompt>> opening = Gui.OpenDialogAsync<DialogPrompt, int>(home);
            Assert.IsFalse(opening.Status.IsCompleted());
            ScreenPage page = Success(Gui.OpenScreenAsync<ScreenPage, int>(1));
            DialogPrompt dialog = Success(opening);
            Assert.IsFalse(dialog.GetComponent<Canvas>().enabled);
            UniTask back = page.CloseAsync();
            yield return Until(() => back.Status.IsCompleted());
            Assert.IsTrue(dialog.GetComponent<Canvas>().enabled);
            Assert.AreEqual(Vector3.one, dialog.transform.localScale);
            Assert.AreEqual(1, dialog.GetComponent<ControlledTransition>().Entrances);
        }

        [UnityTest]
        public IEnumerator ClosingDuringEntranceInterruptsAndReopeningUsesFreshState()
        {
            HudStatus template = Prefab<HudStatus>("status");
            template.gameObject.AddComponent<ControlledTransition>().shouldHoldEntrance = true;
            InputField(template);
            ScrollView(template);
            StartGui();
            UniTask<GuiResult<HudStatus>> opening = Gui.OpenHudAsync<HudStatus, int>(Gui, 1);
            Assert.IsFalse(opening.Status.IsCompleted());
            HudStatus old = Instances<HudStatus>()[0];
            old.GetComponentInChildren<TMP_InputField>().text = "old";
            Canvas.ForceUpdateCanvases();
            UnityEngine.UI.ScrollRect scroll = old.GetComponentInChildren<UnityEngine.UI.ScrollRect>();
            float original = scroll.verticalNormalizedPosition;
            scroll.verticalNormalizedPosition = 0.25f;
            Assert.AreNotEqual(original, scroll.verticalNormalizedPosition);
            UniTask close = old.CloseAsync();
            Assert.IsTrue(old.GetComponent<ControlledTransition>().IsExiting);
            template.GetComponent<ControlledTransition>().shouldHoldEntrance = false;
            UniTask<GuiResult<HudStatus>> next = Gui.OpenHudAsync<HudStatus, int>(Gui, 2);
            Assert.AreEqual(2, Instances<HudStatus>().Length);
            yield return Until(() => close.Status.IsCompleted() && next.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Canceled, opening.GetAwaiter().GetResult().Status);
            HudStatus fresh = Success(next);
            Assert.IsTrue(old == null);
            Assert.AreEqual(2, fresh.Parameter);
            Assert.IsEmpty(fresh.GetComponentInChildren<TMP_InputField>().text);
            Assert.AreEqual(original, fresh.GetComponentInChildren<UnityEngine.UI.ScrollRect>().verticalNormalizedPosition, 0.01f);
        }

        [UnityTest]
        public IEnumerator CancelingLastEntranceClosesItAndRestoresPreviousScreen()
        {
            Prefab<ScreenHome>("home");
            Prefab<ScreenMap>("map").gameObject.AddComponent<ControlledTransition>().shouldHoldEntrance = true;
            StartGui();
            ScreenHome home = Success(Gui.OpenScreenAsync<ScreenHome, int>(1));
            using CancellationTokenSource cancellation = new();
            UniTask<GuiResult<ScreenMap>> pending = Gui.OpenScreenAsync<ScreenMap, int>(2, cancellation.Token);
            Assert.IsFalse(pending.Status.IsCompleted());
            cancellation.Cancel();
            Assert.IsTrue(pending.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Canceled, pending.GetAwaiter().GetResult().Status);
            yield return Until(() => Instances<ScreenMap>().Length == 0);
            Assert.IsTrue(home.GetComponent<Canvas>().enabled);
        }

        [UnityTest]
        public IEnumerator ThrowingToastOffsetDoesNotPreventOpeningOrFocusingADialog()
        {
            Prefab<ToastSlow>("slow").gameObject.AddComponent<FaultingOffsetTransition>();
            Prefab<DialogPrompt>("prompt");
            StartGui();
            UniTask<GuiResult<ToastSlow>> opening = Gui.OpenToastAsync<ToastSlow>(Gui);
            Assert.IsFalse(opening.Status.IsCompleted());
            LogAssert.Expect(LogType.Error, new Regex("InvalidOperationException: Toast offset"));
            DialogPrompt dialog = Success(Gui.OpenDialogAsync<DialogPrompt, int>(Gui));
            Assert.AreSame(dialog, Gui.FocusedInterface);
            yield return Until(() => opening.Status.IsCompleted());
            ToastSlow toast = Success(opening);
            Assert.IsFalse(toast.GetComponent<FaultingOffsetTransition>().WasReadOutsideEntrance);
            Assert.AreSame(dialog, Gui.FocusedInterface);
        }

        [UnityTest]
        public IEnumerator MissingTransitionTargetDoesNotStrandOpening()
        {
            HudMeter template = Prefab<HudMeter>("meter");
            MissingTargetTransition transition = template.gameObject.AddComponent<MissingTargetTransition>();
            transition.target = Child<RectTransform>(template, "Panel_Content");
            Object.Destroy(transition.target.gameObject);
            yield return null;
            StartGui();
            LogAssert.Expect(LogType.Error, new Regex("MissingReferenceException: Missing target"));
            Assert.IsNotNull(Success(Gui.OpenHudAsync<HudMeter, int>(Gui, 1)));
        }

        [UnityTest]
        public IEnumerator LostOrDisabledTransitionLogsAndCompletes()
        {
            Prefab<HudMeter>("meter").gameObject.AddComponent<ControlledTransition>().shouldHoldEntrance = true;
            StartGui();
            UniTask<GuiResult<HudMeter>> pending = Gui.OpenHudAsync<HudMeter, int>(Gui, 0);
            Assert.IsFalse(pending.Status.IsCompleted());
            LogAssert.Expect(LogType.Error, new Regex("transition", RegexOptions.IgnoreCase));
            Object.Destroy(Instances<HudMeter>()[0].GetComponent<ControlledTransition>());
            yield return Until(() => pending.Status.IsCompleted());
            Assert.IsNotNull(Success(pending));
            pending = Gui.OpenHudAsync<HudMeter, int>(Gui, 1);
            LogAssert.Expect(LogType.Error, new Regex("transition", RegexOptions.IgnoreCase));
            foreach (ControlledTransition transition in Instances<ControlledTransition>())
            {
                transition.enabled = false;
            }
            yield return Until(() => pending.Status.IsCompleted());
            Assert.IsNotNull(Success(pending));
        }

        [UnityTest]
        public IEnumerator OwnerCloseAndShutdownCannotRevokeAnExitingChoice()
        {
            Prefab<HudMeter>("meter");
            ControlledTransition transition = Prefab<DialogPrompt>("prompt").gameObject.AddComponent<ControlledTransition>();
            transition.shouldHoldExit = true;
            StartGui();
            HudMeter owner = Success(Gui.OpenHudAsync<HudMeter, int>(Gui, 0));
            UniTask<GuiResult<DialogPrompt>> a = Gui.OpenDialogAsync<DialogPrompt, int>(owner);
            UniTask<GuiResult<DialogPrompt>> b = Gui.OpenDialogAsync<DialogPrompt, int>(Gui);
            yield return Until(() => a.Status.IsCompleted() && b.Status.IsCompleted());
            DialogPrompt first = Success(a);
            DialogPrompt second = Success(b);
            UniTask<GuiResult<int>> owned = first.WaitAsync();
            UniTask<GuiResult<int>> global = second.WaitAsync();
            first.Submit(1);
            second.Submit(2);
            Assert.IsFalse(owned.Status.IsCompleted());
            Assert.IsFalse(global.Status.IsCompleted());
            UniTask close = owner.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.AreEqual(1, Success(owned));
            Assert.IsTrue(Gui.IsBlocking);
            Gui.Dispose();
            Assert.IsFalse(Gui.IsBlocking);
            Assert.AreEqual(2, Success(global));
        }
    }

    public sealed class FaultingOffsetTransition : GuiTransition
    {
        private bool isEntering;
        private bool shouldThrow;

        public bool WasReadOutsideEntrance { get; private set; }

        public override Vector2 RootOffset
        {
            get
            {
                WasReadOutsideEntrance |= !isEntering;
                if (shouldThrow)
                {
                    shouldThrow = false;
                    throw new System.InvalidOperationException("Toast offset");
                }
                return Vector2.zero;
            }
        }

        public override void BeginEnter() => isEntering = shouldThrow = true;
        public override void BeginExit() { }
        public override bool Advance(float unscaledDeltaTime)
        {
            isEntering = false;
            return true;
        }

        public override void ResetToShown() => isEntering = false;
    }

    public sealed class MissingTargetTransition : GuiTransition
    {
        public RectTransform target;

        public override void BeginEnter()
        {
            if (!target)
            {
                throw new MissingReferenceException("Missing target");
            }
        }

        public override void BeginExit() { }
        public override bool Advance(float unscaledDeltaTime) => false;
        public override void ResetToShown() { }
    }
}
