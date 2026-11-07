using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Fleck2;
using Fleck2.Interfaces;
using Jayrock.Json.Conversion;
using KeePassRPC;
using KeePassRPC.Models.DataExchange;
using NUnit.Framework;

namespace KeePassRPCTest
{
    [TestFixture]
    public class PairingThrottleTests
    {
        private class FakeClock
        {
            public DateTime Now = new DateTime(2024, 1, 1, 12, 0, 0, DateTimeKind.Utc);
            public DateTime Read() { return Now; }
            public void Advance(TimeSpan t) { Now = Now + t; }
            public void AdvanceSeconds(double s) { Advance(TimeSpan.FromSeconds(s)); }
        }

        private const int Free = PairingThrottle.DefaultFreeAttempts;

        private static PairingThrottle Make(FakeClock clock)
        {
            return new PairingThrottle(clock.Read, PairingThrottle.DefaultFreeAttempts,
                PairingThrottle.DefaultInitialCooldown, PairingThrottle.DefaultMaxCooldown, PairingThrottle.DefaultQuietReset);
        }

        private static bool Try(PairingThrottle t, out TimeSpan retryAfter)
        {
            return t.TryBeginAttempt(out retryAfter);
        }

        private static void AssertAllowed(PairingThrottle t, string why)
        {
            TimeSpan r;
            Assert.IsTrue(t.TryBeginAttempt(out r), why);
        }

        private static void AssertRejected(PairingThrottle t, double expectedSeconds, string why)
        {
            TimeSpan r;
            Assert.IsFalse(t.TryBeginAttempt(out r), why);
            Assert.AreEqual(expectedSeconds, r.TotalSeconds, 0.001, why + " (retryAfter)");
        }

        // ---- PairingThrottle ----

        [Test]
        public void Defaults_AreAsDesigned()
        {
            Assert.AreEqual(5, PairingThrottle.DefaultFreeAttempts);
            Assert.AreEqual(TimeSpan.FromSeconds(30), PairingThrottle.DefaultInitialCooldown);
            Assert.AreEqual(TimeSpan.FromMinutes(15), PairingThrottle.DefaultMaxCooldown);
            Assert.AreEqual(TimeSpan.FromHours(1), PairingThrottle.DefaultQuietReset);
        }

        [Test]
        public void FirstFiveAttemptsAreAllowedImmediately()
        {
            PairingThrottle t = Make(new FakeClock());
            for (int i = 1; i <= 5; i++) AssertAllowed(t, "attempt " + i);
        }

        [Test]
        public void AttemptAfterFreeAllowanceIsRejectedWithThirtySeconds()
        {
            PairingThrottle t = Make(new FakeClock());
            for (int i = 0; i < Free; i++) AssertAllowed(t, "free attempt");

            AssertRejected(t, 30, "first attempt beyond the free allowance");
        }

        [Test]
        public void RetryAfterShrinksAsTimePasses_AndAttemptAllowedAfterThirtySeconds()
        {
            FakeClock clock = new FakeClock();
            PairingThrottle t = Make(clock);
            for (int i = 0; i < Free; i++) AssertAllowed(t, "free attempt");

            clock.AdvanceSeconds(10);
            AssertRejected(t, 20, "after 10s");
            clock.AdvanceSeconds(19.5);
            AssertRejected(t, 0.5, "after 29.5s");
            clock.AdvanceSeconds(0.5);
            AssertAllowed(t, "after 30s");
        }

        [Test]
        public void CooldownDoublesForEachFurtherAllowedAttempt()
        {
            FakeClock clock = new FakeClock();
            PairingThrottle t = Make(clock);
            for (int i = 0; i < Free; i++) AssertAllowed(t, "free attempt");

            double[] cooldowns = { 30, 60, 120, 240, 480 };
            foreach (double c in cooldowns)
            {
                clock.AdvanceSeconds(c - 1);
                AssertRejected(t, 1, "1s short of " + c);
                clock.AdvanceSeconds(1);
                AssertAllowed(t, "after " + c);
            }
        }

        [Test]
        public void CooldownIsCappedAtFifteenMinutes()
        {
            FakeClock clock = new FakeClock();
            PairingThrottle t = Make(clock);
            for (int i = 0; i < Free; i++) AssertAllowed(t, "free attempt");
            foreach (double c in new double[] { 30, 60, 120, 240, 480 })
            {
                clock.AdvanceSeconds(c);
                AssertAllowed(t, "ramp up");
            }

            // next would be 960 s: capped at 900
            AssertRejected(t, 900, "capped");
            clock.AdvanceSeconds(900);
            AssertAllowed(t, "after cap");
            // and stays capped (also no overflow after very many attempts)
            for (int i = 0; i < 100; i++)
            {
                AssertRejected(t, 900, "still capped " + i);
                clock.AdvanceSeconds(900);
                AssertAllowed(t, "after cap again " + i);
                // quiet reset (1h) is never reached here since we attempt every 15 min
            }
        }

