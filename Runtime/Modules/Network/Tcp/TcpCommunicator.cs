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
        private const int WriteChunkBytes = 64 * 1024;

        private readonly Dictionary<ConnectionHandle, TcpSession> sessions = new Dictionary<ConnectionHandle, TcpSession>();
        private readonly List<TcpSession> active = new List<TcpSession>();
        private readonly LinkedList<TcpEvent> waiting = new LinkedList<TcpEvent>();
        private readonly TcpLimits individual;
        private readonly byte[] probe = new byte[1];

        private int pendingSends;
        private int pendingSendBytes;
        private int pendingReceiveBytes;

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
        internal abstract void DeliverPayload(object origin, ConnectionHandle handle, ReadOnlySpan<byte> payload, object metadata);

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
                    if (!session.hasEnded) failures.Attempt(session.socket.Dispose);
                }
            }
            failures.ThrowIfAny(null);
        }

        protected sealed override void OnDispose()
        {
            foreach (TcpSession session in sessions.Values)
            {
                session.input = null;
                session.sends.Clear();
                session.sendBytes = 0;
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
                lock (Gate)
                {
                    if (!IsRunning) break;
                    FlushWaiting();
                    // A previous session's post may have flushed this snapshot entry's terminal.
                    if (session.hasEnded && !sessions.ContainsKey(session.handle)) continue;
                    hasProgress |= AdvanceTransport(session);
                }

                ProcessInput(session);
                lock (Gate)
                {
                    if (!IsRunning) break;
                    AdvanceClose(session);
                    if (session.hasEnded && !session.isWaiting && session.count == 0)
                    {
                        session.input = null;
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
            TcpSession session = new TcpSession(socket, handle, ReceiveCapacity);
            sessions.Add(handle, session);
            Post(new TcpEvent(TcpEventKind.Connected, session));
        }

        internal SendResult CheckSend(ConnectionHandle handle, out TcpSession target)
        {
            lock (Gate)
            {
                target = null;
                return IsRunning && sessions.TryGetValue(handle, out target) && !target.isClosing
                    ? SendResult.Success : SendResult.NotConnected;
            }
        }

        internal SendResult SendCore(ConnectionHandle handle, ReadOnlySpan<byte> bytes, TcpSession target = null)
        {
            lock (Gate)
            {
                if (CheckSend(handle, out TcpSession session) != SendResult.Success || target != null && session != target)
                    return SendResult.NotConnected;
                if (bytes.Length > TcpOptions.MaxBufferSize || bytes.Length > Options.MaxPendingSendBytes ||
                    bytes.Length > individual.MaxPendingSendBytes)
                    return SendResult.TooLarge;
                if (pendingSends >= Options.MaxPendingSends || session.sends.Count >= individual.MaxPendingSends ||
                    bytes.Length > Options.MaxPendingSendBytes - pendingSendBytes ||
                    bytes.Length > individual.MaxPendingSendBytes - session.sendBytes)
                    return SendResult.Busy;
                // No bytes need a writable socket or an entry retained past this call.
                if (bytes.IsEmpty) return SendResult.Success;
                session.sends.Enqueue(bytes.ToArray());
                session.sendBytes += bytes.Length;
                pendingSendBytes += bytes.Length;
                ++pendingSends;
            }
            WakeWorker();
            return SendResult.Success;
        }

        private bool AdvanceTransport(TcpSession session)
        {
            CheckDeadline(session);
            if (session.hasEnded) return false;

            // A transient write failure cannot prevent a read or FIN on the other direction.
            bool hasProgress = false;
            try
            {
                hasProgress = Write(session);
            }
            catch (SocketException error)
            {
                HandleSocketError(session, error);
            }

            CheckDeadline(session);
            if (session.hasEnded) return hasProgress;
            try
            {
                hasProgress |= Read(session);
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
            session.info.SocketError = error.SocketErrorCode;
            if (session.hasEnded) return;
            StartClosing(session, DisconnectReason.TransportError);
            End(session, DisconnectResult.Failed);
        }

        private bool Write(TcpSession session)
        {
            if (session.sends.Count == 0 || !session.socket.Poll(0, SelectMode.SelectWrite)) return false;
            byte[] bytes = session.sends.Peek();
            int remaining = Math.Min(WriteChunkBytes, bytes.Length - session.sendOffset);
            session.sendOffset += session.socket.Send(bytes, session.sendOffset, remaining, SocketFlags.None);

            if (session.sendOffset == bytes.Length)
            {
                session.sends.Dequeue();
                session.sendOffset = 0;
                session.sendBytes -= bytes.Length;
                pendingSendBytes -= bytes.Length;
                --pendingSends;
            }
            return true;
        }

        private bool Read(TcpSession session)
        {
            if (session.hasRemoteEnd || !session.socket.Poll(0, SelectMode.SelectRead)) return false;
            // A waiting prefix must survive until delivery. A full EOF-bound frame
            // needs a one-byte probe to distinguish FIN from an oversized frame.
            bool hasPrefix = session.isWaiting || session.count > 0 && !session.needsInput;
            bool shouldPeek = hasPrefix || session.count == session.input.Length;
            if (!shouldPeek && session.start > 0)
            {
                Buffer.BlockCopy(session.input, session.start, session.input, 0, session.count);
                session.start = 0;
            }

            int received = shouldPeek
                ? session.socket.Receive(probe, SocketFlags.Peek)
                : session.socket.Receive(session.input, session.count, session.input.Length - session.count, SocketFlags.None);

            // The deadline may have elapsed inside the socket call. Resolve it
            // before either FIN or a newly observed protocol error can win.
            CheckDeadline(session);
            if (session.hasEnded) return false;
            if (received == 0)
            {
                session.hasRemoteEnd = true;
                session.needsInput = false;
                StartClosing(session, DisconnectReason.RemoteClosed);
                return false;
            }
            if (hasPrefix) return false;
            if (shouldPeek)
            {
                session.info.ProtocolError = ProtocolError.TooLarge;
                session.count = 0;
                StartClosing(session, DisconnectReason.ProtocolError);
                End(session, DisconnectResult.Aborted);
                return false;
            }

            session.needsInput = false;
            session.count += received;
            return true;
        }

        private void ProcessInput(TcpSession session)
        {
            while (IsRunning && session.count > 0 && !session.isWaiting)
            {
                lock (Gate)
                {
                    if (!IsRunning) return;
                    if (session.info.HasDecodeFailed || session.needsInput && session.hasEnded)
                    {
                        session.count = 0;
                        return;
                    }
                    if (session.needsInput) return;
                }

                IncomingFrame frame;
                try
                {
                    // User codecs may run concurrently with sending and may block.
                    // The pump owns the input buffer until this call has exited.
                    frame = Inspect(session.input.AsSpan(session.start, session.count), session.hasRemoteEnd);
                }
                catch (Exception exception)
                {
                    lock (Gate)
                    {
                        if (!IsRunning) return;
                        CheckDeadline(session);
                        session.info.Exception ??= exception;
                        session.count = 0;
                        StartClosing(session, DisconnectReason.CodecError);
                        End(session, DisconnectResult.Aborted);
                    }
                    return;
                }
                lock (Gate)
                {
                    if (!IsRunning) return;
                    CheckDeadline(session);
                    if (session.info.HasDecodeFailed)
                    {
                        session.count = 0;
                        return;
                    }
                    if (frame.Status == FrameStatus.Invalid || frame.Status == FrameStatus.TooLarge)
                    {
                        session.count = 0;
                        session.info.ProtocolError = frame.Status == FrameStatus.Invalid
                            ? ProtocolError.InvalidFrame : ProtocolError.TooLarge;
                        StartClosing(session, DisconnectReason.ProtocolError);
                        End(session, DisconnectResult.Aborted);
                        return;
                    }

                    if (frame.Status != FrameStatus.Complete)
                    {
                        if (session.hasRemoteEnd || session.hasEnded)
                        {
                            session.info.HasIncompleteTail = session.hasRemoteEnd;
                            session.count = 0;
                        }
                        else
                        {
                            session.needsInput = true;
                        }
                        return;
                    }
                    Post(new TcpEvent(TcpEventKind.Payload, session) { frame = frame });
                }
            }
        }

        internal bool Close(ConnectionHandle handle, bool shouldAbort)
        {
            lock (Gate)
            {
                if (!IsRunning || !sessions.TryGetValue(handle, out TcpSession session) ||
                    session.hasEnded || session.HasFinishedTransport || session.isClosing && !shouldAbort) return false;
                CheckDeadline(session);
                if (session.hasEnded) return false;
                StartClosing(session, DisconnectReason.LocalClosed);
                if (shouldAbort) End(session, DisconnectResult.Aborted);
                WakeWorker();
                return true;
            }
        }

        internal virtual void OnClosing() { }

        private void StartClosing(TcpSession session, DisconnectReason reason)
        {
            if (session.isClosing) return;
            session.isClosing = true;
            session.closing.Start();
            session.info.Reason = reason;
            OnClosing();
        }

        private void AdvanceClose(TcpSession session)
        {
            CheckDeadline(session);
            if (session.hasEnded || !session.isClosing || session.sends.Count > 0) return;
            if (!session.hasSentEnd)
            {
                try
                {
                    session.socket.Shutdown(SocketShutdown.Send);
                }
                catch (SocketException error)
                {
                    HandleSocketError(session, error);
                    return;
                }
                CheckDeadline(session);
                if (session.hasEnded) return;
                session.hasSentEnd = true;
            }
            if (session.hasRemoteEnd) End(session, DisconnectResult.Completed);
        }

        private void CheckDeadline(TcpSession session)
        {
            // An EOF-bound frame can still be in the codec after the handshake completed.
            if (session.HasFinishedTransport) return;
            if (!session.hasEnded && session.isClosing && session.closing.Elapsed >= Options.DisconnectTimeout)
            {
                End(session, session.hasSentEnd ? DisconnectResult.RemoteCloseTimeout : DisconnectResult.SendTimeout);
            }
        }

        private void End(TcpSession session, DisconnectResult result)
        {
            if (session.hasEnded) return;
            session.hasEnded = true;
            session.info.Result = result;
            session.socket.Dispose();
            pendingSends -= session.sends.Count;
            pendingSendBytes -= session.sendBytes;
            session.sends.Clear();
            session.sendBytes = 0;
        }

        internal void FailDecode(object origin, Exception error)
        {
            // A queued event can outlive the socket and reuse of its server slot.
            // Never look up the current occupant when retiring an older decode.
            TcpSession session = (TcpSession)origin;
            lock (Gate)
            {
                CheckDeadline(session);
                session.info.HasDecodeFailed = true;
                if (error == null)
                {
                    if (session.info.ProtocolError == ProtocolError.None)
                        session.info.ProtocolError = ProtocolError.DecodeFailed;
                    StartClosing(session, DisconnectReason.ProtocolError);
                }
                else
                {
                    session.info.Exception ??= error;
                    StartClosing(session, DisconnectReason.CodecError);
                }
                End(session, DisconnectResult.Aborted);
                WakeWorker();
            }
        }

        // At most one blocked prefix per session. Bytes stay in that session's own input
        // until the queue slot and both receive budgets are available together.
        internal void Post(TcpEvent evt)
        {
            if (evt.kind == TcpEventKind.ListenStopped) ++WaitingListenerStops;
            else evt.session.isWaiting = true;
            waiting.AddLast(evt);
            FlushWaiting();
        }

        private void FlushWaiting()
        {
            LinkedListNode<TcpEvent> node = waiting.First;
            while (node != null && AdmittedEvents < MaxPendingEvents)
            {
                LinkedListNode<TcpEvent> next = node.Next;
                TcpEvent evt = node.Value;
                TcpSession session = evt.session;
                if (evt.kind == TcpEventKind.ListenStopped)
                {
                    if (!Admit(evt)) return;
                    --WaitingListenerStops;
                    waiting.Remove(node);
                    node = next;
                    continue;
                }

                if (evt.kind == TcpEventKind.Payload && session.info.HasDecodeFailed)
                {
                    session.isWaiting = false;
                    session.count = 0;
                    waiting.Remove(node);
                    node = next;
                    continue;
                }
                int length = evt.frame.Length;
                if (session.events < individual.MaxPendingEvents &&
                    length <= individual.MaxPendingReceiveBytes - session.receiveBytes &&
                    length <= Options.MaxPendingReceiveBytes - pendingReceiveBytes)
                {
                    if (evt.kind == TcpEventKind.Payload)
                    {
                        evt.payload = session.input.AsSpan(session.start + evt.frame.Offset, length).ToArray();
                    }
                    if (!Admit(evt)) return;
                    ++session.events;
                    session.receiveBytes += length;
                    pendingReceiveBytes += length;
                    session.start += evt.frame.Consumed;
                    session.count -= evt.frame.Consumed;
                    session.isWaiting = false;
                    if (evt.kind == TcpEventKind.Disconnected) sessions.Remove(session.handle);
                    waiting.Remove(node);
                }
                node = next;
            }
        }

        internal bool Admit(TcpEvent evt)
        {
            if (!TryEnqueue(evt)) return false;
            ++AdmittedEvents;
            return true;
        }

        protected sealed override void OnDequeued(ICommunicatorEvent evt)
        {
            lock (Gate)
            {
                --AdmittedEvents;
                TcpSession session = ((TcpEvent)evt).session;
                if (session != null) --session.events;
            }
        }

        protected sealed override void DispatchEvent(ICommunicatorEvent evt)
        {
            TcpEvent item = (TcpEvent)evt;
            if (item.kind == TcpEventKind.Payload)
            {
                if (item.session.info.HasDecodeFailed) return;
                DeliverPayload(item.session, item.session.handle, item.payload, item.frame.Metadata);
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
                item.session.receiveBytes -= item.payload.Length;
                item.payload = null;
            }
        }
    }
}
