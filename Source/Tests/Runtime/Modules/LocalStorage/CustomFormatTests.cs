using System;
using System.IO;
using Blanketmen.Hypnos.LocalStorage;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.LocalStorage
{
    [Category("Behavior")]
    public sealed class CustomFormatTests : StorageTestBase
    {
        private static StoredDataStatus Read(LocalStorageManager manager, bool isProtected, out string value)
        {
            return isProtected ? manager.Protected.Read("key", out value) : manager.Plain.Read("key", out value);
        }

        [Test]
        public void CustomSerializersCanHandleTypesOutsideTheDefaultFormat()
        {
            IPlainDataStore store = new LocalStorageManager(InstanceName, plainSerializer: new TestSerializer()).Plain;
            Assert.That(store.Write("key", 1.25m), Is.EqualTo(StoredDataWriteStatus.Done));
            Assert.That(store.Read("key", out decimal value), Is.EqualTo(StoredDataStatus.Found));
            Assert.That(value, Is.EqualTo(1.25m));
        }

        [Test]
        public void SwitchingFormatsMakesIncompatibleDefaultRecordsUnreadable()
        {
            IPlainDataStore store = new LocalStorageManager(InstanceName).Plain;
            Assert.That(store.Write("key", 12), Is.EqualTo(StoredDataWriteStatus.Done));

            TestSerializer serializer = new TestSerializer();
            store = new LocalStorageManager(InstanceName, plainSerializer: serializer).Plain;
            Assert.That(store.Read("key", out decimal value), Is.EqualTo(StoredDataStatus.Unreadable));
            Assert.That(value, Is.Zero);
            Assert.That(serializer.received, Is.Null);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SwitchingOneStorePreservesDefaultRecordsAndRequiresItsSerializerOnlyForNewWrites(bool isProtected)
        {
            LocalStorageManager manager = new LocalStorageManager(InstanceName);
            manager.Plain.Write("key", "plain");
            manager.Protected.Write("key", "protected");

            TestSerializer serializer = new TestSerializer();
            LocalStorageManager CreateManager() => isProtected
                ? new LocalStorageManager(InstanceName, protectedSerializer: serializer)
                : new LocalStorageManager(InstanceName, plainSerializer: serializer);

            manager = CreateManager();
            Assert.That(Read(manager, isProtected, out string old), Is.EqualTo(StoredDataStatus.Found));
            Assert.That(old, Is.EqualTo(isProtected ? "protected" : "plain"));
            Assert.That(serializer.received, Is.Null);

            Assert.That(manager.Plain.Write("key", "A"), Is.EqualTo(StoredDataWriteStatus.Done));
            Assert.That(manager.Protected.Write("key", "B"), Is.EqualTo(StoredDataWriteStatus.Done));
            manager = new LocalStorageManager(InstanceName);
            Assert.That(Read(manager, isProtected, out string missing), Is.EqualTo(StoredDataStatus.Unreadable));
            Assert.That(missing, Is.Null);
            Assert.That(Read(manager, !isProtected, out string other), Is.EqualTo(StoredDataStatus.Found));
            Assert.That(other, Is.EqualTo(isProtected ? "A" : "B"));

            manager = CreateManager();
            Assert.That(Read(manager, isProtected, out string current), Is.EqualTo(StoredDataStatus.Found));
            Assert.That(current, Is.EqualTo(isProtected ? "B" : "A"));
            Assert.That(serializer.received, Is.EqualTo(new byte[] { isProtected ? (byte)66 : (byte)65 }));
        }

        [TestCase("null")]
        [TestCase("invalid")]
        [TestCase("other")]
        public void OnlyNullOrInvalidDataMeansUnreadableAndReadFailuresPreserveContent(string failure)
        {
            TestSerializer serializer = new TestSerializer();
            IPlainDataStore store = new LocalStorageManager(InstanceName, plainSerializer: serializer).Plain;
            Assert.That(store.Write("key", "original"), Is.EqualTo(StoredDataWriteStatus.Done));

            if (failure == "other")
            {
                serializer.readError = new IOException();
                Assert.That(Assert.Throws<IOException>(() => store.Read<string>("key", out _)), Is.SameAs(serializer.readError));
            }
            else
            {
                serializer.shouldReadNull = failure == "null";
                serializer.readError = failure == "invalid" ? new InvalidDataException() : null;
                Assert.That(store.Read("key", out string value), Is.EqualTo(StoredDataStatus.Unreadable));
                Assert.That(value, Is.Null);
            }

            serializer.readError = null;
            serializer.shouldReadNull = false;
            Assert.That(store.Read("key", out string original), Is.EqualTo(StoredDataStatus.Found));
            Assert.That(original, Is.EqualTo("original"));
        }

        [TestCase("null")]
        [TestCase("invalid")]
        [TestCase("other")]
        public void SerializationFailuresPropagateAndPreserveThePreviousRecord(string failure)
        {
            TestSerializer serializer = new TestSerializer();
            IPlainDataStore store = new LocalStorageManager(InstanceName, plainSerializer: serializer).Plain;
            Assert.That(store.Write("key", "original"), Is.EqualTo(StoredDataWriteStatus.Done));
            if (failure == "null")
            {
                serializer.shouldWriteNull = true;
                Assert.Throws<InvalidOperationException>(() => store.Write("key", "new"));
            }
            else
            {
                serializer.writeError = failure == "invalid" ? new InvalidDataException() : new IOException();
                Exception error = Assert.Catch(() => store.Write("key", "new"));
                Assert.That(error, Is.SameAs(serializer.writeError));
            }

            Assert.That(store.Read("key", out string original), Is.EqualTo(StoredDataStatus.Found));
            Assert.That(original, Is.EqualTo("original"));
        }
    }
}