        [Test]
        public void RejectedAttemptsDoNotExtendTheCooldownOrCount()
        {
            FakeClock clock = new FakeClock();
            PairingThrottle t = Make(clock);
            for (int i = 0; i < Free; i++) AssertAllowed(t, "free attempt");

            // an attacker hammering the door every 5 s for 25 s
            for (int i = 0; i < 5; i++)
            {
                clock.AdvanceSeconds(5);
                TimeSpan r;
                Assert.IsFalse(Try(t, out r));
            }
            clock.AdvanceSeconds(5); // 30 s since the last allowed attempt
            AssertAllowed(t, "the real user gets in on time");
            // and the cooldown for the next is 60 s, not more (count was not inflated by rejections)
            AssertRejected(t, 60, "next cooldown");
        }

        [Test]
        public void RecordSuccessResetsEverything()
        {
            FakeClock clock = new FakeClock();
            PairingThrottle t = Make(clock);
            for (int i = 0; i < Free; i++) AssertAllowed(t, "free attempt");
            AssertRejected(t, 30, "throttled");

            t.RecordSuccess();

            for (int i = 0; i < Free; i++) AssertAllowed(t, "free again after success " + i);
            AssertRejected(t, 30, "back to the first cooldown");
        }

        [Test]
        public void QuietPeriodResetsTheCount()
        {
            FakeClock clock = new FakeClock();
            PairingThrottle t = Make(clock);
            for (int i = 0; i < Free; i++) AssertAllowed(t, "free attempt");
            clock.AdvanceSeconds(30);
            AssertAllowed(t, "first beyond the allowance"); // next cooldown would be 60 s

            clock.Advance(PairingThrottle.DefaultQuietReset - TimeSpan.FromSeconds(1));
            // not quiet long enough for a reset, but the cooldown is long over
            AssertAllowed(t, "second beyond the allowance"); // next cooldown is 120 s
            AssertRejected(t, 120, "no reset yet");

            clock.Advance(PairingThrottle.DefaultQuietReset);
            for (int i = 0; i < Free; i++) AssertAllowed(t, "free again after quiet period " + i);
            AssertRejected(t, 30, "fresh count");
        }

        [Test]
        public void RejectedAttemptsDoNotDelayTheQuietReset()
        {
            FakeClock clock = new FakeClock();
            PairingThrottle t = Make(clock);
            for (int i = 0; i < Free; i++) AssertAllowed(t, "free attempt");

            // rejected attempts at 20 s and 59m59s must not count as activity
            clock.AdvanceSeconds(20);
            TimeSpan r;
            Assert.IsFalse(Try(t, out r));
            clock.Advance(PairingThrottle.DefaultQuietReset - TimeSpan.FromSeconds(21));
            // allowed attempt at 59m59s (cooldown over); count -> Free + 1
            AssertAllowed(t, "allowed");
            clock.Advance(PairingThrottle.DefaultQuietReset);
            for (int i = 0; i < Free; i++) AssertAllowed(t, "reset happened, free attempt " + i);
            AssertRejected(t, 30, "count was reset to 0 then used up again");
        }

        [Test]
        public void ClockMovingBackwardsNeverGivesMoreThanTheCooldown()
        {
            FakeClock clock = new FakeClock();
            PairingThrottle t = Make(clock);
            for (int i = 0; i < Free; i++) AssertAllowed(t, "free attempt");

            clock.AdvanceSeconds(-3600);

            AssertRejected(t, 30, "clamped");
        }

        [Test]
        public void ConcurrentAttempts_NeverAllowMoreThanTheFreeAllowance()
        {
            FakeClock clock = new FakeClock();
            PairingThrottle t = Make(clock);
            int allowed = 0;

            Parallel.For(0, 200, new ParallelOptions { MaxDegreeOfParallelism = 16 }, i =>
            {
                TimeSpan r;
                if (t.TryBeginAttempt(out r)) Interlocked.Increment(ref allowed);
            });

            Assert.AreEqual(Free, allowed);
        }

