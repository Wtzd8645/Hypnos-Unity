using System;
using System.Collections.Generic;
using System.Threading;
using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Blanketmen.Hypnos.Tests.Gui
{
    public sealed class ControlledLoader : IGuiContentLoader
    {
        public sealed class Load
        {
            internal readonly UniTaskCompletionSource<GuiLoadResult> source = new();

            public string Id { get; internal set; }
            public CancellationToken Token { get; internal set; }
            public int Releases { get; private set; }

            public void Succeed(Component prefab) => source.TrySetResult(GuiLoadResult.Success(prefab.gameObject, () => ++Releases));
            public void Fail(string message, object reason) => source.TrySetResult(GuiLoadResult.Failure(message, reason));
            public void Cancel() => source.TrySetResult(GuiLoadResult.Canceled);
            public void Throw(Exception exception) => source.TrySetException(exception);
        }

        public List<Load> Loads { get; } = new();

        public UniTask<GuiLoadResult> LoadAsync(string contentId, CancellationToken cancellationToken)
        {
            Load load = new Load { Id = contentId, Token = cancellationToken };
            Loads.Add(load);
            return load.source.Task;
        }
    }
}
