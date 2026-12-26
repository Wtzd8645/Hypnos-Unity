using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Blanketmen.Hypnos.Resource;
using Blanketmen.Hypnos.Resource.Http;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
#if UNITY_EDITOR && UNITY_2022_1_OR_NEWER
using UnityEditor;
#endif
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.Resource.Http
{
    [Category("Behavior")]
    public class HttpContentSourceTest
    {
        private const string FileName = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

        private sealed class Receiver : IContentReceiver
        {
            private readonly string path;

            public Action OnBegin { get; set; }
            public Action BeforeWrite { get; set; }
            public long? Start { get; private set; }
            public byte[] Bytes => File.ReadAllBytes(path);

            public Receiver(string path)
            {
                this.path = path;
                File.WriteAllBytes(path, Array.Empty<byte>());
            }

            public void Begin(long offset)
            {
                Assert.IsNull(Start);
                Start = offset;
                OnBegin?.Invoke();
            }

            public void Write(byte[] buffer, int offset, int count)
            {
                Assert.IsNotNull(Start);
                BeforeWrite?.Invoke();
                using FileStream stream = File.Open(path, FileMode.Append);
                stream.Write(buffer, offset, count);
            }
        }

        private static void WaitForRelease(ManualResetEventSlim release)
        {
            if (!release.Wait(15000))
            {
                throw new TimeoutException("The source did not finish while the server was stalled.");
            }
        }

        private string directory;
        private Receiver receiver;
#if UNITY_EDITOR && UNITY_2022_1_OR_NEWER
        private InsecureHttpOption previousOption;
#endif

        [SetUp]
        public void SetUp()
        {
            directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
            receiver = new Receiver(Path.Combine(directory, FileName));
#if UNITY_EDITOR && UNITY_2022_1_OR_NEWER
            previousOption = PlayerSettings.insecureHttpOption;
            PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed;
#endif
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
#if UNITY_EDITOR && UNITY_2022_1_OR_NEWER
                PlayerSettings.insecureHttpOption = previousOption;
#endif
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [UnityTest, Timeout(30000)]
        [PrebuildSetup("Blanketmen.Hypnos.Tests.Editor.Resource.PlayModeContent")]
        [PostBuildCleanup("Blanketmen.Hypnos.Tests.Editor.Resource.PlayModeContent")]
        public IEnumerator ModuleResumesTheInterruptedFileAndLoadsThePublishedContent() => UniTask.ToCoroutine(async () =>
        {
            const string Output = "Temp/HypnosPlayModeContent";
            const string Raw = "Data/file.bin";
            const string Prefab = "First/item.prefab";
            const int Prefix = 75003;
            string version = File.ReadAllText(Output + "/version");
            string[] paths = Directory.GetFiles(Output + "/release");
            string raw = "/" + Path.GetFileName(paths.Single(path => new FileInfo(path).Length == 180003));
            bool wasInterrupted = false;
            using LocalHttpServer server = new LocalHttpServer((request, stream) =>
            {
                byte[] bytes = File.ReadAllBytes(paths.Single(path => "/" + Path.GetFileName(path) == request.Path));
                if (request.Path == raw && !wasInterrupted)
                {
                    wasInterrupted = true;
                    LocalHttpServer.SendHeaders(stream, 200, bytes.Length);
                    stream.Write(bytes, 0, Prefix);
                }
                else if (request.Path == raw)
                {
                    LocalHttpServer.SendHeaders(stream, 206, bytes.Length - Prefix,
                        $"Content-Range: bytes {Prefix}-{bytes.Length - 1}/{bytes.Length}\r\n");
                    stream.Write(bytes, Prefix, bytes.Length - Prefix);
                }
                else
                {
                    LocalHttpServer.SendHeaders(stream, 200, bytes.Length);
                    stream.Write(bytes, 0, bytes.Length);
                }
            });
            ResourceModule module = new ResourceModule(new ResourceOptions(directory,
                new HttpContentSource(server.Address, TimeSpan.FromSeconds(5)), retryCount: 1));
            try
            {
                Assert.IsTrue((await module.StartAsync()).IsSuccess);
                Assert.IsTrue((await module.FetchManifestAsync(version)).IsSuccess);
                Assert.AreEqual("/" + version, server.Requests.First().Path);
                DownloadScope scope = new DownloadScope(new[] { Raw, Prefab });
                Assert.AreEqual(ResourceFailure.None, (await module.DownloadAsync(version, scope)).Failure);
                CollectionAssert.AreEqual(new[] { null, $"bytes={Prefix}-" },
                    server.Requests.Where(request => request.Path == raw).Select(request => request.Range));
                Assert.IsTrue((await module.ActivateAsync(version)).IsSuccess);
                IRawFileHandle file = (await module.LoadRawFileAsync(Raw)).Value;
                Assert.AreEqual(new string('x', 180003), File.ReadAllText(file.Path));
                IAssetHandle<UnityEngine.GameObject> prefab = (await module.LoadAssetAsync<UnityEngine.GameObject>(Prefab)).Value;
                Assert.IsTrue(prefab.Asset.GetComponent<UnityEngine.MeshRenderer>().sharedMaterial.mainTexture != null);
            }
            finally
            {
                await module.EndAsync();
            }
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator FullResponseAnnouncesZeroAndDeliversTheFileInOrder() => UniTask.ToCoroutine(async () =>
        {
            byte[] data = new byte[180003];
            new Random(37).NextBytes(data);
            using LocalHttpServer server = LocalHttpServer.RespondWith(200, data);
            HttpContentSource source = new HttpContentSource(server.Address + "/content/", TimeSpan.FromSeconds(5));
            ContentSourceResult result = await source.FetchAsync(FileName, 0, receiver, CancellationToken.None);

            Assert.AreEqual(ContentSourceResult.Completed, result);
            Assert.AreEqual(0, receiver.Start);
            CollectionAssert.AreEqual(data, receiver.Bytes);
            Assert.AreEqual(1, server.Requests.Length);
            Assert.AreEqual("/content/" + FileName, server.Requests[0].Path);
            Assert.IsNull(server.Requests[0].Range);
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator ResumeRequestsTheRemainingBytesAndUsesTheReturnedStart(
            [Values("4294967299", "*")] string total) => UniTask.ToCoroutine(async () =>
        {
            byte[] data = { 3, 4, 5 };
            string headers = $"Content-Range: Bytes 4294967296-4294967298/{total}\r\n";
            using LocalHttpServer server = LocalHttpServer.RespondWith(206, data, headers);
            HttpContentSource source = new HttpContentSource(server.Address, TimeSpan.FromSeconds(5));
            ContentSourceResult result = await source.FetchAsync(FileName, 4294967296, receiver, CancellationToken.None);

            Assert.AreEqual(ContentSourceResult.Completed, result);
            Assert.AreEqual(4294967296, receiver.Start);
            CollectionAssert.AreEqual(data, receiver.Bytes);
            Assert.AreEqual(1, server.Requests.Length);
            Assert.AreEqual("bytes=4294967296-", server.Requests[0].Range);
            Assert.AreEqual("identity", server.Requests[0].AcceptEncoding);
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator IgnoredRangeRestartsAtZeroWithTheEntireFile() => UniTask.ToCoroutine(async () =>
        {
            byte[] data = { 1, 2, 3, 4, 5 };
            using LocalHttpServer server = LocalHttpServer.RespondWith(200, data, "Content-Type: text/html; charset=utf-8\r\n");
            HttpContentSource source = new HttpContentSource(server.Address, TimeSpan.FromSeconds(5));
            ContentSourceResult result = await source.FetchAsync(FileName, 2, receiver, CancellationToken.None);

            Assert.AreEqual(ContentSourceResult.Completed, result);
            Assert.AreEqual(0, receiver.Start);
            CollectionAssert.AreEqual(data, receiver.Bytes);
            Assert.AreEqual(1, server.Requests.Length);
            Assert.AreEqual("bytes=2-", server.Requests[0].Range);
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator MatchingStartDeliversTheAvailableBytesForVerification() => UniTask.ToCoroutine(async () =>
        {
            byte[] data = { 3, 4, 5 };
            using LocalHttpServer server = LocalHttpServer.RespondWith(206, data, "Content-Range: bytes 2-5/6\r\n");
            HttpContentSource source = new HttpContentSource(server.Address, TimeSpan.FromSeconds(5));
            ContentSourceResult result = await source.FetchAsync(FileName, 2, receiver, CancellationToken.None);

            Assert.AreEqual(ContentSourceResult.Completed, result);
            Assert.AreEqual(2, receiver.Start);
            CollectionAssert.AreEqual(data, receiver.Bytes);
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator PartialResponseMustProveTheRequestedStartBeforeDelivery(
            [Values("bytes 0-2/3", null, "bytes 2-4/5 junk",
                "bytes 2-9223372036854775808/*", "items 2-4/5", "bytes 2-4/* trailing", "bytes 2-4/5, bytes 2-4/5")]
            string range) => UniTask.ToCoroutine(async () =>
        {
            string headers = range == null ? "" : $"Content-Range: {range}\r\n";
            using LocalHttpServer server = LocalHttpServer.RespondWith(206, new byte[] { 1, 2, 3 }, headers);
            HttpContentSource source = new HttpContentSource(server.Address, TimeSpan.FromSeconds(5));
            ContentSourceResult result = await source.FetchAsync(FileName, 2, receiver, CancellationToken.None);

            Assert.AreEqual(ContentSourceResult.OffsetUnavailable, result);
            Assert.IsNull(receiver.Start);
            Assert.IsEmpty(receiver.Bytes);
            Assert.AreEqual(1, server.Requests.Length);
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator RejectedResponsesNeverDeliverTheirBodies([Values(404, 416, 500, 302, 201)] int status) =>
            UniTask.ToCoroutine(async () =>
            {
                byte[] body = Encoding.ASCII.GetBytes("<html>unavailable</html>");
                string headers = status == 302 ? "Location: /proxy\r\n" : "";
                using LocalHttpServer server = LocalHttpServer.RespondWith(status, body, headers);
                HttpContentSource source = new HttpContentSource(server.Address, TimeSpan.FromSeconds(5));
                ContentSourceResult result = await source.FetchAsync(FileName, 2, receiver, CancellationToken.None);

                ContentSourceResult expected = status switch
                {
                    404 => ContentSourceResult.FileNotFound,
                    416 => ContentSourceResult.OffsetUnavailable,
                    _ => ContentSourceResult.TemporaryFailure
                };
                Assert.AreEqual(expected, result);
                Assert.IsNull(receiver.Start);
                Assert.IsEmpty(receiver.Bytes);
                Assert.AreEqual(1, server.Requests.Length);
            });

        [UnityTest, Timeout(15000)]
        public IEnumerator EmptyErrorsDistinguishMissingFilesFromRejectedOffsets([Values(404, 416)] int status) =>
            UniTask.ToCoroutine(async () =>
            {
                using LocalHttpServer server = LocalHttpServer.RespondWith(status, Array.Empty<byte>());
                HttpContentSource source = new HttpContentSource(server.Address, TimeSpan.FromSeconds(5));
                ContentSourceResult result = await source.FetchAsync(FileName, 2, receiver, CancellationToken.None);

                Assert.AreEqual(status == 404 ? ContentSourceResult.FileNotFound : ContentSourceResult.OffsetUnavailable, result);
                Assert.IsNull(receiver.Start);
                Assert.IsEmpty(receiver.Bytes);
            });

        [UnityTest, Timeout(15000)]
        public IEnumerator EmptySuccessStillAnnouncesTheRestart() => UniTask.ToCoroutine(async () =>
        {
            using LocalHttpServer server = LocalHttpServer.RespondWith(200, Array.Empty<byte>());
            HttpContentSource source = new HttpContentSource(server.Address, TimeSpan.FromSeconds(5));
            ContentSourceResult result = await source.FetchAsync(FileName, 2, receiver, CancellationToken.None);

            Assert.AreEqual(ContentSourceResult.Completed, result);
            Assert.AreEqual(0, receiver.Start);
            Assert.IsEmpty(receiver.Bytes);
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator WriteFailureReturnsTheSameExceptionAndStopsDelivery() => UniTask.ToCoroutine(async () =>
        {
            IOException failure = new IOException("Disk full.");
            int writes = 0;
            receiver.BeforeWrite = () =>
            {
                writes++;
                throw failure;
            };
            using LocalHttpServer server = LocalHttpServer.RespondWith(200, new byte[160000]);
            HttpContentSource source = new HttpContentSource(server.Address, TimeSpan.FromSeconds(5));
            try
            {
                await source.FetchAsync(FileName, 0, receiver, CancellationToken.None);
                Assert.Fail("The write failure was lost.");
            }
            catch (IOException error)
            {
                Assert.AreSame(failure, error);
            }
            Assert.AreEqual(1, writes);
            Assert.AreEqual(1, server.Requests.Length);
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator CancellationDuringDeliveryStopsAllLaterWrites() => UniTask.ToCoroutine(async () =>
        {
            using CancellationTokenSource cancellation = new CancellationTokenSource();
            int writes = 0;
            receiver.BeforeWrite = () =>
            {
                writes++;
                cancellation.Cancel();
            };
            using LocalHttpServer server = LocalHttpServer.RespondWith(200, new byte[160000]);
            HttpContentSource source = new HttpContentSource(server.Address, TimeSpan.FromSeconds(5));
            try
            {
                await source.FetchAsync(FileName, 0, receiver, cancellation.Token);
                Assert.Fail("The cancelled call returned a result.");
            }
            catch (OperationCanceledException)
            {
                Assert.IsTrue(cancellation.IsCancellationRequested);
            }
            await UniTask.NextFrame();
            Assert.AreEqual(1, writes);
            Assert.AreEqual(1, server.Requests.Length);
        });

        [UnityTest, Timeout(25000)]
        public IEnumerator InactivityTimesOutBeforeOrAfterAPrefixWhileProgressKeepsTheTransferAlive() =>
            UniTask.ToCoroutine(async () =>
            {
                // Run the three transfers together so each has the regular connection budget.
                TimeSpan timeout = TimeSpan.FromSeconds(5);
                using ManualResetEventSlim release = new ManualResetEventSlim();
                using LocalHttpServer silent = new LocalHttpServer((request, stream) => WaitForRelease(release));
                byte[] prefix = { 1, 2 };
                using LocalHttpServer stalled = new LocalHttpServer((request, stream) =>
                {
                    LocalHttpServer.SendHeaders(stream, 200, 5);
                    stream.Write(prefix, 0, prefix.Length);
                    WaitForRelease(release);
                });
                const int ChunkSize = 32768;
                byte[] data = new byte[ChunkSize * 12];
                new Random(73).NextBytes(data);
                using LocalHttpServer progressing = new LocalHttpServer((request, stream) =>
                {
                    LocalHttpServer.SendHeaders(stream, 200, data.Length);
                    for (int position = 0; position < data.Length; position += ChunkSize)
                    {
                        // Pace the response on the server, independently of the Unity player loop.
                        if (position > 0 && release.Wait(500))
                        {
                            return;
                        }
                        stream.Write(data, position, ChunkSize);
                    }
                });

                Receiver partial = new Receiver(Path.Combine(directory, "partial"));
                Receiver complete = new Receiver(Path.Combine(directory, "complete"));
                try
                {
                    UniTask<ContentSourceResult> before = new HttpContentSource(silent.Address, timeout)
                        .FetchAsync(FileName, 0, receiver, CancellationToken.None);
                    UniTask<ContentSourceResult> during = new HttpContentSource(stalled.Address, timeout)
                        .FetchAsync(FileName, 0, partial, CancellationToken.None);
                    System.Diagnostics.Stopwatch elapsed = System.Diagnostics.Stopwatch.StartNew();
                    TimeSpan lastWrite = TimeSpan.Zero;
                    complete.BeforeWrite = () => lastWrite = elapsed.Elapsed;
                    UniTask<ContentSourceResult> ongoing = new HttpContentSource(progressing.Address, timeout)
                        .FetchAsync(FileName, 0, complete, CancellationToken.None);
                    (ContentSourceResult silentResult, ContentSourceResult stalledResult,
                        ContentSourceResult progressingResult) =
                        await UniTask.WhenAll(before, during, ongoing);

                    Assert.AreEqual(ContentSourceResult.TemporaryFailure, silentResult);
                    Assert.IsNull(receiver.Start);
                    Assert.IsEmpty(receiver.Bytes);
                    Assert.AreEqual(1, silent.Requests.Length);

                    Assert.AreEqual(ContentSourceResult.TemporaryFailure, stalledResult);
                    Assert.AreEqual(0, partial.Start);
                    CollectionAssert.AreEqual(prefix, partial.Bytes);
                    Assert.AreEqual(1, stalled.Requests.Length);

                    Assert.AreEqual(ContentSourceResult.Completed, progressingResult);
                    Assert.Greater(lastWrite, timeout);
                    Assert.AreEqual(0, complete.Start);
                    CollectionAssert.AreEqual(data, complete.Bytes);
                    Assert.AreEqual(1, progressing.Requests.Length);
                }
                finally
                {
                    release.Set();
                }
            });

        [UnityTest, Timeout(15000)]
        public IEnumerator DisconnectionLeavesOnlyTheDeliveredPrefixAndDoesNotRetry() => UniTask.ToCoroutine(async () =>
        {
            byte[] prefix = { 1, 2, 3 };
            using LocalHttpServer server = LocalHttpServer.RespondWith(200, prefix, declaredLength: 10);
            HttpContentSource source = new HttpContentSource(server.Address, TimeSpan.FromSeconds(5));
            ContentSourceResult result = await source.FetchAsync(FileName, 0, receiver, CancellationToken.None);

            Assert.AreEqual(ContentSourceResult.TemporaryFailure, result);
            Assert.AreEqual(0, receiver.Start);
            CollectionAssert.AreEqual(prefix, receiver.Bytes);
            Assert.AreEqual(1, server.Requests.Length);
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator ConnectionRefusalIsTemporaryWithoutDelivery() => UniTask.ToCoroutine(async () =>
        {
            using Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
            HttpContentSource source = new HttpContentSource($"http://{socket.LocalEndPoint}", TimeSpan.FromSeconds(5));
            ContentSourceResult result = await source.FetchAsync(FileName, 0, receiver, CancellationToken.None);

            Assert.AreEqual(ContentSourceResult.TemporaryFailure, result);
            Assert.IsNull(receiver.Start);
            Assert.IsEmpty(receiver.Bytes);
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator AnAlreadyCancelledCallDoesNotRequestOrDeliverContent() => UniTask.ToCoroutine(async () =>
        {
            using LocalHttpServer server = LocalHttpServer.RespondWith(200, new byte[] { 1 });
            HttpContentSource source = new HttpContentSource(server.Address, TimeSpan.FromSeconds(5));
            try
            {
                await source.FetchAsync(FileName, 0, receiver, new CancellationToken(true));
                Assert.Fail("The cancelled call returned a result.");
            }
            catch (OperationCanceledException)
            {
                Assert.IsEmpty(server.Requests);
                Assert.IsNull(receiver.Start);
                Assert.IsEmpty(receiver.Bytes);
            }
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator CancellationFromBeginPreventsTheFirstWrite() => UniTask.ToCoroutine(async () =>
        {
            using CancellationTokenSource cancellation = new CancellationTokenSource();
            receiver.OnBegin = cancellation.Cancel;
            using LocalHttpServer server = LocalHttpServer.RespondWith(200, new byte[] { 1 });
            HttpContentSource source = new HttpContentSource(server.Address, TimeSpan.FromSeconds(5));
            try
            {
                await source.FetchAsync(FileName, 0, receiver, cancellation.Token);
                Assert.Fail("The cancelled call returned a result.");
            }
            catch (OperationCanceledException)
            {
                Assert.AreEqual(0, receiver.Start);
            }
            Assert.IsEmpty(receiver.Bytes);
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator CancellingAStalledTransferDoesNotAffectAnOverlappingCall() => UniTask.ToCoroutine(async () =>
        {
            using ManualResetEventSlim release = new ManualResetEventSlim();
            using CancellationTokenSource cancellation = new CancellationTokenSource();
            using LocalHttpServer server = new LocalHttpServer((request, stream) =>
            {
                if (request.Path == "/" + FileName)
                {
                    LocalHttpServer.SendHeaders(stream, 200, 2);
                    stream.WriteByte(1);
                    if (!release.Wait(5000))
                    {
                        throw new TimeoutException("Cancellation did not end the stalled call.");
                    }
                    try
                    {
                        stream.WriteByte(2);
                    }
                    catch (IOException) when (cancellation.IsCancellationRequested)
                    {
                        // The client may already have closed the cancelled connection.
                    }
                    return;
                }

                LocalHttpServer.SendHeaders(stream, 200, 1);
                stream.WriteByte(3);
            });
            HttpContentSource source = new HttpContentSource(server.Address, TimeSpan.FromSeconds(10));
            string otherName = new string('b', 64);
            Receiver other = new Receiver(Path.Combine(directory, otherName));
            UniTask<ContentSourceResult> first = source.FetchAsync(FileName, 0, receiver, cancellation.Token);
            await UniTask.WaitUntil(() => receiver.Start.HasValue || first.Status.IsCompleted());
            UniTask<ContentSourceResult> second = source.FetchAsync(otherName, 0, other, CancellationToken.None);
            cancellation.Cancel();
            bool wasCancelled = false;
            try
            {
                await first;
            }
            catch (OperationCanceledException)
            {
                wasCancelled = true;
            }
            finally
            {
                release.Set();
            }
            Assert.AreEqual(ContentSourceResult.Completed, await second);
            Assert.IsTrue(wasCancelled);
            CollectionAssert.AreEqual(new byte[] { 1 }, receiver.Bytes);
            CollectionAssert.AreEqual(new byte[] { 3 }, other.Bytes);
            Assert.AreEqual(2, server.Requests.Length);
        });
    }
}
