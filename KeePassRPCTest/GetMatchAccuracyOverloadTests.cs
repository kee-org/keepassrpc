using System.Linq;
using KeePassLib;
using KeePassLib.Security;
using KeePassRPC;
using KeePassRPC.Models.DataExchange;
using KeePassRPC.Models.Persistent;
using KeePassRPC.Models.Shared;
using NUnit.Framework;

namespace KeePassRPCTest
{
    [TestFixture]
    public class GetMatchAccuracyOverloadTests
    {
        [OneTimeSetUp]
        public void InstallSuffixList()
        {
            PublicSuffixTestData.Install();
        }

        [OneTimeTearDown]
        public void RestoreSuffixList()
        {
            PublicSuffixTestData.Restore();
        }

        // entryMam is stored in the entry's config; overrideDomain (may be null) is a database-level override.
        [TestCase(MatchAccuracyMethod.Domain, MatchAccuracyMethod.Domain, null, MatchAccuracyMethod.Exact, "https://shop.example.com/", MatchAccuracyMethod.Domain)]
        [TestCase(MatchAccuracyMethod.Hostname, MatchAccuracyMethod.Domain, null, MatchAccuracyMethod.Exact, "https://shop.example.com/", MatchAccuracyMethod.Hostname)]
        [TestCase(MatchAccuracyMethod.Exact, MatchAccuracyMethod.Hostname, null, MatchAccuracyMethod.Exact, "https://www.example.com/", MatchAccuracyMethod.Exact)]
        [TestCase(MatchAccuracyMethod.Domain, MatchAccuracyMethod.Hostname, "example.com", MatchAccuracyMethod.Exact, "https://shop.example.com/", MatchAccuracyMethod.Exact)]
        [TestCase(MatchAccuracyMethod.Hostname, MatchAccuracyMethod.Domain, "example.com", MatchAccuracyMethod.Exact, "https://shop.example.com/", MatchAccuracyMethod.Exact)]
        [TestCase(MatchAccuracyMethod.Domain, MatchAccuracyMethod.Domain, "other.com", MatchAccuracyMethod.Exact, "https://shop.example.com/", MatchAccuracyMethod.Domain)]
        [TestCase(MatchAccuracyMethod.Domain, MatchAccuracyMethod.Domain, "0.1", MatchAccuracyMethod.Exact, "http://192.168.0.1/", MatchAccuracyMethod.Domain)]
        [TestCase(MatchAccuracyMethod.Domain, MatchAccuracyMethod.Domain, "0.1", MatchAccuracyMethod.Exact, "http://10.1.0.1/", MatchAccuracyMethod.Domain)]
        public void ConfigOverloadGivesSameResultAsReadingTheEntry(
            MatchAccuracyMethod entryMam,
            MatchAccuracyMethod defaultMam,
            string overrideDomain,
            MatchAccuracyMethod overrideMethod,
            string pageUrl,
            MatchAccuracyMethod expected)
        {
            var pwe = EntryWithUrl(entryMam);
            var dbConf = DatabaseWith(defaultMam, overrideDomain, overrideMethod);
            var urlSummary = URLSummary.FromURL(pageUrl);
            var conf = pwe.GetKPRPCConfigNormalised(dbConf.DefaultMatchAccuracy);

            Assert.AreEqual(expected, pwe.GetMatchAccuracyMethod(urlSummary, dbConf));
            Assert.AreEqual(expected, pwe.GetMatchAccuracyMethod(conf, urlSummary, dbConf));
        }

        [Test]
        public void ConfigOverloadUsesTheConfigItIsGiven()
        {
            // Proves the overload does not read the entry again: a changed copy of the config changes the result
            var pwe = EntryWithUrl(MatchAccuracyMethod.Domain);
            var dbConf = DatabaseWith(MatchAccuracyMethod.Domain, null, MatchAccuracyMethod.Exact);
            var urlSummary = URLSummary.FromURL("https://shop.example.com/");
            var conf = pwe.GetKPRPCConfigNormalised(dbConf.DefaultMatchAccuracy);
            conf.MatcherConfigs.First(mc => mc.MatcherType == EntryMatcherType.Url).UrlMatchMethod = MatchAccuracyMethod.Exact;

            Assert.AreEqual(MatchAccuracyMethod.Exact, pwe.GetMatchAccuracyMethod(conf, urlSummary, dbConf));
            Assert.AreEqual(MatchAccuracyMethod.Domain, pwe.GetMatchAccuracyMethod(urlSummary, dbConf));
        }

        private static PwEntry EntryWithUrl(MatchAccuracyMethod entryMam)
        {
            var pwe = new PwEntry(true, true);
            pwe.Strings.Set("URL", new ProtectedString(false, "https://www.example.com/"));
            pwe.SetKPRPCConfig(pwe.GetKPRPCConfigNormalised(entryMam));
            return pwe;
        }

        private static DatabaseConfig DatabaseWith(MatchAccuracyMethod defaultMam, string overrideDomain, MatchAccuracyMethod overrideMethod)
        {
            var dbConf = new DatabaseConfig() { DefaultMatchAccuracy = defaultMam };
            if (overrideDomain != null)
                dbConf.MatchedURLAccuracyOverrides.Add(overrideDomain, overrideMethod);
            return dbConf;
        }
    }
}
