using KeePassRPC;
using KeePassRPC.Models.DataExchange;
using NUnit.Framework;

namespace KeePassRPCTest
{
    [TestFixture]
    public class SrpPairingTests
    {
        private const string Code = "h7y8b";

        private class Handshake
        {
            public SrpPairing Pairing;
            public SrpClientHelper Client;
            public string M;
        }

        private static Handshake StartHandshake(string clientPassword)
        {
            Handshake h = new Handshake();
            h.Pairing = new SrpPairing();
            h.Client = new SrpClientHelper("client-id", clientPassword);
            Error error = h.Pairing.Identify(h.Client.I, h.Client.A, Code);
            Assert.IsNull(error, "identify should succeed");
            h.M = h.Client.CalculateProof(h.Pairing.Salt, h.Pairing.ServerPublicKey);
            return h;
        }

        private static string Corrupt(string m)
        {
            // flip the first hex digit
            return (m[0] == '0' ? "1" : "0") + m.Substring(1);
        }

        [Test]
        public void CorrectCodeAuthenticates()
        {
            Handshake h = StartHandshake(Code);

            SrpProofResult result = h.Pairing.VerifyProof(h.M);

            Assert.IsTrue(result.Authenticated);
            Assert.IsNull(result.Error);
            Assert.IsFalse(result.DisconnectRequired);
            Assert.AreEqual(h.Client.ExpectedM2(h.M).ToLower(), result.M2.ToLower());
            Assert.IsNotEmpty(h.Pairing.Key);
        }

        [Test]
        public void WrongCodeIsRejectedAndDisconnects()
        {
            Handshake h = StartHandshake("not-the-code");

            SrpProofResult result = h.Pairing.VerifyProof(h.M);

            Assert.IsFalse(result.Authenticated);
            Assert.IsNull(result.M2);
            Assert.IsNotNull(result.Error);
            Assert.AreEqual(ErrorCode.AUTH_FAILED, result.Error.code);
            Assert.IsTrue(result.DisconnectRequired, "a wrong proof must end the connection");
        }

        [Test]
        public void WrongProofDisconnects()
        {
            Handshake h = StartHandshake(Code);

            SrpProofResult result = h.Pairing.VerifyProof(Corrupt(h.M));

            Assert.IsFalse(result.Authenticated);
            Assert.AreEqual(ErrorCode.AUTH_FAILED, result.Error.code);
            Assert.IsTrue(result.DisconnectRequired, "a wrong proof must end the connection");
        }

        [Test]
        public void CorrectProofAfterWrongProofDoesNotAuthenticate()
        {
            // The key regression test: one proof per handshake. Without it an
            // attacker can keep guessing against the same code.
            Handshake h = StartHandshake(Code);

            h.Pairing.VerifyProof(Corrupt(h.M));

            SrpProofResult retry = h.Pairing.VerifyProof(h.M);

            Assert.IsFalse(retry.Authenticated, "state from the failed handshake must have been discarded");
            Assert.AreEqual(ErrorCode.AUTH_FAILED, retry.Error.code);
            Assert.IsTrue(retry.DisconnectRequired);
        }

        [Test]
        public void KeyIsUnavailableAfterFailedProof()
        {
            Handshake h = StartHandshake(Code);

            h.Pairing.VerifyProof(Corrupt(h.M));
            h.Pairing.VerifyProof(h.M);

            Assert.Throws<System.Security.Authentication.AuthenticationException>(() => { var k = h.Pairing.Key; });
        }

        [Test]
        public void FreshHandshakeAfterFailureStillWorks()
        {
            Handshake first = StartHandshake(Code);
            first.Pairing.VerifyProof(Corrupt(first.M));

            // The same pairing object (should it ever be reused) and a new
            // identify step must behave like a clean start.
            SrpClientHelper client = new SrpClientHelper("client-id", Code);
            Assert.IsNull(first.Pairing.Identify(client.I, client.A, Code));
            string m = client.CalculateProof(first.Pairing.Salt, first.Pairing.ServerPublicKey);

            Assert.IsTrue(first.Pairing.VerifyProof(m).Authenticated);
        }

        [Test]
        public void MissingProofIsReportedAsMissingParameter()
        {
            Handshake h = StartHandshake(Code);

            SrpProofResult result = h.Pairing.VerifyProof("");

            Assert.IsFalse(result.Authenticated);
            Assert.AreEqual(ErrorCode.AUTH_MISSING_PARAM, result.Error.code);
        }

        [Test]
        public void IdentifyReportsMissingParameters()
        {
            Assert.AreEqual(ErrorCode.AUTH_MISSING_PARAM, new SrpPairing().Identify("", "abc", Code).code);
            Assert.AreEqual(ErrorCode.AUTH_MISSING_PARAM, new SrpPairing().Identify("id", "", Code).code);
        }

        private static void AssertRejectedWithDisconnect(SrpProofResult result)
        {
            Assert.IsFalse(result.Authenticated);
            Assert.IsNull(result.M2);
            Assert.IsNotNull(result.Error);
            Assert.AreEqual(ErrorCode.AUTH_FAILED, result.Error.code);
            Assert.IsTrue(result.DisconnectRequired, "a proof without a live handshake must end the connection");
        }

