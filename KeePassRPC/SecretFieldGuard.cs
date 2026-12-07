using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using KeePass.Util.Spr;
using KeePassLib;
using KeePassLib.Collections;

namespace KeePassRPC
{
    /// <summary>
    /// Stops passkey private keys stored in entry strings (KPEX_PASSKEY_PRIVATE_KEY_PEM and
    /// similar) from being returned to RPC clients, directly or through placeholder templates
    /// and text transforms.
    ///
    /// Naming rule (V2-C6): every secret that Kee stores for a passkey is named
    /// KPEX_PASSKEY_PRIVATE_&lt;NAME&gt;. Any entry string whose name starts with KPEX_PASSKEY_PRIVATE
    /// (case-insensitive, no separator required) is treated as a secret by this class, including a
    /// name such as KPEX_PASSKEY_PRIVATEX.
    ///
    /// Every RPC path that returns an entry string or compiles a template must go through
    /// this class: ReadEntryString for plain reads, SafeCompile for placeholder templates and
    /// FilterRawValue for raw values returned without compiling. Search results are filtered
    /// with RemovePasskeyOnlyMatches.
    ///
    /// Known residual risk: a template can reach key material held by a different entry
    /// (for example {REF:P@I:uuid}) and transform it in a way that the output filter does not
    /// recognise (such as Base64 encoding of the key). The output filter still catches the
    /// plain key text, the PEM header and any 40-character fragment of the key body.
    ///
    /// Values are never logged, and exception messages never contain them.
    /// </summary>
    public static class SecretFieldGuard
    {
        /// <summary>Prefix of every secret entry string (V2-C6). Also the template marker, see PrivateKeyTemplateMarker.</summary>
        public const string PrivateKeyFieldPrefix = "KPEX_PASSKEY_PRIVATE";
        public const string PasskeyFieldPrefix = "KPEX_PASSKEY";

        private const string PrivateKeyTemplateMarker = "KPEX_PASSKEY_PRIVATE";
        private const string PrivateKeyMarker = "PRIVATE KEY";
        private const int KeyWindowLength = 40;

        private static readonly Regex WhitespaceRun = new Regex(@"\s+", RegexOptions.CultureInvariant);
        private static readonly Regex PemHeaderOrFooter = new Regex(@"-----[^-]*-----", RegexOptions.CultureInvariant);

