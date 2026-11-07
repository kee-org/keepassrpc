using System;
using KeePassRPC;
using KeePassRPC.Models.DataExchange;
using NUnit.Framework;

namespace KeePassRPCTest
{
    [TestFixture]
    public class CustomPasswordProfileTests
    {
        private const string Alnum = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";

        private static CustomPasswordProfileDto ValidDto()
        {
            return new CustomPasswordProfileDto
            {
                Length = 12,
                AllowedChars = Alnum,
                RequiredCharSets = new[] { "0123456789", "ABCDEFGHIJKLMNOPQRSTUVWXYZ" },
                MaxConsecutiveRepeats = 0,
                ExcludeLookAlike = false,
                NoRepeatingCharacters = false
            };
        }

        private static void AssertRejected(CustomPasswordProfileDto dto, string messageFragment)
        {
            ArgumentException ex = Assert.Throws<ArgumentException>(() => CustomPasswordProfile.Prepare(dto));
            StringAssert.Contains(messageFragment, ex.Message);
        }

        // Deterministic stand-in for the random source. These tests check the repair logic only.
        private static Func<int, int> Counter()
        {
            int k = 0;
            return n => (k++ * 7) % n;
        }

        [Test]
        public void ValidProfileIsAccepted()
        {
            CustomPasswordProfile.Prepared p = CustomPasswordProfile.Prepare(ValidDto());
            Assert.AreEqual(12, p.Length);
            Assert.AreEqual(Alnum, p.AllowedChars);
            Assert.AreEqual(2, p.RequiredCharSets.Length);
        }

        [Test]
        public void NullProfileIsRejected()
        {
            Assert.Throws<ArgumentException>(() => CustomPasswordProfile.Prepare(null));
        }

        [Test]
        public void LengthBoundsAreInclusiveOneToTwoHundredFiftySix()
        {
            var dto = ValidDto();
            dto.RequiredCharSets = null;

            dto.Length = 1;
            Assert.AreEqual(1, CustomPasswordProfile.Prepare(dto).Length);
            dto.Length = 256;
            Assert.AreEqual(256, CustomPasswordProfile.Prepare(dto).Length);
        }

        [Test]
        public void LengthZeroIsRejected()
        {
            var dto = ValidDto();
            dto.Length = 0;
            AssertRejected(dto, "length must be between 1 and 256");
        }

        [Test]
        public void LengthAboveTwoHundredFiftySixIsRejected()
        {
            var dto = ValidDto();
            dto.Length = 257;
            AssertRejected(dto, "length must be between 1 and 256");
        }

        [Test]
        public void NegativeLengthIsRejected()
        {
            var dto = ValidDto();
            dto.Length = -5;
            AssertRejected(dto, "length must be between 1 and 256");
        }

        [Test]
        public void NullOrEmptyAllowedCharsIsRejected()
        {
            var dto = ValidDto();
            dto.AllowedChars = null;
            AssertRejected(dto, "allowedChars must contain at least one character");

            dto.AllowedChars = "";
            AssertRejected(dto, "allowedChars must contain at least one character");
        }

        [Test]
        public void AllowedCharsOnlyLookAlikesIsRejectedWhenExcluded()
        {
            var dto = ValidDto();
            dto.AllowedChars = "O0Il1|";
            dto.RequiredCharSets = null;
            dto.ExcludeLookAlike = true;
            AssertRejected(dto, "after look-alike characters are excluded");
        }

        [Test]
        public void AllowedCharsOnlyLookAlikesIsAcceptedWhenNotExcluded()
        {
            var dto = ValidDto();
            dto.AllowedChars = "O0Il1|";
            dto.RequiredCharSets = null;
            Assert.AreEqual("O0Il1|", CustomPasswordProfile.Prepare(dto).AllowedChars);
        }

        [Test]
        public void ControlCharacterInAllowedCharsIsRejected()
        {
            var dto = ValidDto();
            dto.AllowedChars = "abc\tdef";
            AssertRejected(dto, "control characters");
        }

        [Test]
        public void SurrogatePairInAllowedCharsIsRejected()
        {
            var dto = ValidDto();
            dto.AllowedChars = "abc😀";
            AssertRejected(dto, "Basic Multilingual Plane");
        }

        [Test]
        public void NegativeMaxConsecutiveRepeatsIsRejected()
        {
            var dto = ValidDto();
            dto.MaxConsecutiveRepeats = -1;
            AssertRejected(dto, "maxConsecutiveRepeats must be 0 (no limit) or greater");
        }