        [Test]
        public void ProofWithoutIdentifyFailsAndDisconnects()
        {
            SrpPairing pairing = new SrpPairing();

            AssertRejectedWithDisconnect(pairing.VerifyProof("0123456789abcdef"));
        }

        [Test]
        public void EmptyProofWithoutIdentifyFailsAndDisconnects()
        {
            // No live handshake: the failure handling wins over "missing parameter"
            AssertRejectedWithDisconnect(new SrpPairing().VerifyProof(""));
            AssertRejectedWithDisconnect(new SrpPairing().VerifyProof(null));
        }

        [Test]
        public void ProofAfterDiscardedStateFailsAndDisconnects()
        {
            Handshake h = StartHandshake(Code);
            h.Pairing.VerifyProof(Corrupt(h.M));

            // even the genuinely correct proof, and an empty one
            AssertRejectedWithDisconnect(h.Pairing.VerifyProof(h.M));
            AssertRejectedWithDisconnect(h.Pairing.VerifyProof(""));
        }

        [Test]
        public void ProofAfterFailedIdentifyFailsAndDisconnects()
        {
            SrpPairing pairing = new SrpPairing();
            SrpClientHelper client = new SrpClientHelper("client-id", Code);

            Error error = pairing.Identify(client.I, "", Code);
            Assert.AreEqual(ErrorCode.AUTH_MISSING_PARAM, error.code);

            AssertRejectedWithDisconnect(pairing.VerifyProof("0123456789abcdef"));
        }

        [Test]
        public void FailedIdentifyAfterSuccessfulIdentifyLeavesNoLiveHandshake()
        {
            Handshake h = StartHandshake(Code);

            // A second identify that fails must not leave the first
            // handshake's expected M live.
            Error error = h.Pairing.Identify(h.Client.I, "", Code);
            Assert.AreEqual(ErrorCode.AUTH_MISSING_PARAM, error.code);

            SrpProofResult result = h.Pairing.VerifyProof(h.M);
            AssertRejectedWithDisconnect(result);
        }

        [Test]
        public void SecondIdentifyReplacesFirstHandshake()
        {
            Handshake h = StartHandshake(Code);
            SrpClientHelper client2 = new SrpClientHelper("client-id", Code);
            Assert.IsNull(h.Pairing.Identify(client2.I, client2.A, Code));
            string m2 = client2.CalculateProof(h.Pairing.Salt, h.Pairing.ServerPublicKey);

            // proof for the superseded handshake is rejected...
            AssertRejectedWithDisconnect(h.Pairing.VerifyProof(h.M));

            // ...and the discarded state means the new one cannot be used either
            AssertRejectedWithDisconnect(h.Pairing.VerifyProof(m2));
        }

        [Test]
        public void SecondIdentifyThenProofForNewHandshakeAuthenticates()
        {
            Handshake h = StartHandshake(Code);
            SrpClientHelper client2 = new SrpClientHelper("client-id", Code);
            Assert.IsNull(h.Pairing.Identify(client2.I, client2.A, Code));
            string m2 = client2.CalculateProof(h.Pairing.Salt, h.Pairing.ServerPublicKey);

            Assert.IsTrue(h.Pairing.VerifyProof(m2).Authenticated);
        }

        [Test]
        public void SecondProofAfterSuccessFailsAndDisconnects()
        {
            Handshake h = StartHandshake(Code);
            Assert.IsTrue(h.Pairing.VerifyProof(h.M).Authenticated);

            // replaying the accepted proof is not allowed: one proof per handshake
            AssertRejectedWithDisconnect(h.Pairing.VerifyProof(h.M));
            AssertRejectedWithDisconnect(h.Pairing.VerifyProof(Corrupt(h.M)));
            AssertRejectedWithDisconnect(h.Pairing.VerifyProof(""));
        }

        [Test]
        public void KeyRemainsAvailableAfterSuccessAndRejectedSecondProof()
        {
            Handshake h = StartHandshake(Code);
            Assert.IsTrue(h.Pairing.VerifyProof(h.M).Authenticated);
            string key = h.Pairing.Key;

            h.Pairing.VerifyProof(h.M);

            Assert.IsNotEmpty(key);
            Assert.AreEqual(key, h.Pairing.Key);
        }

        [Test]
        public void MissingProofDuringLiveHandshakeDoesNotDisconnectOrConsumeHandshake()
        {
            Handshake h = StartHandshake(Code);

            SrpProofResult missing = h.Pairing.VerifyProof("");
            Assert.AreEqual(ErrorCode.AUTH_MISSING_PARAM, missing.Error.code);
            Assert.IsFalse(missing.DisconnectRequired);

            Assert.IsTrue(h.Pairing.VerifyProof(h.M).Authenticated);
        }

        [Test]
        public void SrpAuthenticateIsNullSafe()
        {
            // no handshake yet: expected M is null
            SRP fresh = new SRP();
            Assert.DoesNotThrow(() => fresh.Authenticate("abc"));
            Assert.IsFalse(fresh.Authenticated);
            Assert.DoesNotThrow(() => fresh.Authenticate(null));
            Assert.IsFalse(fresh.Authenticated);

            // live handshake but null client proof
            Handshake h = StartHandshake(Code);
            SRP srp = new SRP();
            Assert.DoesNotThrow(() => srp.Authenticate(null));
            Assert.IsFalse(srp.Authenticated);
        }
    }
}
