using System;
using System.Collections.Generic;
using Blanketmen.Hypnos.Network;

namespace Blanketmen.Hypnos.Tests.Network
{
    internal sealed class TestCommunicator : Communicator
    {
        private sealed class NumberEvent : ICommunicatorEvent
        {
            public int Value { get; }

            public NumberEvent(int value) => Value = value;
        }

        public event Action<int> Received;

        public List<int> Delivered { get; } = new List<int>();
        public Action<int> ReleaseHandler { get; set; }
        public List<int> Released { get; } = new List<int>();
        public List<int> ReclaimedByProducer { get; } = new List<int>();
        public int PendingCount => PendingEvents;

        public bool CanOperate => IsRunning;
        public Func<bool> InitializeHandler { get; set; }
        public Action StoppingHandler { get; set; }
        public Action DisposeHandler { get; set; }
        public int InitializeCount { get; private set; }
        public int DisposeCount { get; private set; }

        public TestCommunicator(int capacity = 4, int? limit = null) : base(capacity, limit) { }

        protected override bool OnInitialize()
        {
            ++InitializeCount;
            return InitializeHandler?.Invoke() ?? true;
        }

        protected override void OnStopping() => StoppingHandler?.Invoke();

        protected override void OnDispose()
        {
            ++DisposeCount;
            DisposeHandler?.Invoke();
        }

        public bool Post(int value)
        {
            NumberEvent evt = new NumberEvent(value);
            if (TryEnqueue(evt))
            {
                return true;
            }

            ReclaimedByProducer.Add(evt.Value);
            return false;
        }

        protected override void DispatchEvent(ICommunicatorEvent evt)
        {
            int value = ((NumberEvent)evt).Value;
            Delivered.Add(value);
            Received?.Invoke(value);
        }

        protected override void ReleaseEvent(ICommunicatorEvent evt)
        {
            int value = ((NumberEvent)evt).Value;
            Released.Add(value);
            ReleaseHandler?.Invoke(value);
        }
    }
}
