using System;
using System.Collections.Generic;
using System.Linq;
using KeePassRPC.Models.DataExchange;

namespace KeePassRPC.Models.Shared
{
    public class FieldMatcherConfig : IEquatable<FieldMatcherConfig>
    {
        public FieldMatcherType? MatcherType;
        public FieldMatcher CustomMatcher;
        public int? Weight; // 0 = client decides or ignores locator
        public MatchAction? ActionOnMatch;

        // The first config that is a custom matcher (null or Custom MatcherType). This is the one the field editor shows and edits.
        public static FieldMatcherConfig FindPrimaryCustom(FieldMatcherConfig[] configs)
        {
            int index = FindPrimaryCustomIndex(configs);
            return index >= 0 ? configs[index] : null;
        }

        private static int FindPrimaryCustomIndex(FieldMatcherConfig[] configs)
        {
            if (configs == null) return -1;
            for (int i = 0; i < configs.Length; i++)
            {
                FieldMatcherConfig fmc = configs[i];
                if (fmc != null && (fmc.MatcherType == null || fmc.MatcherType.GetValueOrDefault(FieldMatcherType.Custom) == FieldMatcherType.Custom))
                    return i;
            }
            return -1;
        }

        // Reads the first id, name, HTML type and DOM query of the primary custom matcher. Missing values are returned as "".
        public static void GetPrimaryValues(FieldMatcherConfig[] configs, out string id, out string name, out string htmlType, out string query)
        {
            id = "";
            name = "";
            htmlType = "";
            query = "";
            FieldMatcherConfig primary = FindPrimaryCustom(configs);
            if (primary == null || primary.CustomMatcher == null) return;

            id = FirstOrEmpty(primary.CustomMatcher.Ids);
            name = FirstOrEmpty(primary.CustomMatcher.Names);
            htmlType = FirstOrEmpty(primary.CustomMatcher.Types);
            query = FirstOrEmpty(primary.CustomMatcher.Queries);
        }

        private static string FirstOrEmpty(string[] values)
        {
            return values != null && values.Length > 0 && values[0] != null ? values[0] : "";
        }

        private static string Normalise(string value)
        {
            return string.IsNullOrEmpty(value) ? "" : value.Trim();
        }

        // Applies the values from the field editor to the field's matcher configs and returns the new array.
        // Never mutates existing. Returns existing (same instance) when the values are unchanged.
        // Only the first value of each array is edited (that is the one the editor shows); later values are kept.
        public static FieldMatcherConfig[] ApplyPrimaryEdit(FieldMatcherConfig[] existing, string id, string name, string htmlType, string query)
        {
            string newId = Normalise(id);
            string newName = Normalise(name);
            string newType = Normalise(htmlType);
            string newQuery = Normalise(query);

            string oldId, oldName, oldType, oldQuery;
            GetPrimaryValues(existing, out oldId, out oldName, out oldType, out oldQuery);
            bool idChanged = newId != Normalise(oldId);
            bool nameChanged = newName != Normalise(oldName);
            bool typeChanged = newType != Normalise(oldType);
            bool queryChanged = newQuery != Normalise(oldQuery);

            if (!idChanged && !nameChanged && !typeChanged && !queryChanged)
                return existing;

            int primaryIndex = FindPrimaryCustomIndex(existing);
            if (primaryIndex < 0)
            {
                // Heuristic-only (or no configs). The new custom config goes first so it takes precedence over the heuristics.
                var result = new List<FieldMatcherConfig>();
                result.Add(ForSingleClientMatch(newId, newName, newType, newQuery));
                if (existing != null) result.AddRange(existing);
                return result.ToArray();
            }

            var updated = (FieldMatcherConfig[])existing.Clone();
            FieldMatcherConfig primary = existing[primaryIndex].Clone();
            if (primary.CustomMatcher == null) primary.CustomMatcher = new FieldMatcher();
            FieldMatcher matcher = primary.CustomMatcher;
            if (idChanged) matcher.Ids = UpdateFirst(matcher.Ids, newId);
            if (nameChanged) matcher.Names = UpdateFirst(matcher.Names, newName);
            if (typeChanged) matcher.Types = UpdateFirst(matcher.Types, newType);
            if (queryChanged) matcher.Queries = UpdateFirst(matcher.Queries, newQuery);
            updated[primaryIndex] = primary;
            return updated;
        }

