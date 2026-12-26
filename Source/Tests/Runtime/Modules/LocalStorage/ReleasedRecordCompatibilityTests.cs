using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Blanketmen.Hypnos.LocalStorage;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Scripting;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.LocalStorage
{
    [Category("Behavior")]
    public sealed class ReleasedRecordCompatibilityTests : StorageTestBase
    {
        private const string PlainInstance = "Plain.V1-A";
        private const string SaveInstance = "Save.V1-B";
        private const string CustomInstance = "Custom.V1-C";
        private const string PlainKey = "Player_1.Data";
        private const string SaveName = "Slot_2.Auto";
        private const string CustomKey = "Raw_3.Data";

        // Keep the V1 files and paths independent of the implementation. Never regenerate them.
        // When the format changes, add cases for the new version alongside these.
        private const string PlainRecordPath = "LocalStorage/506C61696E2E56312D41/Plain/BB407FBD597800E4F7269FDBF4448A2D6AC2A3AB4EC261AE3515796D7AA4FD7D";
        private const string PlainRecord =
            "AQEACREAAAAKAAAAc2lnbmVkQnl0ZQH5/////////wwAAAB1bnNpZ25lZEJ5dGUC/gAAAAAAAAALAAAAc2lnbmVkU2hvcnQBLvv/" +
            "//////8NAAAAdW5zaWduZWRTaG9ydAJusgAAAAAAAAkAAABzaWduZWRJbnQBDwT2//////8LAAAAdW5zaWduZWRJbnQCAChr7gAA" +
            "AAAKAAAAc2lnbmVkTG9uZwEAesRe/v///wwAAAB1bnNpZ25lZExvbmcC//////////8IAAAAaXNBY3RpdmUDAQYAAABzeW1ib2wC" +
            "6JYAAAAAAAAFAAAAc3BlZWQEAACgvwgAAABkaXN0YW5jZQULC+4HPN1eQAUAAABieXRlcwgDAAAAAID/BgAAAHNjb3JlcwcBAgAA" +
            "AAEqAAAAAAAAAAH2/////////wYAAABsYWJlbHMHBgMAAAAGBgAAAOaciOWFiYYGAQAAAEEHAAAAY2hhcHRlcgkCAAAABQAAAHRp" +
            "dGxlBgYAAADluo/nq6AGAAAAbnVtYmVyAQUAAAAAAAAACgAAAGRpZmZpY3VsdHkCAwAAAAAAAACCaLZq5aHA87HLgwHRlnYfPZYE" +
            "V8NiSSXqnCWGiaA0mw==";

        private const string SaveRecordPath = "LocalStorage/536176652E56312D42/Saves/536C6F745F322E4175746F";
        private const long WrittenAtUtcTicks = 639337364362843994L;
        private const string SaveRecord =
            "AQEBWld7DvJh3wisAQAALAAAAAkCAAAABQAAAHRpdGxlBgYAAADlsbHlt5QGAAAAbnVtYmVyAQwAAAAAAAAA4xRkYGDgAuLizPS8" +
            "1BSnypJUxp//IYAHKFyah5Bg+scAAdxw9cEZ+UUljHq/IRp4kTSAZZjyNkF0cMJ1eOaVMPKzfAOr50ZSDxRnYtDIfseA4h6f/Lx0" +
            "RoaqI3H/0NwDkmCCuvM/B1Ais9gxuSSzLJWZkQ2kuzI3KT+H6cU0iPWsIKGC1NQUFgaGBftBylMyi0sS85JTWbm537Hb3I1zAClJ" +
            "AnqymIMZpKPhP9iY5Pyi1GJ2RiYgm1EL6nvGb1BrQSpyEpNSc4rZ2UCa2EACz+Z0PG3tbGNjBLId2YFEckZiQUlqEScT1B0lmSU5" +
            "qWClT3f1P1+9AMTKK81NSi1iZIXawAV2YFpaZnJpTkklEzNUGABUoKM5jxHF1uZOCPBBwX/bXh7vvNLVehLLuYwkuPNhPA==";

        private const string CustomRecordPath = "LocalStorage/437573746F6D2E56312D43/Plain/E7CBE372AF0C17ACF1B1E3D7FAA15BBA99F74DB4D0490711CA5DFAF627931DE0";
        private const string CustomRecord =
            "AQAA/wCAAyp8IySbXqcEmjLlw6EXVUPJv4NlBx43334hfO5JuiQRQA==";

        [Serializable, Preserve]
        private enum Difficulty : byte
        {
            Hard = 3
        }

        [Serializable, Preserve]
        private struct Chapter
        {
            public string title;
            public int number;
        }

        [Serializable, Preserve]
        private sealed class Player
        {
            public sbyte signedByte = default;
            public byte unsignedByte = default;
            public short signedShort = default;
            public ushort unsignedShort = default;
            public int signedInt = default;
            public uint unsignedInt = default;
            public long signedLong = default;
            public ulong unsignedLong = default;
            public bool isActive = default;
            public char symbol = default;
            public float speed = default;
            public double distance = default;
            public byte[] bytes = default;
            public int[] scores = default;
            public List<string> labels = default;
            public Chapter chapter = default;
            public Difficulty difficulty = default;
        }

        private static void AssertPlayer(Player player)
        {
            Assert.That(player.signedByte, Is.EqualTo(-7));
            Assert.That(player.unsignedByte, Is.EqualTo(254));
            Assert.That(player.signedShort, Is.EqualTo(-1234));
            Assert.That(player.unsignedShort, Is.EqualTo(45678));
            Assert.That(player.signedInt, Is.EqualTo(-654321));
            Assert.That(player.unsignedInt, Is.EqualTo(4000000000u));
            Assert.That(player.signedLong, Is.EqualTo(-7000000000L));
            Assert.That(player.unsignedLong, Is.EqualTo(ulong.MaxValue));
            Assert.That(player.isActive, Is.True);
            Assert.That(player.symbol, Is.EqualTo('雨'));
            Assert.That(player.speed, Is.EqualTo(-1.25f));
            Assert.That(player.distance, Is.EqualTo(123.456789));
            Assert.That(player.bytes, Is.EqualTo(new byte[] { 0, 128, 255 }));
            Assert.That(player.scores, Is.EqualTo(new[] { 42, -10 }));
            Assert.That(player.labels, Is.EqualTo(new[] { "月光", null, "A" }));
            Assert.That(player.chapter, Is.EqualTo(new Chapter { title = "序章", number = 5 }));
            Assert.That(player.difficulty, Is.EqualTo(Difficulty.Hard));
        }

        private void PlaceRecord(string instance, string relativePath, string record)
        {
            string directory = TrackDirectory(instance);
            string path = Path.GetFullPath(Path.Combine(Application.persistentDataPath, relativePath));
            // Never leave an untracked fixture behind if the instance directory layout changes.
            Assert.That(path, Does.StartWith(directory.Replace(@"\\?\", "") + Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, Convert.FromBase64String(record));
        }

        [Test]
        public void VersionOnePlainDataRestoresAllValues()
        {
            PlaceRecord(PlainInstance, PlainRecordPath, PlainRecord);
            IPlainDataStore plain = new LocalStorageManager(PlainInstance).Plain;
            Assert.That(plain.Read(PlainKey, out Player player), Is.EqualTo(StoredDataStatus.Found));
            AssertPlayer(player);
        }

        [UnityTest]
        public IEnumerator VersionOneSaveRestoresContentsTimeAndSummary() => UniTask.ToCoroutine(async () =>
        {
            PlaceRecord(SaveInstance, SaveRecordPath, SaveRecord);
            IGameSaveStore saves = new LocalStorageManager(SaveInstance).Saves;
            (StoredDataStatus status, Player player) = await saves.ReadAsync<Player>(SaveName);
            Assert.That(status, Is.EqualTo(StoredDataStatus.Found));
            AssertPlayer(player);

            GameSaveEntry<Chapter> entry = (await saves.ListAsync<Chapter>()).Single();
            Assert.That(entry.Name, Is.EqualTo(SaveName));
            Assert.That(entry.Status, Is.EqualTo(StoredDataStatus.Found));
            Assert.That(entry.WrittenAtUtc.Value.Kind, Is.EqualTo(DateTimeKind.Utc));
            Assert.That(entry.WrittenAtUtc.Value.Ticks, Is.EqualTo(WrittenAtUtcTicks));
            Assert.That(entry.SummaryStatus, Is.EqualTo(StoredDataStatus.Found));
            Assert.That(entry.Summary, Is.EqualTo(new Chapter { title = "山巔", number = 12 }));
        });

        [Test]
        public void VersionOneCustomRecordPassesOriginalBytesToSerializer()
        {
            PlaceRecord(CustomInstance, CustomRecordPath, CustomRecord);
            TestSerializer serializer = new TestSerializer();
            IPlainDataStore plain = new LocalStorageManager(CustomInstance, plainSerializer: serializer).Plain;
            Assert.That(plain.Read<byte[]>(CustomKey, out _), Is.EqualTo(StoredDataStatus.Found));
            Assert.That(serializer.received, Is.EqualTo(new byte[] { 255, 0, 128, 3, 42 }));
        }
    }
}