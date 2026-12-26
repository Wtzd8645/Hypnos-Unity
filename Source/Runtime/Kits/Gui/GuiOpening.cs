using System;
using System.Collections.Generic;
using System.Threading;

namespace Blanketmen.Hypnos.Gui
{
    // Each caller retains its own cancellation and result even when sharing an opening.
    internal sealed class GuiOpenRequest
    {
        internal GuiEntry owner;
        internal long requestOrder;
        internal object parameter;
        internal bool isBlocking;
        internal bool canCloseOnBack;
        internal bool shouldWaitForChoice;
        internal CancellationToken token;
        internal CancellationTokenRegistration registration;
        internal Action<GuiEntry, GuiFailure, Exception> complete;
    }

    internal struct GuiOpenOptions
    {
        internal GuiWorldAnchor anchor;
        internal PopupPlacement? placement;
        internal GuiNotificationQueue queue;
        internal float duration;

        internal bool HasLostAnchor => anchor != null && !anchor.target;
    }

    // An opening shares one load and entrance among its pending requests.
    internal sealed class GuiOpening
    {
        internal readonly GuiOpenOptions options;
        internal readonly GuiKind kind;
        internal readonly Type type;
        internal readonly GuiContentAttribute content;
        internal readonly List<GuiOpenRequest> requests = new();
        internal GuiEntry entry;
        internal bool hasCreatedInstance;

        internal bool AllowsMultiple => kind.AllowsMultiple || content.AllowsMultiple;
        internal GuiOpenRequest Latest => requests[requests.Count - 1];

        internal GuiOpening(GuiKind kind, Type type, GuiContentAttribute content, GuiOpenOptions options)
        {
            this.options = options;
            this.kind = kind;
            this.type = type;
            this.content = content;
        }
    }
}
