using System;
using System.Globalization;

namespace KeePassRPC.Models
{
    /// <summary>
    /// Host-free conversion of a KeePass entry's expiry settings into the value sent to clients in the v2 DTOs.
    /// </summary>
    public static class EntryExpiry
    {
        private const string Iso8601UtcFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";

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
    }
}
