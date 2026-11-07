using System;
using Jayrock.Json.Conversion;
using KeePassLib.Utility;
using KeePassRPC;
using KeePassRPC.Models.DataExchange;
using NUnit.Framework;

namespace KeePassRPCTest
{
    /// <summary>
    /// The stored-key ("key challenge") authentication: step 1 issues a server challenge for a username,
    /// step 2 checks the client's response to it.
    /// </summary>
    [TestFixture]
    public class KeyChallengeTests
    {
        private const string Key = "5feceb66ffc86f38d952786c6d696c79c2dbc239dd4e91b46729d73a27fb57e9";
        private const string ClientChallenge = "123456789";
        // The real time, because connections compare the key's expiry with the real clock
        private static readonly DateTime Now = DateTime.UtcNow;

        private static KeyContainerClass ValidKey()
        {
            return TestConnection.Key("alice", Key, Now.AddDays(1));
        }

        private static string Step1(KeyChallengeResponse kcp)
        {
            KPRPCMessage m = (KPRPCMessage)JsonConvert.Import(typeof(KPRPCMessage), kcp.KeyChallengeResponse1("alice", 2));
            Assert.IsNotNull(m.key);
            Assert.IsNotEmpty(m.key.sc);
            return m.key.sc;
        }

        private static string ClientResponse(string sc, string cc)
        {
            return MemUtil.ByteArrayToHexString(Utils.Hash("1" + Key + sc + cc)).ToLower();
        }

        private static KPRPCMessage Step2(KeyChallengeResponse kcp, string cc, string cr, KeyContainerClass kc, out bool authorised)
        {
            string reply = kcp.KeyChallengeResponse2(cc, cr, kc, 2, Now, out authorised);
            return (KPRPCMessage)JsonConvert.Import(typeof(KPRPCMessage), reply);
        }

        private static void AssertFailed(KPRPCMessage reply, bool authorised, ErrorCode code)
        {
            Assert.IsFalse(authorised);
            Assert.IsNotNull(reply.error);
            Assert.AreEqual(code, reply.error.code);
            Assert.IsNull(reply.key, "a failure must not carry key material");
        }

        [Test]
        public void CorrectResponseToIssuedChallengeAuthorises()
        {
            KeyChallengeResponse kcp = new KeyChallengeResponse(1, new string[0]);
            string sc = Step1(kcp);
            bool authorised;

            KPRPCMessage reply = Step2(kcp, ClientChallenge, ClientResponse(sc, ClientChallenge), ValidKey(), out authorised);

            Assert.IsTrue(authorised);
            Assert.IsNull(reply.error);
            Assert.AreEqual(MemUtil.ByteArrayToHexString(Utils.Hash("0" + Key + sc + ClientChallenge)).ToLower(), reply.key.sr);
        }

        [Test]
        public void ResponseWithoutStep1IsRefused()
        {
            KeyChallengeResponse kcp = new KeyChallengeResponse(1, new string[0]);
            Assert.IsFalse(kcp.ChallengeIssued);
            bool authorised;

            // Exactly what the old code would have accepted: a response computed over an empty server challenge
            KPRPCMessage reply = Step2(kcp, ClientChallenge, ClientResponse("", ClientChallenge), ValidKey(), out authorised);

            AssertFailed(reply, authorised, ErrorCode.AUTH_FAILED);
        }

        [Test]
        public void ObservedExchangeCannotBeReplayedOnAnotherConnectionAsScPlusCc()
        {
            // An observer who saw (sc, cc, cr) of a genuine exchange knows that cr = H("1" + key + sc + cc), which
            // is also H("1" + key + "" + (sc + cc)): a connection that has had no step 1 hashes with an empty
            // challenge, so the observed values replayed as cc' = sc + cc used to authorise it.
            KeyChallengeResponse genuine = new KeyChallengeResponse(1, new string[0]);
            string sc = Step1(genuine);
            string cr = ClientResponse(sc, ClientChallenge);
            bool authorised;
            Step2(genuine, ClientChallenge, cr, ValidKey(), out authorised);
            Assert.IsTrue(authorised, "the genuine exchange itself must work");

            KeyChallengeResponse attacker = new KeyChallengeResponse(1, new string[0]);
            KPRPCMessage reply = Step2(attacker, sc + ClientChallenge, cr, ValidKey(), out authorised);

            AssertFailed(reply, authorised, ErrorCode.AUTH_FAILED);
        }

