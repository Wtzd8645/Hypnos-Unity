using System;
using System.Collections.Generic;
using Blanketmen.Hypnos.Gui;

namespace Blanketmen.Hypnos.Tests.Gui
{
    internal sealed class TestTextSource : ITextSource
    {
        public event Action Changed;

        private IReadOnlyDictionary<uint, string> texts;

        internal TestTextSource(IReadOnlyDictionary<uint, string> texts)
        {
            this.texts = texts;
        }

        public string GetText(uint id) => texts[id];

        internal void Switch(IReadOnlyDictionary<uint, string> next)
        {
            texts = next;
            Changed?.Invoke();
        }
    }
}