        public static bool IsPrivateKeyFieldName(string name)
        {
            return name != null && name.StartsWith(PrivateKeyFieldPrefix, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Reads a named entry string (ValuePath) for returning to a client. Private key strings read as "".
        /// </summary>
        public static string ReadEntryString(PwEntry pwe, string name)
        {
            if (IsPrivateKeyFieldName(name))
                return "";
            return pwe.Strings.ReadSafe(name);
        }

        /// <summary>
        /// Compiles a placeholder template for an entry. Returns "" when the result would reveal a
        /// private key. When the entry holds a private key, the template is compiled against a
        /// copy of the entry without its key strings, so the key cannot be reached indirectly.
        /// </summary>
        public static string SafeCompile(PwEntry pwe, string template, PwDatabase db)
        {
            if (string.IsNullOrEmpty(template))
                return template;

            if (ContainsText(template, PrivateKeyTemplateMarker))
                return "";

            List<string> keyNames = PrivateKeyFieldNames(pwe);
            PwEntry source = pwe;
            if (keyNames.Count > 0)
            {
                source = pwe.CloneDeep();
                foreach (string keyName in keyNames)
                    source.Strings.Remove(keyName);
            }

            string result = SprEngine.Compile(template,
                new SprContext(source, db, SprCompileFlags.All & ~SprCompileFlags.Run, false, false));

            return IsBlockedOutput(pwe, result) ? "" : result;
        }

        /// <summary>
        /// Applies the output checks to a raw value that is returned without being compiled.
        /// Returns "" when the value would reveal a private key.
        /// </summary>
        public static string FilterRawValue(PwEntry pwe, string value)
        {
            if (string.IsNullOrEmpty(value))
                return value;

            if (ContainsText(value, PrivateKeyTemplateMarker))
                return "";

            return IsBlockedOutput(pwe, value) ? "" : value;
        }

        /// <summary>
        /// Removes entries from free-text search results when they match only because of a
        /// KPEX_PASSKEY* string. The entry is checked again without those strings, using the same
        /// search parameters. Entries without such strings are left untouched.
        /// </summary>
        public static void RemovePasskeyOnlyMatches(SearchParameters sp, PwObjectList<PwEntry> results)
        {
            if (sp == null || results == null)
                return;

            List<PwEntry> withPasskeyStrings = new List<PwEntry>();
            foreach (PwEntry pwe in results)
            {
                if (PasskeyFieldNames(pwe).Count > 0)
                    withPasskeyStrings.Add(pwe);
            }

            foreach (PwEntry pwe in withPasskeyStrings)
            {
                if (!MatchesWithoutPasskeyStrings(pwe, sp))
                    results.Remove(pwe);
            }
        }

        private static bool MatchesWithoutPasskeyStrings(PwEntry pwe, SearchParameters sp)
        {
            // The copy is never added to a database. It only lives in this temporary group.
            PwEntry copy = pwe.CloneDeep();
            foreach (string name in PasskeyFieldNames(copy))
                copy.Strings.Remove(name);

            PwGroup scratch = new PwGroup(true, true);
            scratch.AddEntry(copy, true);

            PwObjectList<PwEntry> matches = new PwObjectList<PwEntry>();
            scratch.SearchEntries(sp, matches);
            return matches.UCount > 0;
        }

        private static bool IsBlockedOutput(PwEntry pwe, string value)
        {
            if (string.IsNullOrEmpty(value))
                return false;

            // KeePass leaves unresolvable placeholders as literal text, so a template that names
            // the key field can come back verbatim. The field name is blocked too.
            string spaced = WhitespaceRun.Replace(value, " ");
            if (ContainsText(spaced, PrivateKeyMarker) || ContainsText(spaced, PrivateKeyTemplateMarker))
                return true;

            return ContainsKeyFragment(pwe, value);
        }

        private static bool ContainsKeyFragment(PwEntry pwe, string value)
        {
            List<string> keyNames = PrivateKeyFieldNames(pwe);
            if (keyNames.Count == 0)
                return false;

            string squashed = WhitespaceRun.Replace(value, "");
            foreach (string keyName in keyNames)
            {
                string body = KeyBody(pwe.Strings.ReadSafe(keyName));
                if (body.Length == 0)
                    continue;

                if (squashed.IndexOf(body, StringComparison.Ordinal) >= 0)
                    return true;

                if (body.Length >= KeyWindowLength)
                {
                    for (int start = 0; start + KeyWindowLength <= body.Length; start++)
                    {
                        string window = body.Substring(start, KeyWindowLength);
                        if (squashed.IndexOf(window, StringComparison.Ordinal) >= 0)
                            return true;
                    }
                }
            }

            return false;
        }

        // The base64 content of a PEM block, with the BEGIN/END lines and all whitespace removed.
        private static string KeyBody(string pem)
        {
            if (string.IsNullOrEmpty(pem))
                return "";

            string withoutHeaders = PemHeaderOrFooter.Replace(pem, "");
            return WhitespaceRun.Replace(withoutHeaders, "");
        }

        private static List<string> PrivateKeyFieldNames(PwEntry pwe)
        {
            return NamesStartingWith(pwe, PrivateKeyFieldPrefix);
        }

        private static List<string> PasskeyFieldNames(PwEntry pwe)
        {
            return NamesStartingWith(pwe, PasskeyFieldPrefix);
        }

        private static List<string> NamesStartingWith(PwEntry pwe, string prefix)
        {
            List<string> names = new List<string>();
            foreach (string name in pwe.Strings.GetKeys())
            {
                if (name != null && name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    names.Add(name);
            }
            return names;
        }

        private static bool ContainsText(string haystack, string needle)
        {
            return haystack.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
