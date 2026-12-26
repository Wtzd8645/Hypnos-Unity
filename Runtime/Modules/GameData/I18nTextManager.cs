using System;
using System.IO;
using System.IO.MemoryMappedFiles;

namespace Blanketmen.Hypnos
{
    public readonly unsafe struct NI18nTextArray
    {
        public readonly int length;
        private readonly uint* pointer;

        public string this[int index]
        {
            get
            {
                return pointer == null || index < 0 || index >= length
                    ? throw new AccessViolationException()
                    : I18nTextManager.Instance.GetText(*(pointer + index));
            }
        }

        public NI18nTextArray(uint* ptr, int len)
        {
            pointer = ptr;
            length = len;
        }
    }

    public sealed unsafe class I18nTextManager
    {
        private const string FileExt = ".dat";
        private const string I18nFilePrefix = "I18nText_";
        private const int TextCountSize = 4;
        private const int KeySize = 4;
        private const int InfoTableEntrySize = 8;

        private static readonly System.Text.Encoding StringEncoder = System.Text.Encoding.UTF8;

        public static I18nTextManager Instance { get; } = new I18nTextManager();

        private static string ReadText(byte* i18nMmapPtr, uint id)
        {
            int min = 0;
            int max = *(int*)i18nMmapPtr - 1;
            while (min <= max)
            {
                int mid = (min + max) / 2;
                int offset = TextCountSize + mid * InfoTableEntrySize;
                uint key = *(uint*)(i18nMmapPtr + offset);
                if (id == key)
                {
                    byte* textPtr = i18nMmapPtr + *(int*)(i18nMmapPtr + offset + KeySize);
                    return StringEncoder.GetString(textPtr + TextCountSize, *(int*)textPtr);
                }

                if (id < key)
                {
                    max = mid - 1;
                }
                else
                {
                    min = mid + 1;
                }
            }
            return id.ToString();
        }

        /// <summary>
        /// Raised synchronously once the new language is available to GetText.
        /// Subscriber exceptions are logged without interrupting other updates.
        /// </summary>
        public event Action LanguageChanged;

        private string i18nTextDirPath;
        private MemoryMappedViewAccessor textView;

        public string CurrentLanguage { get; private set; }

        private I18nTextManager() { }

        public void Dispose()
        {
            MemoryMappedViewAccessor previous = textView;
            textView = null;
            CurrentLanguage = null;
            previous?.Dispose();
        }

        public void SetI18nTextDirectoryPath(string i18nTextDirPath)
        {
            this.i18nTextDirPath = i18nTextDirPath;
        }

        public void SwitchLanguage(string langName)
        {
            if (CurrentLanguage == langName)
            {
                return;
            }

            MemoryMappedViewAccessor next;
            try
            {
                string filePath = Path.Combine(i18nTextDirPath, $"{I18nFilePrefix}{langName}{FileExt}");
                // The view keeps the mapping alive independently of the file handle.
                using MemoryMappedFile file = MemoryMappedFile.CreateFromFile(filePath, FileMode.Open, null, 0, MemoryMappedFileAccess.Read);
                next = file.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            }
            catch (Exception e)
            {
                Logging.ReportException(Logging.HypnosCategory, e);
                return;
            }

            MemoryMappedViewAccessor previous = textView;
            textView = next;
            CurrentLanguage = langName;
            previous?.Dispose();
            if (LanguageChanged == null)
            {
                return;
            }

            foreach (Action callback in LanguageChanged.GetInvocationList())
            {
                try
                {
                    callback();
                }
                catch (Exception error)
                {
                    Logging.ReportException(Logging.HypnosCategory, error);
                }
            }
        }

        public string GetText(uint id)
        {
            if (textView == null)
            {
                return id.ToString();
            }

            byte* pointer = null;
            textView.SafeMemoryMappedViewHandle.AcquirePointer(ref pointer);
            try
            {
                return ReadText(pointer, id);
            }
            finally
            {
                textView.SafeMemoryMappedViewHandle.ReleasePointer();
            }
        }
    }
}
