using KeePassLib;
using KeePassLib.Security;
using KeePassRPC;
using KeePassRPC.Models.DataExchange;
using KeePassRPC.Models.Persistent;
using NUnit.Framework;

namespace KeePassRPCTest
{
    /// <summary>
    /// IP address hosts have no registrable domain. The public suffix library would otherwise treat the last
    /// two octets as a domain (192.168.0.1 and 10.1.0.1 both become "0.1"), so Domain matching must never
    /// relate two different IP addresses. The suffix list is the test fixture so these tests run offline.
    /// </summary>
    [TestFixture]
    public class IpAddressDomainTests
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

        [TestCase("http://192.168.0.1/", "192.168.0.1", "", "192.168.0.1", null)]
        [TestCase("http://192.168.0.1:8080/path", "192.168.0.1:8080", "8080", "192.168.0.1", null)]
        [TestCase("https://10.0.0.1", "10.0.0.1", "", "10.0.0.1", null)]
        [TestCase("https://10.0.0.1:443/a?b=c", "10.0.0.1:443", "443", "10.0.0.1", null)]
        [TestCase("http://[::1]/", "[::1]", "", "[::1]", null)]
        [TestCase("http://[::1]:8080/", "[::1]:8080", "8080", "[::1]", null)]
        [TestCase("http://[2001:db8::1]:8080/", "[2001:db8::1]:8080", "8080", "[2001:db8::1]", null)]
        [TestCase("https://[2001:db8::1]", "[2001:db8::1]", "", "[2001:db8::1]", null)]
        [TestCase("http://[::ffff:192.168.0.1]/", "[::ffff:192.168.0.1]", "", "[::ffff:192.168.0.1]", null)]
        [TestCase("http://localhost:8080/", "localhost:8080", "8080", "localhost", null)]
        [TestCase("http://intranet/", "intranet", "", "intranet", null)]
        [TestCase("http://router:8080/", "router:8080", "8080", "router", null)]
        [TestCase("https://www.example.com/path", "www.example.com", "", "www.example.com", "example.com")]
        [TestCase("https://www.example.com:8443/", "www.example.com:8443", "8443", "www.example.com", "example.com")]
        [TestCase("https://a.b.example.co.uk/", "a.b.example.co.uk", "", "a.b.example.co.uk", "example.co.uk")]
        public void HostParts(string url, string hostnameAndPort, string port, string hostnameOnly, string registrable)
        {
            var summary = URLSummary.FromURL(url);
            Assert.AreEqual(hostnameAndPort, summary.HostnameAndPort);
            Assert.AreEqual(port, summary.Port);
            Assert.AreEqual(hostnameOnly, summary.HostnameOnly);
            if (registrable == null)
                Assert.IsNull(summary.Domain, "A host without a registrable domain must have no Domain");
            else
            {
                Assert.IsNotNull(summary.Domain);
                Assert.AreEqual(registrable, summary.Domain.RegistrableDomain);
            }
        }

        // $ matches before a trailing newline; a host with one is not an IP address
        [TestCase("192.168.0.1", true)]
        [TestCase("10.0.0.255", true)]
        [TestCase("[::1]", true)]
        [TestCase("192.168.0.1\n", false)]
        [TestCase("192.168.0.1\r\n", false)]
        [TestCase("1.2.3", false)]
        [TestCase("1.2.3.4.5", false)]
        [TestCase("example.com", false)]
        public void IsIpAddressHost(string host, bool expected)
        {
            System.Reflection.MethodInfo m = typeof(URLSummary).GetMethod("IsIpAddressHost",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(m, "IsIpAddressHost not found");
            Assert.AreEqual(expected, (bool)m.Invoke(null, new object[] { host }));
        }

        // Domain mode is the default. Each row is: entry URL, page URL, expected accuracy.
        [TestCase("http://192.168.0.1/", "http://10.1.0.1/", ExpectedResult = MatchAccuracyEnum.None)]
        [TestCase("http://192.168.0.1/", "http://192.168.1.1/", ExpectedResult = MatchAccuracyEnum.None)]
        [TestCase("http://192.168.0.1/", "http://10.0.0.1/", ExpectedResult = MatchAccuracyEnum.None)]
        [TestCase("http://192.168.0.1/", "http://192.168.0.1/", ExpectedResult = MatchAccuracyEnum.Best)]
        [TestCase("http://192.168.0.1/login", "http://192.168.0.1/", ExpectedResult = MatchAccuracyEnum.HostnameAndPort)]
        [TestCase("http://192.168.0.1:8080/", "http://192.168.0.1:9090/", ExpectedResult = MatchAccuracyEnum.HostnameExcludingPort)]
        [TestCase("http://192.168.0.1:8080/", "http://10.1.0.1:8080/", ExpectedResult = MatchAccuracyEnum.None)]
        [TestCase("http://192.168.0.1/", "http://192.168.0.1:8080/", ExpectedResult = MatchAccuracyEnum.HostnameExcludingPort)]
        [TestCase("http://[2001:db8::1]/", "http://[2001:db8::2]/", ExpectedResult = MatchAccuracyEnum.None)]
        [TestCase("http://[::ffff:192.168.0.1]/", "http://[::ffff:10.1.0.1]/", ExpectedResult = MatchAccuracyEnum.None)]
        [TestCase("http://[::ffff:192.168.0.1]/", "http://[::ffff:192.168.0.1]/", ExpectedResult = MatchAccuracyEnum.Best)]
        [TestCase("http://[2001:db8::1]/", "http://[2001:db8::1]/", ExpectedResult = MatchAccuracyEnum.Best)]
        [TestCase("https://www.example.com/", "https://shop.example.com/", ExpectedResult = MatchAccuracyEnum.Domain)]
        [TestCase("https://www.example.com/", "https://www.example.org/", ExpectedResult = MatchAccuracyEnum.None)]
        public MatchAccuracyEnum DomainModeMatchAccuracy(string entryUrl, string pageUrl)
        {
            return Accuracy(entryUrl, pageUrl, MatchAccuracyMethod.Domain);
        }

        [TestCase("http://192.168.0.1/", "http://10.1.0.1/", ExpectedResult = MatchAccuracyEnum.None)]
        [TestCase("http://192.168.0.1/", "http://192.168.0.1/", ExpectedResult = MatchAccuracyEnum.Best)]
        public MatchAccuracyEnum HostnameModeMatchAccuracy(string entryUrl, string pageUrl)
        {
            return Accuracy(entryUrl, pageUrl, MatchAccuracyMethod.Hostname);
        }

        private static MatchAccuracyEnum Accuracy(string entryUrl, string pageUrl, MatchAccuracyMethod defaultMam)
        {
            // Same steps as FindLogins: resolve the method for the page URL, then score the entry against it.
            var pwe = new PwEntry(true, true);
            pwe.Strings.Set("URL", new ProtectedString(false, entryUrl));
            var dbConf = new DatabaseConfig() { DefaultMatchAccuracy = defaultMam };
            var conf = pwe.GetKPRPCConfigNormalised(dbConf.DefaultMatchAccuracy);
            var urlSummary = URLSummary.FromURL(pageUrl);
            var mam = pwe.GetMatchAccuracyMethod(urlSummary, dbConf);
            return (MatchAccuracyEnum)KeePassRPCService.BestMatchAccuracyForAnyURL(pwe, conf, pageUrl, urlSummary, mam);
        }
    }
}
