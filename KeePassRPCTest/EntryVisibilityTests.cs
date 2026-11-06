using KeePassRPC.Models;
using KeePassRPC.Models.Persistent;
using KeePassRPC.Models.Shared;
using NUnit.Framework;

namespace KeePassRPCTest
{
    [TestFixture]
    public class EntryVisibilityTests
    {
        private static EntryMatcherConfig Matcher(EntryMatcherType type)
        {
            return new EntryMatcherConfig { MatcherType = type };
        }

        [Test]
        public void HidePresent_ReturnsTrue()
        {
            var conf = new EntryConfigv2
            {
                MatcherConfigs = new[] { Matcher(EntryMatcherType.Url), Matcher(EntryMatcherType.Hide) }
            };

            Assert.IsTrue(EntryVisibility.IsHiddenFromClient(conf));
        }

        [Test]
        public void HideAbsent_OtherMatcherTypesOnly_ReturnsFalse()
        {
            var conf = new EntryConfigv2
            {
                MatcherConfigs = new[] { Matcher(EntryMatcherType.Url), Matcher(EntryMatcherType.Custom) }
            };

            Assert.IsFalse(EntryVisibility.IsHiddenFromClient(conf));
        }

        [Test]
        public void NullMatcherConfigs_ReturnsFalse()
        {
            var conf = new EntryConfigv2 { MatcherConfigs = null };

            Assert.IsFalse(EntryVisibility.IsHiddenFromClient(conf));
        }

        [Test]
        public void NullElementsWithoutHide_ReturnsFalse()
        {
            var conf = new EntryConfigv2
            {
                MatcherConfigs = new EntryMatcherConfig[] { null, Matcher(EntryMatcherType.Url), null }
            };

            Assert.IsFalse(EntryVisibility.IsHiddenFromClient(conf));
        }

        [Test]
        public void NullElementsPlusHide_ReturnsTrue()
        {
            var conf = new EntryConfigv2
            {
                MatcherConfigs = new EntryMatcherConfig[] { null, Matcher(EntryMatcherType.Hide), null }
            };

            Assert.IsTrue(EntryVisibility.IsHiddenFromClient(conf));
        }

        [Test]
        public void NullConfig_ReturnsFalse()
        {
            Assert.IsFalse(EntryVisibility.IsHiddenFromClient(null));
        }
    }
}
