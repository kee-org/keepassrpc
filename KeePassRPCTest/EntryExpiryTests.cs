using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using Jayrock.Json;
using Jayrock.Json.Conversion;
using KeePassRPC.Models;
using KeePassRPC.Models.DataExchange.V2;
using KeePassRPC.Models.Shared;
using NUnit.Framework;

namespace KeePassRPCTest
{
    [TestFixture]
    public class EntryExpiryTests
    {
        private static readonly DateTime SampleUtc = new DateTime(2026, 12, 31, 23, 59, 58, DateTimeKind.Utc);
        private const string SampleIso = "2026-12-31T23:59:58Z";

        [Test]
        public void NoExpiryGivesNull()
        {
            Assert.IsNull(EntryExpiry.ToDtoValue(false, SampleUtc));
        }

        [Test]
        public void NoExpiryIgnoresTheStoredTime()
        {
            // KeePass keeps an (irrelevant) ExpiryTime even when Expires is false
            Assert.IsNull(EntryExpiry.ToDtoValue(false, default(DateTime)));
        }

        [Test]
        public void UtcTimeIsFormattedAsIs()
        {
            Assert.AreEqual(SampleIso, EntryExpiry.ToDtoValue(true, SampleUtc));
        }

        [Test]
        public void LocalTimeIsConvertedToUtc()
        {
            Assert.AreEqual(SampleIso, EntryExpiry.ToDtoValue(true, SampleUtc.ToLocalTime()));
        }

        [Test]
        public void UnspecifiedKindIsTreatedAsLocal()
        {
            var unspecified = DateTime.SpecifyKind(SampleUtc.ToLocalTime(), DateTimeKind.Unspecified);
            Assert.AreEqual(SampleIso, EntryExpiry.ToDtoValue(true, unspecified));
        }

        [Test]
        public void ResultIsParseableAsUtcRoundTrip()
        {
            var value = EntryExpiry.ToDtoValue(true, SampleUtc);
            var parsed = DateTime.Parse(value, CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
            Assert.AreEqual(SampleUtc, parsed);
        }

        [Test]
        public void FormatIgnoresCurrentCulture()
        {
            CultureInfo original = Thread.CurrentThread.CurrentCulture;
            CultureInfo odd;
            try
            {
                odd = new CultureInfo("th-TH"); // Buddhist calendar: year would differ if the culture leaked in
            }
            catch (ArgumentException)
            {
                Assert.Ignore("th-TH culture not available on this runtime");
                return;
            }

            try
            {
                Thread.CurrentThread.CurrentCulture = odd;
                Assert.AreEqual(SampleIso, EntryExpiry.ToDtoValue(true, SampleUtc));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = original;
            }
        }
    }

    /// <summary>
    /// Checks that adding ExpiryTime to the v2 DTOs is additive: nothing that was sent before changes,
    /// and JSON that does not contain the new property is still accepted.
    /// </summary>
    [TestFixture]
    public class EntryExpiryDtoCompatibilityTests
    {
        private static string[] PropertyNames(string json)
        {
            var obj = (JsonObject)JsonConvert.Import(typeof(JsonObject), json);
            var names = new System.Collections.Generic.List<string>();
            foreach (string name in obj.Names)
                names.Add(name);
            return names.ToArray();
        }

        [Test]
        public void LightEntryExportsExpiryTime()
        {
            var json = JsonConvert.ExportToString(new LightEntry2 { Title = "t", ExpiryTime = "2026-12-31T23:59:58Z" });
            StringAssert.Contains("\"expiryTime\":\"2026-12-31T23:59:58Z\"", json);
        }

        [Test]
        public void EntryExportsExpiryTime()
        {
            var json = JsonConvert.ExportToString(new Entry2 { Title = "t", ExpiryTime = "2026-12-31T23:59:58Z" });
            StringAssert.Contains("\"expiryTime\":\"2026-12-31T23:59:58Z\"", json);
        }

