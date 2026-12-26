using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Blanketmen.Hypnos.Gui
{
    internal sealed class GuiContentCache
    {
        private sealed class Item
        {
            internal readonly List<GuiOpening> waiting = new();
            internal CancellationTokenSource loading;
            internal GuiLoadResult content;
            internal int users;
            internal double expires;
        }

        private readonly GuiManager manager;
        private readonly IGuiContentLoader loader;
        private readonly float retention;
        private readonly Dictionary<string, Item> items = new();
        private readonly List<string> expired = new();

        internal GuiContentCache(GuiManager manager, IGuiContentLoader loader, float retention)
        {
            this.manager = manager;
            this.loader = loader;
            this.retention = retention;
        }

        internal void Acquire(GuiOpening opening)
        {
            string id = opening.content.Id;
            if (!items.TryGetValue(id, out Item item))
            {
                item = new Item();
                items.Add(id, item);
                item.waiting.Add(opening);
                LoadAsync(id, item).Forget();
            }
            else if (item.loading != null)
            {
                item.waiting.Add(opening);
            }
            else
            {
                ++item.users;
                manager.OnLoaded(opening, item.content, null);
            }
        }

        internal void Cancel(GuiOpening opening)
        {
            if (items.TryGetValue(opening.content.Id, out Item item) && item.waiting.Remove(opening)
                && item.waiting.Count == 0 && !item.loading.IsCancellationRequested)
            {
                try
                {
                    item.loading.Cancel();
                }
                catch (Exception exception)
                {
                    Logging.ReportException(manager.LogCategory, exception);
                }
            }
        }

        private async UniTask LoadAsync(string id, Item item)
        {
            item.loading = new CancellationTokenSource();
            GuiLoadResult result = default;
            Exception fault = null;
            try
            {
                result = await loader.LoadAsync(id, item.loading.Token);
            }
            catch (Exception exception)
            {
                fault = exception;
            }

            // Cancel may complete a loader inline. Dispose its source only after Cancel has returned.
            manager.Dispatch(() => FinishLoad(id, item, result, fault));
        }

        private void FinishLoad(string id, Item item, GuiLoadResult result, Exception fault)
        {
            bool wasCanceled = item.loading.IsCancellationRequested;
            item.loading.Dispose();
            item.loading = null;
            if (wasCanceled)
            {
                Release(result);
                if (item.waiting.Count == 0)
                {
                    items.Remove(id);
                }
                else
                {
                    LoadAsync(id, item).Forget();
                }
                return;
            }

            GuiOpening[] waiting = item.waiting.ToArray();
            item.waiting.Clear();
            if (result.Status == GuiStatus.Succeeded)
            {
                item.content = result;
                item.users = waiting.Length;
            }
            else
            {
                items.Remove(id);
            }

            // Each opening observes the preceding one, but publish results only after the batch.
            foreach (GuiOpening opening in waiting)
            {
                manager.ProcessStep(() => manager.OnLoaded(opening, result, fault));
            }
        }

        internal void Return(string id, bool canRetain)
        {
            Item item = items[id];
            if (--item.users != 0)
            {
                return;
            }
            if (canRetain && retention > 0)
            {
                item.expires = Time.unscaledTimeAsDouble + retention;
                return;
            }

            items.Remove(id);
            Release(item.content);
        }

        internal void ReleaseUnused(double now)
        {
            foreach (KeyValuePair<string, Item> pair in items)
            {
                Item item = pair.Value;
                if (item.loading == null && item.users == 0 && item.expires <= now)
                {
                    expired.Add(pair.Key);
                }
            }
            foreach (string id in expired)
            {
                Item item = items[id];
                items.Remove(id);
                Release(item.content);
            }
            expired.Clear();
        }

        private void Release(GuiLoadResult result)
        {
            try
            {
                result.Release?.Invoke();
            }
            catch (Exception exception)
            {
                Logging.ReportException(manager.LogCategory, exception);
            }
        }
    }
}
