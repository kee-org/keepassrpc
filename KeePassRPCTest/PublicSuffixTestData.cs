using System;
using System.Globalization;
using System.IO;
using DomainPublicSuffix;
using KeePassRPC;

namespace KeePassRPCTest
{
    /// <summary>
    /// Points the DomainPublicSuffix library at a small, test-owned suffix list so that the RP ID tests do not
    /// depend on the machine's PSL. The library reads its disk cache while its first line (a UTC expiry in ticks)
    /// is in the future, so the file is written with an expiry 30 days ahead and the download URL is never used.
    /// The library is process-wide static state, so <see cref="Restore"/> puts it back to the uninitialised state
    /// that the URL tests expect; they must not see this fixture list.
    /// </summary>
    public static class PublicSuffixTestData
    {
        public static void Install()
        {
            string path = Path.Combine(Path.GetTempPath(), "keepassrpc-test-public-suffix.txt");
            File.WriteAllLines(path, new[]
            {
                DateTime.UtcNow.AddDays(30).Ticks.ToString(CultureInfo.InvariantCulture),
                "// test fixture: ICANN section",
                "com",
                "de",
                "io",
                "uk",
                "co.uk",
                "// ===BEGIN PRIVATE DOMAINS===",
                "github.io"
            });

            TLDRulesCache.Reset();
            TLDRulesCache.Init(path, "https://invalid.invalid/public_suffix_list.dat");
            URLSummary.ClearCache();
        }

        public static void Restore()
        {
            TLDRulesCache.Reset();
            TLDRulesCache.Init(null, null);
            URLSummary.ClearCache();
        }
    }
}
