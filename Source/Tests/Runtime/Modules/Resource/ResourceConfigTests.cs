using System;
using System.IO;
using Blanketmen.Hypnos.Resource;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.Resource
{
    [Category("Behavior")]
    public class ResourceConfigTests
    {
        [Test]
        public void OmittingTheLogCategoryUsesTheHypnosCategory()
        {
            ResourceConfig config = new ResourceConfig(Path.GetRandomFileName());

            Assert.AreEqual(1u, config.LogCategory);
        }

        [TestCase(0u)]
        [TestCase(3u)]
        public void ALogCategoryWithoutExactlyOneBitIsRejected(uint category)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new ResourceConfig(Path.GetRandomFileName(), logCategory: category));
        }
    }
}
