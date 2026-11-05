using System;
using System.Collections;

namespace KeePassRPC.Models.Shared
{
    // How we can determine if an entry matches a given search context. At least one property must be set.
    // An array property matches if any of its items match.
    // Some matchers are applied in the KPRPC server when we know we could save transferring unnecessary entries
    // to the client, others are matched according to the client's implementation of the match configuration
    public class EntryMatcher : IEquatable<EntryMatcher>
    {
        public MatcherLogic? MatchLogic; // default to Client initially
        public string[] Queries; // HTML DOM select query
        public string[] PageTitles; // HTML Page title contains
        
        public override bool Equals(Object obj)
        {
            if (ReferenceEquals(null, obj)) return false;
            if (ReferenceEquals(this, obj)) return true;
            if (obj.GetType() != GetType()) return false;
            return Equals((EntryMatcher)obj);
        }

        public bool Equals(EntryMatcher other)
        {
            if (ReferenceEquals(null, other)) return false;
            if (ReferenceEquals(this, other)) return true;
            return MatchLogic == other.MatchLogic && StructuralComparisons.StructuralEqualityComparer.Equals(Queries, other.Queries) && StructuralComparisons.StructuralEqualityComparer.Equals(PageTitles, other.PageTitles);
        }

        // Like Equals, but a null array and an empty array are treated as the same.
        public bool SimilarEnoughTo(EntryMatcher other)
        {
            if (ReferenceEquals(null, other)) return false;
            if (ReferenceEquals(this, other)) return true;
            return MatchLogic == other.MatchLogic && ArrayComparison.SimilarStrings(Queries, other.Queries) && ArrayComparison.SimilarStrings(PageTitles, other.PageTitles);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                var hashCode = MatchLogic.GetHashCode();
                hashCode = (hashCode * 397) ^ (Queries != null ? StructuralComparisons.StructuralEqualityComparer.GetHashCode(Queries) : 0);
                hashCode = (hashCode * 397) ^ (PageTitles != null ? StructuralComparisons.StructuralEqualityComparer.GetHashCode(PageTitles) : 0);
                return hashCode;
            }
        }

        public static bool operator ==(EntryMatcher left, EntryMatcher right)
        {
            return Equals(left, right);
        }

        public static bool operator !=(EntryMatcher left, EntryMatcher right)
        {
            return !Equals(left, right);
        }
    }
}