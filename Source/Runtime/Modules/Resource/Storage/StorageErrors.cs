using System;
using System.IO;

namespace Blanketmen.Hypnos.Resource
{
    internal static class StorageErrors
    {
        public static void CloseAfterFailure(Stream stream, Exception failure)
        {
            try
            {
                stream.Dispose();
            }
            catch (Exception cleanup)
            {
                throw new AggregateException(failure, cleanup);
            }
        }

        public static Exception WithFile(string id, Exception error)
        {
            if (error is AggregateException aggregate)
            {
                return new AggregateException($"Operation failed for '{id}'.", aggregate);
            }
            string message = $"Operation failed for '{id}'. {error.Message}";
            return error is IOException ? new IOException(message, error) : new InvalidOperationException(message, error);
        }

        public static bool IsInsufficientSpace(Exception error)
        {
            if (error is AggregateException aggregate)
            {
                foreach (Exception cause in aggregate.InnerExceptions)
                {
                    if (!IsInsufficientSpace(cause))
                    {
                        return false;
                    }
                }
                return aggregate.InnerExceptions.Count > 0;
            }
            if (!(error is IOException))
            {
                return false;
            }
            // Unity runtimes may surface Win32 disk-full codes or native ENOSPC.
            int code = error.HResult & 0xffff;
            return code == 112 || code == 39 || code == 28;
        }
    }
}
