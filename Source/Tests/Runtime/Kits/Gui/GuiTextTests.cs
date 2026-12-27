using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using Blanketmen.Hypnos.Gui;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Blanketmen.Hypnos.Tests.Gui
{
    [Category("Behavior")]
    public sealed class GuiTextTests
    {
        private const uint Greeting = 1;
        private const uint Literal = 2;

        private static readonly Dictionary<uint, string> English = new Dictionary<uint, string>
        {
            [Greeting] = "Hello {0}",
            [Literal] = "{name}"
        };
        private static readonly Dictionary<uint, string> French = new Dictionary<uint, string>
        {
            [Greeting] = "Salut {0}",
            [Literal] = "{nom}"
        };

        private static TestCaseData[] DirectAssignments()
        {
            TestCaseData Assignment(string method, Action<GuiText> assign) =>
                new TestCaseData(assign).SetName($"{nameof(SettingIdenticalTextStopsLanguageUpdates)}({method})");

            return new[]
            {
                Assignment("TextProperty", label => label.text = "Hello 5"),
                Assignment("SetTextString", label => label.SetText("Hello 5")),
                Assignment("SetTextFormat", label => label.SetText("Hello {0}", 5f)),
                Assignment("SetTextBuilder", label => label.SetText(new StringBuilder("Hello 5"))),
                Assignment("SetTextSpan", label => label.SetText("Hello 5".AsSpan())),
                Assignment("SetTextSpanRange", label => label.SetText("[Hello 5]".AsSpan(), 1, 7)),
                Assignment("SetTextCharacters", label => label.SetText("Hello 5".ToCharArray())),
                Assignment("SetTextRange", label => label.SetText("[Hello 5]".ToCharArray(), 1, 7)),
                Assignment("SetCharArray", label => label.SetCharArray("Hello 5".ToCharArray())),
                Assignment("SetCharArrayRange", label => label.SetCharArray("[Hello 5]".ToCharArray(), 1, 7))
            };
        }

        private TestTextSource source;
        private Canvas canvas;

        [SetUp]
        public void SetUp()
        {
            source = new TestTextSource(English);
            GuiText.Source = source;
            canvas = new GameObject("Panel_Greetings", typeof(Canvas)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        }

        [TearDown]
        public void TearDown()
        {
            if (canvas != null)
            {
                Object.DestroyImmediate(canvas.gameObject);
            }
            GuiText.Source = null;
        }

        [Test]
        public void SwitchingLanguageUpdatesVisibleTextAndPreservesArgumentsBeforeReturning()
        {
            GuiText label = CreateLabel();
            label.SetI18nText(Greeting, "Ada");
            Assert.AreEqual("Hello Ada", label.text);

            source.Switch(French);
            Assert.AreEqual("Salut Ada", label.text);
        }

        [Test]
        public void SwitchingLanguageUpdatesTextOnHiddenCanvasBeforeReturning()
        {
            GuiText label = CreateLabel();
            label.SetI18nText(Greeting, "Ada");
            canvas.enabled = false;

            source.Switch(French);
            Assert.AreEqual("Salut Ada", label.text);
        }

        [Test]
        public void ReactivatedTextDisplaysTheLanguageSelectedWhileInactive()
        {
            GuiText label = CreateLabel();
            label.SetI18nText(Greeting, "Ada");
            label.gameObject.SetActive(false);

            source.Switch(French);
            label.gameObject.SetActive(true);
            Assert.AreEqual("Salut Ada", label.text);
        }

        [Test]
        public void FirstActivationDisplaysTheCurrentLanguageForTextBoundWhileInactive()
        {
            canvas.gameObject.SetActive(false);
            GuiText label = CreateLabel();
            label.SetI18nText(Greeting, "Ada");
            source.Switch(French);
            canvas.gameObject.SetActive(true);
            Assert.AreEqual("Salut Ada", label.text);
        }

        [Test]
        public void TextWithoutArgumentsPreservesLiteralBracesAcrossLanguageChanges()
        {
            GuiText label = CreateLabel();
            label.SetI18nText(Literal);
            Assert.AreEqual("{name}", label.text);

            source.Switch(French);
            Assert.AreEqual("{nom}", label.text);
        }

        [TestCaseSource(nameof(DirectAssignments))]
        public void SettingIdenticalTextStopsLanguageUpdates(Action<GuiText> assign)
        {
            GuiText label = CreateLabel();
            label.SetI18nText(Greeting, "5");
            Assert.AreEqual("Hello 5", label.text);
            assign(label);
            Assert.AreEqual("Hello 5", label.text);
            source.Switch(French);
            Assert.AreEqual("Hello 5", label.text);
        }

        [Test]
        public void TextReplacedThroughTextMeshProRemainsUnchangedAcrossLanguageSwitches()
        {
            GuiText label = CreateLabel();
            label.SetI18nText(Greeting, "Ada");
            TMP_Text text = label;
            text.SetText("Manual");
            source.Switch(French);
            Assert.AreEqual("Manual", label.text);
        }

        [Test]
        public void DirectFormattedTextRemainsUnchangedAcrossLanguageSwitches()
        {
            GuiText label = CreateLabel();
            label.SetI18nText(Greeting, "Ada");
            label.SetText("Count {0}", 5f);
            Assert.AreEqual("Count 5", label.text);
            source.Switch(French);
            Assert.AreEqual("Count 5", label.text);
        }

        [Test]
        public void ReplacingTheSourceUpdatesTextBeforeReturning()
        {
            GuiText label = CreateLabel();
            label.SetI18nText(Greeting, "Ada");

            GuiText.Source = new TestTextSource(French);
            Assert.AreEqual("Salut Ada", label.text);
        }

        [Test]
        public void TextShowsItsIdWithoutASource()
        {
            GuiText label = CreateLabel();
            label.SetI18nText(Greeting, "Ada");

            GuiText.Source = null;
            Assert.AreEqual("1", label.text);
        }

        [Test]
        public void TextThatFailsToUpdateDoesNotKeepOthersInTheOldLanguage()
        {
            GuiText failing = CreateLabel();
            failing.SetI18nText(Greeting, "Ada");
            GuiText label = CreateLabel();
            label.SetI18nText(Literal);

            LogAssert.Expect(LogType.Error, new Regex(".+"));
            source.Switch(new Dictionary<uint, string> { [Greeting] = "Salut {0} {1}", [Literal] = "{nom}" });
            Assert.AreEqual("{nom}", label.text);
        }

        private GuiText CreateLabel()
        {
            GameObject label = new GameObject("Message_Greeting", typeof(RectTransform));
            label.transform.SetParent(canvas.transform, false);
            return label.AddComponent<GuiText>();
        }
    }
}