        [Test]
        public void ChallengeCannotBeUsedTwice()
        {
            KeyChallengeResponse kcp = new KeyChallengeResponse(1, new string[0]);
            string sc = Step1(kcp);
            string cr = ClientResponse(sc, ClientChallenge);
            bool authorised;

            Step2(kcp, ClientChallenge, cr, ValidKey(), out authorised);
            Assert.IsTrue(authorised);
            Assert.IsFalse(kcp.ChallengeIssued, "the challenge is consumed by step 2");

            KPRPCMessage replay = Step2(kcp, ClientChallenge, cr, ValidKey(), out authorised);
            AssertFailed(replay, authorised, ErrorCode.AUTH_FAILED);
        }

        [Test]
        public void ChallengeIsConsumedByAFailedAttemptToo()
        {
            KeyChallengeResponse kcp = new KeyChallengeResponse(1, new string[0]);
            string sc = Step1(kcp);
            bool authorised;

            KPRPCMessage wrong = Step2(kcp, ClientChallenge, ClientResponse(sc, "different"), ValidKey(), out authorised);
            AssertFailed(wrong, authorised, ErrorCode.AUTH_FAILED);
            Assert.IsFalse(kcp.ChallengeIssued);

            // so a second guess, even a correct one, needs a fresh step 1
            KPRPCMessage retry = Step2(kcp, ClientChallenge, ClientResponse(sc, ClientChallenge), ValidKey(), out authorised);
            AssertFailed(retry, authorised, ErrorCode.AUTH_FAILED);
        }

        [Test]
        public void NewStep1ReplacesTheOutstandingChallenge()
        {
            KeyChallengeResponse kcp = new KeyChallengeResponse(1, new string[0]);
            string first = Step1(kcp);
            string second = Step1(kcp);
            Assert.AreNotEqual(first, second);
            bool authorised;

            KPRPCMessage reply = Step2(kcp, ClientChallenge, ClientResponse(first, ClientChallenge), ValidKey(), out authorised);

            AssertFailed(reply, authorised, ErrorCode.AUTH_FAILED);
        }

        [Test]
        public void ClearChallengeForgetsIt()
        {
            KeyChallengeResponse kcp = new KeyChallengeResponse(1, new string[0]);
            string sc = Step1(kcp);
            kcp.ClearChallenge();
            bool authorised;

            KPRPCMessage reply = Step2(kcp, ClientChallenge, ClientResponse(sc, ClientChallenge), ValidKey(), out authorised);

            AssertFailed(reply, authorised, ErrorCode.AUTH_FAILED);
        }

        [Test]
        public void KeyThatExpiredSinceStep1IsRefused()
        {
            KeyChallengeResponse kcp = new KeyChallengeResponse(1, new string[0]);
            string sc = Step1(kcp);
            bool authorised;

            KPRPCMessage reply = Step2(kcp, ClientChallenge, ClientResponse(sc, ClientChallenge),
                TestConnection.Key("alice", Key, Now.AddSeconds(-1)), out authorised);

            AssertFailed(reply, authorised, ErrorCode.AUTH_EXPIRED);
            Assert.IsFalse(kcp.ChallengeIssued);
        }

        [Test]
        public void KeyExpiringExactlyNowIsStillAccepted()
        {
            // same boundary as step 1 (expired means AuthExpires < now)
            KeyChallengeResponse kcp = new KeyChallengeResponse(1, new string[0]);
            string sc = Step1(kcp);
            bool authorised;

            Step2(kcp, ClientChallenge, ClientResponse(sc, ClientChallenge), TestConnection.Key("alice", Key, Now), out authorised);

            Assert.IsTrue(authorised);
        }

        [Test]
        public void MissingKeyContainerIsRefusedNotDereferenced()
        {
            KeyChallengeResponse kcp = new KeyChallengeResponse(1, new string[0]);
            string sc = Step1(kcp);
            bool authorised = true;
            KPRPCMessage reply = null;

            Assert.DoesNotThrow(() => reply = Step2(kcp, ClientChallenge, ClientResponse(sc, ClientChallenge), null, out authorised));

            AssertFailed(reply, authorised, ErrorCode.AUTH_FAILED);
            Assert.IsFalse(kcp.ChallengeIssued);
        }

        [Test]
        public void KeyContainerWithNoKeyIsRefused()
        {
            KeyChallengeResponse kcp = new KeyChallengeResponse(1, new string[0]);
            string sc = Step1(kcp);
            bool authorised;

            KPRPCMessage reply = Step2(kcp, ClientChallenge, ClientResponse(sc, ClientChallenge),
                TestConnection.Key("alice", null, Now.AddDays(1)), out authorised);

            AssertFailed(reply, authorised, ErrorCode.AUTH_FAILED);
        }

