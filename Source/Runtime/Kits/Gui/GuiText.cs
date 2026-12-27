using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

namespace Blanketmen.Hypnos.Gui
{
    /// <summary>
    /// For a TMP_Text reference, assign the text property to stop language updates.
    /// Its non-virtual SetText methods cannot signal an assignment of the same value.
    /// </summary>
    public class GuiText : TextMeshProUGUI
    {
        private static readonly HashSet<GuiText> Texts = new HashSet<GuiText>();

        private static ITextSource source;

        /// <summary>
        /// Provides the text for IDs. Setting it updates existing text before returning.
        /// The caller keeps ownership. Without a source, text shows its ID.
        /// </summary>
        public static ITextSource Source
        {
            get => source;
            set
            {
                if (source != null)
                {
                    source.Changed -= OnSourceChanged;
                }
                source = value;
                if (source != null)
                {
                    source.Changed += OnSourceChanged;
                }
                OnSourceChanged();
            }
        }

#if UNITY_EDITOR
        // Without a domain reload, the source would survive into the next Play Mode session.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearSource()
        {
            Source = null;
        }
#endif

        private static void OnSourceChanged()
        {
            foreach (GuiText text in new List<GuiText>(Texts))
            {
                try
                {
                    text.UpdateTranslation();
                }
                catch (Exception exception)
                {
                    // An earlier update can destroy the text, after which its name throws but ToString does not.
                    Logging.ReportException(Logging.HypnosCategory, new InvalidOperationException(
                        $"{text} cannot show text ID {text.i18nTextId}.", exception));
                }
            }
        }

        [SerializeField] private uint i18nTextId;

        private string[] arguments;
        private string lastTranslation;

        /// <summary>Assigning text directly stops language updates, even when the value is unchanged.</summary>
        public override string text
        {
            get => base.text;
            set
            {
                ClearBinding();
                base.text = value;
            }
        }

#if UNITY_EDITOR
        protected override void Reset()
        {
            base.Reset();
            raycastTarget = false;
        }
#endif

        protected override void Awake()
        {
            base.Awake();
            if (Application.IsPlaying(gameObject))
            {
                Texts.Add(this);
                UpdateTranslation();
            }
        }

        protected override void OnDestroy()
        {
            Texts.Remove(this);
            base.OnDestroy();
        }

        /// <summary>Follows language changes until direct text is assigned. Without arguments, braces are literal.</summary>
        public void SetI18nText(uint id, params string[] args)
        {
            i18nTextId = id;
            arguments = (string[])args?.Clone();
            RefreshText();
        }

        // TMP's setters are non-virtual.
        public new void SetText(string sourceText)
        {
            text = sourceText;
        }

        public new void SetText(string sourceText, float arg0, float arg1 = 0, float arg2 = 0, float arg3 = 0,
            float arg4 = 0, float arg5 = 0, float arg6 = 0, float arg7 = 0)
        {
            ClearBinding();
            base.SetText(sourceText, arg0, arg1, arg2, arg3, arg4, arg5, arg6, arg7);
        }

        public new void SetText(StringBuilder sourceText)
        {
            ClearBinding();
            base.SetText(sourceText);
        }

        public new void SetText(ReadOnlySpan<char> sourceText)
        {
            ClearBinding();
            base.SetText(sourceText);
        }

        public new void SetText(ReadOnlySpan<char> sourceText, int start, int length)
        {
            ClearBinding();
            base.SetText(sourceText, start, length);
        }

        public new void SetText(char[] sourceText) => SetCharArray(sourceText);

        public new void SetText(char[] sourceText, int start, int length) => SetCharArray(sourceText, start, length);

        public new void SetCharArray(char[] sourceText)
        {
            ClearBinding();
            base.SetCharArray(sourceText);
        }

        public new void SetCharArray(char[] sourceText, int start, int length)
        {
            ClearBinding();
            base.SetCharArray(sourceText, start, length);
        }

        private void ClearBinding()
        {
            i18nTextId = 0;
            arguments = null;
            lastTranslation = null;
        }

        private void UpdateTranslation()
        {
            if (i18nTextId == 0)
            {
                return;
            }
            // A call through a TMP_Text reference bypasses the GuiText setters.
            if (lastTranslation != null && base.text != lastTranslation)
            {
                ClearBinding();
                return;
            }
            RefreshText();
        }

        private void RefreshText()
        {
            string value = source == null ? i18nTextId.ToString() : source.GetText(i18nTextId);
            lastTranslation = arguments?.Length > 0 ? string.Format(value, arguments) : value;
            base.text = lastTranslation;
        }
    }
}
