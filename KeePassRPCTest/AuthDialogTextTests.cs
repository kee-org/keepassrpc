using System;
using System.Text;
using KeePassRPC.Forms;
using NUnit.Framework;

namespace KeePassRPCTest
{
    /// <summary>
    /// The text of the pairing dialog is built from what the connecting client says about itself, so it must be
    /// null safe, bounded and unable to inject RTF. (Host free: no WinForms needed.)
    /// </summary>
    [TestFixture]
    public class AuthDialogTextTests
    {
        // Depth of RTF group nesting, ignoring escaped braces; -1 if a group is ever closed that was not opened
        private static int FinalGroupDepth(string rtf, out int groups)
        {
            int depth = 0;
            groups = 0;
            for (int i = 0; i < rtf.Length; i++)
            {
                char c = rtf[i];
                if (c == '\\')
                {
                    i++; // whatever follows a backslash is either an escaped symbol or the start of a control word
                }
                else if (c == '{')
                {
                    depth++;
                    groups++;
                }
                else if (c == '}')
                {
                    depth--;
                    if (depth < 0) return -1;
                }
            }
            return depth;
        }

        // ---- client name ----

        [Test]
        public void SanitiseClientName_Null_IsEmptyNotAnException()
        {
            string result = null;
            Assert.DoesNotThrow(() => result = AuthDialogText.SanitiseClientName(null));
            Assert.AreEqual("", result);
        }

        [Test]
        public void ClientNameForDisplay_NullOrBlankOrAllRejected_GetsTheWarning()
        {
            Assert.AreEqual(AuthDialogText.InvalidNamePlaceholder, AuthDialogText.ClientNameForDisplay(null));
            Assert.AreEqual(AuthDialogText.InvalidNamePlaceholder, AuthDialogText.ClientNameForDisplay(""));
            Assert.AreEqual(AuthDialogText.InvalidNamePlaceholder, AuthDialogText.ClientNameForDisplay("   "));
            Assert.AreEqual(AuthDialogText.InvalidNamePlaceholder, AuthDialogText.ClientNameForDisplay("{}\\\r\n"));
        }

        [TestCase("Kee Firefox-2", "Kee Firefox-2")]
        [TestCase("Kee{\\par}", "Keepar")]
        [TestCase("Ke\r\ne\t\u0000e", "Keee")]
        [TestCase("\"quoted\"", "quoted")]
        public void SanitiseClientName_KeepsOnlyLettersDigitsSpacesAndHyphens(string input, string expected)
        {
            Assert.AreEqual(expected, AuthDialogText.SanitiseClientName(input));
        }

        [Test]
        public void SanitiseClientName_IsCapped()
        {
            string result = AuthDialogText.SanitiseClientName(new string('a', 10000));
            Assert.AreEqual(AuthDialogText.MaxNameLength, result.Length);
        }

        // ---- client description ----

        [Test]
        public void SanitiseClientDescription_Null_IsEmptyNotAnException()
        {
            Assert.AreEqual("", AuthDialogText.SanitiseClientDescription(null));
            Assert.AreEqual(AuthDialogText.NoDescriptionPlaceholder, AuthDialogText.ClientDescriptionForDisplay(null));
            Assert.AreEqual(AuthDialogText.NoDescriptionPlaceholder, AuthDialogText.ClientDescriptionForDisplay(" \r\n "));
        }

        [Test]
        public void SanitiseClientDescription_StripsControlCharacters()
        {
            Assert.AreEqual("abcdef", AuthDialogText.SanitiseClientDescription("a\r\nb\tc\u0000d\u001Be\u007Ff"));
        }

        [Test]
        public void SanitiseClientDescription_StripsInvisibleFormattingAndLineSeparators()
        {
            // right-to-left override, zero width space, line and paragraph separators
            Assert.AreEqual("abcd", AuthDialogText.SanitiseClientDescription("a\u202Eb\u200Bc\u2028\u2029d"));
        }

        [Test]
        public void SanitiseClientDescription_KeepsOrdinaryPunctuationAndNonAsciiText()
        {
            Assert.AreEqual("Pass\u00E9 {x} \\ \"y\" \u4E2D", AuthDialogText.SanitiseClientDescription("Pass\u00E9 {x} \\ \"y\" \u4E2D"));
        }

        [Test]
        public void SanitiseClientDescription_IsCapped()
        {
            Assert.AreEqual(AuthDialogText.MaxDescriptionLength,
                AuthDialogText.SanitiseClientDescription(new string('a', 100000)).Length);
        }

        [Test]
        public void SanitiseClientDescription_NeverLeavesHalfASurrogatePair()
        {
            string emoji = "\U0001F600";
            string input = new string('a', AuthDialogText.MaxDescriptionLength - 1) + emoji;

            string result = AuthDialogText.SanitiseClientDescription(input);

            Assert.AreEqual(AuthDialogText.MaxDescriptionLength - 1, result.Length);
            Assert.IsFalse(char.IsHighSurrogate(result[result.Length - 1]));
        }

        // ---- RTF escaping ----

