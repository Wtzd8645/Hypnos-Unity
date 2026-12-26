using System;
using System.IO;
using Blanketmen.Hypnos.Serialization;
using NUnit.Framework;
using UnityEngine.Scripting;

namespace Blanketmen.Hypnos.Tests
{
    [Category("Behavior")]
    public sealed class SerializerTests
    {
        [Serializable, Preserve]
        public sealed class Payload
        {
            [Preserve] public int count;
        }

        [TestCase(typeof(JsonSerializer), "{")]
        [TestCase(typeof(DotNetXmlSerializer), "{")]
        [TestCase(typeof(DotNetXmlSerializer), "<Payload><count>abc</count></Payload>")]
        [TestCase(typeof(DotNetXmlSerializer), "<Payload><count>2147483648</count></Payload>")]
        public void MalformedDataThrowsInvalidDataWithOriginalCause(Type serializerType, string input)
        {
            ISerializer serializer = serializerType == typeof(JsonSerializer) ? new JsonSerializer() : new DotNetXmlSerializer();
            byte[] data = System.Text.Encoding.UTF8.GetBytes(input);
            InvalidDataException error = Assert.Throws<InvalidDataException>(() => serializer.Deserialize<Payload>(data));
            Assert.That(error.InnerException, Is.Not.Null);
        }
    }
}