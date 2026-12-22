using System;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace Blanketmen.Hypnos.Network
{
    public abstract class TcpClientBase : TcpCommunicator
    {
        public event Action Connected;
        public event Action<ConnectFailure> ConnectFailed;
        public event Action<DisconnectInfo> Disconnected;

        private TcpDial dial;
        private Task<TcpDial.Resolution> lookup;
        private volatile ClientState state;

        public ClientState State => state;

        internal TcpClientBase(TcpOptions options, bool isStream = false)
            : base(options, false, isStream) { }

        public bool Connect(string address, int port)
        {
            lock (Gate)
            {
                if (!IsRunning || state != ClientState.Disconnected || port <= 0 || port > IPEndPoint.MaxPort ||
                    string.IsNullOrWhiteSpace(address)) return false;
                dial = new TcpDial(address, port);
                state = ClientState.Connecting;
                WakeWorker();
                return true;
            }
        }

        public bool Disconnect()
        {
            lock (Gate)
            {
                if (!IsRunning) return false;
                if (dial == null) return Close(default, false);
                TcpDial canceled = dial;
                dial = null;
                canceled.Stop();
                ConnectFailure failure = canceled.Failure(ConnectFailureReason.Canceled, null);
                return Admit(new TcpEvent(TcpEventKind.ConnectFailed, null) { failure = failure });
            }
        }

        public bool Abort() => Close(default, true);

        internal override void OnClosing() => state = ClientState.Disconnecting;

        internal override void StopEndpoint()
        {
            TcpDial previous = dial;
            dial = null;
            lookup = null;
            state = ClientState.Disconnected;
            previous?.Stop();
        }

        internal override bool PumpEndpoint()
        {
            if (dial == null) return false;
            if (!dial.TryFinish(Options.ConnectAttemptTimeout, ref lookup, out Socket socket, out ConnectFailure failure))
                return true;

            dial = null;
            if (failure == null)
            {
                Establish(socket, default);
                state = ClientState.Connected;
            }
            else
            {
                // A client cannot retry until the previous terminal has been dequeued.
                Admit(new TcpEvent(TcpEventKind.ConnectFailed, null) { failure = failure });
            }
            return false;
        }

        internal override void DispatchControl(TcpEvent evt)
        {
            if (evt.kind == TcpEventKind.Connected)
            {
                Connected?.Invoke();
                return;
            }

            state = ClientState.Disconnected;
            if (evt.kind == TcpEventKind.ConnectFailed) ConnectFailed?.Invoke(evt.failure);
            else Disconnected?.Invoke(evt.session.info);
        }
    }
}