        // ---- on a connection ----

        private static string KeyMessage(string username, string cc, string cr)
        {
            KPRPCMessage m = new KPRPCMessage();
            m.protocol = "setup";
            m.key = new KeyParams();
            m.key.username = username;
            m.key.cc = cc;
            m.key.cr = cr;
            m.key.securityLevel = 2;
            return JsonConvert.ExportToString(m);
        }

        private static void Receive(KeePassRPCClientConnection conn, string username, string cc, string cr)
        {
            KPRPCMessage m = (KPRPCMessage)JsonConvert.Import(typeof(KPRPCMessage), KeyMessage(username, cc, cr));
            TestConnection.Call(conn, "KPRPCReceiveSetup", m);
        }

        [Test]
        public void Connection_IdentifyThenReplayedKeyResponse_IsNotAuthorised()
        {
            // The attack: an identify (which needs no secret) sets a username on the connection, then an observed
            // (sc, cc, cr) is replayed as cc' = sc + cc without any step 1 on this connection.
            RecordingSocket socket = new RecordingSocket();
            KeePassRPCClientConnection conn = TestConnection.Make(socket, false, ValidKey());
            TestConnection.Set(conn, "userName", "alice");
            string sc = "987654321";

            Receive(conn, null, sc + ClientChallenge, ClientResponse(sc, ClientChallenge));

            Assert.IsFalse(conn.Authorised);
            Assert.AreEqual(1, socket.Sent.Count);
            Assert.AreEqual(ErrorCode.AUTH_FAILED, socket.LastSent().error.code);
        }

        [Test]
        public void Connection_Step1_DoesNotTouchTheUsernameSetByIdentify()
        {
            RecordingSocket socket = new RecordingSocket();
            KeePassRPCClientConnection conn = TestConnection.Make(socket, false, ValidKey());
            TestConnection.Set(conn, "userName", "attacker-chosen");
            TestConnection.Set(conn, "_keyUserName", "alice");

            Receive(conn, "alice", null, null);

            Assert.AreEqual("attacker-chosen", TestConnection.Get<string>(conn, "userName"));
            Assert.AreEqual("alice", TestConnection.Get<string>(conn, "_keyUserName"));
            Assert.AreEqual(1, socket.Sent.Count);
            Assert.IsNotEmpty(socket.LastSent().key.sc, "step 1 should have issued a challenge");
        }

        [Test]
        public void Connection_Step2_UsesTheChallengeOfThisConnectionsStep1()
        {
            // Everything but the final promotion, which needs the running plugin
            RecordingSocket socket = new RecordingSocket();
            KeePassRPCClientConnection conn = TestConnection.Make(socket, false, ValidKey());
            TestConnection.Set(conn, "_keyUserName", "alice");
            Receive(conn, "alice", null, null);
            string sc = socket.LastSent().key.sc;

            // wrong response: refused, and the challenge is gone
            Receive(conn, null, ClientChallenge, ClientResponse(sc, "other"));
            Assert.IsFalse(conn.Authorised);
            Assert.AreEqual(ErrorCode.AUTH_FAILED, socket.LastSent().error.code);

            // the right response to the old challenge no longer works either
            Receive(conn, null, ClientChallenge, ClientResponse(sc, ClientChallenge));
            Assert.IsFalse(conn.Authorised);
            Assert.AreEqual(ErrorCode.AUTH_FAILED, socket.LastSent().error.code);
        }

        [Test]
        public void Connection_Step1_ForADifferentUsername_DropsTheCachedKeyContainer()
        {
            // Alice's key container is cached. A step 1 for bob must not be answered from it; it has to look
            // for bob's own (there is none to find in this test, so it is refused).
            RecordingSocket socket = new RecordingSocket();
            KeePassRPCClientConnection conn = TestConnection.Make(socket, false, ValidKey());
            TestConnection.Set(conn, "_keyUserName", "alice");

            Receive(conn, "bob", null, null);

            Assert.IsNull(TestConnection.Get<KeyContainerClass>(conn, "_keyContainer"));
            Assert.IsNull(TestConnection.Get<string>(conn, "_keyUserName"));
            Assert.AreEqual(ErrorCode.AUTH_FAILED, socket.LastSent().error.code);
            StringAssert.Contains("Stored key not found", socket.LastSent().error.messageParams[0]);
        }

