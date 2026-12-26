using System;
using System.Collections.Generic;
using UnityEngine;

namespace Blanketmen.Hypnos.Gui
{
    // A slot stays occupied through destruction. Its timer starts after entrance.
    internal sealed class GuiNotificationQueue
    {
        internal static void Validate(float duration)
        {
            if (!(duration > 0) || float.IsInfinity(duration))
            {
                throw new ArgumentOutOfRangeException(nameof(duration));
            }
        }

        private readonly Action<GuiEntry> close;
        private readonly int limit;
        private readonly List<GuiOpening> waiting = new();
        private readonly List<(GuiEntry entry, double deadline)> active = new();
        private GuiOpening loading;

        internal float Duration { get; }

        internal GuiNotificationQueue(int limit, float duration, Action<GuiEntry> close)
        {
            if (limit < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(limit));
            }
            Validate(duration);
            this.limit = limit;
            this.close = close;
            Duration = duration;
        }

        internal void Enqueue(GuiOpening opening) => waiting.Add(opening);

        internal GuiOpening TakeNext()
        {
            if (loading != null || active.Count >= limit || waiting.Count == 0)
            {
                return null;
            }
            loading = waiting[0];
            waiting.RemoveAt(0);
            return loading;
        }

        internal void OnCreated(GuiEntry entry)
        {
            loading = null;
            active.Add((entry, double.PositiveInfinity));
        }

        internal void OnFinished(GuiOpening opening)
        {
            if (opening == loading)
            {
                loading = null;
            }
            else if (opening.entry == null)
            {
                waiting.Remove(opening);
            }
            else if (!opening.entry.IsClosing)
            {
                int index = active.FindIndex(item => item.entry == opening.entry);
                active[index] = (opening.entry, Time.unscaledTimeAsDouble + opening.options.duration);
            }
        }

        internal void OnDestroyed(GuiEntry entry) => active.RemoveAll(item => item.entry == entry);

        internal void Expire()
        {
            double now = Time.unscaledTimeAsDouble;
            foreach ((GuiEntry entry, double deadline) in active)
            {
                if (deadline <= now && !entry.IsClosing)
                {
                    close(entry);
                }
            }
        }
    }
}
