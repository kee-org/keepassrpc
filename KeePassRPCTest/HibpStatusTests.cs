using System;
using System.Globalization;
using System.Linq;
using Jayrock.Json;
using Jayrock.Json.Conversion;
using KeePassLib;
using KeePassLib.Security;
using KeePassRPC.Models;
using KeePassRPC.Models.DataExchange.V2;
using NUnit.Framework;

namespace KeePassRPCTest
{
    [TestFixture]
    public class HibpStatusParseTests
    {
        [TestCase("Pwned (password count: 12345)", true, 12345)]
        [TestCase("Pwned (password count: 1)", true, 1)]
        [TestCase("Pwned (password count: 0)", true, 0)]
        [TestCase("Pwned (password count: 2147483647)", true, int.MaxValue)]
        [TestCase("Pwned (password count: 2147483648)", true, null)] // too big for an int: leaked, count unknown
        [TestCase("Pwned (password count: 99999999999)", true, null)]
        [TestCase("Pwned", true, null)] // BreachCountDetails turned off in the plugin
        [TestCase("Pwned (password count: abc)", true, null)] // malformed count
        [TestCase("Pwned (password count: )", true, null)]
        [TestCase("Pwned (password count: 12", true, null)] // unterminated suffix
        [TestCase("Pwned (password count: -5)", true, null)]
        [TestCase("Secure", false, null)]
        [TestCase("", null, null)]
        [TestCase("   ", null, null)]
        [TestCase("Excluded", null, null)]
        [TestCase("HIBP API error", null, null)]
        [TestCase("HIBP file not found", null, null)]
        [TestCase("Pwnedxyz", null, null)] // not the pwned text followed by a boundary
        [TestCase("Secure extra", null, null)]
        [TestCase("Something else", null, null)]
        [TestCase("  pwned  (PASSWORD COUNT:   42 )  ", true, 42)] // case and whitespace tolerant
        [TestCase("PWNED", true, null)]
        [TestCase("SECURE", false, null)]
        [TestCase("  secure ", false, null)]
        public void ParsesPluginDefaultValues(string value, bool? expectedLeaked, int? expectedCount)
        {
            bool? leaked;
            int? count;
            HibpStatus.Parse(value, null, null, out leaked, out count);

            Assert.AreEqual(expectedLeaked, leaked);
            Assert.AreEqual(expectedCount, count);
        }

        [Test]
        public void CustomTextsAreUsedWhenConfigured()
        {
            bool? leaked;
            int? count;

            HibpStatus.Parse("Kompromittiert (password count: 3)", "Kompromittiert", "Sicher", out leaked, out count);
            Assert.AreEqual(true, leaked);
            Assert.AreEqual(3, count);

            HibpStatus.Parse("Sicher", "Kompromittiert", "Sicher", out leaked, out count);
            Assert.AreEqual(false, leaked);
            Assert.IsNull(count);
        }

        [Test]
        public void DefaultTextsApplyWhenCustomTextsAreBlank()
        {
            bool? leaked;
            int? count;

            HibpStatus.Parse("Pwned (password count: 7)", "", "   ", out leaked, out count);
            Assert.AreEqual(true, leaked);
            Assert.AreEqual(7, count);

            HibpStatus.Parse("Secure", null, null, out leaked, out count);
            Assert.AreEqual(false, leaked);
        }

        [Test]
        public void PluginDefaultTextDoesNotMatchWhenCustomTextIsConfigured()
        {
            bool? leaked;
            int? count;
            HibpStatus.Parse("Pwned (password count: 7)", "Kompromittiert", "Sicher", out leaked, out count);
            Assert.IsNull(leaked);
            Assert.IsNull(count);
        }
    }

    [TestFixture]
    public class HibpStatusEntryTests
    {
        private static PwEntry EntryWithStatus(string columnName, string value)
        {
            var pwe = new PwEntry(true, true);
            pwe.Strings.Set(columnName, new ProtectedString(false, value));
            return pwe;
        }

        [Test]
        public void ReadsPwnedStatusFromDefaultColumn()
        {
            var pwe = EntryWithStatus("Have I been pwned?", "Pwned (password count: 12345)");

            bool? leaked;
            int? count;
            HibpStatus.ReadEntry(pwe, "Have I been pwned?", null, null, out leaked, out count);

            Assert.AreEqual(true, leaked);
            Assert.AreEqual(12345, count);
        }

