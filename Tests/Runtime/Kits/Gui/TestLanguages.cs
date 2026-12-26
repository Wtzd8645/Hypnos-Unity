using System;
using System.IO;
using System.Text;

namespace Blanketmen.Hypnos.Tests.Gui
{
    internal sealed class TestLanguages : IDisposable
    {
        private const uint Greeting = 1;
        private const uint Literal = 2;

        private readonly I18nTextManager manager = I18nTextManager.Instance;
        private string directory;

        internal TestLanguages()
        {
            directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            WriteLanguage("en", "Hello {0}", "{name}");
            WriteLanguage("fr", "Salut {0}", "{nom}");
            manager.SetI18nTextDirectoryPath(directory);
            manager.SwitchLanguage("en");
        }

        public void Dispose()
        {
            manager.Dispose();
            manager.SetI18nTextDirectoryPath(null);
            Directory.Delete(directory, true);
        }

        private void WriteLanguage(string language, string greeting, string literal)
        {
            byte[] first = Encoding.UTF8.GetBytes(greeting);
            byte[] second = Encoding.UTF8.GetBytes(literal);
            const int TableEnd = sizeof(int) + 2 * (sizeof(uint) + sizeof(int));
            using BinaryWriter writer = new BinaryWriter(File.Create(Path.Combine(directory, $"I18nText_{language}.dat")));
            writer.Write(2);
            writer.Write(Greeting);
            writer.Write(TableEnd);
            writer.Write(Literal);
            writer.Write(TableEnd + sizeof(int) + first.Length);
            writer.Write(first.Length);
            writer.Write(first);
            writer.Write(second.Length);
            writer.Write(second);
        }
    }
}
