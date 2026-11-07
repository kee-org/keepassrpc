using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Fleck2;
using Fleck2.Interfaces;
using Jayrock.Json.Conversion;
using KeePassRPC;
using KeePassRPC.Models.DataExchange;
using NUnit.Framework;

namespace KeePassRPCTest
{
    [TestFixture]
    public class PairingTimeoutTests
    {
        private const string Code = "h7y8b";
        private static readonly TimeSpan Timeout = SrpPairing.DefaultPairingTimeout;

        private class FakeClock
        {
            public DateTime Now = new DateTime(2024, 1, 1, 12, 0, 0, DateTimeKind.Utc);
            public DateTime Read() { return Now; }
            public void Advance(TimeSpan t) { Now = Now + t; }
        }

        private class Handshake
        {
            public FakeClock Clock;
            public SrpPairing Pairing;
            public SrpClientHelper Client;
            public string M;
        }

        private static Handshake StartHandshake()
        {
            Handshake h = new Handshake();
            h.Clock = new FakeClock();
            h.Pairing = new SrpPairing(Timeout, h.Clock.Read);
            Identify(h);
            return h;
        }

        private static void Identify(Handshake h)
        {
            h.Client = new SrpClientHelper("client-id", Code);
            Assert.IsNull(h.Pairing.Identify(h.Client.I, h.Client.A, Code));
            h.M = h.Client.CalculateProof(h.Pairing.Salt, h.Pairing.ServerPublicKey);
        }

        // ---- SrpPairing ----

        [Test]
        public void DefaultTimeoutIsTenMinutes()
        {
            Assert.AreEqual(TimeSpan.FromMinutes(10), SrpPairing.DefaultPairingTimeout);
            Assert.AreEqual(SrpPairing.DefaultPairingTimeout, new SrpPairing().PairingTimeout);
        }

        [Test]
        public void ProofJustBeforeTimeoutAuthenticates()
        {
            Handshake h = StartHandshake();
            h.Clock.Advance(Timeout - TimeSpan.FromMilliseconds(1));

            SrpProofResult result = h.Pairing.VerifyProof(h.M);

            Assert.IsTrue(result.Authenticated);
            Assert.IsNull(result.Error);
            Assert.IsFalse(result.DisconnectRequired);
            Assert.IsNotEmpty(h.Pairing.Key);
        }

        [Test]
        public void ProofAfterTimeoutFailsWithAuthExpiredAndDisconnects()
        {
            Handshake h = StartHandshake();
            h.Clock.Advance(Timeout + TimeSpan.FromMilliseconds(1));

            SrpProofResult result = h.Pairing.VerifyProof(h.M);

            Assert.IsFalse(result.Authenticated);
            Assert.IsNull(result.M2);
            Assert.IsNotNull(result.Error);
            Assert.AreEqual(ErrorCode.AUTH_EXPIRED, result.Error.code);
            Assert.IsTrue(result.DisconnectRequired);
        }

        [Test]
        public void ProofExactlyAtTimeoutIsExpired()
        {
            Handshake h = StartHandshake();
            h.Clock.Advance(Timeout);

            SrpProofResult result = h.Pairing.VerifyProof(h.M);

            Assert.IsFalse(result.Authenticated);
            Assert.AreEqual(ErrorCode.AUTH_EXPIRED, result.Error.code);
        }

        [Test]
        public void EmptyProofAfterTimeoutIsExpiredNotMissingParameter()
        {
            Handshake h = StartHandshake();
            h.Clock.Advance(Timeout + TimeSpan.FromSeconds(1));

            SrpProofResult result = h.Pairing.VerifyProof("");

            Assert.AreEqual(ErrorCode.AUTH_EXPIRED, result.Error.code);
            Assert.IsTrue(result.DisconnectRequired);
        }

        [Test]
        public void CorrectProofNoLongerAuthenticatesAfterExpiredProofEvenIfClockMovesBack()
        {
            Handshake h = StartHandshake();
            h.Clock.Advance(Timeout + TimeSpan.FromSeconds(1));
            h.Pairing.VerifyProof(h.M);

            // state was discarded, so a retry fails whatever the clock says
            h.Clock.Now = h.Clock.Now - Timeout;
            SrpProofResult retry = h.Pairing.VerifyProof(h.M);

            Assert.IsFalse(retry.Authenticated);
            Assert.AreEqual(ErrorCode.AUTH_FAILED, retry.Error.code);
            Assert.IsTrue(retry.DisconnectRequired);
            Assert.Throws<System.Security.Authentication.AuthenticationException>(() => { var k = h.Pairing.Key; });
        }

