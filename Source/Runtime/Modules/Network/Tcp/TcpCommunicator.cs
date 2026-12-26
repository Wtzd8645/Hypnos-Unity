using System;
using System.Collections.Generic;
using System.Net.Sockets;

namespace Blanketmen.Hypnos.Network
{
    public abstract class TcpCommunicator : Communicator, INetworkPump
    {
        // Nonblocking sockets never leave an outstanding operation using module memory.
        // The manager can interrupt this idle delay for caller operations and returned capacity.
        private const int PollMilliseconds = 4;

        private readonly Dictionary<ConnectionHandle, TcpSession> sessions = new Dictionary<ConnectionHandle, TcpSession>();
        private readonly List<TcpSession> active = new List<TcpSession>();
        private readonly LinkedList<TcpEvent> waiting = new LinkedList<TcpEvent>();
        private readonly TcpLimits individual;
        private readonly byte[] probe = new byte[1];

        private int pendingSends;
        private int pendingSendBytes;
        private int pendingReceiveBytes;

        private bool shouldRetryWaiting;
        private bool hasInvalidWaitingPayloads;

        internal object Gate { get; } = new object();
        internal TcpOptions Options { get; }
        internal int MaxFrameSize => Options.MaxFrameSize;
        internal abstract int ReceiveCapacity { get; }
        internal int SessionCount => sessions.Count;
        internal int WaitingListenerStops { get; private set; }

        // Count a slot until OnDequeued can also release its per-session charge.
        // The FIFO itself may have already removed the item while waiting for Gate.
        internal int AdmittedEvents { get; private set; }

        internal TcpCommunicator(TcpOptions options, bool isServer, bool isStream)
            : base(options.MaxPendingEvents, options.MaxEventsPerUpdate)
        {
            Options = options.Snapshot(isServer, isStream);
            individual = Options.PerConnection ?? Options;
        }

        internal abstract bool PumpEndpoint();
        internal abstract void StopEndpoint();
        internal abstract void DispatchControl(TcpEvent evt);
        internal abstract IncomingFrame Inspect(ReadOnlySpan<byte> bytes, bool endOfInput);
        internal abstract void DeliverPayload(TcpSession session, ReadOnlySpan<byte> payload, object metadata);

        internal IncomingFrame InspectStream(int count)
        {
            int length = Math.Min(count, Math.Min(Options.MaxPendingReceiveBytes, individual.MaxPendingReceiveBytes));
            return new IncomingFrame(FrameStatus.Complete, length, 0, length);
        }

        protected sealed override void OnStopping()
        {
            CleanupFailures failures = new CleanupFailures();
            lock (Gate)
            {
                failures.Attempt(StopEndpoint);
                foreach (TcpSession session in sessions.Values)
                {
                    failures.Attempt(session.Stop);
                }
            }
            failures.ThrowIfAny(null);
        }

        protected sealed override void OnDispose()
        {
            foreach (TcpSession session in sessions.Values)
            {
                session.ReleaseBuffers();
            }
            sessions.Clear();
            active.Clear();
            waiting.Clear();
            WaitingListenerStops = 0;
            pendingSends = 0;
            pendingSendBytes = 0;
        }

        int INetworkPump.Pump()
        {
            bool hasEndpoint;
            lock (Gate)
            {
                if (!IsRunning) return -1;
                FlushWaiting();
                hasEndpoint = PumpEndpoint();
                active.AddRange(sessions.Values);
            }

            bool hasProgress = false;
            foreach (TcpSession session in active)
            {
                ReadOnlySpan<byte> input;
                bool endOfInput;
                lock (Gate)
                {
                    if (!IsRunning) break;
                    FlushWaiting();
                    // A previous session's post may have flushed this snapshot entry's terminal.
                    if (session.HasEnded && (!sessions.TryGetValue(session.handle, out TcpSession current) || current != session))
                        continue;
                    hasProgress |= AdvanceTransport(session);
                    input = session.GetInput(out endOfInput);
                }

                ProcessInput(session, input, endOfInput);
                lock (Gate)
                {
                    if (!IsRunning) break;
                    AdvanceClose(session);
                    if (session.TryPrepareTerminal())
                    {
                        Post(new TcpEvent(TcpEventKind.Disconnected, session));
                    }
                }
            }
            active.Clear();
            if (hasProgress) return 0;
            return hasEndpoint || sessions.Count > 0 ? PollMilliseconds : -1;
        }

        internal void Establish(Socket socket, ConnectionHandle handle)
        {
            TcpSession session = new TcpSession(socket, handle, ReceiveCapacity, individual, Options.DisconnectTimeout);
            sessions.Add(handle, session);
            Post(new TcpEvent(TcpEventKind.Connected, session));
        }

