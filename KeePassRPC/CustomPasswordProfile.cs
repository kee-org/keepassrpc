using System;
using System.Collections.Generic;
using System.Text;
using KeePassRPC.Models.DataExchange;

namespace KeePassRPC
{
    /// <summary>
    /// Validation and rule checks for client-supplied password profiles (CustomPasswordProfileDto).
    /// This code has no dependency on the KeePass runtime so it can be unit tested directly.
    /// CustomPasswordGenerator does the generation with KeePass's own generator.
    /// </summary>
    public static class CustomPasswordProfile
    {
        public const int MinLength = 1;
        public const int MaxLength = 256;

        /// <summary>
        /// KeePassLib's PwCharSet.LookAlike. KeePass removes these characters when ExcludeLookAlike is set.
        /// CustomPasswordGeneratorTests checks that this matches KeePass.
        /// </summary>
        public const string LookAlikeChars = "O0Il1|";

        /// <summary>
        /// A validated profile. Allowed characters and required sets are normalised: duplicates removed, look-alike
        /// characters removed when requested, and every required set intersected with the allowed characters.
        /// </summary>
        public sealed class Prepared
        {
            public int Length;
            public string AllowedChars;
            public string[] RequiredCharSets;
            public int MaxConsecutiveRepeats;
            public bool ExcludeLookAlike;
            public bool NoRepeatingCharacters;
        }

        /// <summary>
        /// Validates a client profile and returns its normalised form. Throws ArgumentException with a message
        /// describing the first rule that is broken. Messages never include the characters of a password.
        /// </summary>
        public static Prepared Prepare(CustomPasswordProfileDto dto)
        {
            if (dto == null)
                throw new ArgumentException("A password profile is required.");

            if (dto.Length < MinLength || dto.Length > MaxLength)
                throw new ArgumentException("Password profile length must be between " + MinLength + " and " + MaxLength +
                    " characters, not " + dto.Length + ".");

            if (dto.MaxConsecutiveRepeats < 0)
                throw new ArgumentException("Password profile maxConsecutiveRepeats must be 0 (no limit) or greater, not " +
                    dto.MaxConsecutiveRepeats + ".");

            string allowed = NormaliseAllowedChars(dto.AllowedChars, dto.ExcludeLookAlike);

            string[] requested = dto.RequiredCharSets ?? new string[0];
            if (requested.Length > dto.Length)
                throw new ArgumentException("Password profile has " + requested.Length + " requiredCharSets but a length of " +
                    dto.Length + ". Each required set needs its own character, so the length must be at least the number of sets.");

            string[] sets = new string[requested.Length];
            for (int i = 0; i < requested.Length; i++)
            {
                if (string.IsNullOrEmpty(requested[i]))
                    throw new ArgumentException("Password profile requiredCharSets[" + i + "] must not be empty.");

                sets[i] = Intersect(requested[i], allowed);
                if (sets[i].Length == 0)
                    throw new ArgumentException("Password profile requiredCharSets[" + i + "] has no characters that are allowed " +
                        "by allowedChars" + (dto.ExcludeLookAlike ? " after look-alike characters are excluded" : "") + ".");
            }

            if (dto.NoRepeatingCharacters)
            {
                if (dto.Length > allowed.Length)
                    throw new ArgumentException("Password profile length " + dto.Length + " is greater than the " + allowed.Length +
                        " distinct allowed characters, but noRepeatingCharacters is set.");

                if (!HasDistinctRepresentatives(sets))
                    throw new ArgumentException("Password profile requiredCharSets cannot all be satisfied when " +
                        "noRepeatingCharacters is set, because some sets need the same character.");
            }

            if (dto.MaxConsecutiveRepeats > 0 && allowed.Length == 1 && dto.Length > dto.MaxConsecutiveRepeats)
                throw new ArgumentException("Password profile allows only one character, so maxConsecutiveRepeats " +
                    dto.MaxConsecutiveRepeats + " cannot be satisfied for a length of " + dto.Length + ".");

            return new Prepared
            {
                Length = dto.Length,
                AllowedChars = allowed,
                RequiredCharSets = sets,
                MaxConsecutiveRepeats = dto.MaxConsecutiveRepeats,
                ExcludeLookAlike = dto.ExcludeLookAlike,
                NoRepeatingCharacters = dto.NoRepeatingCharacters
            };
        }

