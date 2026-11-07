using System;
using KeePassRPC.Models.DataExchange;

namespace KeePassRPC
{
    /// <summary>
    /// The result of checking a client's SRP proof (M).
    /// </summary>
    internal class SrpProofResult
    {
        /// <summary>
        /// True only if the proof matched and the client is now authenticated.
        /// </summary>
        public bool Authenticated;

        /// <summary>
        /// Our proof (M2) to send back to the client. Only set on success.
        /// </summary>
        public string M2;

        /// <summary>
        /// Set if the proof could not be accepted. The reply to the client
        /// should carry this error.
        /// </summary>
        public Error Error;

        /// <summary>
        /// True if the caller must send the reply, then close any pairing UI
        /// and close the connection. The pairing state has already been
        /// discarded so no further proof can ever be checked against it.
        /// </summary>
        public bool DisconnectRequired;
    }

    /// <summary>
    /// Owns the server side SRP state for one pairing attempt on one connection
    /// and decides what should happen at each step. It deliberately knows
    /// nothing about sockets or UI so that the policy can be unit tested; the
    /// connection class is responsible for sending replies, showing/hiding the
    /// auth dialog and closing the socket as instructed by the results.
    /// </summary>
    internal class SrpPairing
    {
        /// <summary>
        /// How long a pairing attempt (from a successful identify) may stay
        /// open. Long enough for a human to switch windows and type the code.
        /// </summary>
        public static readonly TimeSpan DefaultPairingTimeout = TimeSpan.FromMinutes(10);

        private readonly object _lock = new object();
        private readonly Func<DateTime> _clock;
        private readonly TimeSpan _pairingTimeout;

        private SRP _srp = new SRP();
        private DateTime _handshakeStarted;

        // True from a successful Identify until a proof (right or wrong) has
        // been checked. A proof is only ever compared against the expected M
        // while this is true; at all other times it is a failure.
        private bool _handshakeLive;

        public SrpPairing() : this(DefaultPairingTimeout, null) { }

        /// <param name="pairingTimeout">How long a live handshake may wait for its proof.</param>
        /// <param name="clock">Source of the current UTC time (null for the system clock); injectable for tests.</param>
        public SrpPairing(TimeSpan pairingTimeout, Func<DateTime> clock)
        {
            _pairingTimeout = pairingTimeout;
            _clock = clock ?? (() => DateTime.UtcNow);
        }

        public TimeSpan PairingTimeout { get { return _pairingTimeout; } }

        /// <summary>
        /// Discard a handshake that is still waiting for its proof once it has
        /// been open for the whole pairing timeout. Does nothing (returns
        /// false) if there is no live handshake, it has not yet timed out, or
        /// the client has already authenticated.
        /// </summary>
        /// <returns>True if a handshake was expired by this call, in which case
        /// the caller should tell the client and close the connection.</returns>
        public bool ExpireIfOverdue()
        {
            lock (_lock)
            {
                if (!_handshakeLive || !IsOverdue())
                    return false;

                Discard();
                return true;
            }
        }

        public string Salt { get { lock (_lock) { return _srp.s; } } }
        public string ServerPublicKey { get { lock (_lock) { return _srp.Bstr; } } }
        public string UserName { get { lock (_lock) { return _srp.I; } } }

        /// <summary>
        /// The session key. Throws if the client has not been authenticated.
        /// </summary>
        public string Key { get { lock (_lock) { return _srp.Key; } } }

        /// <summary>
        /// Handle the client's identification (I, A). The caller supplies the
        /// one-time code that the user will have to type into the client.
        /// </summary>
        /// <returns>An error to report to the client, or null if the handshake
        /// succeeded and the caller should now show the code to the user.</returns>
        /// <remarks>Always starts from fresh SRP state so that a failed
        /// identify leaves no live handshake (and no expected M from an earlier
        /// identify) and a successful one leaves only the new handshake.</remarks>
        public Error Identify(string I, string A, string code)
        {
            lock (_lock)
            {
                _srp = new SRP();
                _handshakeLive = false;

                _srp.CalculatePasswordHash(code);

                if (string.IsNullOrEmpty(I))
                    return new Error(ErrorCode.AUTH_MISSING_PARAM, new[] { "I" });
                if (string.IsNullOrEmpty(A))
                    return new Error(ErrorCode.AUTH_MISSING_PARAM, new[] { "A" });

                _srp.Setup();

                Error error = _srp.Handshake(I, A);
                if (error.code > 0)
                    return error;

                _handshakeLive = true;
                _handshakeStarted = _clock();
                return null;
            }
        }

        /// <summary>
        /// Handle the client's proof (M).
        /// </summary>
        public SrpProofResult VerifyProof(string M)
        {
            lock (_lock)
            {
                return VerifyProofLocked(M);
            }
        }

        private SrpProofResult VerifyProofLocked(string M)
        {
            SrpProofResult result = new SrpProofResult();

            // A proof with no live handshake to check it against (no identify
            // yet, identify failed, state already discarded by an earlier
            // failure, or a proof already accepted) is a failure, whatever it
            // contains.
            if (!_handshakeLive)
                return Fail(result, new Error(ErrorCode.AUTH_FAILED, new[] { "Keys do not match" }));

            // The code is only valid for a limited time. This is checked before
            // anything else so that it holds whether or not the timer has run.
            if (IsOverdue())
                return Fail(result, new Error(ErrorCode.AUTH_EXPIRED));

            if (string.IsNullOrEmpty(M))
            {
                result.Error = new Error(ErrorCode.AUTH_MISSING_PARAM, new[] { "M" });
                return result;
            }

            // Each handshake (and so each one-time code) gets exactly one
            // proof, so it stops being live as soon as one has been checked.
            _handshakeLive = false;

            _srp.Authenticate(M);

            if (!_srp.Authenticated)
                return Fail(result, new Error(ErrorCode.AUTH_FAILED, new[] { "Keys do not match" }));

            // Keep the authenticated SRP object: the connection reads Key from it.
            result.Authenticated = true;
            result.M2 = _srp.M2;
            return result;
        }

        // Callers must hold _lock and know that a handshake is live.
        private bool IsOverdue()
        {
            return _clock() - _handshakeStarted >= _pairingTimeout;
        }

        // Callers must hold _lock.
        private void Discard()
        {
            // Authenticated state is kept: the connection still needs its Key
            // and it is not a guessable secret any more.
            if (!_srp.Authenticated)
                _srp = new SRP();
            _handshakeLive = false;
        }

        // Callers must hold _lock.
        private SrpProofResult Fail(SrpProofResult result, Error error)
        {
            result.Error = error;

            // Throw the state away so the code, salt, B and expected M can
            // never be checked against another guess, and make the caller drop
            // the connection. The exception is state that already authenticated
            // successfully (a rejected repeat proof): the connection still
            // needs its Key, and it is not a guessable secret any more.
            // Future pairing hardening (failure cool-down etc.) belongs here.
            Discard();
            result.DisconnectRequired = true;
            return result;
        }
    }
}
