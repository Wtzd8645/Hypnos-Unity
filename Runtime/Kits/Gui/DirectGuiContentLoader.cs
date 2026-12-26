using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Blanketmen.Hypnos.Gui
{
    /// <summary>Resolves listed identifiers synchronously and delegates only missing identifiers.</summary>
    public sealed class DirectGuiContentLoader : IGuiContentLoader
    {
        private readonly Dictionary<string, GameObject> prefabs = new();
        private readonly IGuiContentLoader fallback;

        public DirectGuiContentLoader(IEnumerable<GuiContentReference> references, IGuiContentLoader fallback = null)
        {
            this.fallback = fallback;
            foreach (GuiContentReference entry in references)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.id) || !entry.prefab)
                {
                    throw new ArgumentException("Each direct reference needs an identifier and prefab.", nameof(references));
                }

                prefabs.Add(entry.id, entry.prefab.gameObject);
            }
        }

        public UniTask<GuiLoadResult> LoadAsync(string contentId, CancellationToken cancellationToken)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return UniTask.FromResult(GuiLoadResult.Canceled);
            }

            if (prefabs.TryGetValue(contentId, out GameObject prefab))
            {
                return UniTask.FromResult(GuiLoadResult.Success(prefab, null));
            }

            if (contentId == MessageBox.DefaultContentId)
            {
                GameObject builtIn = Resources.Load<GameObject>(contentId);
                return UniTask.FromResult(builtIn ? GuiLoadResult.Success(builtIn, null)
                    : GuiLoadResult.Failure($"Missing built-in prefab '{contentId}'."));
            }

            return fallback?.LoadAsync(contentId, cancellationToken)
                ?? UniTask.FromResult(GuiLoadResult.Failure($"No direct reference for '{contentId}'."));
        }
    }
}
