using System;
using System.Net;
using System.Net.Sockets;

namespace Blanketmen.Hypnos.Network
{
    public abstract class TcpServerBase : TcpCommunicator
    {
        public event Action<ConnectionHandle> Connected;
        public event Action<ConnectionHandle, DisconnectInfo> Disconnected;
        public event Action<SocketError> ListenStopped;

        private Socket listener;

        public IPEndPoint LocalEndPoint
        {
            get
            {
                lock (Gate)
                {
                    return (IPEndPoint)listener?.LocalEndPoint;
                }
            }
        }

        internal TcpServerBase(TcpOptions options, bool isStream = false)
            : base(options, true, isStream) { }

        public bool Listen(IPAddress localAddress, int port) => Listen(localAddress, port, out _);

        public bool Listen(IPAddress localAddress, int port, out SocketError error)
        {
            lock (Gate)
            {
                error = SocketError.NotInitialized;
                if (!IsRunning) return false;
                error = SocketError.AlreadyInProgress;
                if (listener != null) return false;
                error = SocketError.InvalidArgument;
                if (localAddress == null || port < 0 || port > IPEndPoint.MaxPort) return false;
                if (Options.IsDualMode && !localAddress.Equals(IPAddress.IPv6Any)) return false;

                error = SocketError.NoBufferSpaceAvailable;
                if (WaitingListenerStops >= MaxPendingEvents) return false;

                Socket socket = null;
                try
                {
                    socket = new Socket(localAddress.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
                    if (localAddress.AddressFamily == AddressFamily.InterNetworkV6)
                    {
                        socket.DualMode = Options.IsDualMode;
                    }
                    socket.Blocking = false;
                    socket.Bind(new IPEndPoint(localAddress, port));
                    socket.Listen(Options.MaxConnections);
                    listener = socket;
                    error = SocketError.Success;
                    WakeWorker();
                    return true;
                }
                catch (SocketException exception)
                {
                    error = exception.SocketErrorCode;
                    return false;
                }
                catch (NotSupportedException)
                {
                    error = SocketError.OperationNotSupported;
                    return false;
                }
                finally
                {
                    if (listener == null) socket?.Dispose();
                }
            }
        }

        public bool Deafen()
        {
            lock (Gate)
            {
                if (!IsRunning || listener == null) return false;
                StopListening();
                return true;
            }
        }

        internal override void StopEndpoint() => StopListening();

        internal override bool PumpEndpoint()
        {
            if (listener == null) return false;
            Socket accepted = null;
            try
            {
                // Continue monitoring the listener even while admission is paused.
                if (!listener.Poll(0, SelectMode.SelectRead) || SessionCount >= Options.MaxConnections ||
                    AdmittedEvents >= MaxPendingEvents) return true;

                accepted = listener.Accept();
                accepted.Blocking = false;
                Establish(accepted, new ConnectionHandle(new object()));
                accepted = null;
                return true;
            }
            catch (SocketException exception)
            {
                if (accepted != null || CanKeepListening(exception.SocketErrorCode)) return true;
                ReportStop(exception.SocketErrorCode);
            }
            catch (ObjectDisposedException)
            {
                ReportStop(SocketError.OperationAborted);
            }
            finally
            {
                accepted?.Dispose();
            }
            return false;
        }

        private bool CanKeepListening(SocketError error)
        {
            if (error == SocketError.WouldBlock || error == SocketError.Interrupted ||
                error == SocketError.ConnectionAborted || error == SocketError.ConnectionReset) return true;

            try
            {
                return (int)listener.GetSocketOption(SocketOptionLevel.Socket, SocketOptionName.AcceptConnection) != 0;
            }
            catch (SocketException)
            {
                return false;
            }
            catch (ObjectDisposedException)
            {
                return false;
            }
        }

        private void ReportStop(SocketError error)
        {
            StopListening();
            Post(new TcpEvent(TcpEventKind.ListenStopped, null) { listenError = error });
        }

        internal override void DispatchControl(TcpEvent evt)
        {
            if (evt.kind == TcpEventKind.ListenStopped) ListenStopped?.Invoke(evt.listenError);
            else if (evt.kind == TcpEventKind.Connected) Connected?.Invoke(evt.session.handle);
            else Disconnected?.Invoke(evt.session.handle, evt.session.info);
        }

        private void StopListening()
        {
            Socket previous = listener;
            listener = null;
            previous?.Dispose();
        }

        public bool Disconnect(ConnectionHandle handle) => Close(handle, false);

        public bool Abort(ConnectionHandle handle) => Close(handle, true);
    }
}
