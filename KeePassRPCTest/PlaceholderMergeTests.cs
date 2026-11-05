using KeePassRPC.Models;
using NUnit.Framework;

namespace KeePassRPCTest
{
    [TestFixture]
    public class PlaceholderMergeTests
    {
        private const string Placeholder = "{REF:U@I:0123456789ABCDEF0123456789ABCDEF}";

        [Test]
        public void KeepsStoredPlaceholderWhenIncomingEqualsResolvedText()
        {
            // The client shows the resolved text and sends it back unchanged.
            Assert.IsTrue(PlaceholderMergeHelper.ShouldKeepStoredValue(Placeholder, "alice", "alice"));
        }

        [Test]
        public void WritesWhenIncomingIsGenuinelyNewValue()
        {
            Assert.IsFalse(PlaceholderMergeHelper.ShouldKeepStoredValue(Placeholder, "alice", "bob"));
        }

        [Test]
        public void WritesWhenIncomingEqualsStoredRawValue()
        {
            // Nothing to preserve: the caller writes the same value as before.
            Assert.IsFalse(PlaceholderMergeHelper.ShouldKeepStoredValue("plain", "plain", "plain"));
            Assert.IsFalse(PlaceholderMergeHelper.ShouldKeepStoredValue(Placeholder, "alice", Placeholder));
        }

        [Test]
        public void WritesPlainStoredValueWhenChanged()
        {
            Assert.IsFalse(PlaceholderMergeHelper.ShouldKeepStoredValue("old", "old", "new"));
        }

        [Test]
        public void NullInputsAreTreatedAsEmpty()
        {
            Assert.IsFalse(PlaceholderMergeHelper.ShouldKeepStoredValue(null, null, null));
            Assert.IsFalse(PlaceholderMergeHelper.ShouldKeepStoredValue(null, null, "x"));
            Assert.IsFalse(PlaceholderMergeHelper.ShouldKeepStoredValue("", "", ""));
            Assert.IsFalse(PlaceholderMergeHelper.ShouldKeepStoredValue("", "", null));
        }

        [Test]
        public void EmptyResolvedTextKeepsPlaceholderWhenIncomingIsEmpty()
        {
            // A placeholder resolving to empty text, sent back as empty, keeps the placeholder.
            Assert.IsTrue(PlaceholderMergeHelper.ShouldKeepStoredValue(Placeholder, "", null));
            Assert.IsTrue(PlaceholderMergeHelper.ShouldKeepStoredValue(Placeholder, null, ""));
        }

        [Test]
        public void NullStoredWithIncomingValueWrites()
        {
            Assert.IsFalse(PlaceholderMergeHelper.ShouldKeepStoredValue(null, null, "alice"));
        }
    }
}
