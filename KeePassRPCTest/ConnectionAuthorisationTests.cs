using System;
using System.Text;
using Jayrock.Json.Conversion;
using Jayrock.JsonRpc;
using KeePassRPC;
using KeePassRPC.Models.DataExchange;
using NUnit.Framework;

namespace KeePassRPCTest
{
    /// <summary>
    /// Message authentication and the rules about when a connection may send JSON-RPC, plus the pairing dialog
    /// housekeeping that happens on the connection.
    /// </summary>
    [TestFixture]
    public class ConnectionAuthorisationTests
    {
        private const string Key = "5feceb66ffc86f38d952786c6d696c79c2dbc239dd4e91b46729d73a27fb57e9";

        public class PingService : JsonRpcService
        {
            public int Calls;

            [JsonRpcMethod("Ping")]
            public string Ping()
            {
                Calls++;
                return "pong";
            }
        }

        private static KeePassRPCClientConnection MakeConnection(RecordingSocket socket, bool authorised)
        {
            return TestConnection.Make(socket, authorised,
                TestConnection.Key("alice", Key, DateTime.UtcNow.AddDays(1)));
        }

        private static string Tamper(string base64)
        {
            byte[] bytes = Convert.FromBase64String(base64);
            bytes[bytes.Length - 1] ^= 1;
            return Convert.ToBase64String(bytes);
        }

        private static JSONRPCContainer Encrypted(KeePassRPCClientConnection conn, string json)
        {
            JSONRPCContainer c = conn.Encrypt(json);
            Assert.IsNotNull(c);
            return c;
        }

        // ---- MAC check ----

        [Test]
        public void Decrypt_GenuineMessage_RoundTrips()
        {
            KeePassRPCClientConnection conn = MakeConnection(new RecordingSocket(), true);
            Assert.AreEqual("{\"id\":1,\"method\":\"Ping\"}", conn.Decrypt(Encrypted(conn, "{\"id\":1,\"method\":\"Ping\"}")));
        }

        [Test]
        public void Decrypt_TamperedMac_IsRejected()
        {
            KeePassRPCClientConnection conn = MakeConnection(new RecordingSocket(), true);
            JSONRPCContainer c = Encrypted(conn, "{\"id\":1,\"method\":\"Ping\"}");
            c.hmac = Tamper(c.hmac);

            Assert.IsNull(conn.Decrypt(c));
        }

        [Test]
        public void Decrypt_TamperedMessage_IsRejected()
        {
            KeePassRPCClientConnection conn = MakeConnection(new RecordingSocket(), true);
            JSONRPCContainer c = Encrypted(conn, "{\"id\":1,\"method\":\"Ping\"}");
            c.message = Tamper(c.message);

            Assert.IsNull(conn.Decrypt(c));
        }

        [Test]
        public void Decrypt_MacOfTheWrongLength_IsRejected()
        {
            KeePassRPCClientConnection conn = MakeConnection(new RecordingSocket(), true);
            JSONRPCContainer c = Encrypted(conn, "{\"id\":1,\"method\":\"Ping\"}");
            byte[] mac = Convert.FromBase64String(c.hmac);

            c.hmac = Convert.ToBase64String(mac, 0, mac.Length - 1);
            Assert.IsNull(conn.Decrypt(c), "truncated");

            byte[] longer = new byte[mac.Length + 1];
            Array.Copy(mac, longer, mac.Length);
            c.hmac = Convert.ToBase64String(longer);
            Assert.IsNull(conn.Decrypt(c), "extended");
        }

        [TestCase("not base64 at all!")]
        [TestCase("abc")]
        [TestCase("====")]
        [TestCase("a\u0000b")]
        public void Decrypt_MacThatIsNotBase64_IsRejectedWithoutThrowing(string hmac)
        {
            KeePassRPCClientConnection conn = MakeConnection(new RecordingSocket(), true);
            JSONRPCContainer c = Encrypted(conn, "{\"id\":1,\"method\":\"Ping\"}");
            c.hmac = hmac;

            string result = "not set";
            Assert.DoesNotThrow(() => result = conn.Decrypt(c));
            Assert.IsNull(result);
        }

        [Test]
        public void Decrypt_NoKeyAvailable_ReturnsNull()
        {
            KeePassRPCClientConnection genuine = MakeConnection(new RecordingSocket(), true);
            JSONRPCContainer c = Encrypted(genuine, "{\"id\":1,\"method\":\"Ping\"}");

            // an unauthorised connection that never claimed a username has no key to decrypt with
            KeePassRPCClientConnection stranger = TestConnection.Make(new RecordingSocket(), false, null);
            Assert.IsNull(stranger.Decrypt(c));
        }

