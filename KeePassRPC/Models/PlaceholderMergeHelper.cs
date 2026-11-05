using System;

namespace KeePassRPC.Models
{
    /// <summary>
    /// Host-free decision logic used when merging an incoming username/password into an
    /// existing entry (see MergeEntries).
    /// </summary>
    public static class PlaceholderMergeHelper
    {
        /// <summary>
        /// Decides whether the stored (raw) value of a field should be kept, rather than
        /// overwritten with the incoming value.
        ///
        /// Clients display the resolved (dereferenced) text of a field, so when they send
        /// that text back unchanged we must not replace a placeholder such as {REF:...}
        /// with its resolved text.
        ///
        /// Semantics:
        ///  - incoming equal to the stored raw text: returns false. The caller writes as
        ///    before, which leaves the value unchanged.
        ///  - incoming differs from the stored raw text but equals the stored value's
        ///    resolved text: returns true. The caller keeps the stored raw value and its
        ///    protection flag.
        ///  - otherwise (a genuinely new value): returns false and the caller writes it.
        ///
        /// Null inputs are treated as the empty string. Values are never logged.
        /// </summary>
        /// <param name="stored">The raw string currently stored on the destination entry.</param>
        /// <param name="dereferencedStored">The resolved text of <paramref name="stored"/>.</param>
        /// <param name="incoming">The value supplied by the client.</param>
        public static bool ShouldKeepStoredValue(string stored, string dereferencedStored, string incoming)
        {
            string s = stored ?? "";
            string d = dereferencedStored ?? "";
            string i = incoming ?? "";

            if (string.Equals(i, s, StringComparison.Ordinal))
                return false;

            return string.Equals(i, d, StringComparison.Ordinal);
        }
    }
}
