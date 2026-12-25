using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Threading;

namespace Blanketmen.Hypnos.Tests.Resource.Http
{
    public sealed class LocalHttpServer : IDisposable
    {
        public sealed class Request
        {
            public string Path { get; }
            public string Range { get; }
            public string AcceptEncoding { get; }

            internal Request(string requestLine, StreamReader reader)
            {
                Path = requestLine.Split(' ')[1];
                string line;
                while (!string.IsNullOrEmpty(line = reader.ReadLine()))
                {
                    if (line.StartsWith("Range:", StringComparison.OrdinalIgnoreCase))
                    {
                        Range = line.Substring("Range:".Length).Trim();
                    }
                    if (line.StartsWith("Accept-Encoding:", StringComparison.OrdinalIgnoreCase))
                    {
                        AcceptEncoding = line.Substring("Accept-Encoding:".Length).Trim();
                    }
                }
            }
        }

        public static LocalHttpServer RespondWith(int status, byte[] body, string headers = "", int? declaredLength = null)
        {
            return new LocalHttpServer((request, stream) =>
            {
                SendHeaders(stream, status, declaredLength ?? body.Length, headers);
                stream.Write(body, 0, body.Length);
            });
        }

        public static void SendHeaders(Stream stream, int status, int length, string headers = "")
        {
            byte[] bytes = Encoding.ASCII.GetBytes(
                $"HTTP/1.1 {status} Response\r\nConnection: close\r\nContent-Length: {length}\r\n{headers}\r\n");
            stream.Write(bytes, 0, bytes.Length);
        }

        private readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
        private readonly ConcurrentQueue<Request> requests = new ConcurrentQueue<Request>();
        private readonly Action<Request, Stream> respond;
        private readonly Thread worker;
        private volatile bool isStopped;
        private ExceptionDispatchInfo failure;

        public string Address { get; }
        public Request[] Requests => requests.ToArray();

        public LocalHttpServer(Action<Request, Stream> respond)
        {
            this.respond = respond;
            listener.Start();
            Address = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}";
            worker = new Thread(Serve) { IsBackground = true };
            worker.Start();
        }

        private void Serve()
        {
            try
            {
                while (!isStopped)
                {
                    using TcpClient client = listener.AcceptTcpClient();
                    client.ReceiveTimeout = client.SendTimeout = 5000;
                    using NetworkStream stream = client.GetStream();
                    using StreamReader reader = new StreamReader(stream, Encoding.ASCII, false, 1024, true);
                    string requestLine = reader.ReadLine();
                    if (requestLine == null)
                    {
                        // The client can abort after connecting but before sending a request.
                        continue;
                    }
                    Request request = new Request(requestLine, reader);
                    requests.Enqueue(request);
                    respond(request, stream);
                }
            }
            catch (SocketException) when (isStopped)
            {
            }
            catch (ObjectDisposedException) when (isStopped)
            {
            }
            catch (Exception error)
            {
                failure = ExceptionDispatchInfo.Capture(error);
            }
        }

        public void Dispose()
        {
            if (isStopped)
            {
                return;
            }
            isStopped = true;
            listener.Stop();
            if (!worker.Join(6000))
            {
                throw new TimeoutException("The HTTP server did not stop.");
            }
            failure?.Throw();
        }
    }
}
