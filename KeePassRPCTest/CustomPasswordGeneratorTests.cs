using System;
using System.Collections.Generic;
using System.Linq;
using KeePassLib.Cryptography.PasswordGenerator;
using KeePassLib.Security;
using KeePassRPC;
using KeePassRPC.Models.DataExchange;
using NUnit.Framework;

namespace KeePassRPCTest
{
    /// <summary>
    /// Generation tests. These run KeePass's own PwGenerator in the test process, so they need the KeePass.exe
    /// reference to load. They check the output with rules written out here, not only with IsValidResult.
    /// </summary>
    [TestFixture]
    public class CustomPasswordGeneratorTests
    {
        private const int SamplesPerProfile = 300;
        private const string Alnum = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
        private const string PrintableAsciiAndSymbols = " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~";

        [Test]
        public void LookAlikeListMatchesKeePass()
        {
            Assert.AreEqual(PwCharSet.LookAlike, CustomPasswordProfile.LookAlikeChars);
        }

        [Test]
        public void KeePassRandomIndexStaysInRangeAndIsNotConstant()
        {
            Assert.AreEqual(0, CustomPasswordGenerator.RandomIndex(1));

            var counts = new int[3];
            for (int i = 0; i < 3000; i++)
                counts[CustomPasswordGenerator.RandomIndex(3)]++;

            foreach (int count in counts)
                Assert.That(count, Is.InRange(800, 1200), "RandomIndex is badly biased");
        }

        [Test]
        public void EscapedSpecialCharactersGenerateOnlyThemselves()
        {
            // Each of these is a character that is special in a KeePass pattern or in a character set, or ambiguous
            const string special = "\\]^{}[-  .|()*+?$#'\"`~";
            foreach (char c in special)
            {
                string generated = KeePassPattern("[" + CustomPasswordProfile.EscapePatternSet(c.ToString()) + "]{40}");
                Assert.AreEqual(new string(c, 40), generated, "character U+" + ((int)c).ToString("X4"));
            }
        }

        [Test]
        public void EscapedSetOfSpecialCharactersGeneratesOnlyThoseCharacters()
        {
            const string set = "\\]^{}[-";
            string generated = KeePassPattern("[" + CustomPasswordProfile.EscapePatternSet(set) + "]{600}");

            Assert.AreEqual(600, generated.Length);
            Assert.IsTrue(generated.All(c => set.IndexOf(c) >= 0), "generated a character outside the set");
            foreach (char c in set)
                Assert.IsTrue(generated.IndexOf(c) >= 0, "character U+" + ((int)c).ToString("X4") + " never generated");
        }

        [Test]
        public void EscapedAsciiAndNonAsciiSetGeneratesOnlyThoseCharacters()
        {
            string set = PrintableAsciiAndSymbols + "éü€Ω";
            string generated = KeePassPattern("[" + CustomPasswordProfile.EscapePatternSet(set) + "]{4000}");

            Assert.IsTrue(generated.All(c => set.IndexOf(c) >= 0), "generated a character outside the set");
            Assert.AreEqual(set.Length, generated.Distinct().Count(), "not every character was generated");
        }

        [Test]
        public void PatternWithRequiredSetsAndRemainderHasTheRightShape()
        {
            string pattern = CustomPasswordProfile.BuildPattern(new[] { "0123", "\\]" }, Alnum, 10);
            string generated = KeePassPattern(pattern);
            Assert.AreEqual(12, generated.Length);
            Assert.IsTrue(generated.IndexOfAny("0123".ToCharArray()) >= 0);
            Assert.IsTrue(generated.IndexOfAny("\\]".ToCharArray()) >= 0);
        }

