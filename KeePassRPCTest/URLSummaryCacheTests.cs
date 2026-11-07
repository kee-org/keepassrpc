using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Threading;
using KeePassRPC;
using NUnit.Framework;

namespace KeePassRPCTest
{
    [TestFixture]
    public class URLSummaryCacheTests
    {
        private const int CacheLimit = 8192;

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

        [SetUp]
        public void EmptyCache()
        {
            URLSummary.ClearCache();
        }

        [Test]
        public void RepeatedCallsReturnTheSameCachedInstance()
        {
            var first = URLSummary.FromURL("https://www.example.com/a");
            var second = URLSummary.FromURL("https://www.example.com/a");
            Assert.AreSame(first, second);
            Assert.AreEqual(1, URLSummary.CacheCount);
        }

        [Test]
        public void CachedValuesEqualAFreshParse()
        {
            var cached = URLSummary.FromURL("https://a.b.example.co.uk:8443/path");
            URLSummary.ClearCache();
            var fresh = URLSummary.FromURL("https://a.b.example.co.uk:8443/path");

            Assert.AreNotSame(cached, fresh);
            AssertSameSummary(cached, fresh);
            Assert.AreEqual("example.co.uk", fresh.Domain.RegistrableDomain);
        }

        [Test]
        public void NullIsNotCachedAndStillThrows()
        {
            Assert.Throws<NullReferenceException>(() => URLSummary.FromURL(null));
            Assert.AreEqual(0, URLSummary.CacheCount);
        }

        [Test]
        public void ClearCacheForgetsResults()
        {
            var before = URLSummary.FromURL("https://www.example.com/");
            Assert.AreEqual(1, URLSummary.CacheCount);

            URLSummary.ClearCache();
            Assert.AreEqual(0, URLSummary.CacheCount);

            var after = URLSummary.FromURL("https://www.example.com/");
            Assert.AreNotSame(before, after);
            AssertSameSummary(before, after);
        }

        [Test]
        public void CacheEvictsEverythingWhenFullAndKeepsWorking()
        {
            URLSummary firstBefore = null;
            for (int i = 0; i < CacheLimit; i++)
            {
                var summary = URLSummary.FromURL("https://host" + i.ToString(CultureInfo.InvariantCulture) + ".example.com/");
                if (i == 0) firstBefore = summary;
            }
            Assert.AreEqual(CacheLimit, URLSummary.CacheCount);
            Assert.AreSame(firstBefore, URLSummary.FromURL("https://host0.example.com/"));

            // One more distinct URL on a full cache clears it, then stores only the new result
            URLSummary.FromURL("https://overflow.example.com/");
            Assert.AreEqual(1, URLSummary.CacheCount);

            var reparsed = URLSummary.FromURL("https://host0.example.com/");
            Assert.AreNotSame(firstBefore, reparsed);
            AssertSameSummary(firstBefore, reparsed);
        }

        [Test]
        public void ConcurrentCallsGetEqualResults()
        {
            var urls = new string[60];
            for (int i = 0; i < urls.Length; i++)
                urls[i] = "https://host" + i.ToString(CultureInfo.InvariantCulture) + ".example.com:8443/path?q=" + i.ToString(CultureInfo.InvariantCulture);
            urls[0] = "http://192.168.0.1:8080/";
            urls[1] = "https://www.example.co.uk/";
            urls[2] = "https://localhost/";

            var expected = new URLSummary[urls.Length];
            for (int j = 0; j < urls.Length; j++)
                expected[j] = URLSummary.FromURL(urls[j]);

            var problems = new ConcurrentBag<string>();
            var threads = new Thread[8];
            for (int t = 0; t < threads.Length; t++)
            {
                threads[t] = new Thread(() =>
                {
                    try
                    {
                        for (int iteration = 0; iteration < 300; iteration++)
                        {
                            for (int j = 0; j < urls.Length; j++)
                            {
                                var summary = URLSummary.FromURL(urls[j]);
                                if (!SameSummary(expected[j], summary))
                                    problems.Add(urls[j]);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        problems.Add("exception: " + ex.Message);
                    }
                });
            }

            // A clearing thread makes sure reads racing with ClearCache still return equal results
            var clearer = new Thread(() =>
            {
                for (int i = 0; i < 200; i++)
                    URLSummary.ClearCache();
            });

            foreach (var thread in threads)
                thread.Start();
            clearer.Start();
            foreach (var thread in threads)
                thread.Join();
            clearer.Join();

            Assert.AreEqual(0, problems.Count, string.Join(", ", problems.ToArray()));
            Assert.LessOrEqual(URLSummary.CacheCount, CacheLimit);
        }

        private static void AssertSameSummary(URLSummary expected, URLSummary actual)
        {
            Assert.AreEqual(expected.HostnameAndPort, actual.HostnameAndPort);
            Assert.AreEqual(expected.HostnameOnly, actual.HostnameOnly);
            Assert.AreEqual(expected.Port, actual.Port);
            if (expected.Domain == null)
                Assert.IsNull(actual.Domain);
            else
                Assert.AreEqual(expected.Domain.RegistrableDomain, actual.Domain.RegistrableDomain);
        }

        private static bool SameSummary(URLSummary expected, URLSummary actual)
        {
            if (expected.HostnameAndPort != actual.HostnameAndPort || expected.HostnameOnly != actual.HostnameOnly ||
                expected.Port != actual.Port)
                return false;
            if (expected.Domain == null || actual.Domain == null)
                return expected.Domain == actual.Domain;
            return expected.Domain.RegistrableDomain == actual.Domain.RegistrableDomain;
        }
    }
}