        private static string NormaliseAllowedChars(string allowedChars, bool excludeLookAlike)
        {
            if (string.IsNullOrEmpty(allowedChars))
                throw new ArgumentException("Password profile allowedChars must contain at least one character.");

            var seen = new HashSet<char>();
            var distinct = new StringBuilder();
            foreach (char c in allowedChars)
            {
                if (char.IsSurrogate(c))
                    throw new ArgumentException("Password profile allowedChars must contain only Basic Multilingual Plane characters.");
                if (c < 0x20)
                    throw new ArgumentException("Password profile allowedChars must not contain control characters.");
                if (excludeLookAlike && LookAlikeChars.IndexOf(c) >= 0)
                    continue;
                if (seen.Add(c))
                    distinct.Append(c);
            }

            if (distinct.Length == 0)
                throw new ArgumentException("Password profile allowedChars has no characters left" +
                    (excludeLookAlike ? " after look-alike characters are excluded" : "") + ".");

            return distinct.ToString();
        }

        /// <summary>
        /// The characters of <paramref name="set"/> that also appear in <paramref name="allowed"/>, without duplicates.
        /// </summary>
        private static string Intersect(string set, string allowed)
        {
            var allowedSet = new HashSet<char>(allowed);
            var seen = new HashSet<char>();
            var result = new StringBuilder();
            foreach (char c in set)
            {
                if (allowedSet.Contains(c) && seen.Add(c))
                    result.Append(c);
            }
            return result.ToString();
        }

        /// <summary>
        /// True if one character can be chosen from every set with no character chosen twice (a system of distinct
        /// representatives, found by augmenting paths).
        /// </summary>
        public static bool HasDistinctRepresentatives(string[] sets)
        {
            var owner = new Dictionary<char, int>();
            for (int i = 0; i < sets.Length; i++)
            {
                if (!TryAssign(i, sets, owner, new HashSet<char>()))
                    return false;
            }
            return true;
        }