        [Test]
        public void SystemClockConstructorWorks()
        {
            PairingThrottle t = new PairingThrottle();
            for (int i = 0; i < Free; i++) AssertAllowed(t, "free attempt");
            TimeSpan r;
            Assert.IsFalse(t.TryBeginAttempt(out r));
            Assert.Greater(r.TotalSeconds, 29);
            Assert.LessOrEqual(r.TotalSeconds, 30);
        }

        // ---- connection integration ----

        private class RecordingSocket : IWebSocketConnection
        {
            public readonly List<string> Events = new List<string>();
            public readonly List<string> Sent = new List<string>();

            public Fleck2Extensions.Action OnOpen { get; set; }
            public Fleck2Extensions.Action OnClose { get; set; }
            public Action<string> OnMessage { get; set; }
            public Action<byte[]> OnBinary { get; set; }
            public Action<Exception> OnError { get; set; }
            public IWebSocketConnectionInfo ConnectionInfo { get { return null; } }

            public void Send(string message) { Events.Add("send"); Sent.Add(message); }
            public void Send(byte[] message) { }
            public void Close() { Events.Add("close"); }
        }

        private static void SetField(object target, string name, object value)
        {
            FieldInfo f = typeof(KeePassRPCClientConnection).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(f, name + " field not found");
            f.SetValue(target, value);
        }

        private static KeePassRPCClientConnection MakeConnection(IWebSocketConnection socket, PairingThrottle throttle, SrpPairing pairing)
        {
            object conn = FormatterServices.GetUninitializedObject(typeof(KeePassRPCClientConnection));
            SetField(conn, "_webSocketConnection", socket);
            SetField(conn, "_srpPairing", pairing);
            SetField(conn, "_pairingThrottle", throttle);
            return (KeePassRPCClientConnection)conn;
        }

        private static KPRPCMessage SetupMessage(string stage, string I, string A)
        {
            KPRPCMessage m = new KPRPCMessage();
            m.protocol = "setup";
            m.srp = new SRPParams();
            m.srp.stage = stage;
            m.srp.I = I;
            m.srp.A = A;
            return m;
        }

        private static void ReceiveSetup(KeePassRPCClientConnection conn, KPRPCMessage m)
        {
            MethodInfo mi = typeof(KeePassRPCClientConnection).GetMethod("KPRPCReceiveSetup", BindingFlags.Instance | BindingFlags.NonPublic);
            try
            {
                mi.Invoke(conn, new object[] { m });
            }
            catch (TargetInvocationException e)
            {
                throw e.InnerException;
            }
        }

        private static PairingThrottle ExhaustedThrottle(FakeClock clock)
        {
            PairingThrottle t = Make(clock);
            for (int i = 0; i < Free; i++) AssertAllowed(t, "free attempt");
            return t;
        }