        [Test]
        public void ExpireIfOverdue_BeforeTimeout_DoesNothing()
        {
            Handshake h = StartHandshake();
            h.Clock.Advance(Timeout - TimeSpan.FromSeconds(1));

            Assert.IsFalse(h.Pairing.ExpireIfOverdue());

            Assert.IsTrue(h.Pairing.VerifyProof(h.M).Authenticated, "handshake must still be usable");
        }

        [Test]
        public void ExpireIfOverdue_AfterTimeout_DiscardsHandshakeOnce()
        {
            Handshake h = StartHandshake();
            h.Clock.Advance(Timeout + TimeSpan.FromSeconds(1));

            Assert.IsTrue(h.Pairing.ExpireIfOverdue());
            Assert.IsFalse(h.Pairing.ExpireIfOverdue(), "already discarded");

            // the correct proof can no longer authenticate, even with the clock rewound
            h.Clock.Now = h.Clock.Now - Timeout;
            SrpProofResult result = h.Pairing.VerifyProof(h.M);
            Assert.IsFalse(result.Authenticated);
            Assert.IsTrue(result.DisconnectRequired);
            Assert.Throws<System.Security.Authentication.AuthenticationException>(() => { var k = h.Pairing.Key; });
        }

        [Test]
        public void ExpireIfOverdue_WithoutHandshake_DoesNothing()
        {
            FakeClock clock = new FakeClock();
            SrpPairing pairing = new SrpPairing(Timeout, clock.Read);
            clock.Advance(Timeout + Timeout);

            Assert.IsFalse(pairing.ExpireIfOverdue());
        }

        [Test]
        public void ExpireIfOverdue_AfterSuccessfulAuth_DoesNothingAndKeyStillWorks()
        {
            Handshake h = StartHandshake();
            Assert.IsTrue(h.Pairing.VerifyProof(h.M).Authenticated);
            string key = h.Pairing.Key;
            h.Clock.Advance(Timeout + Timeout);

            Assert.IsFalse(h.Pairing.ExpireIfOverdue());

            Assert.AreEqual(key, h.Pairing.Key);
        }

        [Test]
        public void ExpireIfOverdue_AfterFailedProof_DoesNothing()
        {
            Handshake h = StartHandshake();
            h.Pairing.VerifyProof("0123456789abcdef");
            h.Clock.Advance(Timeout + Timeout);

            Assert.IsFalse(h.Pairing.ExpireIfOverdue());
        }

        [Test]
        public void IdentifyAfterExpiryGetsAFreshWindow()
        {
            Handshake h = StartHandshake();
            h.Clock.Advance(Timeout + TimeSpan.FromSeconds(1));
            Assert.IsTrue(h.Pairing.ExpireIfOverdue());

            Identify(h);
            // a stale timer firing now must not touch the new handshake
            Assert.IsFalse(h.Pairing.ExpireIfOverdue());
            h.Clock.Advance(Timeout - TimeSpan.FromSeconds(1));

            Assert.IsTrue(h.Pairing.VerifyProof(h.M).Authenticated);
        }

        [Test]
        public void IdentifyAfterExpiredProofGetsAFreshWindow()
        {
            Handshake h = StartHandshake();
            h.Clock.Advance(Timeout + TimeSpan.FromSeconds(1));
            Assert.AreEqual(ErrorCode.AUTH_EXPIRED, h.Pairing.VerifyProof(h.M).Error.code);

            Identify(h);
            h.Clock.Advance(Timeout - TimeSpan.FromSeconds(1));

            Assert.IsTrue(h.Pairing.VerifyProof(h.M).Authenticated);
        }

        [Test]
        public void ReIdentifyRestartsTheWindow()
        {
            Handshake h = StartHandshake();
            h.Clock.Advance(Timeout - TimeSpan.FromSeconds(10));

            Identify(h); // second identify at 2:50
            h.Clock.Advance(TimeSpan.FromSeconds(30)); // 3:20 since the first, 0:30 since the second

            Assert.IsFalse(h.Pairing.ExpireIfOverdue());
            Assert.IsTrue(h.Pairing.VerifyProof(h.M).Authenticated);
        }

        // ---- connection timer callback ----

        private class RecordingSocket : IWebSocketConnection
        {
            public readonly List<string> Events = new List<string>();
            public readonly List<string> Sent = new List<string>();
            public bool ThrowOnSend;

            public Fleck2Extensions.Action OnOpen { get; set; }
            public Fleck2Extensions.Action OnClose { get; set; }
            public Action<string> OnMessage { get; set; }
            public Action<byte[]> OnBinary { get; set; }
            public Action<Exception> OnError { get; set; }
            public IWebSocketConnectionInfo ConnectionInfo { get { return null; } }

