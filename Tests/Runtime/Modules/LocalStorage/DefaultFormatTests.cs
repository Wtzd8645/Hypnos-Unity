using System;
using System.Collections.Generic;
using Blanketmen.Hypnos.LocalStorage;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Scripting;

namespace Blanketmen.Hypnos.Tests.LocalStorage
{
    [Category("Behavior")]
    public sealed class DefaultFormatTests : StorageTestBase
    {
        [Serializable, Preserve]
        private enum Limit : ulong
        {
            Low = 0,
            High = ulong.MaxValue
        }

        [Serializable, Preserve]
        private struct Bounds
        {
            public bool isEnabled;
            public char character;
            public sbyte signedByte;
            public byte unsignedByte;
            public short signedShort;
            public ushort unsignedShort;
            public int signedInt;
            public uint unsignedInt;
            public long signedLong;
            public ulong unsignedLong;
            public Limit limit;
            public float single;
            public double number;
        }

        [Serializable, Preserve]
        private class Parent
        {
            [SerializeField] private int hidden;

            public int Hidden { get => hidden; set => hidden = value; }
        }

        [Serializable, Preserve]
        private class Intermediate : Parent { }

        [Serializable, Preserve]
        private sealed class Child : Intermediate
        {
            public const decimal Constant = 8m;

            public static int shared;

            [SerializeField] private int included;
            public int number;
            public readonly int fixedNumber;
            [NonSerialized] public int ignored;
            private int excluded;

            public int Included { get => included; set => included = value; }
            public int Excluded { get => excluded; set => excluded = value; }
            public int Property { get; set; }

            private Child() { }

            public Child(int number)
            {
                this.number = number;
                fixedNumber = number;
            }
        }

        [Serializable, Preserve]
        private sealed class Duplicate : Parent
        {
            public int hidden = 1;
        }

        [Serializable, Preserve]
        private abstract class AbstractParent { }

        [Serializable, Preserve]
        private sealed class ConcreteChild : AbstractParent { }

        [Serializable, Preserve]
        private class IntList : List<int> { }

        [Serializable, Preserve]
        private sealed class DerivedIntList : IntList { }

        [Serializable, Preserve]
        private sealed class IntDictionary : Dictionary<int, string> { }

        [Serializable, Preserve]
        private sealed class UnsupportedField
        {
            public List<Dictionary<int, string>> nested = null;
        }

        [Serializable, Preserve]
        private sealed class NoDefaultConstructor
        {
            public NoDefaultConstructor(int number) { }
        }

        [Serializable, Preserve]
        private sealed class Container
        {
            public Parent item;
        }

        [Serializable, Preserve]
        private sealed class Node
        {
            public Node next;
            public int index;
        }

        [Serializable, Preserve]
        private sealed class OldFields
        {
            public int kept = 12;
            public int removed = 13;
            public int oldName = 14;
        }

        [Serializable, Preserve]
        private sealed class NewFields
        {
            public int kept = 0;
            public int added = 15;
            public int newName = 16;
        }

        [Serializable, Preserve]
        private sealed class ChangedFields
        {
            public string kept = "";
        }

        [Serializable, Preserve]
        private sealed class CollectionField<T>
        {
            public T[] items = null;
        }

        private IPlainDataStore store;

