using System;
using System.IO;
using System.Runtime.ExceptionServices;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace Blanketmen.Hypnos.Resource
{
    internal sealed class PackagedInstallerContent : IPackagedInstallerContent
    {
        private sealed class CopyHandler : DownloadHandlerScript
        {
            private readonly DownloadReceiver receiver;

            public ExceptionDispatchInfo Failure { get; private set; }

            public CopyHandler(DownloadReceiver receiver) : base(new byte[65536])
            {
                this.receiver = receiver;
            }

            protected override bool ReceiveData(byte[] data, int dataLength)
            {
                if (Failure != null)
                {
                    return false;
                }
                try
                {
                    receiver.Write(data, 0, dataLength);
                    return true;
                }
                catch (Exception error)
                {
                    Failure = ExceptionDispatchInfo.Capture(error);
                    return false;
                }
            }
        }

        private static async UniTask SendAsync(UnityWebRequest request)
        {
            // Wait for native completion across Play Mode exit. The caller interprets request.result.
            AsyncOperation operation = request.SendWebRequest();
            await operation;
        }

        private readonly string directory;

        public PackagedInstallerContent(string directory)
        {
            this.directory = directory.TrimEnd('/');
        }

        public UniTask<byte[]> ReadManifestAsync() => ReadAsync(InstallerLayout.ManifestName);
        public UniTask<byte[]> ReadFileListAsync() => ReadAsync(InstallerLayout.FileListName);

        private async UniTask<byte[]> ReadAsync(string name)
        {
            using UnityWebRequest request = UnityWebRequest.Get(directory + "/" + name);
            await SendAsync(request);
            if (request.result == UnityWebRequest.Result.Success)
            {
                return request.downloadHandler.data;
            }
            // Unity reports a missing entry in a local archive as a failed request.
            if (request.result == UnityWebRequest.Result.ProtocolError)
            {
                return null;
            }
            throw new IOException($"Cannot read installer '{name}': {request.error}.");
        }

        public string GetLocation(string hash) => directory + "/" + InstallerLayout.FileName(hash);

        public async UniTask CopyToAsync(string hash, Stream destination)
        {
            DownloadReceiver receiver = new DownloadReceiver(hash, 0, _ => destination, leaveOpen: true);
            CopyHandler handler = new CopyHandler(receiver);
            using UnityWebRequest request = new UnityWebRequest(GetLocation(hash));
            request.downloadHandler = handler;
            receiver.Begin(0);
            try
            {
                await SendAsync(request);
            }
            finally
            {
                try
                {
                    await receiver.FinishAsync();
                }
                finally
                {
                    await UniTask.SwitchToMainThread();
                }
            }
            handler.Failure?.Throw();
            if (request.result != UnityWebRequest.Result.Success)
            {
                throw new IOException($"Cannot read packaged file '{hash}': {request.error}.");
            }
        }
    }
}
