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
        /// Null if the entry does not expire. Output only: ignored when a client sends an entry to the server.
        /// </summary>
        public string ExpiryTime;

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
