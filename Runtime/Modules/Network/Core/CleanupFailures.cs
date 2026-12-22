using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;

namespace Blanketmen.Hypnos.Network
{
    internal sealed class CleanupFailures
    {
        private const string DataKey = "Blanketmen.Hypnos.Network.CleanupFailures";

        // Delivery must propagate the exact callback/codec exception, even if cleanup fails too.
        internal static void Attach(Exception original, Exception cleanupFailure)
        {
            try
            {
                IDictionary data = original.Data;
                if (!(data[DataKey] is List<Exception> failures))
                {
                    if (data.IsReadOnly)
                    {
                        return;
                    }
                    failures = new List<Exception>();
                    data[DataKey] = failures;
                }
                failures.Add(cleanupFailure);
            }
            catch (Exception)
            {
                // Data is virtual. A failing accessor or custom dictionary must never mask delivery failure.
            }
        }

        private readonly List<Exception> errors = new List<Exception>();

        internal void Record(Exception error) => errors.Add(error);

        internal void Attempt(Action cleanup)
        {
            try
            {
                cleanup();
            }
            catch (Exception error)
            {
                errors.Add(error);
            }
        }

        internal void ThrowIfAny(Exception initial)
        {
            if (errors.Count == 0)
            {
                return;
            }

            if (initial != null)
            {
                errors.Insert(0, initial);
            }
            if (errors.Count == 1)
            {
                ExceptionDispatchInfo.Capture(errors[0]).Throw();
            }
            throw new AggregateException(errors);
        }
    }
}
