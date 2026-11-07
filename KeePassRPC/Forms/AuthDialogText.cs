using System;
using System.Globalization;
using System.Text;

namespace KeePassRPC.Forms
{
    /// <summary>
    /// Builds the text that the pairing dialog (AuthForm) shows. Everything the connecting client supplies (its
    /// name and description) is attacker-controlled, so it is cleaned and escaped here. Kept free of any
    /// WinForms types so that it can be unit tested without a display.
    /// </summary>
    internal static class AuthDialogText
    {
        internal const int MaxNameLength = 64;
        internal const int MaxDescriptionLength = 256;

        internal const string InvalidNamePlaceholder = "Client with an invalid name (CAUTION!!!)";
        internal const string NoDescriptionPlaceholder = "Client has supplied no description (CAUTION!!!)";

        /// <summary>
        /// Letters, digits, spaces and hyphens only (so no control characters and nothing RTF could act on),
        /// at most MaxNameLength characters. Null is treated as an empty name.
        /// </summary>
        internal static string SanitiseClientName(string name)
        {
            if (name == null) return "";

            StringBuilder sb = new StringBuilder();
            foreach (char c in name)
            {
                if (char.IsLetter(c) || char.IsDigit(c) || c == ' ' || c == '-')
                    sb.Append(c);
            }
            return Limit(sb.ToString(), MaxNameLength);
        }

        /// <summary>
        /// Removes control characters (including line breaks and tabs) and the invisible formatting characters
        /// that can be used to disguise text (e.g. right-to-left overrides), then limits the length to
        /// MaxDescriptionLength characters. Null is treated as an empty description.
        /// </summary>
        internal static string SanitiseClientDescription(string description)
        {
            if (description == null) return "";

            StringBuilder sb = new StringBuilder();
            foreach (char c in description)
            {
                if (char.IsControl(c)) continue;
                UnicodeCategory category = char.GetUnicodeCategory(c);
                if (category == UnicodeCategory.Format
                    || category == UnicodeCategory.LineSeparator
                    || category == UnicodeCategory.ParagraphSeparator)
                    continue;
                sb.Append(c);
            }
            return Limit(sb.ToString(), MaxDescriptionLength);
        }

        /// <summary>
        /// The client name to show: sanitised, or a warning if nothing usable is left.
        /// </summary>
        internal static string ClientNameForDisplay(string name)
        {
            string clean = SanitiseClientName(name);
            return string.IsNullOrWhiteSpace(clean) ? InvalidNamePlaceholder : clean;
        }

        /// <summary>
        /// The client description to show: sanitised, or a warning if nothing usable is left.
        /// </summary>
        internal static string ClientDescriptionForDisplay(string description)
        {
            string clean = SanitiseClientDescription(description);
            return string.IsNullOrWhiteSpace(clean) ? NoDescriptionPlaceholder : clean;
        }

        /// <summary>
        /// Makes arbitrary text safe to embed in the body of an RTF document: the characters that RTF gives
        /// a meaning to (backslash and braces) are escaped and everything that is not plain printable ASCII
        /// becomes a \uN? escape (RTF text is 7-bit; UTF-16 code units are written as signed 16-bit numbers).
        /// </summary>
        internal static string EscapeRtf(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";

            StringBuilder sb = new StringBuilder(text.Length + 8);
            foreach (char c in text)
            {
                if (c == '\\' || c == '{' || c == '}')
                {
                    sb.Append('\\').Append(c);
                }
                else if (c >= 0x20 && c < 0x7F)
                {
                    sb.Append(c);
                }
                else if (c < 0x20)
                {
                    // Control characters have no place in the text we show
                    continue;
                }
                else
                {
                    sb.Append("\\u").Append(((short)c).ToString(CultureInfo.InvariantCulture)).Append('?');
                }
            }
            return sb.ToString();
        }

        /// <summary>
        /// The RTF for the box that explains the security level. The name must already have been through
        /// ClientNameForDisplay; both parameters are escaped here regardless.
        /// </summary>
        internal static string BuildSecurityLevelRtf(string securityLevel, string clientName)
        {
            string level = EscapeRtf(securityLevel);
            string name = EscapeRtf(clientName);

            return @"{\rtf1\ansi{\fonttbl\f0\fArial;}\f0\fs20 " + name + @" will connect using {\b " + level
                + @"} security. Please go to this web page to learn about the different levels of security and how to configure your personal security preferences:\par" + "\r\n"
                + @"{\fs18 https://forum.kee.pm/t/connection-security-levels/1075}\par\par" + "\r\n\r\n"
                + @"If you do not know what ""{\b " + name + @"}"" is or have reason to suspect that a malicious program on your computer is pretending to be ""{\b " + name
                + @"}"" you can deny the request by clicking the button below." + "\r\n}";
        }

        /// <summary>
        /// The RTF for the box that says who is asking. Both parameters should already have been through
        /// ClientNameForDisplay / ClientDescriptionForDisplay; they are escaped here regardless.
        /// </summary>
        internal static string BuildClientIdRtf(string clientName, string clientDescription)
        {
            string name = EscapeRtf(clientName);
            string description = EscapeRtf(clientDescription);

            return @"{\rtf1\ansi{\fonttbl\f0\fArial;}\f0 A program claiming to be ""{\b " + name
                + @"}"" is asking you to confirm you want to allow it to access your passwords.\par" + "\r\n"
                + @"\par" + "\r\n"
                + @"""{\b " + name + @"}"" claims that it is ""{\b " + description + @"}"".\par" + "\r\n}";
        }

        // Cut to at most max characters without leaving half of a surrogate pair behind, and tidy the ends
        private static string Limit(string text, int max)
        {
            if (text.Length > max)
            {
                text = text.Substring(0, max);
                if (char.IsHighSurrogate(text[text.Length - 1]))
                    text = text.Substring(0, text.Length - 1);
            }
            return text.Trim();
        }
    }
}