            public void Send(string message)
            {
                Events.Add("send");
                if (ThrowOnSend) throw new ObjectDisposedException("socket");
                Sent.Add(message);
            }

            public void Send(byte[] message) { }
            public void Close() { Events.Add("close"); }
        }

        private static KeePassRPCClientConnection MakeConnection(IWebSocketConnection socket, SrpPairing pairing)
        {
            object conn = FormatterServices.GetUninitializedObject(typeof(KeePassRPCClientConnection));
            SetField(conn, "_webSocketConnection", socket);
            SetField(conn, "_srpPairing", pairing);
            return (KeePassRPCClientConnection)conn;
        }

        private static void SetField(object target, string name, object value)
        {
            FieldInfo f = typeof(KeePassRPCClientConnection).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(f, name + " field not found");
            f.SetValue(target, value);
        }

        [Test]
        public void TimerCallback_AfterTimeout_SendsAuthExpiredThenCloses()
        {
            Handshake h = StartHandshake();
            RecordingSocket socket = new RecordingSocket();
            KeePassRPCClientConnection conn = MakeConnection(socket, h.Pairing);
            h.Clock.Advance(Timeout + TimeSpan.FromSeconds(1));

            conn.OnPairingTimeout();

            Assert.AreEqual(new[] { "send", "close" }, socket.Events.ToArray());
            KPRPCMessage msg = (KPRPCMessage)JsonConvert.Import(typeof(KPRPCMessage), socket.Sent[0]);
            Assert.AreEqual("setup", msg.protocol);
            Assert.IsNotNull(msg.error);
            Assert.AreEqual(ErrorCode.AUTH_EXPIRED, msg.error.code);
            Assert.IsFalse(h.Pairing.VerifyProof(h.M).Authenticated, "handshake must be dead");
        }

        [Test]
        public void TimerCallback_BeforeTimeout_DoesNothing()
        {
            Handshake h = StartHandshake();
            RecordingSocket socket = new RecordingSocket();
            KeePassRPCClientConnection conn = MakeConnection(socket, h.Pairing);
            h.Clock.Advance(Timeout - TimeSpan.FromSeconds(1));

            conn.OnPairingTimeout();

            Assert.IsEmpty(socket.Events);
            Assert.IsTrue(h.Pairing.VerifyProof(h.M).Authenticated);
        }

        [Test]
        public void TimerCallback_AfterAuthentication_DoesNothing()
        {
            Handshake h = StartHandshake();
            Assert.IsTrue(h.Pairing.VerifyProof(h.M).Authenticated);
            RecordingSocket socket = new RecordingSocket();
            KeePassRPCClientConnection conn = MakeConnection(socket, h.Pairing);
            conn.Authorised = true;
            h.Clock.Advance(Timeout + Timeout);

            conn.OnPairingTimeout();

            Assert.IsEmpty(socket.Events);
        }

        [Test]
        public void TimerCallback_AuthorisedConnection_DoesNothingEvenIfOverdue()
        {
            Handshake h = StartHandshake();
            RecordingSocket socket = new RecordingSocket();
            KeePassRPCClientConnection conn = MakeConnection(socket, h.Pairing);
            conn.Authorised = true;
            h.Clock.Advance(Timeout + Timeout);

            conn.OnPairingTimeout();

            Assert.IsEmpty(socket.Events);
        }

        [Test]
        public void TimerCallback_SendFails_StillClosesAndDoesNotThrow()
        {
            Handshake h = StartHandshake();
            RecordingSocket socket = new RecordingSocket();
            socket.ThrowOnSend = true;
            KeePassRPCClientConnection conn = MakeConnection(socket, h.Pairing);
            h.Clock.Advance(Timeout + TimeSpan.FromSeconds(1));

            Assert.DoesNotThrow(() => conn.OnPairingTimeout());

            Assert.AreEqual(new[] { "send", "close" }, socket.Events.ToArray());
        }

        [Test]
        public void TimerCallback_NoPairing_DoesNothing()
        {
            RecordingSocket socket = new RecordingSocket();
            KeePassRPCClientConnection conn = MakeConnection(socket, null);

            Assert.DoesNotThrow(() => conn.OnPairingTimeout());
            Assert.IsEmpty(socket.Events);
        }

        [Test]
        public void TimerCallback_FiredTwice_OnlySendsOnce()
        {
            Handshake h = StartHandshake();
            RecordingSocket socket = new RecordingSocket();
            KeePassRPCClientConnection conn = MakeConnection(socket, h.Pairing);
            h.Clock.Advance(Timeout + TimeSpan.FromSeconds(1));

            conn.OnPairingTimeout();
            conn.OnPairingTimeout();

            Assert.AreEqual(new[] { "send", "close" }, socket.Events.ToArray());
        }
    }
}