        // Replaces the first value, or removes it when the new value is empty (later values are kept).
        // Creates a single-item array when there was no array.
        // Only called when the value has changed, so values is never a null/empty array together with an empty newValue.
        private static string[] UpdateFirst(string[] values, string newValue)
        {
            if (newValue.Length == 0)
                return values != null ? values.Skip(1).ToArray() : null;
            if (values == null || values.Length == 0)
                return new[] { newValue };
            var copy = (string[])values.Clone();
            copy[0] = newValue;
            return copy;
        }

        public FieldMatcherConfig Clone()
        {
            return new FieldMatcherConfig
            {
                MatcherType = MatcherType,
                CustomMatcher = CustomMatcher != null ? CustomMatcher.Clone() : null,
                Weight = Weight,
                ActionOnMatch = ActionOnMatch
            };
        }

        public static FieldMatcherConfig ForSingleClientMatch(string id, string name, FormFieldType fft)
        {
            var htmlType = Utilities.FormFieldTypeToHtmlType(fft);
            return ForSingleClientMatch(id, name, htmlType, null);
        }

        public static FieldMatcherConfig ForSingleClientMatch(string id, string name, string htmlType, string domSelector)
        {
            return new FieldMatcherConfig
            {
                CustomMatcher = new FieldMatcher
                {
                    Ids = string.IsNullOrEmpty(id) ? new string[0] : new[] { id },
                    Names = string.IsNullOrEmpty(name) ? new string[0] : new[] { name },
                    Types = string.IsNullOrEmpty(htmlType) ? new string[0] : new []{ htmlType },
                    Queries = string.IsNullOrEmpty(domSelector) ? new string[0] : new []{ domSelector }
                }
            };
        }

        public bool Equals(FieldMatcherConfig other)
        {
            if (ReferenceEquals(null, other)) return false;
            if (ReferenceEquals(this, other)) return true;
            return MatcherType == other.MatcherType && Equals(CustomMatcher, other.CustomMatcher) && Weight == other.Weight && ActionOnMatch == other.ActionOnMatch;
        }

        // Like Equals, but null and empty arrays inside the custom matcher are treated as the same.
        public bool SimilarEnoughTo(FieldMatcherConfig other)
        {
            if (ReferenceEquals(null, other)) return false;
            if (ReferenceEquals(this, other)) return true;
            bool matchersSimilar = ReferenceEquals(CustomMatcher, null)
                ? ReferenceEquals(other.CustomMatcher, null)
                : (other.CustomMatcher != null && CustomMatcher.SimilarEnoughTo(other.CustomMatcher));
            return MatcherType == other.MatcherType && matchersSimilar && Weight == other.Weight && ActionOnMatch == other.ActionOnMatch;
        }

        public override bool Equals(object obj)
        {
            if (ReferenceEquals(null, obj)) return false;
            if (ReferenceEquals(this, obj)) return true;
            if (obj.GetType() != GetType()) return false;
            return Equals((FieldMatcherConfig)obj);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                var hashCode = MatcherType.GetHashCode();
                hashCode = (hashCode * 397) ^ (CustomMatcher != null ? CustomMatcher.GetHashCode() : 0);
                hashCode = (hashCode * 397) ^ Weight.GetHashCode();
                hashCode = (hashCode * 397) ^ ActionOnMatch.GetHashCode();
                return hashCode;
            }
        }

        public static bool operator ==(FieldMatcherConfig left, FieldMatcherConfig right)
        {
            return Equals(left, right);
        }

        public static bool operator !=(FieldMatcherConfig left, FieldMatcherConfig right)
        {
            return !Equals(left, right);
        }
    }
}