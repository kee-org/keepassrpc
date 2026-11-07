using System;
using KeePassLib.Cryptography;
using KeePassLib.Cryptography.PasswordGenerator;
using KeePassLib.Security;

namespace KeePassRPC
{
    /// <summary>
    /// Generates a password for a validated client profile (see CustomPasswordProfile) with KeePass's own
    /// pattern generator and KeePass's cryptographically secure random source.
    /// </summary>
    public static class CustomPasswordGenerator
    {
        /// <summary>
        /// How many times KeePass is asked for a candidate before the candidate is repaired.
        /// </summary>
        public const int MaxAttempts = 200;

        /// <summary>
        /// How many times the repair is attempted, each time from the same candidate with new random choices.
        /// </summary>
        public const int MaxRepairRounds = 20;

        /// <summary>
        /// Generates a password satisfying the profile. Throws InvalidOperationException if no valid password was
        /// produced within the bounded number of attempts. The exception message never contains the password.
        /// </summary>
        public static string Generate(CustomPasswordProfile.Prepared profile)
        {
            string candidate = null;

            for (int attempt = 0; attempt < MaxAttempts; attempt++)
            {
                string generated = GenerateWithKeePass(ShuffledCopy(profile.RequiredCharSets), profile);
                if (generated == null)
                    continue; // only possible with NoRepeatingCharacters: KeePass picked characters greedily; try again

                candidate = generated;
                if (CustomPasswordProfile.SatisfiesMaxConsecutive(generated, profile.MaxConsecutiveRepeats))
                    return Verified(generated, profile);
            }

            // KeePass's output met every rule except possibly the run limit. Repair the last candidate.
            if (candidate == null)
                throw new InvalidOperationException("KeePass could not generate a password for the requested profile.");

            for (int round = 0; round < MaxRepairRounds; round++)
            {
                char[] chars = candidate.ToCharArray();
                if (CustomPasswordProfile.RepairRuns(chars, profile, RandomIndex))
                    return Verified(new string(chars), profile);
            }

            throw new InvalidOperationException("Could not generate a password that satisfies the requested profile.");
        }

        /// <summary>
        /// A uniformly distributed index in [0, count), drawn from KeePass's cryptographically secure random source.
        /// </summary>
        public static int RandomIndex(int count)
        {
            if (count < 1)
                throw new ArgumentOutOfRangeException("count");

            uint range = (uint)count;
            uint limit = uint.MaxValue - (uint.MaxValue % range); // a multiple of range, so the modulus is unbiased
            while (true)
            {
                uint value = BitConverter.ToUInt32(CryptoRandom.Instance.GetRandomBytes(4), 0);
                if (value < limit)
                    return (int)(value % range);
            }
        }

        private static string[] ShuffledCopy(string[] items)
        {
            string[] copy = (string[])items.Clone();
            for (int i = copy.Length - 1; i > 0; i--)
            {
                int j = RandomIndex(i + 1);
                string tmp = copy[i];
                copy[i] = copy[j];
                copy[j] = tmp;
            }
            return copy;
        }

        /// <summary>
        /// One pattern-generated candidate: each required set is represented by a [set]{1} element (in the order
        /// given), and the remaining characters come from [allowedChars]. The pattern is permuted, so the required
        /// characters are not at fixed positions. Returns null if KeePass cannot satisfy the no-repeat rule with this
        /// ordering.
        /// </summary>
        private static string GenerateWithKeePass(string[] orderedRequiredSets, CustomPasswordProfile.Prepared profile)
        {
            var keePassProfile = new PwProfile();
            keePassProfile.GeneratorType = PasswordGeneratorType.Pattern;
            keePassProfile.Pattern = CustomPasswordProfile.BuildPattern(orderedRequiredSets, profile.AllowedChars,
                profile.Length - orderedRequiredSets.Length);
            keePassProfile.PatternPermutePassword = true;
            keePassProfile.CollectUserEntropy = false;
            keePassProfile.Length = (uint)profile.Length;
            keePassProfile.ExcludeLookAlike = profile.ExcludeLookAlike;
            keePassProfile.NoRepeatingCharacters = profile.NoRepeatingCharacters;

            ProtectedString generated;
            PwgError error = PwGenerator.Generate(out generated, keePassProfile, null, null);
            if (error == PwgError.Success)
                return generated.ReadString();

            if (error == PwgError.TooFewCharacters && profile.NoRepeatingCharacters)
                return null;

            // The pattern is built from validated input, so any other error is a bug or a KeePass change. Do not
            // include the pattern: it contains the allowed characters.
            throw new InvalidOperationException("KeePass pattern generation failed: " + error);
        }

        private static string Verified(string password, CustomPasswordProfile.Prepared profile)
        {
            if (!CustomPasswordProfile.IsValidResult(password, profile))
                throw new InvalidOperationException("Generated password did not satisfy the requested profile.");
            return password;
        }
    }
}
