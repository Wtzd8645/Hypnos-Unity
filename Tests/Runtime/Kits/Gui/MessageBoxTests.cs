using System;
using System.Collections;
using System.Linq;
using System.Threading;
using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.Gui
{
    [Category("Behavior")]
    public sealed class MessageBoxTests : GuiFixture
    {
        [UnityTest]
        public IEnumerator ShortcutReturnsPressedIndexAndCancellationClosesTheBox()
        {
            Gamepad pad = AddDevice<Gamepad>();
            StartGui();
            MessageBoxParameters prompt = new("Choose one", new MessageBoxText[] { "A", "B" });
            UniTask<GuiResult<int>> choice = Gui.OpenMessageBoxAsync(Gui, prompt);
            yield return Until(() => Gui.FocusedInterface is MessageBox);
            yield return Press(pad, GamepadButton.DpadDown);
            yield return Press(pad, GamepadButton.South);
            yield return Until(() => choice.Status.IsCompleted());
            Assert.AreEqual(1, Success(choice));
            Assert.IsEmpty(Instances<MessageBox>());

            using CancellationTokenSource token = new();
            UniTask<GuiResult<int>> canceled = Gui.OpenMessageBoxAsync(Gui, prompt, cancellationToken: token.Token);
            yield return Until(() => Gui.FocusedInterface is MessageBox);
            token.Cancel();
            yield return Until(() => canceled.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Canceled, canceled.GetAwaiter().GetResult().Status);
            Assert.IsEmpty(Instances<MessageBox>());
        }

        [Test]
        public void ShortcutPreservesCustomContentFailure()
        {
            Config.MessageBoxContentId = "custom";
            ControlledLoader loader = new();
            StartGui(loader);
            MessageBoxParameters prompt = new("Saved", new MessageBoxText[] { "OK" });
            UniTask<GuiResult<int>> choice = Gui.OpenMessageBoxAsync(Gui, prompt);
            loader.Loads[0].Fail("missing", 37);
            GuiResult<int> result = choice.GetAwaiter().GetResult();
            Assert.AreEqual(GuiStatus.Failed, result.Status);
            Assert.AreEqual(typeof(MessageBox), result.Failure.InterfaceType);
            Assert.AreEqual("custom", result.Failure.ContentId);
            Assert.AreEqual(GuiFailureReason.ContentUnavailable, result.Failure.Reason);
            Assert.AreEqual("missing", result.Failure.Message);
            Assert.AreEqual(37, result.Failure.LoaderReason);
        }

        [UnityTest]
        public IEnumerator LanguageChangeRefreshesTitleMessageAndButtonButPreservesDirectText()
        {
            using TestLanguages languages = new();
            Keyboard keyboard = AddDevice<Keyboard>();
            StartGui();
            MessageBoxParameters prompt = new(new MessageBoxText(1, "Sam"),
                new MessageBoxText[] { new MessageBoxText(1, "Ada"), "Cancel" }, new MessageBoxText(2));
            UniTask<GuiResult<int>> choice = Gui.OpenAndWaitAsync<MessageBox, MessageBoxParameters, int>(Gui, prompt);
            yield return Until(() => Gui.FocusedInterface is MessageBox);
            UiText[] labels = Gui.FocusedInterface.GetComponentsInChildren<UiText>();
            CollectionAssert.AreEquivalent(new[] { "{name}", "Hello Sam", "Hello Ada", "Cancel" },
                labels.Select(label => label.text));
            I18nTextManager.Instance.SwitchLanguage("fr");
            CollectionAssert.AreEquivalent(new[] { "{nom}", "Salut Sam", "Salut Ada", "Cancel" },
                labels.Select(label => label.text));
            Assert.AreEqual("Salut Ada", Events.currentSelectedGameObject.GetComponentInChildren<UiText>().text);
            yield return Press(keyboard, Key.Enter);
            yield return Until(() => choice.Status.IsCompleted());
            Assert.AreEqual(0, Success(choice));
        }

        [Test]
        public void MissingButtonsThrowBeforeLoadingOrChangingFocus()
        {
            ControlledLoader loader = new();
            Prefab<ScreenMenu>("menu");
            StartGui(loader);
            ScreenMenu menu = Success(Gui.OpenScreenAsync<ScreenMenu>());
            MessageBoxParameters empty = new("Continue?", Array.Empty<MessageBoxText>());
            Assert.Throws<ArgumentException>(() => Gui.OpenDialogAsync<MessageBox, MessageBoxParameters, int>(Gui, empty));
            Assert.Throws<ArgumentException>(() => Gui.OpenAndWaitAsync<MessageBox, MessageBoxParameters, int>(Gui, default));
            Assert.IsEmpty(loader.Loads);
            Assert.AreSame(menu, Gui.FocusedInterface);
            Assert.IsEmpty(Instances<MessageBox>());
        }

        [UnityTest]
        public IEnumerator SingleButtonWithoutTitleReturnsFirstIndex()
        {
            Keyboard keyboard = AddDevice<Keyboard>();
            StartGui();
            MessageBoxParameters prompt = new("Saved", new MessageBoxText[] { "OK" });
            UniTask<GuiResult<int>> choice = Gui.OpenAndWaitAsync<MessageBox, MessageBoxParameters, int>(Gui, prompt);
            yield return Until(() => Gui.FocusedInterface is MessageBox || choice.Status.IsCompleted());
            Assert.IsInstanceOf<MessageBox>(Gui.FocusedInterface);
            CollectionAssert.AreEquivalent(new[] { "Saved", "OK" },
                Gui.FocusedInterface.GetComponentsInChildren<UiText>().Select(label => label.text));
            yield return Press(keyboard, Key.Enter);
            yield return Until(() => choice.Status.IsCompleted());
            Assert.AreEqual(0, Success(choice));
        }

        [UnityTest]
        public IEnumerator EachButtonShowsItsLabelAndReturnsItsOwnIndex()
        {
            Gamepad pad = AddDevice<Gamepad>();
            StartGui();
            MessageBoxParameters prompt = new("Choose one", new MessageBoxText[] { "A", "B", "C" }, "Route");
            UniTask<GuiResult<MessageBox>> opening = Gui.OpenDialogAsync<MessageBox, MessageBoxParameters, int>(Gui, prompt);
            yield return Until(() => opening.Status.IsCompleted());
            MessageBox box = Success(opening);
            CollectionAssert.AreEquivalent(new[] { "Route", "Choose one", "A", "B", "C" },
                box.GetComponentsInChildren<UiText>().Select(label => label.text));
            Assert.AreEqual(3, box.GetComponentsInChildren<UiButton>().Length);
            UniTask<GuiResult<int>> choice = box.WaitAsync();
            yield return null;
            yield return Press(pad, GamepadButton.DpadDown);
            yield return Press(pad, GamepadButton.DpadDown);
            Assert.AreEqual("C", Events.currentSelectedGameObject.GetComponentInChildren<UiText>().text);
            yield return Press(pad, GamepadButton.South);
            yield return Until(() => choice.Status.IsCompleted());
            Assert.AreEqual(2, Success(choice));
            Assert.IsTrue(box == null);
        }
    }
}