        [Test]
        public void ThrottledIdentify_SendsAuthFailedThenCloses_WithNoPairingState()
        {
            FakeClock clock = new FakeClock();
            PairingThrottle throttle = ExhaustedThrottle(clock);
            clock.AdvanceSeconds(10); // 20 s left
            SrpPairing pairing = new SrpPairing();
            RecordingSocket socket = new RecordingSocket();
            KeePassRPCClientConnection conn = MakeConnection(socket, throttle, pairing);
            SrpClientHelper client = new SrpClientHelper("client-id", "whatever");

            // KPRPC is null on this connection, so any attempt to show a dialog would throw
            Assert.DoesNotThrow(() => ReceiveSetup(conn, SetupMessage("identifyToServer", client.I, client.A)));

            Assert.AreEqual(new[] { "send", "close" }, socket.Events.ToArray());
            KPRPCMessage msg = (KPRPCMessage)JsonConvert.Import(typeof(KPRPCMessage), socket.Sent[0]);
            Assert.AreEqual("setup", msg.protocol);
            Assert.AreEqual("identifyToClient", msg.srp.stage);
            Assert.IsNotNull(msg.error);
            Assert.AreEqual(ErrorCode.AUTH_FAILED, msg.error.code);
            Assert.AreEqual("Too many unsuccessful pairing attempts. Try again in 20 seconds.", msg.error.messageParams[0]);
            Assert.IsNull(msg.srp.s, "no salt");
            Assert.IsNull(msg.srp.B, "no server public key");
            // no SRP state: a proof cannot be checked against anything
            Assert.IsFalse(pairing.VerifyProof("0123456789abcdef").Authenticated);
            Assert.IsNull(conn.GetType().GetField("_pairingTimer", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(conn), "no timer");
        }

        [Test]
        public void ThrottledIdentify_RoundsSecondsUp()
        {
            Assert.AreEqual("Too many unsuccessful pairing attempts. Try again in 21 seconds.",
                KeePassRPCClientConnection.ThrottledMessage(TimeSpan.FromSeconds(20.001)));
            Assert.AreEqual("Too many unsuccessful pairing attempts. Try again in 1 seconds.",
                KeePassRPCClientConnection.ThrottledMessage(TimeSpan.FromMilliseconds(1)));
            Assert.AreEqual("Too many unsuccessful pairing attempts. Try again in 900 seconds.",
                KeePassRPCClientConnection.ThrottledMessage(TimeSpan.FromMinutes(15)));
        }

        [Test]
        public void ThrottledIdentify_RejectedAttemptDoesNotExtendCooldown()
        {
            FakeClock clock = new FakeClock();
            PairingThrottle throttle = ExhaustedThrottle(clock);
            clock.AdvanceSeconds(29);
            SrpClientHelper client = new SrpClientHelper("client-id", "whatever");
            RecordingSocket socket = new RecordingSocket();
            ReceiveSetup(MakeConnection(socket, throttle, new SrpPairing()), SetupMessage("identifyToServer", client.I, client.A));
            clock.AdvanceSeconds(1);

            TimeSpan r;
            Assert.IsTrue(throttle.TryBeginAttempt(out r));
        }

        [Test]
        public void MalformedIdentify_DoesNotConsumeAnAttempt()
        {
            FakeClock clock = new FakeClock();
            PairingThrottle throttle = ExhaustedThrottle(clock);
            clock.AdvanceSeconds(30); // one attempt is available
            RecordingSocket socket = new RecordingSocket();
            KeePassRPCClientConnection conn = MakeConnection(socket, throttle, new SrpPairing());

            // missing A: rejected by the SRP layer with no dialog (so KPRPC == null is never touched)
            ReceiveSetup(conn, SetupMessage("identifyToServer", "client-id", null));
            ReceiveSetup(conn, SetupMessage("identifyToServer", null, "abc"));

            Assert.AreEqual(new[] { "send", "send" }, socket.Events.ToArray(), "no close for ordinary protocol errors");
            KPRPCMessage msg = (KPRPCMessage)JsonConvert.Import(typeof(KPRPCMessage), socket.Sent[0]);
            Assert.AreEqual(ErrorCode.AUTH_MISSING_PARAM, msg.error.code);
            TimeSpan r;
            Assert.IsTrue(throttle.TryBeginAttempt(out r), "the available attempt was not used up");
        }

        [Test]
        public void SuccessfulProof_ResetsTheThrottle()
        {
            FakeClock clock = new FakeClock();
            PairingThrottle throttle = ExhaustedThrottle(clock);
            SrpPairing pairing = new SrpPairing();
            SrpClientHelper client = new SrpClientHelper("client-id", "h7y8b");
            Assert.IsNull(pairing.Identify(client.I, client.A, "h7y8b"));
            string M = client.CalculateProof(pairing.Salt, pairing.ServerPublicKey);
            KeePassRPCClientConnection conn = MakeConnection(new RecordingSocket(), throttle, pairing);

            // The rest of the success path needs the KeePass host (KPRPC is null here) so it
            // is expected to fail after the point at which the throttle must have been reset.
            try
            {
                ReceiveSetup(conn, SetupMessage("proofToServer", null, null).WithProof(M));
            }
            catch (NullReferenceException)
            {
            }

            for (int i = 0; i < Free; i++) AssertAllowed(throttle, "free again after reset " + i);
            AssertRejected(throttle, 30, "then the normal cooldown again");
        }

        [Test]
        public void FailedProof_DoesNotResetTheThrottle()
        {
            FakeClock clock = new FakeClock();
            PairingThrottle throttle = ExhaustedThrottle(clock);
            SrpPairing pairing = new SrpPairing();
            SrpClientHelper client = new SrpClientHelper("client-id", "h7y8b");
            Assert.IsNull(pairing.Identify(client.I, client.A, "h7y8b"));
            KeePassRPCClientConnection conn = MakeConnection(new RecordingSocket(), throttle, pairing);

            ReceiveSetup(conn, SetupMessage("proofToServer", null, null).WithProof("0123456789abcdef"));

            AssertRejected(throttle, 30, "still throttled");
        }
    }

    internal static class SetupMessageExtensions
    {
        public static KPRPCMessage WithProof(this KPRPCMessage m, string M)
        {
            m.srp.M = M;
            return m;
        }
    }
}
