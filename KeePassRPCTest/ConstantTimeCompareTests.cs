using System;
using KeePassRPC;
using KeePassRPC.Models.DataExchange;
using NUnit.Framework;

namespace KeePassRPCTest
{
    [TestFixture]
    public class ConstantTimeCompareTests
    {
        private const string Hex = "5feceb66ffc86f38d952786c6d696c79c2dbc239dd4e91b46729d73a27fb57e9";

        [Test]
        public void EqualStringsAreEqual()
        {
            Assert.IsTrue(Utils.ConstantTimeEquals(Hex, Hex));
            Assert.IsTrue(Utils.ConstantTimeEquals(Hex, new string(Hex.ToCharArray())));
            Assert.IsTrue(Utils.ConstantTimeEqualsIgnoreCase(Hex, new string(Hex.ToCharArray())));
        }

        [Test]
        public void DifferentStringsAreNotEqual()
        {
            Assert.IsFalse(Utils.ConstantTimeEquals(Hex, "0000000000000000000000000000000000000000000000000000000000000000"));
            Assert.IsFalse(Utils.ConstantTimeEqualsIgnoreCase(Hex, "0000000000000000000000000000000000000000000000000000000000000000"));
        }

        [Test]
        public void DifferenceInLastCharacterOnlyIsDetected()
        {
            string other = Hex.Substring(0, Hex.Length - 1) + "8";
            Assert.IsFalse(Utils.ConstantTimeEquals(Hex, other));
            Assert.IsFalse(Utils.ConstantTimeEqualsIgnoreCase(Hex, other));
            Assert.IsFalse(Utils.ConstantTimeEqualsIgnoreCase(other, Hex));
        }

        [Test]
        public void DifferenceInFirstCharacterOnlyIsDetected()
        {
            string other = "6" + Hex.Substring(1);
            Assert.IsFalse(Utils.ConstantTimeEquals(Hex, other));
            Assert.IsFalse(Utils.ConstantTimeEqualsIgnoreCase(Hex, other));
            Assert.IsFalse(Utils.ConstantTimeEqualsIgnoreCase(other, Hex));
        }

        [Test]
        public void DifferenceInMiddleCharacterOnlyIsDetected()
        {
            string other = Hex.Substring(0, 30) + "0" + Hex.Substring(31);
            Assert.AreNotEqual(Hex, other);
            Assert.IsFalse(Utils.ConstantTimeEquals(Hex, other));
            Assert.IsFalse(Utils.ConstantTimeEqualsIgnoreCase(Hex, other));
        }

        [Test]
        public void CaseSensitiveVariantDistinguishesCase()
        {
            Assert.IsFalse(Utils.ConstantTimeEquals(Hex, Hex.ToUpperInvariant()));
            Assert.IsFalse(Utils.ConstantTimeEquals("abc", "ABC"));
        }

        [Test]
        public void IgnoreCaseVariantAcceptsAnyCaseOfHex()
        {
            Assert.IsTrue(Utils.ConstantTimeEqualsIgnoreCase(Hex, Hex.ToUpperInvariant()));
            Assert.IsTrue(Utils.ConstantTimeEqualsIgnoreCase(Hex.ToUpperInvariant(), Hex));
            Assert.IsTrue(Utils.ConstantTimeEqualsIgnoreCase("aBcDeF0123", "AbCdEf0123"));
        }

        [Test]
        public void IgnoreCaseVariantStillDetectsDifferencesInUpperCaseInput()
        {
            string other = Hex.Substring(0, Hex.Length - 1) + "8";
            Assert.IsFalse(Utils.ConstantTimeEqualsIgnoreCase(Hex, other.ToUpperInvariant()));
        }

        [Test]
        public void DifferentLengthsAreNotEqual()
        {
            Assert.IsFalse(Utils.ConstantTimeEquals(Hex, Hex + "0"));
            Assert.IsFalse(Utils.ConstantTimeEquals(Hex + "0", Hex));
            Assert.IsFalse(Utils.ConstantTimeEquals(Hex, Hex.Substring(0, Hex.Length - 1)));
            Assert.IsFalse(Utils.ConstantTimeEquals(Hex, ""));
            Assert.IsFalse(Utils.ConstantTimeEqualsIgnoreCase(Hex, Hex + "0"));
            Assert.IsFalse(Utils.ConstantTimeEqualsIgnoreCase(Hex.Substring(0, 10), Hex));
            Assert.IsFalse(Utils.ConstantTimeEqualsIgnoreCase("", Hex));
        }

        [Test]
        public void EmptyStringsAreEqualToEachOther()
        {
            Assert.IsTrue(Utils.ConstantTimeEquals("", ""));
            Assert.IsTrue(Utils.ConstantTimeEqualsIgnoreCase("", ""));
        }

        [Test]
        public void NullNeverEqualsAnything()
        {
            Assert.IsFalse(Utils.ConstantTimeEquals((string)null, (string)null));
            Assert.IsFalse(Utils.ConstantTimeEquals(null, Hex));
            Assert.IsFalse(Utils.ConstantTimeEquals(Hex, null));
            Assert.IsFalse(Utils.ConstantTimeEquals(null, ""));
            Assert.IsFalse(Utils.ConstantTimeEquals("", null));
            Assert.IsFalse(Utils.ConstantTimeEqualsIgnoreCase(null, null));
            Assert.IsFalse(Utils.ConstantTimeEqualsIgnoreCase(null, Hex));
            Assert.IsFalse(Utils.ConstantTimeEqualsIgnoreCase(Hex, null));
            Assert.IsFalse(Utils.ConstantTimeEqualsIgnoreCase(null, ""));
            Assert.IsFalse(Utils.ConstantTimeEqualsIgnoreCase("", null));
        }

