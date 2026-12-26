using System;
using System.Globalization;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine.Networking;

namespace Blanketmen.Hypnos.Resource.Http
{
    /// <summary>Fetches immutable files from a static HTTP or HTTPS directory on the Unity main thread.</summary>
    public sealed class HttpContentSource : IContentSource
    {
        private readonly string serverAddress;
        private readonly TimeSpan timeout;

        /// <param name="serverAddress">Absolute directory URL without a query or fragment.</param>
        /// <param name="timeout">Maximum time without download progress, including the initial wait.</param>
        public HttpContentSource(string serverAddress, TimeSpan timeout)
        {
            if (!Uri.TryCreate(serverAddress, UriKind.Absolute, out Uri address)
                || (address.Scheme != Uri.UriSchemeHttp && address.Scheme != Uri.UriSchemeHttps)
                || address.Query.Length != 0 || address.Fragment.Length != 0)
            {
                throw new ArgumentException("Expected an HTTP or HTTPS directory URL.", nameof(serverAddress));
            }
            if (timeout <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(timeout), timeout, "Must be positive.");
            }

            this.serverAddress = address.AbsoluteUri.TrimEnd('/');
            this.timeout = timeout;
        }

        public async UniTask<ContentSourceResult> FetchAsync(string fileName, long offset, IContentReceiver receiver,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(fileName) || fileName == "." || fileName == ".."
                || fileName.Contains('/') || fileName.Contains('\\'))
            {
                throw new ArgumentException($"Expected a single file name, got '{fileName}'.", nameof(fileName));
            }
            if (offset < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(offset), offset, $"Negative offset for '{fileName}'.");
            }
            if (receiver == null)
            {
                throw new ArgumentNullException(nameof(receiver), $"A receiver is required for '{fileName}'.");
            }
            cancellationToken.ThrowIfCancellationRequested();

            using UnityWebRequest request = new UnityWebRequest(serverAddress + "/" + Uri.EscapeDataString(fileName));
            request.redirectLimit = 0;
            request.SetRequestHeader("Accept-Encoding", "identity");
            if (offset > 0)
            {
                request.SetRequestHeader("Range", "bytes=" + offset.ToString(CultureInfo.InvariantCulture) + "-");
            }

            HttpContentHandler handler = new HttpContentHandler(request, offset, receiver, cancellationToken);
            request.downloadHandler = handler;
            return await handler.TransferAsync(timeout);
        }
    }
}
