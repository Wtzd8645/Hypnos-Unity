using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Blanketmen.Hypnos.Gui
{
    /// <summary>Complete on Unity's main thread, even after cancellation or GUI shutdown.</summary>
    public interface IGuiContentLoader
    {
        UniTask<GuiLoadResult> LoadAsync(string contentId, CancellationToken cancellationToken);
    }

    public readonly struct GuiLoadResult
    {
        public static GuiLoadResult Canceled => default;

        public static GuiLoadResult Success(GameObject prefab, Action release) =>
            new GuiLoadResult(GuiStatus.Succeeded, prefab, release, null, null);

        public static GuiLoadResult Failure(string message, object reason = null) =>
            new GuiLoadResult(GuiStatus.Failed, null, null, message, reason);

        public GuiStatus Status { get; }
        public GameObject Prefab { get; }
        /// <summary>Invoked once per successful load, including late success. Null if no cleanup is required.</summary>
        public Action Release { get; }
        public string Message { get; }
        public object Reason { get; }

        private GuiLoadResult(GuiStatus status, GameObject prefab, Action release, string message, object reason)
        {
            Status = status;
            Prefab = prefab;
            Release = release;
            Message = message;
            Reason = reason;
        }
    }
}