        [Test]
        public void EmptyRequiredSetIsRejected()
        {
            var dto = ValidDto();
            dto.RequiredCharSets = new[] { "0123", "" };
            AssertRejected(dto, "requiredCharSets[1] must not be empty");
        }

        [Test]
        public void NullRequiredSetEntryIsRejected()
        {
            var dto = ValidDto();
            dto.RequiredCharSets = new string[] { null };
            AssertRejected(dto, "requiredCharSets[0] must not be empty");
        }

        [Test]
        public void RequiredSetWithNoAllowedCharactersIsRejected()
        {
            var dto = ValidDto();
            dto.AllowedChars = "abc";
            dto.RequiredCharSets = new[] { "xyz" };
            AssertRejected(dto, "requiredCharSets[0] has no characters that are allowed");
        }

        [Test]
        public void RequiredSetOutsideAllowedCharsIsIntersected()
        {
            var dto = ValidDto();
            dto.AllowedChars = "abc";
            dto.RequiredCharSets = new[] { "xbyb" };
            CustomPasswordProfile.Prepared p = CustomPasswordProfile.Prepare(dto);
            Assert.AreEqual("b", p.RequiredCharSets[0]);
        }

        [Test]
        public void RequiredSetOfOnlyLookAlikesIsRejectedWhenExcluded()
        {
            var dto = ValidDto();
            dto.RequiredCharSets = new[] { "O0" };
            dto.ExcludeLookAlike = true;
            AssertRejected(dto, "requiredCharSets[0] has no characters that are allowed");
        }

        [Test]
        public void LookAlikesAreRemovedFromRequiredSetsAndAllowedCharsWhenExcluded()
        {
            var dto = ValidDto();
            dto.RequiredCharSets = new[] { "O0a" };
            dto.ExcludeLookAlike = true;
            CustomPasswordProfile.Prepared p = CustomPasswordProfile.Prepare(dto);
            Assert.AreEqual("a", p.RequiredCharSets[0]);
            foreach (char c in CustomPasswordProfile.LookAlikeChars)
                Assert.AreEqual(-1, p.AllowedChars.IndexOf(c), "look-alike '" + c + "' should be excluded");
        }

        [Test]
        public void MoreRequiredSetsThanLengthIsRejected()
        {
            var dto = ValidDto();
            dto.Length = 2;
            dto.RequiredCharSets = new[] { "0", "1", "2" };
            AssertRejected(dto, "Each required set needs its own character");
        }

        [Test]
        public void RequiredSetCountEqualToLengthIsAccepted()
        {
            var dto = ValidDto();
            dto.Length = 3;
            dto.RequiredCharSets = new[] { "0", "1", "2" };
            Assert.AreEqual(3, CustomPasswordProfile.Prepare(dto).RequiredCharSets.Length);
        }

        [Test]
        public void DuplicateAllowedCharsAreRemoved()
        {
            var dto = ValidDto();
            dto.AllowedChars = "aabbcca";
            dto.RequiredCharSets = null;
            Assert.AreEqual("abc", CustomPasswordProfile.Prepare(dto).AllowedChars);
        }

        [Test]
        public void LengthAboveDistinctCharacterCountIsRejectedWithNoRepeats()
        {
            var dto = ValidDto();
            dto.AllowedChars = "abc";
            dto.RequiredCharSets = null;
            dto.Length = 4;
            dto.NoRepeatingCharacters = true;
            AssertRejected(dto, "distinct allowed characters, but noRepeatingCharacters is set");
        }

        [Test]
        public void LengthEqualToDistinctCharacterCountIsAcceptedWithNoRepeats()
        {
            var dto = ValidDto();
            dto.AllowedChars = "abc";
            dto.RequiredCharSets = null;
            dto.Length = 3;
            dto.NoRepeatingCharacters = true;
            Assert.AreEqual(3, CustomPasswordProfile.Prepare(dto).Length);
        }

        [Test]
        public void SetsThatNeedTheSameCharacterAreRejectedWithNoRepeats()
        {
            var dto = ValidDto();
            dto.Length = 4;
            dto.RequiredCharSets = new[] { "a", "a" };
            dto.AllowedChars = "abcd";
            dto.NoRepeatingCharacters = true;
            AssertRejected(dto, "cannot all be satisfied when noRepeatingCharacters is set");
        }

