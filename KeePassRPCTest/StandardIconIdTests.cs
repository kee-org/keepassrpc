
using KeePassRPC;
using KeePassRPC.Models.DataExchange.V2;
using NUnit.Framework;

namespace KeePassRPCTest
{
    [TestFixture]
    public class StandardIconIdTests
    {
        private static string[] Source(int count)
        {
            var source = new string[count];
            for (int i = 0; i < count; i++)
                source[i] = "icon-" + i;
            return source;
        }

        [Test]
        public void HighestIndexOffsetsFirstId()
        {
            var source = Source(70);
            IconData[] result = IconConverter.BuildUnknownIconData(source, 68);

            Assert.AreEqual(2, result.Length);
            Assert.AreEqual("68", result[0].Id);
            Assert.AreEqual("69", result[1].Id);
        }

        [Test]
        public void ZeroIndexStartsAtZero()
        {
            var source = Source(5);
            IconData[] result = IconConverter.BuildUnknownIconData(source, 0);

            Assert.AreEqual(5, result.Length);
            Assert.AreEqual("0", result[0].Id);
        }

        [Test]
        public void IdsAreContiguousAndDataMatchesSource()
        {
            var source = Source(80);
            IconData[] result = IconConverter.BuildUnknownIconData(source, 68);

            Assert.AreEqual(12, result.Length);
            for (int i = 0; i < result.Length; i++)
            {
                Assert.AreEqual((68 + i).ToString(), result[i].Id);
                Assert.AreEqual(source[68 + i], result[i].Icon);
            }
        }

        [Test]
        public void HighestIndexBeyondLengthReturnsEmpty()
        {
            var source = Source(3);
            IconData[] result = IconConverter.BuildUnknownIconData(source, 68);

            Assert.AreEqual(0, result.Length);
        }

        [Test]
        public void NullSourceReturnsEmpty()
        {
            IconData[] result = IconConverter.BuildUnknownIconData(null, 0);

            Assert.AreEqual(0, result.Length);
        }
    }
}
