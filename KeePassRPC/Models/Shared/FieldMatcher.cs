using System;
using System.Collections;

namespace KeePassRPC.Models.Shared
{
    // How we can locate a field in the client. At least one property must be set.
    // An array property matches if any of its items match.
    public class FieldMatcher : IEquatable<FieldMatcher>
    {
        public MatcherLogic? MatchLogic; // default to Client initially
        public string[] Ids; // HTML id attribute
        public string[] Names; // HTML name attribute
        public string[] Types; // HTML input type
        public string[] Queries; // HTML DOM select query
        public string[] Labels; // HTML Label or otherwise visible UI label
        public string[] AutocompleteValues; // HTML autocomplete attribute values
        public int? MaxLength; // max chars allowed in a candidate field for this to match
        public int? MinLength; // min chars allowed in a candidate field for this to match

        public bool Equals(FieldMatcher other)
        {
            if (ReferenceEquals(null, other)) return false;
            if (ReferenceEquals(this, other)) return true;
            return MatchLogic == other.MatchLogic && StructuralComparisons.StructuralEqualityComparer.Equals(Ids, other.Ids) && StructuralComparisons.StructuralEqualityComparer.Equals(Names, other.Names) && StructuralComparisons.StructuralEqualityComparer.Equals(Types, other.Types) && StructuralComparisons.StructuralEqualityComparer.Equals(Queries, other.Queries) && StructuralComparisons.StructuralEqualityComparer.Equals(Labels, other.Labels) && StructuralComparisons.StructuralEqualityComparer.Equals(AutocompleteValues, other.AutocompleteValues) && MaxLength == other.MaxLength && MinLength == other.MinLength;
        }

        // Like Equals, but a null array and an empty array are treated as the same.
        public bool SimilarEnoughTo(FieldMatcher other)
        {
            if (ReferenceEquals(null, other)) return false;
            if (ReferenceEquals(this, other)) return true;
            return MatchLogic == other.MatchLogic && ArrayComparison.SimilarStrings(Ids, other.Ids) && ArrayComparison.SimilarStrings(Names, other.Names) && ArrayComparison.SimilarStrings(Types, other.Types) && ArrayComparison.SimilarStrings(Queries, other.Queries) && ArrayComparison.SimilarStrings(Labels, other.Labels) && ArrayComparison.SimilarStrings(AutocompleteValues, other.AutocompleteValues) && MaxLength == other.MaxLength && MinLength == other.MinLength;
        }

        public override bool Equals(object obj)
        {
            if (ReferenceEquals(null, obj)) return false;
            if (ReferenceEquals(this, obj)) return true;
            if (obj.GetType() != GetType()) return false;
            return Equals((FieldMatcher)obj);
        }

        // Deep copy: every member is copied, arrays included, so the clone can be edited without touching this instance.
        public FieldMatcher Clone()
        {
            return new FieldMatcher
            {
                MatchLogic = MatchLogic,
                Ids = CloneStrings(Ids),
                Names = CloneStrings(Names),
                Types = CloneStrings(Types),
                Queries = CloneStrings(Queries),
                Labels = CloneStrings(Labels),
                AutocompleteValues = CloneStrings(AutocompleteValues),
                MaxLength = MaxLength,
                MinLength = MinLength
            };
        }

        internal static string[] CloneStrings(string[] values)
        {
            return values != null ? (string[])values.Clone() : null;
        }

        public override int GetHashCode()
        {
            unchecked
            {
                var hashCode = MatchLogic.GetHashCode();
                hashCode = (hashCode * 397) ^ (Ids != null ? StructuralComparisons.StructuralEqualityComparer.GetHashCode(Ids) : 0);
                hashCode = (hashCode * 397) ^ (Names != null ? StructuralComparisons.StructuralEqualityComparer.GetHashCode(Names) : 0);
                hashCode = (hashCode * 397) ^ (Types != null ? StructuralComparisons.StructuralEqualityComparer.GetHashCode(Types) : 0);
                hashCode = (hashCode * 397) ^ (Queries != null ? StructuralComparisons.StructuralEqualityComparer.GetHashCode(Queries) : 0);
                hashCode = (hashCode * 397) ^ (Labels != null ? StructuralComparisons.StructuralEqualityComparer.GetHashCode(Labels) : 0);
                hashCode = (hashCode * 397) ^ (AutocompleteValues != null ? StructuralComparisons.StructuralEqualityComparer.GetHashCode(AutocompleteValues) : 0);
                hashCode = (hashCode * 397) ^ MaxLength.GetHashCode();
                hashCode = (hashCode * 397) ^ MinLength.GetHashCode();
                return hashCode;
            }
        }

        public static bool operator ==(FieldMatcher left, FieldMatcher right)
        {
            return Equals(left, right);
        }

        public static bool operator !=(FieldMatcher left, FieldMatcher right)
        {
            return !Equals(left, right);
        }
    }
}