        private static LightEntry2 PopulatedLightEntry(string expiryTime)
        {
            return new LightEntry2
            {
                Urls = new[] { "https://a.test" },
                Title = "t",
                UniqueID = "AB",
                UsernameValue = "u",
                UsernameName = "n",
                Icon = new Icon(),
                AuthenticationMethods = new[] { "password" },
                ExpiryTime = expiryTime
            };
        }

        private static Entry2 PopulatedEntry(string expiryTime)
        {
            return new Entry2
            {
                Urls = new[] { "https://a.test" },
                Title = "t",
                UniqueID = "AB",
                UsernameValue = "u",
                UsernameName = "n",
                Icon = new Icon(),
                AuthenticationMethods = new[] { "password" },
                Realm = "r",
                Fields = new ResolvedField[0],
                Behaviour = EntryAutomationBehaviour.AlwaysAutoFill,
                Parent = new Group2(),
                Db = new Database2(),
                MatcherConfigs = new EntryMatcherConfig[0],
                ExpiryTime = expiryTime
            };
        }

        private static readonly string[] LightEntryNamesBeforeExpiry =
        {
            "urls", "title", "uniqueID", "usernameValue", "usernameName", "icon", "authenticationMethods"
        };

        private static readonly string[] EntryNamesBeforeExpiry =
        {
            "urls", "title", "uniqueID", "usernameValue", "usernameName", "icon", "authenticationMethods",
            "realm", "fields", "behaviour", "matchAccuracy", "parent", "db", "matcherConfigs"
        };

        [Test]
        public void NonExpiringEntryOmitsExpiryTime()
        {
            // Jayrock omits null members, so a non-expiring entry produces exactly the same JSON as before this feature
            var json = JsonConvert.ExportToString(new LightEntry2 { Title = "t" });
            Assert.AreEqual("{\"title\":\"t\"}", json);
        }

        [Test]
        public void ExpiringLightEntryAddsOnlyExpiryTime()
        {
            var without = PropertyNames(JsonConvert.ExportToString(PopulatedLightEntry(null)));
            var with = PropertyNames(JsonConvert.ExportToString(PopulatedLightEntry("2026-12-31T23:59:58Z")));
            CollectionAssert.AreEquivalent(LightEntryNamesBeforeExpiry, without);
            CollectionAssert.AreEquivalent(LightEntryNamesBeforeExpiry.Concat(new[] { "expiryTime" }), with);
        }

        [Test]
        public void ExpiringEntryAddsOnlyExpiryTime()
        {
            var without = PropertyNames(JsonConvert.ExportToString(PopulatedEntry(null)));
            var with = PropertyNames(JsonConvert.ExportToString(PopulatedEntry("2026-12-31T23:59:58Z")));
            CollectionAssert.AreEquivalent(EntryNamesBeforeExpiry, without);
            CollectionAssert.AreEquivalent(EntryNamesBeforeExpiry.Concat(new[] { "expiryTime" }), with);
        }

        [Test]
        public void JsonWithoutExpiryTimeIsAccepted()
        {
            const string oldJson = "{\"urls\":[\"https://a.test\"],\"title\":\"t\",\"uniqueID\":\"AB\",\"usernameValue\":\"u\"," +
                                   "\"usernameName\":\"n\",\"authenticationMethods\":[\"password\"],\"realm\":\"r\",\"matchAccuracy\":3}";
            var entry = (Entry2)JsonConvert.Import(typeof(Entry2), oldJson);
            Assert.AreEqual("t", entry.Title);
            Assert.AreEqual("r", entry.Realm);
            Assert.AreEqual(3, entry.MatchAccuracy);
            Assert.IsNull(entry.ExpiryTime);

            var light = (LightEntry2)JsonConvert.Import(typeof(LightEntry2), oldJson);
            Assert.AreEqual("AB", light.UniqueID);
            Assert.IsNull(light.ExpiryTime);
        }

        [Test]
        public void ExpiryTimeRoundTrips()
        {
            var json = JsonConvert.ExportToString(new Entry2 { Title = "t", ExpiryTime = "2026-12-31T23:59:58Z" });
            var entry = (Entry2)JsonConvert.Import(typeof(Entry2), json);
            Assert.AreEqual("2026-12-31T23:59:58Z", entry.ExpiryTime);
        }
    }
}
