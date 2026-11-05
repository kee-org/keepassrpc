using System;
using KeePassRPC.Models.Shared;
using System.Collections;

namespace KeePassRPC.Models.Persistent
{
    public class EntryConfigv2 : IEquatable<EntryConfigv2>
    {
        public int Version = 2;
        public string[] AltUrls;
        public string[] BlockedUrls;
        public string[] RegExBlockedUrls;
        public string[] RegExUrls;
        public string HttpRealm;
        public string[] AuthenticationMethods; // e.g. "facebook","password","passkey"
        public EntryAutomationBehaviour? Behaviour;
        public EntryMatcherConfig[] MatcherConfigs;
        public Field[] Fields;

        /// <summary>
        /// Initializes a new instance of the <see cref="EntryConfigv2"/> class.
        /// Url Match accuracy configuration depends on defaults in DB settings
        /// </summary>
        public EntryConfigv2(MatchAccuracyMethod accuracyMethod)
        {
            throw new NotImplementedException();
            //TODO: implement once we no longer go via v1 constructor and normaliser for new configs
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="EntryConfigv2"/> class.
        /// Match configuration defaults to MatchAccuracyMethod.Domain. In practice 
        /// this is only called by Jayrock deserialisation methods so the match accuracy
        /// method will be set to whatever value is stored in the JSON being used to
        /// represent this EntryConfig when at rest inside a custom string.
        /// </summary>
        public EntryConfigv2()
        {
        }

        public bool Equals(EntryConfigv2 other)
        {
            if (ReferenceEquals(null, other)) return false;
            if (ReferenceEquals(this, other)) return true;
            return Version == other.Version && StructuralComparisons.StructuralEqualityComparer.Equals(AltUrls, other.AltUrls) && StructuralComparisons.StructuralEqualityComparer.Equals(BlockedUrls, other.BlockedUrls) && StructuralComparisons.StructuralEqualityComparer.Equals(RegExBlockedUrls, other.RegExBlockedUrls) && StructuralComparisons.StructuralEqualityComparer.Equals(RegExUrls, other.RegExUrls) && HttpRealm == other.HttpRealm && StructuralComparisons.StructuralEqualityComparer.Equals(AuthenticationMethods, other.AuthenticationMethods) && Behaviour == other.Behaviour && StructuralComparisons.StructuralEqualityComparer.Equals(MatcherConfigs, other.MatcherConfigs) && StructuralComparisons.StructuralEqualityComparer.Equals(Fields, other.Fields);
        }

        /// <summary>
        /// Like Equals, but used only to decide whether this config is effectively the default config
        /// (so does not need saving). Null and empty arrays are treated as the same, and default Field
        /// UUIDs are ignored because they are freshly generated for every default config.
        /// </summary>
        public bool SimilarEnoughToNotJustifySaving(EntryConfigv2 other)
        {
            if (ReferenceEquals(null, other)) return false;
            if (ReferenceEquals(this, other)) return true;
            return Version == other.Version
                && ArrayComparison.SimilarStrings(AltUrls, other.AltUrls)
                && ArrayComparison.SimilarStrings(BlockedUrls, other.BlockedUrls)
                && ArrayComparison.SimilarStrings(RegExBlockedUrls, other.RegExBlockedUrls)
                && ArrayComparison.SimilarStrings(RegExUrls, other.RegExUrls)
                && HttpRealm == other.HttpRealm
                && ArrayComparison.SimilarStrings(AuthenticationMethods, other.AuthenticationMethods)
                && Behaviour == other.Behaviour
                && ArrayComparison.SimilarItems(MatcherConfigs, other.MatcherConfigs, (a, b) => ReferenceEquals(a, null) ? ReferenceEquals(b, null) : (!ReferenceEquals(b, null) && a.SimilarEnoughTo(b)))
                && ArrayComparison.SimilarItems(Fields, other.Fields, (a, b) => ReferenceEquals(a, null) ? ReferenceEquals(b, null) : (!ReferenceEquals(b, null) && a.EqualsIgnoringUuid(b)));
        }

        public override bool Equals(object obj)
        {
            if (ReferenceEquals(null, obj)) return false;
            if (ReferenceEquals(this, obj)) return true;
            if (obj.GetType() != GetType()) return false;
            return Equals((EntryConfigv2)obj);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                var hashCode = Version;
                hashCode = (hashCode * 397) ^ (AltUrls != null ? StructuralComparisons.StructuralEqualityComparer.GetHashCode(AltUrls) : 0);
                hashCode = (hashCode * 397) ^ (BlockedUrls != null ? StructuralComparisons.StructuralEqualityComparer.GetHashCode(BlockedUrls) : 0);
                hashCode = (hashCode * 397) ^ (RegExBlockedUrls != null ? StructuralComparisons.StructuralEqualityComparer.GetHashCode(RegExBlockedUrls) : 0);
                hashCode = (hashCode * 397) ^ (RegExUrls != null ? StructuralComparisons.StructuralEqualityComparer.GetHashCode(RegExUrls) : 0);
                hashCode = (hashCode * 397) ^ (HttpRealm != null ? HttpRealm.GetHashCode() : 0);
                hashCode = (hashCode * 397) ^ (AuthenticationMethods != null ? StructuralComparisons.StructuralEqualityComparer.GetHashCode(AuthenticationMethods) : 0);
                hashCode = (hashCode * 397) ^ Behaviour.GetHashCode();
                hashCode = (hashCode * 397) ^ (MatcherConfigs != null ? StructuralComparisons.StructuralEqualityComparer.GetHashCode(MatcherConfigs) : 0);
                hashCode = (hashCode * 397) ^ (Fields != null ? StructuralComparisons.StructuralEqualityComparer.GetHashCode(Fields) : 0);
                return hashCode;
            }
        }

        public static bool operator ==(EntryConfigv2 left, EntryConfigv2 right)
        {
            return Equals(left, right);
        }

        public static bool operator !=(EntryConfigv2 left, EntryConfigv2 right)
        {
            return !Equals(left, right);
        }
    }
}