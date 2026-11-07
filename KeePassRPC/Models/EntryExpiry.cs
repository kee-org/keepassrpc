using System;
using System.Globalization;
using KeePassLib;

namespace KeePassRPC.Models
{
    /// <summary>
    /// What a client's expiryTime value asks the server to do to an entry's expiry when it is added or updated.
    /// </summary>
    public enum ExpiryChange
    {
        Unchanged,
        Clear,
        Set
    }

    /// <summary>
    /// Host-free conversion of a KeePass entry's expiry settings into the value sent to clients in the v2 DTOs,
    /// and back again for AddEntry and UpdateEntry.
    /// </summary>
    public static class EntryExpiry
    {
        private const string Iso8601UtcFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";

        private static readonly string[] WriteFormats =
        {
            "yyyy-MM-dd'T'HH:mm:ss'Z'",
            "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'"
        };

        /// <summary>
        /// Returns the expiry time as an ISO 8601 UTC string (e.g. 2026-12-31T23:59:59Z), or null if the entry
        /// does not expire. KeePass keeps entry times in local time, so a DateTime of unspecified kind is
        /// treated as local (the same assumption KeePass itself makes).
        /// </summary>
        public static string ToDtoValue(bool expires, DateTime expiryTime)
        {
            if (!expires)
                return null;

            DateTime utc;
            switch (expiryTime.Kind)
            {
                case DateTimeKind.Utc:
                    utc = expiryTime;
                    break;
                case DateTimeKind.Unspecified:
                    utc = DateTime.SpecifyKind(expiryTime, DateTimeKind.Local).ToUniversalTime();
                    break;
                default:
                    utc = expiryTime.ToUniversalTime();
                    break;
            }

            return utc.ToString(Iso8601UtcFormat, CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Reads the expiryTime a client sent with an entry in AddEntry or UpdateEntry.
        /// null (absent) = Unchanged, so an old client that does not send the member never clears an expiry;
        /// "" = Clear (the entry never expires); an ISO 8601 UTC time such as 2026-12-31T23:59:58Z = Set.
        /// Anything else throws ArgumentException, so a malformed value is rejected rather than silently ignored.
        /// </summary>
        public static ExpiryChange ParseDtoValue(string value, out DateTime expiryUtc)
        {
            expiryUtc = default(DateTime);

            if (value == null)
                return ExpiryChange.Unchanged;

            if (value.Length == 0)
                return ExpiryChange.Clear;

            DateTime parsed;
            if (!DateTime.TryParseExact(value, WriteFormats, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out parsed))
            {
                throw new ArgumentException("expiryTime must be an ISO 8601 UTC time such as 2026-12-31T23:59:58Z, " +
                                            "or an empty string to clear the expiry. Received: " + value);
            }

            expiryUtc = parsed;
            return ExpiryChange.Set;
        }

        /// <summary>
        /// Applies an expiry change to a KeePass entry. Unchanged leaves the entry untouched. Set and Clear also
        /// update the entry's modification time. Call this after KeePass has recorded the entry's history backup,
        /// so that the backup keeps the previous expiry.
        /// </summary>
        public static void ApplyToEntry(PwEntry pwe, ExpiryChange change, DateTime expiryUtc)
        {
            switch (change)
            {
                case ExpiryChange.Set:
                    pwe.Expires = true;
                    pwe.ExpiryTime = DateTime.SpecifyKind(expiryUtc, DateTimeKind.Utc);
                    pwe.Touch(true);
                    break;
                case ExpiryChange.Clear:
                    pwe.Expires = false;
                    pwe.Touch(true);
                    break;
            }
        }
    }
}