        [Test]
        public void SrpAuthenticateAcceptsLowerCaseProof()
        {
            SrpClientHelper client;
            string m;
            SRP srp = HandshakeServer(out client, out m);
            srp.Authenticate(m.ToLowerInvariant());
            Assert.IsTrue(srp.Authenticated);
        }

        [Test]
        public void SrpAuthenticateAcceptsUpperCaseProof()
        {
            SrpClientHelper client;
            string m;
            SRP srp = HandshakeServer(out client, out m);
            srp.Authenticate(m.ToUpperInvariant());
            Assert.IsTrue(srp.Authenticated);
        }

        [Test]
        public void SrpAuthenticateAcceptsMixedCaseProof()
        {
            SrpClientHelper client;
            string m;
            SRP srp = HandshakeServer(out client, out m);
            char[] mixed = m.ToCharArray();
            for (int i = 0; i < mixed.Length; i++)
                mixed[i] = (i % 2 == 0) ? char.ToUpperInvariant(mixed[i]) : char.ToLowerInvariant(mixed[i]);
            string mixedProof = new string(mixed);
            Assert.AreNotEqual(m, mixedProof, "test needs a proof that differs from M in case");
            Assert.AreNotEqual(m.ToLowerInvariant(), mixedProof, "test needs a proof that differs from lower-case M");
            srp.Authenticate(mixedProof);
            Assert.IsTrue(srp.Authenticated);
        }

        [Test]
        public void SrpAuthenticateRejectsProofDifferingOnlyInLastOrFirstCharacter()
        {
            SrpClientHelper client;
            string m;
            SRP srp = HandshakeServer(out client, out m);
            char last = m[m.Length - 1];
            srp.Authenticate(m.Substring(0, m.Length - 1) + (last == '0' ? '1' : '0'));
            Assert.IsFalse(srp.Authenticated);
            srp.Authenticate((m[0] == '0' ? "1" : "0") + m.Substring(1));
            Assert.IsFalse(srp.Authenticated);
            srp.Authenticate(m.Substring(1));
            Assert.IsFalse(srp.Authenticated);
            srp.Authenticate(m + "0");
            Assert.IsFalse(srp.Authenticated);
            srp.Authenticate("");
            Assert.IsFalse(srp.Authenticated);
            // and the genuine proof still works afterwards
            srp.Authenticate(m);
            Assert.IsTrue(srp.Authenticated);
        }

        // Runs the real server and client sides of the SRP handshake with the
        // same one-time code and returns the server SRP object together with
        // the client's proof.
        private static SRP HandshakeServer(out SrpClientHelper client, out string m)
        {
            SRP srp = new SRP();
            srp.CalculatePasswordHash("h7y8b");
            srp.Setup();
            client = new SrpClientHelper("client-id", "h7y8b");
            Error error = srp.Handshake(client.I, client.A);
            Assert.AreEqual(ErrorCode.SUCCESS, error.code);
            m = client.CalculateProof(srp.s, srp.Bstr);
            return srp;
        }

        // ---- byte arrays (used for MACs) ----

        private static readonly byte[] Mac = new byte[] {
            0x5f, 0xec, 0xeb, 0x66, 0xff, 0xc8, 0x6f, 0x38, 0xd9, 0x52, 0x78, 0x6c, 0x6d, 0x69, 0x6c, 0x79, 0xc2, 0xdb, 0xc2, 0x39 };

        private static byte[] Copy(byte[] a) { return (byte[])a.Clone(); }

        [Test]
        public void EqualByteArraysAreEqual()
        {
            Assert.IsTrue(Utils.ConstantTimeEquals(Mac, Mac));
            Assert.IsTrue(Utils.ConstantTimeEquals(Mac, Copy(Mac)));
        }

        [Test]
        public void ByteArraysDifferingInAnySingleBitAreNotEqual()
        {
            for (int i = 0; i < Mac.Length; i++)
            {
                for (int bit = 0; bit < 8; bit++)
                {
                    byte[] other = Copy(Mac);
                    other[i] ^= (byte)(1 << bit);
                    Assert.IsFalse(Utils.ConstantTimeEquals(Mac, other), "byte " + i + " bit " + bit);
                    Assert.IsFalse(Utils.ConstantTimeEquals(other, Mac));
                }
            }
        }

        [Test]
        public void ByteArraysOfDifferentLengthAreNotEqual()
        {
            byte[] longer = new byte[Mac.Length + 1];
            Array.Copy(Mac, longer, Mac.Length);
            byte[] shorter = new byte[Mac.Length - 1];
            Array.Copy(Mac, shorter, shorter.Length);

            Assert.IsFalse(Utils.ConstantTimeEquals(Mac, longer));
            Assert.IsFalse(Utils.ConstantTimeEquals(longer, Mac));
            Assert.IsFalse(Utils.ConstantTimeEquals(Mac, shorter));
            Assert.IsFalse(Utils.ConstantTimeEquals(Mac, new byte[0]));
        }

        [Test]
        public void EmptyByteArraysAreEqual()
        {
            Assert.IsTrue(Utils.ConstantTimeEquals(new byte[0], new byte[0]));
        }

        [Test]
        public void NullByteArrayNeverEqualsAnything()
        {
            Assert.IsFalse(Utils.ConstantTimeEquals((byte[])null, (byte[])null));
            Assert.IsFalse(Utils.ConstantTimeEquals((byte[])null, Mac));
            Assert.IsFalse(Utils.ConstantTimeEquals(Mac, (byte[])null));
            Assert.IsFalse(Utils.ConstantTimeEquals((byte[])null, new byte[0]));
            Assert.IsFalse(Utils.ConstantTimeEquals(new byte[0], (byte[])null));
        }
    }
}
