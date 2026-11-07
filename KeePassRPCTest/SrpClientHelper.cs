using KeePassLib.Utility;
using KeePassRPC;

namespace KeePassRPCTest
{
    /// <summary>
    /// The client side of the SRP maths (mirrors what the Kee browser extension
    /// does) so that tests can perform a genuine handshake against SrpPairing.
    /// </summary>
    internal class SrpClientHelper
    {
        private static readonly BigInteger N = new BigInteger(
            "d4c7f8a2b32c11b8fba9581ec4ba4f1b04215642ef7355e37c0fc0443ef756ea2c6b8eeb755a1c723027663caa265ef785b8ff6a9b35227a52d86633dbdfca43", 16);
        private static readonly BigInteger g = new BigInteger(2);
        private static readonly BigInteger k = new BigInteger("b7867f1299da8cc24ab93e08986ebc4d6a478ad0", 16);

        private readonly string _password;
        private readonly BigInteger _a;
        private BigInteger _A;
        private string _S;
        private string _Astr;

        public string I { get; private set; }

        public SrpClientHelper(string username, string password)
        {
            I = username;
            _password = password;
            _a = new BigInteger(Utils.GetRandomBytes(32));
            _A = g.modPow(_a, N);
            _Astr = _A.ToString(16);
        }

        /// <summary>
        /// The A value to send in the identifyToServer message
        /// </summary>
        public string A { get { return _Astr; } }

        /// <summary>
        /// Process the server's salt (s) and public value (B) and return the proof (M) to send to the server.
        /// </summary>
        public string CalculateProof(string s, string Bstr)
        {
            BigInteger B = new BigInteger(Bstr, 16);
            BigInteger x = new BigInteger(Utils.Hash(s + _password));
            BigInteger u = new BigInteger(Utils.Hash(_Astr + Bstr));
            BigInteger v = g.modPow(x, N);

            BigInteger bas = (B - (k * v)) % N;
            BigInteger S = bas.modPow(_a + (u * x), N);
            _S = S.ToString(16);

            return MemUtil.ByteArrayToHexString(Utils.Hash(_Astr + Bstr + _S));
        }

        /// <summary>
        /// The M2 we expect the server to return for a successful proof
        /// </summary>
        public string ExpectedM2(string M)
        {
            return MemUtil.ByteArrayToHexString(Utils.Hash(_Astr + M.ToLower() + _S));
        }
    }
}