        [SetUp]
        public void CreateStore()
        {
            store = new LocalStorageManager(InstanceName).Plain;
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PrimitiveAndEnumBoundsSurviveStructRoundTrip(bool isMaximum)
        {
            Bounds value = new Bounds
            {
                isEnabled = isMaximum,
                character = isMaximum ? char.MaxValue : char.MinValue,
                signedByte = isMaximum ? sbyte.MaxValue : sbyte.MinValue,
                unsignedByte = isMaximum ? byte.MaxValue : byte.MinValue,
                signedShort = isMaximum ? short.MaxValue : short.MinValue,
                unsignedShort = isMaximum ? ushort.MaxValue : ushort.MinValue,
                signedInt = isMaximum ? int.MaxValue : int.MinValue,
                unsignedInt = isMaximum ? uint.MaxValue : uint.MinValue,
                signedLong = isMaximum ? long.MaxValue : long.MinValue,
                unsignedLong = isMaximum ? ulong.MaxValue : ulong.MinValue,
                limit = isMaximum ? Limit.High : Limit.Low,
                single = isMaximum ? float.MaxValue : float.MinValue,
                number = isMaximum ? double.MaxValue : double.MinValue
            };
            AssertRestored(value, value);
        }

        [Test]
        public void CollectionsPreserveEmptyValuesNullElementsAndUnicode()
        {
            List<string[]> values = new List<string[]> { Array.Empty<string>(), null, new[] { "", null, "\0\U0001F600" } };
            AssertRestored(values, values);
            AssertRestored(new List<int>(), Array.Empty<int>());
            AssertRestored(new[] { '\ud800', '\udfff' }, new List<char> { '\ud800', '\udfff' });
        }

        [Test]
        public void OnlySelectedInstanceFieldsIncludingPrivateBaseFieldsAreRestored()
        {
            Child value = new Child(3) { Included = 4, Hidden = 5, Excluded = 6, Property = 7, ignored = 9 };
            try
            {
                Child.shared = 10;
                Write(value);
                Child.shared = 0;
                Child restored = Read<Child>();
                Assert.That(restored.number, Is.EqualTo(3));
                Assert.That(restored.Included, Is.EqualTo(4));
                Assert.That(restored.Hidden, Is.EqualTo(5));
                Assert.That(restored.Excluded, Is.Zero);
                Assert.That(restored.Property, Is.Zero);
                Assert.That(restored.fixedNumber, Is.Zero);
                Assert.That(restored.ignored, Is.Zero);
                Assert.That(Child.shared, Is.Zero);
            }
            finally
            {
                Child.shared = 0;
            }
        }

        [Test]
        public void TenObjectLevelsAllowScalarFieldsAndNullLeaves()
        {
            Node value = null;
            for (int index = 10; index > 0; index--)
                value = new Node { next = value, index = index };

            Write(value);
            Node restored = Read<Node>();
            for (int index = 1; index <= 10; index++)
            {
                Assert.That(restored.index, Is.EqualTo(index));
                restored = restored.next;
            }
            Assert.That(restored, Is.Null);
        }

        [TestCase("dictionary")]
        [TestCase("listBase")]
        [TestCase("dictionaryBase")]
        [TestCase("indirectListBase")]
        [TestCase("object")]
        [TestCase("nullable")]
        [TestCase("framework")]
        [TestCase("frameworkCollection")]
        [TestCase("unity")]
        [TestCase("field")]
        [TestCase("element")]
        [TestCase("rank")]
        [TestCase("abstract")]
        [TestCase("constructor")]
        [TestCase("duplicate")]
        public void UnsupportedTypesAreRejectedBeforeAccessWithOrWithoutARecord(string reason)
        {
            switch (reason)
            {
                case "dictionary": AssertUnsupported(new Dictionary<int, string>()); break;
                case "listBase": AssertUnsupported(new IntList()); break;
                case "dictionaryBase": AssertUnsupported(new IntDictionary()); break;
                case "indirectListBase": AssertUnsupported(new DerivedIntList()); break;
                case "object": AssertUnsupported(new object()); break;
                case "nullable": AssertUnsupported<int?>(1); break;
                case "framework": AssertUnsupported(DateTime.MinValue); break;
                case "frameworkCollection": AssertUnsupported(new System.Collections.Specialized.StringCollection()); break;
                case "unity": AssertUnsupported(Vector3.zero); break;
                case "field": AssertUnsupported(new UnsupportedField()); break;
                case "element": AssertUnsupported(Array.Empty<DateTime>()); break;
                case "rank": AssertUnsupported(new int[1, 1]); break;
                case "abstract": AssertUnsupported<AbstractParent>(new ConcreteChild()); break;
                case "constructor": AssertUnsupported(new NoDefaultConstructor(1)); break;
                case "duplicate": AssertUnsupported(new Duplicate()); break;
                default: Assert.Fail(reason); break;
            }
        }

        [TestCase("field")]
        [TestCase("element")]
        [TestCase("depth")]
        [TestCase("cycle")]
        public void UnsupportedValuesLeaveTheOriginalRecordIntact(string reason)
        {
            Write(42);
            Child child = new Child(1);
            Node node = new Node();
            switch (reason)
            {
                case "field":
                    Assert.Throws<NotSupportedException>(() => Write(new Container { item = child }));
                    break;
                case "element":
                    Assert.Throws<NotSupportedException>(() => Write(new Parent[] { child }));
                    break;
                case "depth":
                    for (int index = 1; index < 10; index++)
                        node = new Node { next = node };
                    Assert.Throws<NotSupportedException>(() => Write(new List<Node> { node }));
                    break;
                case "cycle":
                    node.next = node;
                    Assert.Throws<NotSupportedException>(() => Write(node));
                    break;
                default:
                    Assert.Fail(reason);
                    break;
            }
            Assert.That(Read<int>(), Is.EqualTo(42));
        }

        [TestCase(0xd800)]
        [TestCase(0xdfff)]
        public void UnpairedSurrogatesAreRejectedWithoutChangingTheRecord(int surrogate)
        {
            Write(42);
            Assert.Throws<ArgumentException>(() => Write(new[] { "a" + (char)surrogate + "b" }));
            Assert.That(Read<int>(), Is.EqualTo(42));
        }

        [Test]
        public void FieldsMatchByNameAndNewOrRenamedFieldsKeepInitialValues()
        {
            Write(new OldFields());
            NewFields restored = Read<NewFields>();
            Assert.That(restored.kept, Is.EqualTo(12));
            Assert.That(restored.added, Is.EqualTo(15));
            Assert.That(restored.newName, Is.EqualTo(16));
            AssertUnreadable<ChangedFields>();
        }

        [Test]
        public void IntegersCharactersAndEnumsConvertOnlyWithinRange()
        {
            AssertRestored(Limit.High, ulong.MaxValue);
            AssertUnreadable<long>();
            AssertRestored(char.MaxValue, (Limit)char.MaxValue);
            AssertRestored(65535, char.MaxValue);
            AssertRestored((short)-128, sbyte.MinValue);
            AssertUnreadable<Limit>();
            AssertRestored(256UL, (short)256);
            AssertUnreadable<byte>();
            AssertUnreadable<float>();
            AssertRestored(1f, 1f);
            AssertUnreadable<double>();
        }

        [Test]
        public void ByteArraysAndListsConvertInEitherDirection()
        {
            byte[] bytes = { 0, 1, 255 };
            List<byte> list = new List<byte>(bytes);
            AssertRestored(bytes, list);
            AssertRestored(list, bytes);
            byte[][] arrays = { null, bytes };
            List<List<byte>> lists = new List<List<byte>> { null, list };
            AssertRestored(arrays, lists);
            AssertRestored(lists, arrays);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EmptyAndNullNestedCollectionsStillCheckElementTypes(bool hasNullElement)
        {
            int[][] values = hasNullElement ? new int[][] { null } : Array.Empty<int[]>();
            AssertRestored(values, hasNullElement ? new List<long[]> { null } : new List<long[]>());
            AssertUnreadable<List<bool[]>>();
        }

        [Test]
        public void NullArrayFieldsStillCheckElementTypes()
        {
            Write(new CollectionField<int>());
            AssertUnreadable<CollectionField<bool>>();
        }

        private void AssertUnsupported<T>(T value)
        {
            Assert.Throws<NotSupportedException>(() => store.Read<T>("key", out _));
            Assert.Throws<NotSupportedException>(() => Write(value));
            Assert.That(store.Read<int>("key", out _), Is.EqualTo(StoredDataStatus.NotFound));
            Write(42);
            Assert.Throws<NotSupportedException>(() => store.Read<T>("key", out _));
            Assert.Throws<NotSupportedException>(() => Write(value));
            Assert.That(Read<int>(), Is.EqualTo(42));
        }

        private void AssertUnreadable<T>()
        {
            Assert.That(store.Read("key", out T value), Is.EqualTo(StoredDataStatus.Unreadable));
            Assert.That(value, Is.EqualTo(default(T)));
        }

        private void AssertRestored<T, TResult>(T original, TResult expected)
        {
            Write(original);
            Assert.That(Read<TResult>(), Is.EqualTo(expected));
        }

        private void Write<T>(T value)
        {
            Assert.That(store.Write("key", value), Is.EqualTo(StoredDataWriteStatus.Done));
        }

        private T Read<T>()
        {
            Assert.That(store.Read("key", out T value), Is.EqualTo(StoredDataStatus.Found));
            return value;
        }
    }
}