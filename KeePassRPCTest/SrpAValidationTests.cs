using System;
using KeePassRPC;
using KeePassRPC.Models.DataExchange;
using NUnit.Framework;

namespace KeePassRPCTest
{
    /// <summary>
    /// The client's public value A is text from an untrusted peer. These tests first establish what the SRP
    /// big integer does with awkward values (the reason for validating A before it is parsed) and then check
    /// that SRP.Handshake refuses them cleanly.
    /// </summary>
    [TestFixture]
    public class SrpAValidationTests
    {
        private const string Code = "h7y8b";

        private static string Repeat(string digit, int count)
        {
            return new string(digit[0], count);
        }

        // ---- what BigInteger itself does (why the check is needed) ----

        [Test]
        public void BigInteger_AcceptsANegativeValue()
        {
            Assert.AreEqual(-5, new BigInteger("-5", 16).IntValue());
        }

        [Test]
        public void BigInteger_IgnoresSurroundingWhitespaceIncludingANewline()
        {
            Assert.AreEqual(0xab, new BigInteger("ab\n", 16).IntValue());
        }

        [Test]
        public void BigInteger_ThrowsIndexOutOfRangeForBlankInput()
        {
            Assert.Throws<IndexOutOfRangeException>(() => new BigInteger(" ", 16));
        }

        [Test]
        public void BigInteger_ThrowsArithmeticExceptionForLongInput()
        {
            Assert.DoesNotThrow(() => new BigInteger(Repeat("7", 559), 16));
            Assert.Throws<ArithmeticException>(() => new BigInteger(Repeat("7", 561), 16));
            Assert.Throws<ArithmeticException>(() => new BigInteger(Repeat("7", 1024), 16));
        }

        // ---- SRP.Handshake ----

        private static SRP NewServer()
        {
            SRP srp = new SRP();
            srp.CalculatePasswordHash(Code);
            srp.Setup();
            return srp;
        }

        [Test]
        public void Handshake_ARealA_Succeeds()
        {
            SrpClientHelper client = new SrpClientHelper("client-id", Code);
            Error error = NewServer().Handshake(client.I, client.A);
            Assert.AreEqual(ErrorCode.SUCCESS, error.code);
        }

        [Test]
        public void Handshake_AInUpperCase_StillParses()
        {
            SrpClientHelper client = new SrpClientHelper("client-id", Code);
            Error error = NewServer().Handshake(client.I, client.A.ToUpperInvariant());
            Assert.AreEqual(ErrorCode.SUCCESS, error.code);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase(" ")]
        [TestCase("\t")]
        [TestCase("-5")]
        [TestCase("-")]
        [TestCase("+5")]
        [TestCase("0x10")]
        [TestCase("ab\n")]
        [TestCase("\nab")]
        [TestCase(" ab")]
        [TestCase("ab cd")]
        [TestCase("abg")]
        [TestCase("\uFF11\uFF12")]
        [TestCase("1\u0000")]
        public void Handshake_AThatIsNotPlainHex_IsInvalid(string A)
        {
            Error error = null;
            Assert.DoesNotThrow(() => error = NewServer().Handshake("client-id", A));
            Assert.AreEqual(ErrorCode.AUTH_INVALID_PARAM, error.code);
        }

        [TestCase(0)]   // 0 is hex but is a multiple of N
        public void Handshake_AThatIsZero_IsInvalid(int ignored)
        {
            Assert.AreEqual(ErrorCode.AUTH_INVALID_PARAM, NewServer().Handshake("client-id", "0").code);
            Assert.AreEqual(ErrorCode.AUTH_INVALID_PARAM, NewServer().Handshake("client-id", "0000").code);
        }

        // N is 128 hex digits and a genuine A = g^a mod N is below it, so the longest accepted A is 128 digits
        // (the Dart server enforces the same limit)
        [TestCase(129)]
        [TestCase(433)]     // first length whose product with v^u overflows BigInteger
        [TestCase(560)]
        [TestCase(1024)]
        [TestCase(100000)]
        public void Handshake_ALongerThan128Digits_IsInvalidNotAnException(int digits)
        {
            Error error = null;
            Assert.DoesNotThrow(() => error = NewServer().Handshake("client-id", "7" + Repeat("f", digits - 1)));
            Assert.AreEqual(ErrorCode.AUTH_INVALID_PARAM, error.code);
        }

        [Test]
        public void Handshake_A128DigitsJustBelowN_IsAccepted()
        {
            // N - 1: the largest value a genuine client could send
            string nMinusOne = "d4c7f8a2b32c11b8fba9581ec4ba4f1b04215642ef7355e37c0fc0443ef756ea2c6b8eeb755a1c723027663caa265ef785b8ff6a9b35227a52d86633dbdfca42";
            Assert.AreEqual(128, nMinusOne.Length);
            Assert.AreEqual(128, SRP.MaxAHexLength);
            Assert.AreEqual(ErrorCode.SUCCESS, NewServer().Handshake("client-id", nMinusOne).code);
        }

        [Test]
        public void Handshake_A129Digits_IsInvalidEvenWithLeadingZero()
        {
            string nMinusOne = "d4c7f8a2b32c11b8fba9581ec4ba4f1b04215642ef7355e37c0fc0443ef756ea2c6b8eeb755a1c723027663caa265ef785b8ff6a9b35227a52d86633dbdfca42";
            Assert.AreEqual(ErrorCode.AUTH_INVALID_PARAM, NewServer().Handshake("client-id", "0" + nMinusOne).code);
        }

        [Test]
        public void Identify_WithAnInvalidA_LeavesNoLiveHandshake()
        {
            SrpPairing pairing = new SrpPairing();

            Error error = pairing.Identify("client-id", "-5", Code);

            Assert.AreEqual(ErrorCode.AUTH_INVALID_PARAM, error.code);
            SrpProofResult proof = pairing.VerifyProof("00");
            Assert.IsFalse(proof.Authenticated);
            Assert.IsTrue(proof.DisconnectRequired);
        }
    }
}