        [Test]
        public void OverlappingSetsWithDistinctRepresentativesAreAcceptedWithNoRepeats()
        {
            var dto = ValidDto();
            dto.Length = 2;
            dto.AllowedChars = "ab";
            dto.RequiredCharSets = new[] { "ab", "a" };
            dto.NoRepeatingCharacters = true;
            Assert.AreEqual(2, CustomPasswordProfile.Prepare(dto).Length);
        }

        [Test]
        public void SingleAllowedCharacterCannotMeetRunLimitForLongerLength()
        {
            var dto = ValidDto();
            dto.AllowedChars = "a";
            dto.RequiredCharSets = null;
            dto.Length = 2;
            dto.MaxConsecutiveRepeats = 1;
            AssertRejected(dto, "allows only one character");
        }

        [Test]
        public void SingleAllowedCharacterIsAcceptedWhenLengthFitsRunLimit()
        {
            var dto = ValidDto();
            dto.AllowedChars = "a";
            dto.RequiredCharSets = null;
            dto.Length = 2;
            dto.MaxConsecutiveRepeats = 2;
            Assert.AreEqual(2, CustomPasswordProfile.Prepare(dto).Length);
        }

        [Test]
        public void NullRequiredSetsIsAccepted()
        {
            var dto = ValidDto();
            dto.RequiredCharSets = null;
            Assert.AreEqual(0, CustomPasswordProfile.Prepare(dto).RequiredCharSets.Length);
        }

        [Test]
        public void SatisfiesMaxConsecutiveTable()
        {
            Assert.IsTrue(CustomPasswordProfile.SatisfiesMaxConsecutive("aabb", 2));
            Assert.IsFalse(CustomPasswordProfile.SatisfiesMaxConsecutive("aaab", 2));
            Assert.IsTrue(CustomPasswordProfile.SatisfiesMaxConsecutive("aaab", 3));
            Assert.IsTrue(CustomPasswordProfile.SatisfiesMaxConsecutive("abc", 1));
            Assert.IsFalse(CustomPasswordProfile.SatisfiesMaxConsecutive("aa", 1));
            Assert.IsTrue(CustomPasswordProfile.SatisfiesMaxConsecutive("", 1));
            Assert.IsTrue(CustomPasswordProfile.SatisfiesMaxConsecutive("aaaaaa", 0)); // 0 = no limit
            Assert.IsFalse(CustomPasswordProfile.SatisfiesMaxConsecutive(null, 1));
        }

        [Test]
        public void SatisfiesMaxConsecutiveOnlyCountsAdjacentRuns()
        {
            Assert.IsTrue(CustomPasswordProfile.SatisfiesMaxConsecutive("abab", 1));
            Assert.IsTrue(CustomPasswordProfile.SatisfiesMaxConsecutive("aabbaa", 2));
            Assert.IsFalse(CustomPasswordProfile.SatisfiesMaxConsecutive("aabbaaa", 2));
        }

        [Test]
        public void ContainsOneFromEachSetTable()
        {
            Assert.IsTrue(CustomPasswordProfile.ContainsOneFromEachSet("abc", new[] { "xb", "c" }));
            Assert.IsFalse(CustomPasswordProfile.ContainsOneFromEachSet("abc", new[] { "x" }));
            Assert.IsFalse(CustomPasswordProfile.ContainsOneFromEachSet("abc", new[] { "a", "xyz" }));
            Assert.IsTrue(CustomPasswordProfile.ContainsOneFromEachSet("abc", new string[0]));
            Assert.IsFalse(CustomPasswordProfile.ContainsOneFromEachSet(null, new[] { "a" }));
        }

        [Test]
        public void DistinctRepresentativesTable()
        {
            Assert.IsTrue(CustomPasswordProfile.HasDistinctRepresentatives(new[] { "ab", "a" }));
            Assert.IsFalse(CustomPasswordProfile.HasDistinctRepresentatives(new[] { "a", "a" }));
            Assert.IsTrue(CustomPasswordProfile.HasDistinctRepresentatives(new[] { "ab", "ab" }));
            Assert.IsFalse(CustomPasswordProfile.HasDistinctRepresentatives(new[] { "ab", "ab", "ab" }));
            Assert.IsFalse(CustomPasswordProfile.HasDistinctRepresentatives(new[] { "ab", "a", "b" }));
            // The first set must give up 'a' to the second set (augmenting path)
            Assert.IsTrue(CustomPasswordProfile.HasDistinctRepresentatives(new[] { "abc", "a", "b" }));
            Assert.IsTrue(CustomPasswordProfile.HasDistinctRepresentatives(new string[0]));
        }

