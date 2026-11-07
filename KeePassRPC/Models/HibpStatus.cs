using System;
using System.Globalization;
using System.Text.RegularExpressions;
using KeePassLib;

namespace KeePassRPC.Models
{
    /// <summary>
    /// Interprets the password status that the third-party KeePass plugin "HIBP Offline Check"
    /// (github.com/mihaifm/HIBPOfflineCheck) stores in a custom string field on each entry.
    /// KeePassRPC never checks passwords itself. This class only reads the text the plugin wrote.
    /// Nothing here writes to an entry or changes its modification time.
    /// </summary>
    public static class HibpStatus
    {
        /// <summary>Custom configuration key holding the field name the plugin writes its status to.</summary>
        public const string ColumnNameConfigKey = "HIBPOfflineCheck.ColumnName";

        /// <summary>Custom configuration key holding the status text used for a pwned password.</summary>
        public const string InsecureTextConfigKey = "HIBPOfflineCheck.InsecureText";

        /// <summary>Custom configuration key holding the status text used for a secure password.</summary>
        public const string SecureTextConfigKey = "HIBPOfflineCheck.SecureText";

        /// <summary>The plugin's default status field name ("Column name" setting).</summary>
        public const string DefaultColumnName = "Have I been pwned?";

        /// <summary>The plugin's default status text for a pwned password ("InsecureText" setting).</summary>
        public const string DefaultPwnedText = "Pwned";

        /// <summary>The plugin's default status text for a secure password ("SecureText" setting).</summary>
        public const string DefaultSecureText = "Secure";

        // With the plugin's BreachCountDetails option on (the default), a pwned status is followed by
        // " (password count: N)" where N is the number of breaches the password appeared in.
        private static readonly Regex BreachCountSuffix = new Regex(
            @"^\(\s*password count:\s*([0-9]+)\s*\)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>
        /// Interprets a status field value.
        /// </summary>
        /// <param name="value">The raw value of the status field (null or empty when the entry has no status).</param>
        /// <param name="pwnedText">The configured pwned text, or null/empty for the plugin default.</param>
        /// <param name="secureText">The configured secure text, or null/empty for the plugin default.</param>
        /// <param name="leaked">True when the status says pwned, false when it says secure, null when there is no
        /// status or it is not one the plugin writes (for example "Excluded" or an error message).</param>
        /// <param name="count">The breach count when the status is pwned and carries a count that fits in an int;
        /// otherwise null.</param>
        public static void Parse(string value, string pwnedText, string secureText, out bool? leaked, out int? count)
        {
            leaked = null;
            count = null;

            if (string.IsNullOrWhiteSpace(value))
                return;

            string text = value.Trim();
            string pwned = string.IsNullOrWhiteSpace(pwnedText) ? DefaultPwnedText : pwnedText.Trim();
            string secure = string.IsNullOrWhiteSpace(secureText) ? DefaultSecureText : secureText.Trim();

            if (string.Equals(text, secure, StringComparison.OrdinalIgnoreCase))
            {
                leaked = false;
                return;
            }

            if (!text.StartsWith(pwned, StringComparison.OrdinalIgnoreCase))
                return;

            // The pwned text must be followed by nothing or by a parenthesised suffix, so that
            // a value such as "Pwnedxyz" is not mistaken for a pwned status.
            string suffix = text.Substring(pwned.Length).Trim();
            if (suffix.Length > 0 && suffix[0] != '(')
                return;

            leaked = true;
            if (suffix.Length == 0)
                return;

            Match match = BreachCountSuffix.Match(suffix);
            int parsed;
            if (match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.None,
                CultureInfo.InvariantCulture, out parsed))
            {
                count = parsed;
            }
        }

        /// <summary>
        /// Reads an entry's status field and interprets it. Read-only: the entry is not modified.
        /// </summary>
        /// <param name="pwe">The entry to read.</param>
        /// <param name="columnName">The status field name, or null/empty for the plugin default.</param>
        /// <param name="pwnedText">The configured pwned text, or null/empty for the plugin default.</param>
        /// <param name="secureText">The configured secure text, or null/empty for the plugin default.</param>
        /// <param name="leaked">See Parse.</param>
        /// <param name="count">See Parse.</param>
        public static void ReadEntry(PwEntry pwe, string columnName, string pwnedText, string secureText,
            out bool? leaked, out int? count)
        {
            string fieldName = string.IsNullOrWhiteSpace(columnName) ? DefaultColumnName : columnName;
            Parse(pwe.Strings.ReadSafe(fieldName), pwnedText, secureText, out leaked, out count);
        }
    }
}