        [Test]
        public void Connection_Step1_ForTheSameUsername_KeepsTheCachedKeyContainer()
        {
            RecordingSocket socket = new RecordingSocket();
            KeyContainerClass kc = ValidKey();
            KeePassRPCClientConnection conn = TestConnection.Make(socket, false, kc);
            TestConnection.Set(conn, "_keyUserName", "alice");

            Receive(conn, "alice", null, null);

            Assert.AreSame(kc, TestConnection.Get<KeyContainerClass>(conn, "_keyContainer"));
        }

        [Test]
        public void Connection_Step1_UsernameMismatch_ForgetsTheClaimAndTheChallenge()
        {
            RecordingSocket socket = new RecordingSocket();
            KeePassRPCClientConnection conn = TestConnection.Make(socket, false, TestConnection.Key("someone-else", Key, Now.AddDays(1)));

            Receive(conn, "alice", null, null);

            Assert.IsNull(TestConnection.Get<string>(conn, "_keyUserName"));
            Assert.IsNull(TestConnection.Get<KeyContainerClass>(conn, "_keyContainer"));
            Assert.AreEqual(ErrorCode.AUTH_FAILED, socket.LastSent().error.code);
            Assert.IsFalse(TestConnection.Get<KeyChallengeResponse>(conn, "_kcp").ChallengeIssued);
        }

        [Test]
        public void Connection_SecurityLevelTooLow_RepliesThenClosesTheSocket()
        {
            RecordingSocket socket = new RecordingSocket();
            KeePassRPCClientConnection conn = TestConnection.Make(socket, false, ValidKey());
            TestConnection.Set(conn, "securityLevelClientMinimum", 2);
            KPRPCMessage m = (KPRPCMessage)JsonConvert.Import(typeof(KPRPCMessage),
                "{\"protocol\":\"setup\",\"key\":{\"username\":\"alice\",\"securityLevel\":1}}");

            TestConnection.Call(conn, "KPRPCReceiveSetup", m);

            Assert.AreEqual(new[] { "send", "close" }, socket.Events.ToArray());
            Assert.AreEqual(ErrorCode.AUTH_CLIENT_SECURITY_LEVEL_TOO_LOW, socket.LastSent().error.code);
        }

        [Test]
        public void Connection_SrpSecurityLevelTooLow_RepliesThenClosesTheSocket()
        {
            RecordingSocket socket = new RecordingSocket();
            KeePassRPCClientConnection conn = TestConnection.Make(socket, false, null);
            TestConnection.Set(conn, "securityLevelClientMinimum", 2);
            KPRPCMessage m = (KPRPCMessage)JsonConvert.Import(typeof(KPRPCMessage),
                "{\"protocol\":\"setup\",\"srp\":{\"stage\":\"identifyToServer\",\"I\":\"x\",\"A\":\"1\",\"securityLevel\":1}}");

            TestConnection.Call(conn, "KPRPCReceiveSetup", m);

            Assert.AreEqual(new[] { "send", "close" }, socket.Events.ToArray());
            Assert.AreEqual(ErrorCode.AUTH_CLIENT_SECURITY_LEVEL_TOO_LOW, socket.LastSent().error.code);
        }

        [Test]
        public void Connection_StoredKeyNotFound_RepliesThenClosesTheSocket()
        {
            // security level 0 stores no key anywhere, so there is nothing to find (and no plugin is needed to say so)
            RecordingSocket socket = new RecordingSocket();
            KeePassRPCClientConnection conn = TestConnection.Make(socket, false, null);

            Receive(conn, "alice", null, null);

            Assert.AreEqual(new[] { "send", "close" }, socket.Events.ToArray());
            Assert.AreEqual(ErrorCode.AUTH_FAILED, socket.LastSent().error.code);
            StringAssert.Contains("Stored key not found", socket.LastSent().error.messageParams[0]);
        }

        [Test]
        public void Connection_KeyMessageWithNoKeyMember_IsRefusedNotDereferenced()
        {
            RecordingSocket socket = new RecordingSocket();
            KeePassRPCClientConnection conn = TestConnection.Make(socket, false, null);
            KPRPCMessage m = (KPRPCMessage)JsonConvert.Import(typeof(KPRPCMessage), "{\"protocol\":\"setup\"}");

            Assert.DoesNotThrow(() => TestConnection.Call(conn, "KPRPCReceiveSetup", m));

            Assert.AreEqual(ErrorCode.INVALID_MESSAGE, socket.LastSent().error.code);
        }
    }
}