        internal bool TryGetSendTarget(ConnectionHandle handle, out TcpSession target, TcpSession original = null)
        {
            lock (Gate)
            {
                return TryGetSendTargetLocked(handle, original, out target);
            }
        }

        private bool TryGetSendTargetLocked(ConnectionHandle handle, TcpSession original, out TcpSession target)
        {
            target = null;
            return IsRunning && sessions.TryGetValue(handle, out target) && target.CanSend &&
                (original == null || target == original);
        }

        internal SendResult SendCore(ConnectionHandle handle, ReadOnlySpan<byte> bytes, TcpSession target = null)
        {
            lock (Gate)
            {
                if (!TryGetSendTargetLocked(handle, target, out TcpSession session))
                    return SendResult.NotConnected;
                if (bytes.Length > TcpOptions.MaxBufferSize || bytes.Length > Options.MaxPendingSendBytes ||
                    bytes.Length > individual.MaxPendingSendBytes)
                    return SendResult.TooLarge;
                if (pendingSends >= Options.MaxPendingSends || bytes.Length > Options.MaxPendingSendBytes - pendingSendBytes ||
                    !session.HasSendCapacity(bytes.Length))
                    return SendResult.Busy;
                // No bytes need a writable socket or an entry retained past this call.
                if (bytes.IsEmpty) return SendResult.Success;
                session.EnqueueSend(bytes);
                pendingSendBytes += bytes.Length;
                ++pendingSends;
            }
            WakeWorker();
            return SendResult.Success;
        }

        private bool AdvanceTransport(TcpSession session)
        {
            if (CheckDeadline(session)) return false;

            // A transient write failure cannot prevent a read or FIN on the other direction.
            bool hasProgress = false;
            try
            {
                hasProgress = session.TryWrite(out int releasedBytes);
                if (releasedBytes > 0)
                {
                    pendingSendBytes -= releasedBytes;
                    --pendingSends;
                }
            }
            catch (SocketException error)
            {
                HandleSocketError(session, error);
            }

            if (CheckDeadline(session)) return hasProgress;
            try
            {
                // Resolve time spent in Receive before committing FIN or a protocol error.
                bool hasRead = session.TryRead(probe, out int received);
                if (CheckDeadline(session) || !hasRead) return hasProgress;
                DisconnectReason? reason = session.CommitRead(received);
                if (!reason.HasValue) return true;
                StartClosing(session, reason.Value);
                if (reason == DisconnectReason.ProtocolError) End(session, DisconnectResult.Aborted);
            }
            catch (SocketException error)
            {
                HandleSocketError(session, error);
            }
            return hasProgress;
        }

        private void HandleSocketError(TcpSession session, SocketException error)
        {
            if (error.SocketErrorCode == SocketError.WouldBlock || error.SocketErrorCode == SocketError.Interrupted)
                return;
            CheckDeadline(session);
            session.RecordSocketError(error.SocketErrorCode);
            if (session.HasEnded) return;
            StartClosing(session, DisconnectReason.TransportError);
            End(session, DisconnectResult.Failed);
        }

        private void ProcessInput(TcpSession session, ReadOnlySpan<byte> input, bool endOfInput)
        {
            while (!input.IsEmpty && IsRunning)
            {
                IncomingFrame frame;
                try
                {
                    // User codecs may run concurrently with sending and may block.
                    // The pump owns the input buffer until this call has exited.
                    frame = Inspect(input, endOfInput);
                }
                catch (Exception exception)
                {
                    lock (Gate)
                    {
                        if (!IsRunning) return;
                        CheckDeadline(session);
                        session.FailInspection(exception);
                        StartClosing(session, DisconnectReason.CodecError);
                        End(session, DisconnectResult.Aborted);
                    }
                    return;
                }
                lock (Gate)
                {
                    if (!IsRunning) return;
                    CheckDeadline(session);
                    if (!session.AcceptFrame(frame.Status, out bool isInvalid))
                    {
                        if (isInvalid)
                        {
                            StartClosing(session, DisconnectReason.ProtocolError);
                            End(session, DisconnectResult.Aborted);
                        }
                        return;
                    }
                    Post(new TcpEvent(TcpEventKind.Payload, session) { frame = frame });
                    input = session.GetInput(out endOfInput);
                }
            }
        }

        internal bool Close(ConnectionHandle handle, bool shouldAbort)
        {
            lock (Gate)
            {
                if (!IsRunning || !sessions.TryGetValue(handle, out TcpSession session) ||
                    !session.CanClose(shouldAbort) || CheckDeadline(session)) return false;
                StartClosing(session, DisconnectReason.LocalClosed);
                if (shouldAbort) End(session, DisconnectResult.Aborted);
                WakeWorker();
                return true;
            }
        }

        internal virtual void OnClosing() { }

