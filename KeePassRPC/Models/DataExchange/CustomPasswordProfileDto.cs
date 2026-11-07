namespace KeePassRPC.Models.DataExchange
{
    /// <summary>
    /// A password profile supplied by the client to GeneratePasswordFromProfile, for sites whose
    /// password rules cannot be expressed by a KeePass profile. Sent as a JSON object with the
    /// lower-camel-case names of the fields below:
    /// { "length": 16, "allowedChars": "...", "requiredCharSets": ["...", "..."], "maxConsecutiveRepeats": 2,
    ///   "excludeLookAlike": false, "noRepeatingCharacters": false }
    /// </summary>
    public class CustomPasswordProfileDto
    {
        /// <summary>
        /// The exact number of characters the generated password must have. Must be between 1 and 256 inclusive.
        /// </summary>
        public int Length;

        /// <summary>
        /// The characters the password may contain. Mandatory and non-empty. Every character must be in the
        /// Basic Multilingual Plane and must not be a control character (U+0000 to U+001F).
        /// </summary>
        public string AllowedChars;

        /// <summary>
        /// Each entry is a set of characters of which at least one must appear in the password. Characters that
        /// are not in AllowedChars are ignored. An entry with no allowed characters left is an error.
        /// Entries may overlap. The number of entries must not exceed Length. May be null or empty.
        /// </summary>
        public string[] RequiredCharSets;

        /// <summary>
        /// The longest run of identical consecutive characters the password may contain. 0 means no limit.
        /// N means that no character may be repeated more than N times in a row (1 forbids any two
        /// identical adjacent characters).
        /// </summary>
        public int MaxConsecutiveRepeats;

        /// <summary>
        /// When true, the look-alike characters O, 0, I, l, 1 and | are not used (as KeePass's own
        /// ExcludeLookAlike option does) in AllowedChars or in RequiredCharSets.
        /// </summary>
        public bool ExcludeLookAlike;

        /// <summary>
        /// When true, no character appears more than once in the password.
        /// </summary>
        public bool NoRepeatingCharacters;

        public CustomPasswordProfileDto() { }
    }
}
