using System;

namespace KeePassRPC
{
    /// <summary>
    /// Limits how often new pairing attempts (and therefore auth dialogs and
    /// online guesses at the pairing code) can be started, across every
    /// connection. Pure logic with an injectable clock; the connection class
    /// decides what to tell the client.
    ///
    /// An attempt is counted when it is started (not when it fails) so that
    /// attempts abandoned by a disconnect, superseded by another identify,
    /// denied by the user, timed out or failed are all covered without any
    /// extra hooks. The first few attempts since the last successful pairing
    /// are free. After that an attempt is allowed only once a cool-down has
    /// passed since the last *allowed* attempt; the cool-down doubles with
    /// each further allowed attempt up to a maximum. Rejected attempts change
    /// nothing, otherwise an attacker retrying in a loop could keep a real
    /// user locked out indefinitely.
    /// </summary>
    internal class PairingThrottle
    {
        public const int DefaultFreeAttempts = 5;
        public static readonly TimeSpan DefaultInitialCooldown = TimeSpan.FromSeconds(30);
        public static readonly TimeSpan DefaultMaxCooldown = TimeSpan.FromMinutes(15);
        public static readonly TimeSpan DefaultQuietReset = TimeSpan.FromHours(1);

        private readonly object _lock = new object();
        private readonly Func<DateTime> _clock;
        private readonly int _freeAttempts;
        private readonly TimeSpan _initialCooldown;
        private readonly TimeSpan _maxCooldown;
        private readonly TimeSpan _quietReset;

        private int _attempts;
        private DateTime _lastAllowed;

        public PairingThrottle() : this(null, DefaultFreeAttempts, DefaultInitialCooldown, DefaultMaxCooldown, DefaultQuietReset) { }

        /// <param name="clock">Source of the current UTC time (null for the system clock)</param>
        /// <param name="freeAttempts">Attempts allowed with no delay after each success or quiet period</param>
        /// <param name="initialCooldown">Wait required before the first attempt beyond the free ones</param>
        /// <param name="maxCooldown">Upper limit for the (doubling) wait</param>
        /// <param name="quietReset">If no attempt is allowed for this long, start counting afresh</param>
        public PairingThrottle(Func<DateTime> clock, int freeAttempts, TimeSpan initialCooldown, TimeSpan maxCooldown, TimeSpan quietReset)
        {
            _clock = clock ?? (() => DateTime.UtcNow);
            _freeAttempts = freeAttempts;
            _initialCooldown = initialCooldown;
            _maxCooldown = maxCooldown;
            _quietReset = quietReset;
        }

        /// <summary>
        /// Ask to start a pairing attempt. If allowed it is counted.
        /// </summary>
        /// <param name="retryAfter">If not allowed, how long until an attempt would be; otherwise zero.</param>
        public bool TryBeginAttempt(out TimeSpan retryAfter)
        {
            lock (_lock)
            {
                DateTime now = _clock();

                if (_attempts > 0 && now - _lastAllowed >= _quietReset)
                    _attempts = 0;

                if (_attempts >= _freeAttempts)
                {
                    TimeSpan cooldown = CooldownFor(_attempts - _freeAttempts);
                    TimeSpan remaining = cooldown - (now - _lastAllowed);
                    if (remaining > TimeSpan.Zero)
                    {
                        // If the clock has gone backwards never ask for more than the cool-down itself
                        retryAfter = remaining > cooldown ? cooldown : remaining;
                        return false;
                    }
                }

                _attempts++;
                _lastAllowed = now;
                retryAfter = TimeSpan.Zero;
                return true;
            }
        }

        /// <summary>
        /// A pairing completed successfully: forget all earlier attempts.
        /// </summary>
        public void RecordSuccess()
        {
            lock (_lock)
            {
                _attempts = 0;
            }
        }

        // Cool-down before the attempt that follows (extraAttempts) attempts beyond the free ones
        private TimeSpan CooldownFor(int extraAttempts)
        {
            TimeSpan cooldown = _initialCooldown;
            for (int i = 0; i < extraAttempts && cooldown < _maxCooldown; i++)
                cooldown = TimeSpan.FromTicks(cooldown.Ticks * 2);
            return cooldown > _maxCooldown ? _maxCooldown : cooldown;
        }
    }
}