        [Test]
        public void Decrypt_NullContainer_ReturnsNull()
        {
            Assert.IsNull(MakeConnection(new RecordingSocket(), true).Decrypt(null));
        }

        // ---- no JSON-RPC before authorisation ----

        private static void ReceiveJsonRpc(KeePassRPCClientConnection conn, JSONRPCContainer container, PingService service)
        {
            TestConnection.Call(conn, "KPRPCReceiveJSONRPC", container, service);
        }

        [Test]
        public void JsonRpc_BeforeAuthorisation_IsRefusedWithAuthFailedAndNotDispatched()
        {
            // A key is on hand and the request is perfectly encrypted with it: that is not enough
            RecordingSocket socket = new RecordingSocket();
            KeePassRPCClientConnection conn = MakeConnection(socket, false);
            TestConnection.Set(conn, "userName", "alice");
            TestConnection.Set(conn, "_keyUserName", "alice");
            PingService service = new PingService();

            ReceiveJsonRpc(conn, Encrypted(conn, "{\"id\":1,\"method\":\"Ping\"}"), service);

            Assert.AreEqual(0, service.Calls);
            Assert.AreEqual(1, socket.Sent.Count);
            KPRPCMessage reply = socket.LastSent();
            Assert.AreEqual("error", reply.protocol);
            Assert.AreEqual(ErrorCode.AUTH_FAILED, reply.error.code);
            Assert.AreEqual("Not authorised", reply.error.messageParams[0]);
            Assert.AreEqual(0, socket.CloseCount);
        }

        [Test]
        public void JsonRpc_BeforeAuthorisation_AnythingAtAllIsRefused()
        {
            RecordingSocket socket = new RecordingSocket();
            KeePassRPCClientConnection conn = MakeConnection(socket, false);
            PingService service = new PingService();

            Assert.DoesNotThrow(() => ReceiveJsonRpc(conn, null, service));

            Assert.AreEqual(ErrorCode.AUTH_FAILED, socket.LastSent().error.code);
            Assert.AreEqual(0, service.Calls);
        }

        [Test]
        public void JsonRpc_WhenAuthorised_IsDispatchedAndAnswered()
        {
            RecordingSocket socket = new RecordingSocket();
            KeePassRPCClientConnection conn = MakeConnection(socket, true);
            PingService service = new PingService();

            ReceiveJsonRpc(conn, Encrypted(conn, "{\"id\":1,\"method\":\"Ping\"}"), service);

            Assert.AreEqual(1, service.Calls);
            KPRPCMessage reply = socket.LastSent();
            Assert.AreEqual("jsonrpc", reply.protocol);
            StringAssert.Contains("\"result\":\"pong\"", conn.Decrypt(reply.jsonrpc));
        }

        [Test]
        public void JsonRpc_MissingJsonrpcMember_IsDroppedWithoutReply()
        {
            RecordingSocket socket = new RecordingSocket();
            KeePassRPCClientConnection conn = MakeConnection(socket, true);

            Assert.DoesNotThrow(() => ReceiveJsonRpc(conn, null, new PingService()));

            Assert.AreEqual(0, socket.Sent.Count);
        }

        [Test]
        public void JsonRpc_MembersMissingFromTheContainer_AreDroppedWithoutReply()
        {
            RecordingSocket socket = new RecordingSocket();
            KeePassRPCClientConnection conn = MakeConnection(socket, true);

            Assert.DoesNotThrow(() => ReceiveJsonRpc(conn, new JSONRPCContainer(), new PingService()));

            Assert.AreEqual(0, socket.Sent.Count);
        }

        [Test]
        public void JsonRpc_BadMac_IsDroppedWithoutReplyOrDispatch()
        {
            RecordingSocket socket = new RecordingSocket();
            KeePassRPCClientConnection conn = MakeConnection(socket, true);
            PingService service = new PingService();
            JSONRPCContainer c = Encrypted(conn, "{\"id\":1,\"method\":\"Ping\"}");
            c.hmac = Tamper(c.hmac);

            Assert.DoesNotThrow(() => ReceiveJsonRpc(conn, c, service));

            Assert.AreEqual(0, socket.Sent.Count);
            Assert.AreEqual(0, service.Calls);
        }

