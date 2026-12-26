using System;

namespace Blanketmen.Hypnos.Gui
{
    /// <summary>Only a failed request has diagnostics. A default result is canceled.</summary>
    public enum GuiStatus
    {
        Canceled,
        Succeeded,
        Failed
    }

    /// <summary>Distinguishes loading failures from prefabs missing the requested interface.</summary>
    public enum GuiFailureReason
    {
        ContentUnavailable,
        ContentMismatch
    }

    /// <summary>Identifies the failed interface request and preserves any reason supplied by its loader.</summary>
    public sealed class GuiFailure
    {
        public Type InterfaceType { get; }
        public string ContentId { get; }
        public GuiFailureReason Reason { get; }
        public string Message { get; }
        public object LoaderReason { get; }

        internal GuiFailure(Type type, string id, GuiFailureReason reason, string message, object loaderReason = null)
        {
            InterfaceType = type;
            ContentId = id;
            Reason = reason;
            Message = message;
            LoaderReason = loaderReason;
        }
    }

    /// <summary>A close or snackbar action wait is either Succeeded or Canceled. The default is Canceled.</summary>
    public readonly struct GuiResult
    {
        internal static readonly GuiResult Success = new(GuiStatus.Succeeded);

        public GuiStatus Status { get; }
        /// <summary>Null for both succeeded and canceled waits.</summary>
        public GuiFailure Failure { get; }

        private GuiResult(GuiStatus status)
        {
            Status = status;
            Failure = null;
        }
    }

    /// <summary>Only success has a value. Only failure has diagnostics. The default result is canceled.</summary>
    public readonly struct GuiResult<T>
    {
        public GuiStatus Status { get; }
        public T Value { get; }
        public GuiFailure Failure { get; }

        internal GuiResult(T value)
        {
            Status = GuiStatus.Succeeded;
            Value = value;
            Failure = null;
        }

        internal GuiResult(GuiFailure failure)
        {
            Status = GuiStatus.Failed;
            Value = default;
            Failure = failure;
        }
    }
}
