using System.Threading;
using Cysharp.Threading.Tasks;

namespace Blanketmen.Hypnos.Gui
{
    internal interface ISnackbar
    {
        void OnAction();
    }

    /// <summary>A snackbar with one pointer action and no opening parameter.</summary>
    public abstract class SnackbarBase : SnackbarBase<System.ValueTuple> { }

    /// <summary>Place one GuiSnackbarAction on a raycastable graphic. Avoid controls that take selection.</summary>
    public abstract class SnackbarBase<TParameter> : GuiInterface<TParameter>, ISnackbar
    {
        private bool wasActionClicked;

        internal sealed override void ValidateContent(System.Type interfaceType)
        {
            int count = GetComponentsInChildren<GuiSnackbarAction>(true).Length;
            if (count != 1)
            {
                Logging.Record(LogLevel.Error, Gui.LogCategory, nameof(GuiManager), "Expected exactly one GuiSnackbarAction.",
                    ("InterfaceType", interfaceType.ToString()), ("ContentId", entry.content.Id), ("ActionCount", count.ToString()));
            }
        }

        void ISnackbar.OnAction()
        {
            if (entry?.isOperable == true && !entry.IsClosing)
            {
                wasActionClicked = true;
                CloseAsync().Forget();
            }
        }

        /// <summary>Succeeds after destruction only if the action was clicked. Canceling a wait leaves the snackbar open.</summary>
        public UniTask<GuiResult> WaitAsync(CancellationToken cancellationToken = default) =>
            WaitForCloseAsync(cancellationToken).ContinueWith(result => wasActionClicked ? result : default);
    }
}
