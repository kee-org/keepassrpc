using System;
using System.Collections;

namespace KeePassRPC.Models.Shared
{
    public class Field : IEquatable<Field>
    {
        public string Uuid; // base64 encoded UUID
        public string Name; // display name, not form field name attribute
        public string ValuePath; // e.g. "Username" for a KeePass Property or "." for this object
        public string Value;
        public int Page = 1; // Fields with multiple positive page numbers are effectively treated as multiple Entries when Kee assesses potential matches and field candidates to fill. Other clients might use for similar logical grouping purposes.
        public FieldType Type;
        public PlaceholderHandling? PlaceholderHandling;
        public FieldMatcherConfig[] MatcherConfigs;

        public bool Equals(Field other)
        {
            if (ReferenceEquals(null, other)) return false;
            if (ReferenceEquals(this, other)) return true;
            return string.Equals(Uuid, other.Uuid) && Name == other.Name && ValuePath == other.ValuePath && Value == other.Value && Page == other.Page && Type == other.Type && PlaceholderHandling == other.PlaceholderHandling && StructuralComparisons.StructuralEqualityComparer.Equals(MatcherConfigs, other.MatcherConfigs);
        }

        // Like Equals, but ignores Uuid and treats null and empty MatcherConfigs (and nested arrays) as the same.
        public bool EqualsIgnoringUuid(Field other)
        {
            if (ReferenceEquals(null, other)) return false;
            if (ReferenceEquals(this, other)) return true;
            return Name == other.Name && ValuePath == other.ValuePath && Value == other.Value && Page == other.Page && Type == other.Type && PlaceholderHandling == other.PlaceholderHandling && ArrayComparison.SimilarItems(MatcherConfigs, other.MatcherConfigs, (a, b) => ReferenceEquals(a, null) ? ReferenceEquals(b, null) : (!ReferenceEquals(b, null) && a.SimilarEnoughTo(b)));
        }

        public override bool Equals(object obj)
        {
            if (ReferenceEquals(null, obj)) return false;
            if (ReferenceEquals(this, obj)) return true;
            if (obj.GetType() != GetType()) return false;
            return Equals((Field)obj);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                var hashCode = Uuid != null ? Uuid.GetHashCode() : 0;
                hashCode = (hashCode * 397) ^ (Name != null ? Name.GetHashCode() : 0);
                hashCode = (hashCode * 397) ^ (ValuePath != null ? ValuePath.GetHashCode() : 0);
                hashCode = (hashCode * 397) ^ (Value != null ? Value.GetHashCode() : 0);
                hashCode = (hashCode * 397) ^ Page;
                hashCode = (hashCode * 397) ^ (int)Type;
                hashCode = (hashCode * 397) ^ PlaceholderHandling.GetHashCode();
                hashCode = (hashCode * 397) ^ (MatcherConfigs != null ? StructuralComparisons.StructuralEqualityComparer.GetHashCode(MatcherConfigs) : 0);
                return hashCode;
            }
        }

        public static bool operator ==(Field left, Field right)
        {
            return Equals(left, right);
        }

        public static bool operator !=(Field left, Field right)
        {
            return !Equals(left, right);
        }
    }
}