        [Test]
        public void JsonRpc_DecryptThatCannotSucceed_NeverReachesTheParser()
        {
            // Valid MAC, valid base64, but not decryptable: Decrypt returns null and StringReader(null) would throw
            RecordingSocket socket = new RecordingSocket();
            KeePassRPCClientConnection conn = MakeConnection(socket, true);
            JSONRPCContainer c = Encrypted(conn, "{\"id\":1,\"method\":\"Ping\"}");
            c.iv = "";

            Assert.DoesNotThrow(() => ReceiveJsonRpc(conn, c, new PingService()));

            Assert.AreEqual(0, socket.Sent.Count);
        }

        // Jayrock lets these two escape from Process: no id (it does not support notifications), no method name
        [TestCase("{}")]
        [TestCase("{\"method\":\"Ping\"}")]
        [TestCase("{\"id\":1}")]
        public void JsonRpc_RequestThatIsNotACall_IsDroppedWithoutReply(string request)
        {
            RecordingSocket socket = new RecordingSocket();
            KeePassRPCClientConnection conn = MakeConnection(socket, true);
            PingService service = new PingService();

            Assert.DoesNotThrow(() => ReceiveJsonRpc(conn, Encrypted(conn, request), service));

            Assert.AreEqual(0, socket.Sent.Count, "no reply is sent");
            Assert.AreEqual(0, service.Calls);
        }

        [Test]
        public void JsonRpc_ConnectionStillWorksAfterADroppedRequest()
        {
            RecordingSocket socket = new RecordingSocket();
            KeePassRPCClientConnection conn = MakeConnection(socket, true);
            PingService service = new PingService();

            ReceiveJsonRpc(conn, Encrypted(conn, "{}"), service);
            ReceiveJsonRpc(conn, Encrypted(conn, "{\"id\":2,\"method\":\"Ping\"}"), service);

            Assert.AreEqual(1, service.Calls);
            Assert.AreEqual(1, socket.Sent.Count);
        }

        // ---- a failed re-identify leaves nothing running ----

        private static KPRPCMessage Identify(string I, string A)
        {
            KPRPCMessage m = new KPRPCMessage();
            m.protocol = "setup";
            m.srp = new SRPParams();
            m.srp.stage = "identifyToServer";
            m.srp.I = I;
            m.srp.A = A;
            m.srp.securityLevel = 2;
            m.clientDisplayName = "Test client";
            return m;
        }

        private static string IdentifyToServer(KeePassRPCClientConnection conn, KPRPCMessage m, out bool disconnect)
        {
            object[] args = new object[] { m, false };
            string reply = (string)TestConnection.Call(conn, "SRPIdentifyToServer", args);
            disconnect = (bool)args[1];
            return reply;
        }

        [TestCase("zz")]
        [TestCase("0")]
        [TestCase("-5")]
        public void FailedIdentify_StopsTheStalePairingTimer(string badA)
        {
            // A previous identify started a timer (and showed a dialog). A new identify that fails resets the SRP
            // state, so the timer has nothing left to do and OnPairingTimeout would return early, leaving the
            // dialog showing a code that can no longer work.
            RecordingSocket socket = new RecordingSocket();
            KeePassRPCClientConnection conn = MakeConnection(socket, false);
            System.Threading.Timer stale = new System.Threading.Timer(delegate { }, null, TimeSpan.FromHours(1), System.Threading.Timeout.InfiniteTimeSpan);
            TestConnection.Set(conn, "_pairingTimer", stale);
            bool disconnect;

            string reply = IdentifyToServer(conn, Identify("client", badA), out disconnect);

            KPRPCMessage m = (KPRPCMessage)JsonConvert.Import(typeof(KPRPCMessage), reply);
            Assert.AreEqual(ErrorCode.AUTH_INVALID_PARAM, m.error.code);
            Assert.IsNull(TestConnection.Get<System.Threading.Timer>(conn, "_pairingTimer"), "the timer must be stopped");
            Assert.IsFalse(disconnect, "the client may identify again on this connection");
            Assert.AreEqual(0, socket.CloseCount);
        }

        [Test]
        public void FailedIdentify_MissingA_StopsTheStalePairingTimer()
        {
            KeePassRPCClientConnection conn = MakeConnection(new RecordingSocket(), false);
            TestConnection.Set(conn, "_pairingTimer",
                new System.Threading.Timer(delegate { }, null, TimeSpan.FromHours(1), System.Threading.Timeout.InfiniteTimeSpan));
            bool disconnect;

            IdentifyToServer(conn, Identify("client", null), out disconnect);

            Assert.IsNull(TestConnection.Get<System.Threading.Timer>(conn, "_pairingTimer"));
        }
    }
}
