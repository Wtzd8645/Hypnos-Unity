using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace Blanketmen.Hypnos.Network
{
    internal sealed class TcpDial
    {
        internal readonly struct Resolution
        {
            internal readonly IPAddress[] addresses;
            internal readonly SocketError? error;

            internal Resolution(IPAddress[] addresses, SocketError? error)
            {
                this.addresses = addresses;
                this.error = error;
            }
        }

        // No task owns the client or calls back into the manager. An uncancelable
        // lookup still occupies the single DNS slot until the OS call returns.
        private static Task<Resolution> Resolve(string host)
        {
            return Task.Run(() =>
            {
                try
                {
                    return new Resolution(Dns.GetHostAddresses(host), null);
                }
                catch (SocketException exception)
                {
                    return new Resolution(null, exception.SocketErrorCode);
                }
                catch (ArgumentException)
                {
                    return new Resolution(null, SocketError.InvalidArgument);
                }
                catch (Exception)
                {
                    return new Resolution(null, SocketError.SocketError);
                }
            });
        }

        private readonly string host;
        private readonly int port;
        private readonly List<ConnectAttempt> failures = new List<ConnectAttempt>();
        private Task<Resolution> resolution;
        private IPAddress[] addresses;
        private Socket candidate;
        private int index;
        private Stopwatch timer;

        internal TcpDial(string address, int port)
        {
            this.port = port;
            if (IPAddress.TryParse(address, out IPAddress ip)) addresses = new[] { ip };
            else host = address;
        }

        internal void Stop()
        {
            candidate?.Dispose();
            candidate = null;
        }

        internal bool TryFinish(TimeSpan timeout, ref Task<Resolution> lookup, out Socket socket, out ConnectFailure failure)
        {
            socket = null;
            failure = null;
            if (addresses == null)
            {
                if (resolution == null)
                {
                    if (lookup != null && !lookup.IsCompleted) return false;
                    resolution = lookup = Resolve(host);
                }
                if (!resolution.IsCompleted) return false;
                Resolution result = resolution.Result;
                lookup = null;
                if (result.addresses == null || result.addresses.Length == 0)
                {
                    failure = Failure(ConnectFailureReason.NameResolutionFailed, result.error);
                    return true;
                }
                addresses = result.addresses;
            }

            IPAddress address = addresses[index];
            SocketError? error = PollCandidate(address, timeout);
            // A synchronous OS result and a readiness poll can both cross the deadline.
            // Keep any actual socket error as a diagnostic even if the timer won.
            bool hasTimedOut = timer.Elapsed >= timeout || error == SocketError.TimedOut;
            if (hasTimedOut && (error == null || error == SocketError.Success)) error = SocketError.TimedOut;
            if (error == null) return false;
            if (error == SocketError.Success)
            {
                socket = candidate;
                candidate = null;
                return true;
            }

            Stop();
            ConnectFailureReason reason = hasTimedOut
                ? ConnectFailureReason.TimedOut : ConnectFailureReason.TransportError;
            failures.Add(new ConnectAttempt(address, reason, error));
            if (++index < addresses.Length) return false;
            failure = host == null ? Failure(reason, error) : Failure(ConnectFailureReason.AllCandidatesFailed, null);
            return true;
        }

        internal ConnectFailure Failure(ConnectFailureReason reason, SocketError? error)
        {
            return new ConnectFailure(reason, error, failures.AsReadOnly());
        }

        private SocketError? PollCandidate(IPAddress address, TimeSpan timeout)
        {
            try
            {
                if (candidate == null)
                {
                    timer = Stopwatch.StartNew();
                    candidate = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
                    candidate.Blocking = false;
                    try
                    {
                        candidate.Connect(new IPEndPoint(address, port));
                    }
                    catch (SocketException exception) when (exception.SocketErrorCode == SocketError.WouldBlock ||
                        exception.SocketErrorCode == SocketError.InProgress || exception.SocketErrorCode == SocketError.AlreadyInProgress)
                    {
                        return null;
                    }
                }

                if (timer.Elapsed >= timeout) return SocketError.TimedOut;
                if (!candidate.Poll(0, SelectMode.SelectError) && !candidate.Poll(0, SelectMode.SelectWrite)) return null;
                return (SocketError)(int)candidate.GetSocketOption(SocketOptionLevel.Socket, SocketOptionName.Error);
            }
            catch (SocketException exception)
            {
                return exception.SocketErrorCode;
            }
            catch (NotSupportedException)
            {
                return SocketError.OperationNotSupported;
            }
        }
    }
}