        private static bool TryAssign(int set, string[] sets, Dictionary<char, int> owner, HashSet<char> visited)
        {
            foreach (char c in sets[set])
            {
                if (!visited.Add(c))
                    continue;

                int other;
                if (!owner.TryGetValue(c, out other) || TryAssign(other, sets, owner, visited))
                {
                    owner[c] = set;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Escapes every character of a KeePass pattern character set. Inside [...] a bare letter is a KeePass
        /// character-class code (for example [a] means all lower case letters), so every character is escaped with a
        /// backslash, which makes it literal. Verified against KeePass for every BMP character except U+0000, U+0009,
        /// U+000A and U+000D, which are rejected by Prepare.
        /// </summary>
        public static string EscapePatternSet(string chars)
        {
            var sb = new StringBuilder(chars.Length * 2);
            foreach (char c in chars)
                sb.Append('\\').Append(c);
            return sb.ToString();
        }

        /// <summary>
        /// Builds a KeePass pattern with one [set]{1} element for each required set, in the order given, followed by
        /// [allowedChars]{remaining} for the characters not yet chosen.
        /// </summary>
        public static string BuildPattern(IList<string> requiredSets, string allowedChars, int remaining)
        {
            var sb = new StringBuilder();
            foreach (string set in requiredSets)
                sb.Append('[').Append(EscapePatternSet(set)).Append("]{1}");

            if (remaining > 0)
                sb.Append('[').Append(EscapePatternSet(allowedChars)).Append("]{").Append(remaining).Append('}');

            return sb.ToString();
        }

        /// <summary>
        /// True if no character is repeated more than <paramref name="maxConsecutiveRepeats"/> times in a row.
        /// 0 (or less) means no limit.
        /// </summary>
        public static bool SatisfiesMaxConsecutive(string password, int maxConsecutiveRepeats)
        {
            if (password == null)
                return false;
            if (maxConsecutiveRepeats <= 0)
                return true;

            int run = 0;
            for (int i = 0; i < password.Length; i++)
            {
                run = (i > 0 && password[i] == password[i - 1]) ? run + 1 : 1;
                if (run > maxConsecutiveRepeats)
                    return false;
            }
            return true;
        }

        /// <summary>
        /// True if the password contains at least one character from every set.
        /// </summary>
        public static bool ContainsOneFromEachSet(string password, string[] sets)
        {
            if (password == null || sets == null)
                return false;

            foreach (string set in sets)
            {
                if (password.IndexOfAny(set.ToCharArray()) < 0)
                    return false;
            }
            return true;
        }

        /// <summary>
        /// True if the password meets every rule of the prepared profile. Used to check generated output.
        /// </summary>
        public static bool IsValidResult(string password, Prepared profile)
        {
            if (password == null || password.Length != profile.Length)
                return false;

            foreach (char c in password)
            {
                if (profile.AllowedChars.IndexOf(c) < 0)
                    return false;
            }

            if (!ContainsOneFromEachSet(password, profile.RequiredCharSets))
                return false;

            if (!SatisfiesMaxConsecutive(password, profile.MaxConsecutiveRepeats))
                return false;

            if (profile.NoRepeatingCharacters && DistinctCount(password) != password.Length)
                return false;

            return true;
        }

        private static int DistinctCount(string s)
        {
            var seen = new HashSet<char>(s);
            return seen.Count;
        }

        /// <summary>
        /// Repairs runs longer than the profile allows. The password is scanned left to right, and each character
        /// that completes an over-long run is replaced by a random allowed character chosen with
        /// <paramref name="randomIndex"/> (which returns a uniform value in [0, n)). A replacement is only made if it
        /// keeps the run limit, keeps every required set covered and, when requested, keeps all characters distinct.
        /// Returns false if no valid replacement exists at some point. The array may then be partly changed.
        /// </summary>
        public static bool RepairRuns(char[] password, Prepared profile, Func<int, int> randomIndex)
        {
            int max = profile.MaxConsecutiveRepeats;
            if (max <= 0)
                return true;

            for (int i = 0; i < password.Length; i++)
            {
                if (RunEndingAt(password, i) <= max)
                    continue;

                var candidates = new List<char>();
                foreach (char c in profile.AllowedChars)
                {
                    if (c == password[i])
                        continue;
                    if (profile.NoRepeatingCharacters && Array.IndexOf(password, c) >= 0)
                        continue;
                    if (!KeepsRunLimit(password, i, c, max))
                        continue;
                    if (!KeepsRequiredSetCoverage(password, i, c, profile.RequiredCharSets))
                        continue;
                    candidates.Add(c);
                }

                if (candidates.Count == 0)
                    return false;

                password[i] = candidates[randomIndex(candidates.Count)];
            }

            return true;
        }

        private static int RunEndingAt(char[] password, int index)
        {
            int run = 0;
            for (int j = index; j >= 0 && password[j] == password[index]; j--)
                run++;
            return run;
        }

        private static bool KeepsRunLimit(char[] password, int index, char c, int max)
        {
            int left = 0;
            for (int j = index - 1; j >= 0 && password[j] == c && left < max; j--)
                left++;
            return left + 1 <= max;
        }

        private static bool KeepsRequiredSetCoverage(char[] password, int index, char c, string[] sets)
        {
            foreach (string set in sets)
            {
                if (set.IndexOf(password[index]) < 0)
                    continue; // the character being replaced is not what covers this set

                bool coveredElsewhere = false;
                for (int j = 0; j < password.Length && !coveredElsewhere; j++)
                    coveredElsewhere = j != index && set.IndexOf(password[j]) >= 0;

                if (!coveredElsewhere && set.IndexOf(c) < 0)
                    return false;
            }
            return true;
        }
    }
}
