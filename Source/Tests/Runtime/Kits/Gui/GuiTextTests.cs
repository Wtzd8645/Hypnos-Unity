using System;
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

        private readonly I18nTextManager manager = I18nTextManager.Instance;
        private TestLanguages languages;
        private Canvas canvas;

        [SetUp]
        public void SetUp()
        {
            languages = new TestLanguages();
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
            languages.Dispose();
        }

        [Test]
        public void SwitchingLanguageUpdatesVisibleTextAndPreservesArgumentsBeforeReturning()
        {
            GuiText label = CreateLabel();
            label.SetI18nText(Greeting, "Ada");
            Assert.AreEqual("Hello Ada", label.text);

            manager.SwitchLanguage("fr");
            Assert.AreEqual("Salut Ada", label.text);
        }

        [Test]
        public void SwitchingLanguageUpdatesTextOnHiddenCanvasBeforeReturning()
        {
            GuiText label = CreateLabel();
            label.SetI18nText(Greeting, "Ada");
            canvas.enabled = false;

            manager.SwitchLanguage("fr");
            Assert.AreEqual("Salut Ada", label.text);
        }

        [Test]
        public void ReactivatedTextDisplaysTheLanguageSelectedWhileInactive()
        {
            GuiText label = CreateLabel();
            label.SetI18nText(Greeting, "Ada");
            label.gameObject.SetActive(false);

            manager.SwitchLanguage("fr");
            label.gameObject.SetActive(true);
            Assert.AreEqual("Salut Ada", label.text);
        }

        [Test]
        public void FirstActivationDisplaysTheCurrentLanguageForTextBoundWhileInactive()
        {
            canvas.gameObject.SetActive(false);
            GuiText label = CreateLabel();
            label.SetI18nText(Greeting, "Ada");
            manager.SwitchLanguage("fr");
            canvas.gameObject.SetActive(true);
            Assert.AreEqual("Salut Ada", label.text);
        }

        [Test]
        public void TextWithoutArgumentsPreservesLiteralBracesAcrossLanguageChanges()
        {
            GuiText label = CreateLabel();
            label.SetI18nText(Literal);
            Assert.AreEqual("{name}", label.text);

            manager.SwitchLanguage("fr");
            Assert.AreEqual("{nom}", label.text);
        }

        [Test]
        public void DisposingReleasesTheLanguageAndAllowsReopeningIt()
        {
            manager.Dispose();
            Assert.IsNull(manager.CurrentLanguage);
            Assert.AreEqual("1", manager.GetText(Greeting));
            manager.SwitchLanguage("en");
            Assert.AreEqual("Hello {0}", manager.GetText(Greeting));
        }

        [TestCaseSource(nameof(DirectAssignments))]
        public void SettingIdenticalTextStopsLanguageUpdates(Action<GuiText> assign)
        {
            GuiText label = CreateLabel();
            label.SetI18nText(Greeting, "5");
            Assert.AreEqual("Hello 5", label.text);
            assign(label);
            Assert.AreEqual("Hello 5", label.text);
            manager.SwitchLanguage("fr");
            Assert.AreEqual("Hello 5", label.text);
        }

        [Test]
        public void TextReplacedThroughTextMeshProRemainsUnchangedAcrossLanguageSwitches()
        {
            GuiText label = CreateLabel();
            label.SetI18nText(Greeting, "Ada");
            TMP_Text text = label;
            text.SetText("Manual");
            manager.SwitchLanguage("fr");
            Assert.AreEqual("Manual", label.text);
        }

        [Test]
        public void DirectFormattedTextRemainsUnchangedAcrossLanguageSwitches()
        {
            GuiText label = CreateLabel();
            label.SetI18nText(Greeting, "Ada");
            label.SetText("Count {0}", 5f);
            Assert.AreEqual("Count 5", label.text);
            manager.SwitchLanguage("fr");
            Assert.AreEqual("Count 5", label.text);
        }

        [Test]
        public void MissingLanguagePreservesCurrentTextAndOnlyTheNextSuccessNotifies()
        {
            GuiText label = CreateLabel();
            label.SetI18nText(Greeting, "Ada");
            int count = 0;
            string notifiedLanguage = null;
            string notifiedText = null;
            void OnLanguageChanged()
            {
                count++;
                notifiedLanguage = manager.CurrentLanguage;
                notifiedText = manager.GetText(Greeting);
            }

            manager.LanguageChanged += OnLanguageChanged;
            try
            {
                LogAssert.Expect(LogType.Error, new Regex(".+"));
                manager.SwitchLanguage("missing");
                Assert.AreEqual(0, count);
                Assert.AreEqual("en", manager.CurrentLanguage);
                Assert.AreEqual("Hello Ada", label.text);
                Assert.AreEqual("Hello {0}", manager.GetText(Greeting));

                manager.SwitchLanguage("fr");
                Assert.AreEqual(1, count);
                Assert.AreEqual("fr", notifiedLanguage);
                Assert.AreEqual("Salut {0}", notifiedText);
                Assert.AreEqual("Salut Ada", label.text);
            }
            finally
            {
                manager.LanguageChanged -= OnLanguageChanged;
            }
        }

        private GuiText CreateLabel()
        {
            GameObject label = new GameObject("Message_Greeting", typeof(RectTransform));
            label.transform.SetParent(canvas.transform, false);
            return label.AddComponent<GuiText>();
        }
    }
}
