using System;
using System.IO;
using Blanketmen.Hypnos.Resource;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.Resource
{
    [Category("Behavior")]
    public class ResourceOptionsTests
    {
        [Test]
        public void OmittingTheLogCategoryUsesTheHypnosCategory()
        {
            ResourceOptions options = new ResourceOptions(Path.GetRandomFileName());

            Assert.AreEqual(1u, options.LogCategory);
        }

        [TestCase(0u)]
        [TestCase(3u)]
        public void ALogCategoryWithoutExactlyOneBitIsRejected(uint category)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new ResourceOptions(Path.GetRandomFileName(), logCategory: category));
        }
    }
}
