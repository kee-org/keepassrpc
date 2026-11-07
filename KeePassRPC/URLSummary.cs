using System.Collections.Generic;
using System.Text.RegularExpressions;
using DomainPublicSuffix;

namespace KeePassRPC
{
    // Instances are immutable and may be shared between callers (see FromURL).
    public class URLSummary
    {
        public readonly string HostnameAndPort;
        public readonly string HostnameOnly;
        public readonly string Port;
        public readonly DomainName Domain;

        // Parsing a URL needs a public suffix lookup and a search parses every entry URL against every searched
        // URL, so results are cached. The cache is only valid for the public suffix list that was loaded when the
        // result was computed, so ClearCache must be called after every TLDRulesCache.Init or Reset.
        private const int MaxCacheEntries = 8192;
        private static readonly object cacheLock = new object();
        private static readonly Dictionary<string, URLSummary> cache = new Dictionary<string, URLSummary>();
        private static int cacheGeneration;

        private URLSummary(string hostnameAndPort, string hostnameOnly, string port, DomainName domain)
        {
            HostnameAndPort = hostnameAndPort;
            HostnameOnly = hostnameOnly;
            Port = port;
            Domain = domain;
        }

        public static URLSummary FromURL(string URL)
        {
            // null is never cached; Parse throws for it exactly as it always has
            if (URL == null)
                return Parse(URL);

            int generation;
            lock (cacheLock)
            {
                URLSummary cached;
                if (cache.TryGetValue(URL, out cached))
                    return cached;
                generation = cacheGeneration;
            }

            // Parsing happens outside the lock. Two threads may parse the same URL; both results are equal.
            URLSummary summary = Parse(URL);

            lock (cacheLock)
            {
                // If the suffix list changed while we were parsing, this result may belong to the old one
                if (generation != cacheGeneration)
                    return summary;
                if (cache.Count >= MaxCacheEntries)
                    cache.Clear();
                cache[URL] = summary;
            }
            return summary;
        }

        /// <summary>
        /// Forgets every cached result. Call after TLDRulesCache.Init or Reset, because cached Domain values depend on
        /// the public suffix list that was loaded when they were computed. This does not reset the library's own
        /// per-domain cache (DomainCache), which has no clear method: a name it has already resolved keeps its rule
        /// for the life of the process. The list is loaded once at plugin start, so this only matters for tests.
        /// </summary>
        internal static void ClearCache()
        {
            lock (cacheLock)
            {
                cache.Clear();
                cacheGeneration++;
            }
        }

        /// <summary>Number of results currently cached (for tests).</summary>
        internal static int CacheCount
        {
            get
            {
                lock (cacheLock)
                {
                    return cache.Count;
                }
            }
        }

        private static URLSummary Parse(string URL)
        {
            if (URL.StartsWith("data:"))
            {
                return new URLSummary("", "", "", null);
            }

            bool isFile = false;
            int protocolIndex = URL.IndexOf("://");
            string hostAndPort = "";
            if (URL.StartsWith("file://"))
            {
                isFile = true;
                // the "host and port" of a file is the actual file name
                // (i.e. everything except the query string)
                int qsIndex = URL.IndexOf("?");
                if (qsIndex > -1)
                    hostAndPort = URL.Substring(7, qsIndex - 7);
                else if (URL.Length > 7)
                    hostAndPort = URL.Substring(7);
            }
            else if (protocolIndex > -1)
            {
                string URLExcludingProt = URL.Substring(protocolIndex + 3);
                int pathStart = URLExcludingProt.IndexOf("/", 0);

                if (pathStart > -1 && URLExcludingProt.Length > pathStart)
                {
                    hostAndPort = URL.Substring(protocolIndex + 3, pathStart);
                }
                else if (pathStart == -1) // it's already just a hostname and optional port
                {
                    hostAndPort = URLExcludingProt;
                }
            }
            else
            {
                // we haven't received a protocol

                string URLExcludingProt = URL;
                int pathStart = URLExcludingProt.IndexOf("/", 0);

                if (pathStart > -1 && URLExcludingProt.Length > pathStart)
                {
                    hostAndPort = URL.Substring(0, pathStart);
                }
                else if (pathStart == -1) // it's already just a hostname and optional port
                {
                    hostAndPort = URLExcludingProt;
                }
            }
            string hostnameOnly = hostAndPort;
            int portIndex = -1;
            DomainName domain = null;

            if (!isFile)
            {
                int ipv6Bracket = hostAndPort.LastIndexOf("]");
                if (ipv6Bracket == hostAndPort.Length - 1 && ipv6Bracket > 0)
                    portIndex = -1;
                else
                    portIndex = hostAndPort.LastIndexOf(":");
                
                // Protect against common malformed URL (Windows file path without file protocol)
                if (portIndex <= 1)
                    portIndex = -1;

                hostnameOnly = hostAndPort.Substring(0, portIndex > 0 ? portIndex : hostAndPort.Length);
                // IP addresses have no registrable domain. The suffix library would otherwise treat the last two
                // labels as one (192.168.0.1 and 10.1.0.1 would both become "0.1"), so they never get a Domain.
                if (!IsIpAddressHost(hostnameOnly))
                {
                    DomainName.TryParse(hostnameOnly, out domain);
                    if (domain == null || domain.RegistrableDomain == null) domain = null;
                }
            }
            return new URLSummary(hostAndPort,
                hostnameOnly,
                portIndex > 0 && portIndex+1 < hostAndPort.Length ? hostAndPort.Substring(portIndex+1) : "", 
                domain);
        }

        // Bracketed IPv6 (which may embed an IPv4 address, e.g. [::ffff:192.168.0.1]) or dotted-quad IPv4
        private static bool IsIpAddressHost(string hostnameOnly)
        {
            if (hostnameOnly.StartsWith("[") && hostnameOnly.EndsWith("]"))
                return true;
            // \z not $, which would also match before a trailing newline
            return Regex.IsMatch(hostnameOnly, @"^[0-9]{1,3}(\.[0-9]{1,3}){3}\z");
        }
    }
}
