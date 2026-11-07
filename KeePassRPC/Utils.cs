using System;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace KeePassRPC
{
    internal static class Utils
    {

        internal static byte[] Hash(string data)
        {
            byte[] dataBytes = Encoding.UTF8.GetBytes(data);
            return Hash(dataBytes);
        }

        internal static byte[] Hash(byte[] data)
        {
            using (SHA256 shaM = new SHA256Managed())
            {
                return shaM.ComputeHash(data);
            }
        }

        /// <summary>
        /// Compares two strings (e.g. an expected and a received proof or
        /// MAC) without leaking, through timing, how many leading characters
        /// matched: every character is always examined and there is no early
        /// exit on the first difference.
        /// A length mismatch returns false immediately, so this reveals the
        /// length of the strings. That is acceptable where the length is
        /// public (e.g. the fixed-length hex of a SHA-256 hash).
        /// Null never equals anything (including null).
        /// </summary>
        internal static bool ConstantTimeEquals(string a, string b)
        {
            if (a == null || b == null)
                return false;

            // The length of the expected value is not a secret in our uses
            // (fixed-length hex hashes) so it is fine to return early here.
            if (a.Length != b.Length)
                return false;

            // Accumulate the differences of every character pair and only
            // look at the result at the end.
            int diff = 0;
            for (int i = 0; i < a.Length; i++)
                diff |= a[i] ^ b[i];
            return diff == 0;
        }

        /// <summary>
        /// Compares two byte arrays (e.g. an expected and a received MAC) without
        /// leaking, through timing, how many leading bytes matched: every byte is
        /// always examined and there is no early exit on the first difference.
        /// A length mismatch returns false immediately (the length of a MAC is
        /// public). Null never equals anything (including null).
        /// </summary>
        internal static bool ConstantTimeEquals(byte[] a, byte[] b)
        {
            if (a == null || b == null)
                return false;

            if (a.Length != b.Length)
                return false;

            int diff = 0;
            for (int i = 0; i < a.Length; i++)
                diff |= a[i] ^ b[i];
            return diff == 0;
        }

        /// <summary>
        /// As ConstantTimeEquals but ignoring case (using the invariant
        /// culture), e.g. for hex strings that a client may send in upper or
        /// lower case.
        /// </summary>
        internal static bool ConstantTimeEqualsIgnoreCase(string a, string b)
        {
            if (a == null || b == null)
                return false;

            return ConstantTimeEquals(a.ToLowerInvariant(), b.ToLowerInvariant());
        }

        internal static byte[] GetRandomBytes(int quantity)
        {
            byte[] randomNumber = new byte[quantity];
            //TODO2: We don't need many random numbers very often but maybe could improve
            // performance a tad by re-using the same generator object
            using (RNGCryptoServiceProvider Gen = new RNGCryptoServiceProvider())
            {
                Gen.GetNonZeroBytes(randomNumber);
                return randomNumber;
            }
        }

        internal const string Base32Characters = "ybndrfg8ejkmcpqxot1vwisza345h769";

        internal static string EncodeToBase32(uint input)
        {
            string result = "";

            if (input == 0)
                result += Base32Characters[0];
            else
                while (input > 0)
                {
                    result = Base32Characters[(int)(input % Base32Characters.Length)] + result;
                    input /= (uint)Base32Characters.Length;
                }

            return result;
        }

        internal static string GetTypeablePassword(byte[] password)
        {
            return EncodeToBase32(BitConverter.ToUInt32(password, 0));
        }

        private static Form GetTopForm()
        {
            FormCollection fc = Application.OpenForms;
            if (fc == null || fc.Count == 0) return null;
            return fc[fc.Count - 1];
        }

        internal static void ShowMonoSafeMessageBox(string description, string title = "KeePassRPC",
            MessageBoxButtons mb =  MessageBoxButtons.OK, MessageBoxIcon mi = MessageBoxIcon.Information, MessageBoxDefaultButton mdb = MessageBoxDefaultButton.Button1)
        {
            IWin32Window win = null;
            try
            {
                Form f = GetTopForm();
                if (f != null && f.InvokeRequired)
                {
                    f.Invoke(new Action(() => MessageBox.Show(description, title, mb, mi, mdb)));
                    return;
                }

                win = f;
            } catch (Exception)
            {
            }

            if (win == null)
            {
                MessageBox.Show(description, title, mb, mi, mdb);
                return;
            }

            try
            {
                MessageBox.Show(win, description, title, mb, mi, mdb);
                return;
            }
            catch (Exception)
            {
            }
            MessageBox.Show(description, title, mb, mi, mdb);
        }

    }
}