        private void StartClosing(TcpSession session, DisconnectReason reason)
        {
            if (session.TryStartClosing(reason)) OnClosing();
        }

        private void AdvanceClose(TcpSession session)
        {
            try
            {
                DisconnectResult? result = session.AdvanceClose();
                if (result.HasValue) End(session, result.Value);
            }
            catch (SocketException error)
            {
                HandleSocketError(session, error);
            }
        }

        private bool CheckDeadline(TcpSession session)
        {
            DisconnectResult? result = session.TimeoutResult;
            if (result.HasValue) End(session, result.Value);
            return session.HasEnded;
        }

        private void End(TcpSession session, DisconnectResult result)
        {
            if (!session.TryEnd(result, out int releasedSends, out int releasedBytes)) return;
            pendingSends -= releasedSends;
            pendingSendBytes -= releasedBytes;
        }

        internal void FailDecode(TcpSession session, Exception error)
        {
            // A queued event can outlive the socket and reuse of its server slot.
            // Never look up the current occupant when retiring an older decode.
            lock (Gate)
            {
                CheckDeadline(session);
                DisconnectReason reason = session.FailDecode(error);
                if (session.HasWaitingPayload) hasInvalidWaitingPayloads = true;
                StartClosing(session, reason);
                End(session, DisconnectResult.Aborted);
                WakeWorker();
            }
        }

        // At most one blocked prefix per session. Bytes stay in that session's own input
        // until the queue slot and both receive budgets are available together.
        internal void Post(TcpEvent evt)
        {
            // Capacity can return while Inspect runs outside Gate.
            FlushWaiting();
            if (Admit(evt) || !IsRunning) return;
            if (evt.kind == TcpEventKind.ListenStopped) ++WaitingListenerStops;
            else evt.session.WaitForAdmission();
            waiting.AddLast(evt);
        }

        private void FlushWaiting()
        {
            if (!shouldRetryWaiting && !hasInvalidWaitingPayloads) return;
            shouldRetryWaiting = false;
            LinkedListNode<TcpEvent> node = waiting.First;
            while (node != null && (hasInvalidWaitingPayloads || AdmittedEvents < MaxPendingEvents))
            {
                LinkedListNode<TcpEvent> next = node.Next;
                TcpEvent evt = node.Value;
                // Failed decodes retire their blocked payload even when the FIFO is full.
                if (evt.kind == TcpEventKind.Payload && evt.session.info.HasDecodeFailed)
                {
                    evt.session.DiscardWaitingPayload();
                    waiting.Remove(node);
                }
                else if (Admit(evt))
                {
                    if (evt.kind == TcpEventKind.ListenStopped) --WaitingListenerStops;
                    waiting.Remove(node);
                }
                node = next;
            }
            hasInvalidWaitingPayloads = false;
        }

        internal bool Admit(TcpEvent evt)
        {
            if (AdmittedEvents >= MaxPendingEvents) return false;
            TcpSession session = evt.session;
            int length = evt.frame.Length;
            if (session != null && (!session.CanAdmit(length) ||
                length > Options.MaxPendingReceiveBytes - pendingReceiveBytes)) return false;
            if (evt.kind == TcpEventKind.Payload)
            {
                evt.payload = session.CopyPayload(evt.frame);
            }
            if (!TryEnqueue(evt))
            {
                evt.payload = null;
                return false;
            }
            ++AdmittedEvents;
            if (session != null)
            {
                session.CommitAdmission(evt);
                pendingReceiveBytes += length;
                if (evt.kind == TcpEventKind.Disconnected) sessions.Remove(session.handle);
            }
            return true;
        }

        protected sealed override void OnDequeued(ICommunicatorEvent evt)
        {
            lock (Gate)
            {
                --AdmittedEvents;
                ((TcpEvent)evt).session?.ReleaseEventSlot();
                if (waiting.Count > 0) shouldRetryWaiting = true;
            }
        }

        protected sealed override void DispatchEvent(ICommunicatorEvent evt)
        {
            TcpEvent item = (TcpEvent)evt;
            if (item.kind == TcpEventKind.Payload)
            {
                if (item.session.info.HasDecodeFailed) return;
                DeliverPayload(item.session, item.payload, item.frame.Metadata);
            }
            else
            {
                DispatchControl(item);
            }
        }

        protected sealed override void ReleaseEvent(ICommunicatorEvent evt)
        {
            TcpEvent item = (TcpEvent)evt;
            if (item.payload == null) return;
            lock (Gate)
            {
                pendingReceiveBytes -= item.payload.Length;
                item.session.ReleasePayload(item.payload.Length);
                if (waiting.Count > 0 && item.payload.Length > 0 && AdmittedEvents < MaxPendingEvents)
                    shouldRetryWaiting = true;
                item.payload = null;
            }
        }
    }
}
