namespace KeePassRPC.Models.DataExchange.V2
{
    public class LightEntry2
    {
        public string[] Urls;
        public string Title;
        public string UniqueID;
        public string UsernameValue;
        public string UsernameName;
        public Icon Icon;
        public string[] AuthenticationMethods;

        /// <summary>
        /// When the entry expires, as an ISO 8601 UTC string (e.g. 2026-12-31T23:59:59Z).
        /// Null if the entry does not expire. Written by AddEntry and UpdateEntry: null (absent) leaves the
        /// expiry unchanged on update, an empty string clears it, and a time sets it (see EntryExpiry.ParseDtoValue).
        /// Requires KPRPC_FEATURE_ENTRY_EXPIRY_WRITE.
        /// </summary>
        public string ExpiryTime;

        /// <summary>
        /// Whether the password is known to have appeared in a data breach, according to the status field written
        /// by the third-party KeePass plugin "HIBP Offline Check". True = the plugin reports the password as pwned,
        /// false = reports it as secure, null = no status recorded or an unrecognised one. Output only: read from
        /// the entry and never written back. Requires KPRPC_FEATURE_PASSWORD_LEAK_STATUS.
        /// </summary>
        public bool? PasswordLeaked;

        /// <summary>
        /// The number of times the password was found in breach data, when the plugin recorded it alongside a pwned
        /// status. Null otherwise (no status, not pwned, or no count). Output only. Requires KPRPC_FEATURE_PASSWORD_LEAK_STATUS.
        /// </summary>
        public int? PasswordLeakCount;

        public LightEntry2() { }

        public LightEntry2(
            string[] urls,
            string title,
            string uniqueId,
            Icon icon,
            string usernameName,
            string usernameValue,
            string[] authenticationMethods,
            string expiryTime)
        {
            Urls = urls;
            Title = title;
            UniqueID = uniqueId;
            Icon = icon;
            UsernameName = usernameName;
            UsernameValue = usernameValue;
            AuthenticationMethods = authenticationMethods;
            ExpiryTime = expiryTime;
        }
    }
}
