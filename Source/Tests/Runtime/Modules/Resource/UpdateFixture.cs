using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Blanketmen.Hypnos.Resource;
using Cysharp.Threading.Tasks;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.Resource
{
    public abstract class UpdateFixture
    {
        private protected const string AssetId = "Data/file.bin";
        private protected static readonly DownloadScope SingleFile = new DownloadScope(new[] { AssetId });

        private protected sealed class ControlledFiles : IStorageFiles
        {
            private sealed class FailingFile : FileStream
            {
                private readonly ControlledFiles owner;

                public FailingFile(string path, FileMode mode, ControlledFiles owner)
                    : base(path, mode, FileAccess.Write, FileShare.Read)
                {
                    this.owner = owner;
                }

                public override void Write(byte[] buffer, int offset, int count)
                {
                    owner.writeThread = Thread.CurrentThread.ManagedThreadId;
                    if (owner.writeError != null)
                    {
                        throw owner.writeError;
                    }
                    base.Write(buffer, offset, count);
                }

                protected override void Dispose(bool disposing)
                {
                    base.Dispose(disposing);
                    if (disposing && owner.closeError != null)
                    {
                        throw owner.closeError;
                    }
                }
            }

            private readonly StorageFiles files = new StorageFiles();
            public Action beforeReplace;
            public Action afterReplace;
            public Exception writeError;
            public Exception closeError;
            public int writeThread;

            public FileStream OpenWrite(string path, FileMode mode)
            {
                if (writeError == null && closeError == null)
                {
                    return files.OpenWrite(path, mode);
                }
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                return new FailingFile(path, mode, this);
            }

            public void Replace(string source, string destination)
            {
                beforeReplace?.Invoke();
                files.Replace(source, destination);
                afterReplace?.Invoke();
            }
        }

        private protected sealed class Source : IContentSource
        {
            public readonly List<(string name, long offset)> calls = new List<(string, long)>();
            public Func<string, long, IContentReceiver, CancellationToken, UniTask<ContentSourceResult>> respond;

            public UniTask<ContentSourceResult> FetchAsync(string fileName, long offset, IContentReceiver receiver,
                CancellationToken cancellationToken)
            {
                calls.Add((fileName, offset));
                return respond(fileName, offset, receiver, cancellationToken);
            }
        }

        private protected static async UniTask<Exception> CaptureAsync<T>(UniTask<T> task) where T : ResourceResult
        {
            try
            {
                await task;
            }
            catch (Exception error)
            {
                return error;
            }
            throw new AssertionException("Expected an exception.");
        }

        private protected static ContentManifest RawManifest(params byte[] bytes)
        {
            ContentFile file = new ContentFile(ContentHash.Compute(bytes), bytes.Length, ContentFileKind.RawFile);
            return new ContentManifest(new[] { file }, new[] { new ManifestEntry(AssetId, ContentKind.RawFile, file.Hash) });
        }

        private protected static ContentSourceResult Send(IContentReceiver receiver, byte[] bytes, long offset = 0)
        {
            receiver.Begin(offset);
            receiver.Write(bytes, (int)offset, bytes.Length - (int)offset);
            return ContentSourceResult.Completed;
        }

        private protected string directory;
        private protected ContentStorage storage;
        private protected Source source;

        [SetUp]
        public void SetUp()
        {
            directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
            storage = new ContentStorage(directory, new FileInstallerContent(Path.Combine(directory, "installer")));
            source = new Source();
        }

        [TearDown]
        public void TearDown()
        {
            Directory.Delete(directory, true);
        }

        private protected string Save(ContentManifest manifest)
        {
            Assert.AreEqual(ResourceFailureReason.None, storage.SaveManifest(manifest.VersionId, manifest.Write()));
            return manifest.VersionId;
        }

        private protected ContentStorage OpenStorage(ControlledFiles files) =>
            new ContentStorage(directory, new FileInstallerContent(Path.Combine(directory, "installer")), files);

        private protected string CopyStorage(string original = null)
        {
            original ??= directory;
            string copy = Directory.CreateDirectory(Path.Combine(directory, Guid.NewGuid().ToString("N"))).FullName;
            foreach (string path in Directory.GetFiles(Path.Combine(original, "Hypnos.Resource"), "*", SearchOption.AllDirectories))
            {
                string destination = Path.Combine(copy, path.Substring(original.Length + 1));
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                File.Copy(path, destination);
            }
            return copy;
        }
    }
}