        [Test]
        public void ReadsSecureStatusFromConfiguredColumn()
        {
            var pwe = EntryWithStatus("Breach status", "Secure");

            bool? leaked;
            int? count;
            HibpStatus.ReadEntry(pwe, "Breach status", "Pwned", "Secure", out leaked, out count);

            Assert.AreEqual(false, leaked);
            Assert.IsNull(count);
        }

        [Test]
        public void BlankColumnNameFallsBackToPluginDefault()
        {
            var pwe = EntryWithStatus("Have I been pwned?", "Pwned");

            bool? leaked;
            int? count;
            HibpStatus.ReadEntry(pwe, "  ", null, null, out leaked, out count);

            Assert.AreEqual(true, leaked);
            Assert.IsNull(count);
        }

        [Test]
        public void AbsentFieldGivesNull()
        {
            var pwe = new PwEntry(true, true);

            bool? leaked;
            int? count;
            HibpStatus.ReadEntry(pwe, "Have I been pwned?", null, null, out leaked, out count);

            Assert.IsNull(leaked);
            Assert.IsNull(count);
        }

        [Test]
        public void StatusInAnotherColumnIsNotRead()
        {
            var pwe = EntryWithStatus("Have I been pwned?", "Pwned (password count: 5)");

            bool? leaked;
            int? count;
            HibpStatus.ReadEntry(pwe, "Breach status", null, null, out leaked, out count);

            Assert.IsNull(leaked);
            Assert.IsNull(count);
        }

        [Test]
        public void ReadingDoesNotModifyTheEntry()
        {
            var pwe = EntryWithStatus("Have I been pwned?", "Pwned (password count: 12345)");
            DateTime lastModified = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
            pwe.LastModificationTime = lastModified;
            uint stringCount = pwe.Strings.UCount;

            bool? leaked;
            int? count;
            HibpStatus.ReadEntry(pwe, "Have I been pwned?", null, null, out leaked, out count);

            Assert.AreEqual(lastModified, pwe.LastModificationTime);
            Assert.AreEqual(stringCount, pwe.Strings.UCount);
            Assert.AreEqual("Pwned (password count: 12345)", pwe.Strings.ReadSafe("Have I been pwned?"));
        }
    }

    [TestFixture]
    public class HibpStatusDtoTests
    {
        private static string[] PropertyNames(string json)
        {
            var obj = (JsonObject)JsonConvert.Import(typeof(JsonObject), json);
            return obj.Names.Cast<string>().ToArray();
        }

        [Test]
        public void StatusMembersAreOmittedWhenNull()
        {
            var json = JsonConvert.ExportToString(new LightEntry2 { Title = "t" });
            Assert.AreEqual("{\"title\":\"t\"}", json);
        }

        [Test]
        public void PwnedStatusIsExported()
        {
            var json = JsonConvert.ExportToString(new LightEntry2 { Title = "t", PasswordLeaked = true, PasswordLeakCount = 12345 });
            StringAssert.Contains("\"passwordLeaked\":true", json);
            StringAssert.Contains("\"passwordLeakCount\":12345", json);
        }

        [Test]
        public void SecureStatusIsExportedWithoutCount()
        {
            var json = JsonConvert.ExportToString(new Entry2 { Title = "t", PasswordLeaked = false });
            StringAssert.Contains("\"passwordLeaked\":false", json);
            Assert.IsFalse(PropertyNames(json).Contains("passwordLeakCount"));
        }

        [Test]
        public void EntryDto2InheritsStatusMembers()
        {
            var json = JsonConvert.ExportToString(new Entry2 { Title = "t", PasswordLeaked = true, PasswordLeakCount = 2 });
            CollectionAssert.Contains(PropertyNames(json), "passwordLeaked");
            CollectionAssert.Contains(PropertyNames(json), "passwordLeakCount");
        }

        [Test]
        public void JsonWithoutStatusMembersIsAccepted()
        {
            var entry = (LightEntry2)JsonConvert.Import(typeof(LightEntry2), "{\"title\":\"t\"}");
            Assert.IsNull(entry.PasswordLeaked);
            Assert.IsNull(entry.PasswordLeakCount);
        }
    }
}