        public static IEnumerable<TestCaseData> ProfileCases()
        {
            yield return new TestCaseData(new CustomPasswordProfileDto
            {
                Length = 16,
                AllowedChars = Alnum + "!@#$%^&*()-_=+[]{};:,.<>/?~\\|",
                RequiredCharSets = new[] { "0123456789", "ABCDEFGHIJKLMNOPQRSTUVWXYZ", "!@#$%" },
                MaxConsecutiveRepeats = 0
            }).SetName("Mixed classes with symbols, no run limit");

            yield return new TestCaseData(new CustomPasswordProfileDto
            {
                Length = 20,
                AllowedChars = "abc",
                RequiredCharSets = new[] { "a", "b" },
                MaxConsecutiveRepeats = 1
            }).SetName("Three letters, no two identical neighbours");

            yield return new TestCaseData(new CustomPasswordProfileDto
            {
                Length = 40,
                AllowedChars = "ab",
                RequiredCharSets = new[] { "a", "b" },
                MaxConsecutiveRepeats = 1
            }).SetName("Two letters over 40 characters, which needs the repair step");

            yield return new TestCaseData(new CustomPasswordProfileDto
            {
                Length = 12,
                AllowedChars = "0123456789",
                RequiredCharSets = null,
                MaxConsecutiveRepeats = 1
            }).SetName("Digits only, no two identical neighbours");

            yield return new TestCaseData(new CustomPasswordProfileDto
            {
                Length = 24,
                AllowedChars = "ab",
                RequiredCharSets = null,
                MaxConsecutiveRepeats = 2
            }).SetName("Two letters, at most two in a row");

            yield return new TestCaseData(new CustomPasswordProfileDto
            {
                Length = 10,
                AllowedChars = Alnum,
                RequiredCharSets = new[] { "0123456789", "ABCDEFGHIJKLMNOPQRSTUVWXYZ" },
                NoRepeatingCharacters = true
            }).SetName("No repeated characters");

            yield return new TestCaseData(new CustomPasswordProfileDto
            {
                Length = 3,
                AllowedChars = "xyz",
                RequiredCharSets = new[] { "xy", "yz" },
                MaxConsecutiveRepeats = 1,
                NoRepeatingCharacters = true
            }).SetName("Overlapping required sets with no repeats");

            yield return new TestCaseData(new CustomPasswordProfileDto
            {
                Length = 2,
                AllowedChars = "ab",
                RequiredCharSets = new[] { "ab", "a" },
                NoRepeatingCharacters = true
            }).SetName("Tiny overlapping sets with no repeats (greedy retry path)");

            yield return new TestCaseData(new CustomPasswordProfileDto
            {
                Length = 8,
                AllowedChars = "abO0",
                RequiredCharSets = new[] { "O0a", "b" },
                ExcludeLookAlike = true
            }).SetName("Look-alike characters excluded");

            yield return new TestCaseData(new CustomPasswordProfileDto
            {
                Length = 4,
                AllowedChars = "wxyz",
                RequiredCharSets = new[] { "w", "x", "y", "z" },
                MaxConsecutiveRepeats = 1,
                NoRepeatingCharacters = true
            }).SetName("One required character per position");

            yield return new TestCaseData(new CustomPasswordProfileDto
            {
                Length = 1,
                AllowedChars = "q",
                RequiredCharSets = new[] { "q" }
            }).SetName("Single character");
        }

        [TestCaseSource(nameof(ProfileCases))]
        public void GeneratedPasswordsMeetEveryRule(CustomPasswordProfileDto dto)
        {
            CustomPasswordProfile.Prepared profile = CustomPasswordProfile.Prepare(dto);

            var seen = new HashSet<string>();
            for (int i = 0; i < SamplesPerProfile; i++)
            {
                string password = CustomPasswordGenerator.Generate(profile);
                AssertMeetsRules(password, dto);
                seen.Add(password);
            }

            // Sanity check that the output is not constant. Only profiles with far more possible passwords than
            // samples are checked, so that repeats are very unlikely.
            if (dto.AllowedChars.Length >= 10 && dto.Length >= 12)
                Assert.That(seen.Count, Is.GreaterThan(SamplesPerProfile * 9 / 10), "output has too little variety");
        }

        [Test]
        public void GeneratePasswordFromProfileRejectsInvalidProfileBeforeGenerating()
        {
            var dto = new CustomPasswordProfileDto
            {
                Length = 30,
                AllowedChars = "O0Il1|",
                RequiredCharSets = null,
                ExcludeLookAlike = true
            };
            Assert.Throws<ArgumentException>(() => CustomPasswordProfile.Prepare(dto));
        }

        /// <summary>
        /// Checks a generated password against the rules of the DTO, written independently of the production
        /// checks: exact length, only allowed characters, one from each set, the run limit, no repeats, and no
        /// look-alikes when requested.
        /// </summary>
        private static void AssertMeetsRules(string password, CustomPasswordProfileDto dto)
        {
            Assert.IsNotNull(password);
            Assert.AreEqual(dto.Length, password.Length, "length");

            foreach (char c in password)
            {
                Assert.IsTrue(dto.AllowedChars.IndexOf(c) >= 0, "character outside allowedChars");
                if (dto.ExcludeLookAlike)
                    Assert.IsTrue(CustomPasswordProfile.LookAlikeChars.IndexOf(c) < 0, "look-alike character used");
            }

            foreach (string requested in dto.RequiredCharSets ?? new string[0])
            {
                bool found = false;
                foreach (char c in requested)
                {
                    if (dto.AllowedChars.IndexOf(c) < 0)
                        continue;
                    if (dto.ExcludeLookAlike && CustomPasswordProfile.LookAlikeChars.IndexOf(c) >= 0)
                        continue;
                    if (password.IndexOf(c) >= 0)
                        found = true;
                }
                Assert.IsTrue(found, "required set not represented: " + requested);
            }

            if (dto.MaxConsecutiveRepeats > 0)
            {
                int run = 1;
                for (int i = 1; i < password.Length; i++)
                {
                    run = password[i] == password[i - 1] ? run + 1 : 1;
                    Assert.IsTrue(run <= dto.MaxConsecutiveRepeats, "run longer than maxConsecutiveRepeats");
                }
            }

            if (dto.NoRepeatingCharacters)
                Assert.AreEqual(password.Length, password.Distinct().Count(), "repeated character");
        }

        private static string KeePassPattern(string pattern)
        {
            var profile = new PwProfile();
            profile.GeneratorType = PasswordGeneratorType.Pattern;
            profile.Pattern = pattern;
            profile.PatternPermutePassword = false;
            profile.CollectUserEntropy = false;

            ProtectedString generated;
            PwgError error = PwGenerator.Generate(out generated, profile, null, null);
            Assert.AreEqual(PwgError.Success, error, "KeePass rejected a pattern built by KeePassRPC");
            return generated.ReadString();
        }
    }
}
