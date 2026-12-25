using System.IO;
using System.Runtime.InteropServices;
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
using Microsoft.Win32.SafeHandles;
#endif

namespace Blanketmen.Hypnos.LocalStorage
{
    internal static class StorageFileSystem
    {
        private const int ErrorHandleDiskFull = 39;
        private const int ErrorDiskFull = 112;

#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
        private const int MoveFileReplaceExisting = 0x1;
        private const int MoveFileWriteThrough = 0x8;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool MoveFileExW(string existingFileName, string newFileName, int flags);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool FlushFileBuffers(SafeFileHandle file);

        internal static void Replace(string temporary, string path)
        {
            // ReplaceFileW can lose the destination on failure (1176). Use a same-volume rename only.
            if (!MoveFileExW(temporary, path, MoveFileReplaceExisting | MoveFileWriteThrough))
                throw Win32Error("commit", Marshal.GetLastWin32Error());
        }

        private static IOException Win32Error(string operation, int code)
        {
            return new IOException($"Could not {operation} the record (Win32 error {code}).", HResult(code));
        }
#else
        private const int NoSpaceLeft = 28;

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal", EntryPoint = "HypnosSyncFile")]
        private static extern int SyncFile([MarshalAs(UnmanagedType.LPUTF8Str)] string path);
#else
        private const int ReadOnly = 0;

        [DllImport("libc", EntryPoint = "open", SetLastError = true)]
        private static extern int Open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);

        [DllImport("libc", EntryPoint = "fsync", SetLastError = true)]
        private static extern int Fsync(int descriptor);

        [DllImport("libc", EntryPoint = "close", SetLastError = true)]
        private static extern int Close(int descriptor);

        private static int SyncFile(string path)
        {
            // On POSIX, IL2CPP's file handle is not a file descriptor.
            int descriptor = Open(path, ReadOnly);
            if (descriptor < 0)
                return Marshal.GetLastWin32Error();

            int error = 0;
            try
            {
                if (Fsync(descriptor) != 0)
                    error = Marshal.GetLastWin32Error();
            }
            finally
            {
                if (Close(descriptor) != 0 && error == 0)
                    error = Marshal.GetLastWin32Error();
            }
            return error;
        }
#endif

        internal static void Replace(string temporary, string path)
        {
            if (File.Exists(path))
                File.Replace(temporary, path, null);
            else
                File.Move(temporary, path);
        }
#endif

        // Unity's FileStream.Flush(true) can discard native sync errors.
        internal static void Flush(FileStream stream)
        {
            stream.Flush();
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
            if (!FlushFileBuffers(stream.SafeFileHandle))
                throw Win32Error("flush", Marshal.GetLastWin32Error());
#else
            int error = SyncFile(stream.Name);
            if (error == 0)
                return;

            string message = $"Could not flush the record (errno {error}).";
            // Only ENOSPC maps to a disk-full HRESULT. Other errno values can collide with Win32 codes.
            if (error == NoSpaceLeft)
                throw new IOException(message, HResult(ErrorHandleDiskFull));
            throw new IOException(message);
#endif
        }

        private static int HResult(int code)
        {
            return unchecked((int)0x80070000) | (code & 0xffff);
        }

        internal static bool IsInsufficientSpace(IOException error)
        {
            // Unity's POSIX layer reports ERROR_HANDLE_DISK_FULL as well.
            int code = error.HResult & 0xffff;
            return code == ErrorHandleDiskFull || code == ErrorDiskFull;
        }
    }
}