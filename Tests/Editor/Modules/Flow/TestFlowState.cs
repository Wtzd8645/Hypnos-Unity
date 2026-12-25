using System;
using System.Collections.Generic;
using System.Threading;
using Blanketmen.Hypnos.Flow;
using Cysharp.Threading.Tasks;

namespace Blanketmen.Hypnos.Tests.Flow
{
    internal sealed class TestFlowState : FlowState
    {
        public FlowStateId Id { get; }
        public List<string> Calls { get; }
        public List<FlowEntry> Entries { get; } = new List<FlowEntry>();
        public List<CancellationToken> EntryTokens { get; } = new List<CancellationToken>();
        public List<FlowStateId> ExitTargets { get; } = new List<FlowStateId>();
        public List<CancellationToken> ExitTokens { get; } = new List<CancellationToken>();
        public List<float> Ticks { get; } = new List<float>();
        public List<float> FixedTicks { get; } = new List<float>();

        public Func<FlowEntry, CancellationToken, UniTask> OnEnter { get; set; }
        public Func<FlowStateId, CancellationToken, UniTask> OnExit { get; set; }
        public Action<float> OnTick { get; set; }
        public Action<float> OnFixedTick { get; set; }
        public Action OnDispose { get; set; }

        public TestFlowState(string name, List<string> calls)
        {
            Id = new FlowStateId(name);
            Calls = calls;
        }

        public FlowStateDefinition Define(FlowStateId? parentId = null, params FlowTransition[] transitions)
        {
            return new FlowStateDefinition(Id, _ => this, parentId, transitions);
        }

        public override UniTask EnterAsync(FlowEntry entry, CancellationToken token)
        {
            Calls.Add($"Enter {Id}");
            Entries.Add(entry);
            EntryTokens.Add(token);
            return OnEnter?.Invoke(entry, token) ?? UniTask.CompletedTask;
        }

        public override UniTask ExitAsync(FlowStateId targetId, CancellationToken token)
        {
            Calls.Add($"Exit {Id}");
            ExitTargets.Add(targetId);
            ExitTokens.Add(token);
            return OnExit?.Invoke(targetId, token) ?? UniTask.CompletedTask;
        }

        public override void Tick(float deltaSeconds)
        {
            Calls.Add($"Tick {Id}");
            Ticks.Add(deltaSeconds);
            OnTick?.Invoke(deltaSeconds);
        }

        public override void FixedTick(float fixedDeltaSeconds)
        {
            Calls.Add($"FixedTick {Id}");
            FixedTicks.Add(fixedDeltaSeconds);
            OnFixedTick?.Invoke(fixedDeltaSeconds);
        }

        public override void Dispose()
        {
            Calls.Add($"Dispose {Id}");
            OnDispose?.Invoke();
        }
    }
}
