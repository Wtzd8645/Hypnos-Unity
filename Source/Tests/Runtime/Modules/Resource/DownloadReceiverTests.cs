using System;
using System.Collections;
using System.IO;
using System.Threading;
using Blanketmen.Hypnos.Resource;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.Resource
{
    [Category("ConstraintCheck")]
    public class DownloadReceiverTests : UpdateFixture
    {
        private sealed class BlockedFile : FileStream
        {
            private readonly ManualResetEventSlim entered;
            private readonly ManualResetEventSlim release;
            private readonly IOException failure;

            public BlockedFile(string path, ManualResetEventSlim entered, ManualResetEventSlim release, IOException failure)
                : base(path, FileMode.CreateNew, FileAccess.Write)
            {
                this.entered = entered;
                this.release = release;
                this.failure = failure;
            }

            public override void Write(byte[] buffer, int offset, int count)
            {
                entered.Set();
                if (!release.Wait(TimeSpan.FromSeconds(5)))
                {
                    throw new TimeoutException("Storage was not released.");
                }
                if (failure != null)
                {
                    throw failure;
                }
                base.Write(buffer, offset, count);
            }
        }

        [UnityTest, Timeout(15000)]
        public IEnumerator FullBufferWaitsForStorageAndAcceptsOversizedDeliveryFromTheMainThread() =>
            UniTask.ToCoroutine(() => CheckBlockedWriteAsync(null));

        [UnityTest, Timeout(15000)]
        public IEnumerator StorageFailureWakesTheBlockedWriterWithTheOriginalError() =>
            UniTask.ToCoroutine(() => CheckBlockedWriteAsync(new IOException("Disk full", 112)));

        private async UniTask CheckBlockedWriteAsync(IOException failure)
        {
            const int Limit = DownloadReceiver.MaxBufferedBytes;
            byte[] data = new byte[3 * Limit + 17];
            for (int i = 0; i < data.Length; i++)
            {
                data[i] = (byte)(i % 251);
            }
            string path = Path.Combine(directory, "download");
            using ManualResetEventSlim entered = new ManualResetEventSlim();
            using ManualResetEventSlim release = new ManualResetEventSlim();
            DownloadReceiver receiver = new DownloadReceiver(ContentHash.Compute(data), 0,
                _ => new BlockedFile(path, entered, release, failure));
            Exception deliveryError = null;
            Thread producer = new Thread(() =>
            {
                try
                {
                    receiver.Write(data, Limit, 1);
                }
                catch (Exception error)
                {
                    deliveryError = error;
                }
            }) { IsBackground = true };

            bool wasBlocked = false;
            Exception finishError = null;
            receiver.Begin(0);
            try
            {
                receiver.Write(data, 0, 17);
                Assert.IsTrue(entered.Wait(TimeSpan.FromSeconds(3)));
                receiver.Write(data, 17, Limit - 17);
                producer.Start();
                // The producer has no wait other than backpressure from the receiver.
                wasBlocked = SpinWait.SpinUntil(() => !producer.IsAlive ||
                    (producer.ThreadState & ThreadState.WaitSleepJoin) != 0, TimeSpan.FromSeconds(3)) && producer.IsAlive;
                release.Set();
                if (!producer.Join(TimeSpan.FromSeconds(3)))
                {
                    producer.Interrupt();
                    producer.Join(TimeSpan.FromSeconds(1));
                    Assert.Fail("Delivery did not resume after releasing storage.");
                }
                if (failure == null)
                {
                    receiver.Write(data, Limit + 1, data.Length - Limit - 1);
                }
            }
            finally
            {
                release.Set();
                try
                {
                    await receiver.FinishAsync();
                }
                catch (Exception error)
                {
                    finishError = error;
                }
                await UniTask.SwitchToMainThread();
            }
            Assert.IsTrue(wasBlocked, "Delivery exceeded the byte limit while storage was blocked.");
            Assert.AreSame(failure, deliveryError);
            Assert.AreSame(failure, finishError);
            if (failure == null)
            {
                CollectionAssert.AreEqual(data, File.ReadAllBytes(path));
            }
        }
    }
}