        [Test]
        public void BuildPatternEscapesEveryCharacterAndAddsRemainder()
        {
            string pattern = CustomPasswordProfile.BuildPattern(new[] { "ab", "c" }, "xyz", 3);
            Assert.AreEqual("[\\a\\b]{1}[\\c]{1}[\\x\\y\\z]{3}", pattern);
        }

        [Test]
        public void BuildPatternOmitsRemainderWhenZero()
        {
            Assert.AreEqual("[\\0]{1}[\\1]{1}", CustomPasswordProfile.BuildPattern(new[] { "0", "1" }, "xyz", 0));
        }

        [Test]
        public void EscapingPrefixesEverySpecialPatternCharacterWithBackslash()
        {
            // \ ] ^ { } [ - become \\ \] \^ \{ \} \[ \-
            Assert.AreEqual("\\\\\\]\\^\\{\\}\\[\\-", CustomPasswordProfile.EscapePatternSet("\\]^{}[-"));
        }

        [Test]
        public void RepairRunsReplacesTheOnlyValidCharacter()
        {
            var profile = new CustomPasswordProfile.Prepared
            {
                Length = 3,
                AllowedChars = "ab",
                RequiredCharSets = new[] { "a", "b" },
                MaxConsecutiveRepeats = 1,
                NoRepeatingCharacters = false
            };
            char[] chars = "aaa".ToCharArray();
            Assert.IsTrue(CustomPasswordProfile.RepairRuns(chars, profile, Counter()));
            Assert.AreEqual("aba", new string(chars));
        }

        [Test]
        public void RepairRunsFixesLongRunsAndKeepsOtherRules()
        {
            var profile = new CustomPasswordProfile.Prepared
            {
                Length = 12,
                AllowedChars = "abc",
                RequiredCharSets = new[] { "a", "b" },
                MaxConsecutiveRepeats = 2,
                NoRepeatingCharacters = false
            };
            // The 'b' is needed for the required set, so it must survive the repair
            char[] chars = "aaaaaaaaaaab".ToCharArray();
            Assert.IsTrue(CustomPasswordProfile.RepairRuns(chars, profile, Counter()));
            Assert.IsTrue(CustomPasswordProfile.IsValidResult(new string(chars), profile));
        }

        [Test]
        public void RepairRunsReportsFailureWhenNoReplacementExists()
        {
            // Only one character is allowed, so the second 'a' cannot be replaced without breaking the run limit
            var profile = new CustomPasswordProfile.Prepared
            {
                Length = 2,
                AllowedChars = "a",
                RequiredCharSets = new string[0],
                MaxConsecutiveRepeats = 1,
                NoRepeatingCharacters = false
            };
            Assert.IsFalse(CustomPasswordProfile.RepairRuns("aa".ToCharArray(), profile, Counter()));
        }

        [Test]
        public void IsValidResultChecksEveryRuleWithoutRepeats()
        {
            var profile = CustomPasswordProfile.Prepare(new CustomPasswordProfileDto
            {
                Length = 4,
                AllowedChars = "abcd",
                RequiredCharSets = new[] { "c" },
                MaxConsecutiveRepeats = 1,
                NoRepeatingCharacters = true
            });

            Assert.IsTrue(CustomPasswordProfile.IsValidResult("cabd", profile));
            Assert.IsFalse(CustomPasswordProfile.IsValidResult("cab", profile));  // wrong length
            Assert.IsFalse(CustomPasswordProfile.IsValidResult("cabe", profile)); // character not allowed
            Assert.IsFalse(CustomPasswordProfile.IsValidResult("abdb", profile)); // required 'c' missing
            Assert.IsFalse(CustomPasswordProfile.IsValidResult("cbcd", profile)); // repeated 'c' (no repeats)
        }

        [Test]
        public void IsValidResultChecksRunLimitWithoutNoRepeats()
        {
            var profile = CustomPasswordProfile.Prepare(new CustomPasswordProfileDto
            {
                Length = 4,
                AllowedChars = "abc",
                RequiredCharSets = new[] { "c" },
                MaxConsecutiveRepeats = 1,
                NoRepeatingCharacters = false
            });

            Assert.IsTrue(CustomPasswordProfile.IsValidResult("cacb", profile));
            Assert.IsFalse(CustomPasswordProfile.IsValidResult("ccab", profile)); // run of two
        }
    }
}