        [Test]
        public void EscapeRtf_EscapesBackslashAndBraces()
        {
            Assert.AreEqual(@"\\par \{\\b\} \\", AuthDialogText.EscapeRtf(@"\par {\b} \"));
        }

        [TestCase("\u00E9", @"\u233?")]
        [TestCase("\u20AC", @"\u8364?")]
        [TestCase("\uF000", @"\u-4096?")]     // above 32767 is written as a signed 16 bit number
        [TestCase("\U0001F600", @"\u-10179?\u-8704?")]   // a surrogate pair is two UTF-16 code units
        public void EscapeRtf_NonAsciiBecomesUnicodeEscapes(string input, string expected)
        {
            Assert.AreEqual(expected, AuthDialogText.EscapeRtf(input));
        }

        [Test]
        public void EscapeRtf_OutputIsPureAscii()
        {
            string escaped = AuthDialogText.EscapeRtf("caf\u00E9 \u4E2D\u6587 \U0001F600 \u202E {\\}\r\n\u007F");
            foreach (char c in escaped)
                Assert.IsTrue(c >= 0x20 && c < 0x7F, "unexpected character U+" + ((int)c).ToString("X4"));
        }

        [Test]
        public void EscapeRtf_NullOrEmpty_IsEmpty()
        {
            Assert.AreEqual("", AuthDialogText.EscapeRtf(null));
            Assert.AreEqual("", AuthDialogText.EscapeRtf(""));
        }

        // ---- the finished documents ----

        private const string Hostile = "}}}}{\\rtf1\\fs999 {\\field{\\*\\fldinst HYPERLINK \"file:///c:/windows/system32/calc.exe\"}} \\par\\b0 evil{";

        [Test]
        public void ClientIdRtf_HostileDescription_CannotChangeTheStructureOfTheDocument()
        {
            int benignGroups, hostileGroups;
            string benign = AuthDialogText.BuildClientIdRtf("Kee", "a harmless description");
            string hostile = AuthDialogText.BuildClientIdRtf("Kee", Hostile);

            Assert.AreEqual(0, FinalGroupDepth(benign, out benignGroups));
            Assert.AreEqual(0, FinalGroupDepth(hostile, out hostileGroups));
            Assert.AreEqual(benignGroups, hostileGroups, "the description must not add or remove any RTF group");
            StringAssert.Contains(@"\}\}\}\}\{\\rtf1\\fs999 \{\\field", hostile);
        }

        [Test]
        public void ClientIdRtf_ContainsTheNameAndDescriptionOnceEach()
        {
            string rtf = AuthDialogText.BuildClientIdRtf("Kee", "the Kee browser add-on");
            StringAssert.Contains("claiming to be \"{\\b Kee}\"", rtf);
            StringAssert.Contains("it is \"{\\b the Kee browser add-on}\"", rtf);
        }

        [Test]
        public void ClientIdRtf_NonAsciiDescription_IsEscaped()
        {
            string rtf = AuthDialogText.BuildClientIdRtf("Kee", "caf\u00E9");
            StringAssert.Contains(@"caf\u233?", rtf);
            foreach (char c in rtf)
                Assert.IsTrue(c < 0x7F, "RTF must be 7 bit");
        }

        [Test]
        public void SecurityLevelRtf_HostileNameAndLevel_CannotChangeTheStructureOfTheDocument()
        {
            int benignGroups, hostileGroups;
            string benign = AuthDialogText.BuildSecurityLevelRtf("medium", "Kee");
            string hostile = AuthDialogText.BuildSecurityLevelRtf(Hostile, Hostile);

            Assert.AreEqual(0, FinalGroupDepth(benign, out benignGroups));
            Assert.AreEqual(0, FinalGroupDepth(hostile, out hostileGroups));
            Assert.AreEqual(benignGroups, hostileGroups);
        }

        [Test]
        public void Rtf_NameStartingWithADigit_IsNotReadAsPartOfAControlWord()
        {
            // "\fs20" immediately followed by "5Foo" would be the control word \fs205 (a 102.5 point font)
            string security = AuthDialogText.BuildSecurityLevelRtf("low", "5Foo");
            string id = AuthDialogText.BuildClientIdRtf("5Foo", "7 things");

            StringAssert.Contains(@"\fs20 5Foo", security);
            StringAssert.DoesNotContain(@"\fs205", security);
            StringAssert.Contains(@"{\b 5Foo}", id);
            StringAssert.Contains(@"{\b 7 things}", id);
        }

        [Test]
        public void Builders_NullArguments_DoNotThrow()
        {
            Assert.DoesNotThrow(() => AuthDialogText.BuildSecurityLevelRtf(null, null));
            Assert.DoesNotThrow(() => AuthDialogText.BuildClientIdRtf(null, null));
        }

        [Test]
        public void Rtf_KeepsTheSupportLink()
        {
            StringAssert.Contains("https://forum.kee.pm/t/connection-security-levels/1075", AuthDialogText.BuildSecurityLevelRtf("low", "Kee"));
        }
    }
}
