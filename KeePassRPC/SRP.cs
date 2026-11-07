using System;
using System.Security.Authentication;
using System.Text.RegularExpressions;
using KeePassLib.Utility;
using KeePassRPC.Models.DataExchange;

namespace KeePassRPC
{
    // HARNESS STABILITY: the Dart vector harness (tool/kprpc_vectors in the keevault2 repo) reads the
    // private fields _S and _M of this class by reflection. Do not rename them (or change what they
    // hold) without updating that harness in the same change.
    internal class SRP
    {
        private BigInteger _N;
        private string _Nstr;
        private BigInteger _g;
        private BigInteger _k;
        private string _K;
        private BigInteger _x;
        private BigInteger _v;
        private string _s;
        private BigInteger _S;
        private string _I;
        private BigInteger _B;
        private string _Bstr;
        private BigInteger _b;
        private string _M;

        public BigInteger N { get { return _N; } }
        public BigInteger g { get { return _g; } }
        public BigInteger v { get { return _v; } }
        public string s { get { return _s; } }
        public string I { get { return _I; } }
        public BigInteger B { get { return _B; } }
        public string Bstr { get { return _Bstr; } }
        public BigInteger b { get { return _b; } }
        public string M2;

        private bool _Authenticated;
        public bool Authenticated { get { return _Authenticated; } }

        // If someone wants to use the session key for encrypting traffic, they can
        // access the key with this property.
        public string Key
        {
            get
            {
                if (_K == null)
                {
                    if (Authenticated)
                    {
                        _K = MemUtil.ByteArrayToHexString(Utils.Hash(_S.ToString(16))).ToLower();
                        return _K;
                    }

                    throw new AuthenticationException("User has not been authenticated.");
                }

                return _K;
            }
        }

        public SRP()
        {
            _Nstr = "d4c7f8a2b32c11b8fba9581ec4ba4f1b04215642ef7355e37c0fc0443ef756ea2c6b8eeb755a1c723027663caa265ef785b8ff6a9b35227a52d86633dbdfca43";
            _N = new BigInteger(_Nstr, 16);
            _g = new BigInteger(2);
            _k = new BigInteger("b7867f1299da8cc24ab93e08986ebc4d6a478ad0", 16);
        }

        internal void CalculatePasswordHash(string password)
        {
            BigInteger sTemp = new BigInteger(Utils.GetRandomBytes(32));
            _s = sTemp.ToString();
            _x = new BigInteger(Utils.Hash(_s + password));
            _v = g.modPow(_x, _N);
        }

        internal void Setup()
        {
            do {
                _b = new BigInteger(Utils.GetRandomBytes(32));
                _B = (_k * _v) + (_g.modPow(_b, _N));
            } while (_B % _N == 0);
            _Bstr = _B.ToString(16);
        }

        // The client's public value A is attacker-controlled text. A legitimate A is g^a mod N so is
        // never longer than N (128 hex digits); the Dart server refuses anything longer too, so keep the two
        // in step. Anything that is not plain unsigned hex of at most that length is refused before it reaches
        // BigInteger, which would otherwise accept a leading '-' (a negative A), trim whitespace, throw
        // IndexOutOfRangeException for blank input and throw ArithmeticException for long input.
        // \z rather than $ so that a trailing newline is not tolerated.
        internal const int MaxAHexLength = 128;
        private static readonly Regex AHexPattern = new Regex(
            @"^[0-9a-fA-F]{1," + MaxAHexLength + @"}\z", RegexOptions.CultureInvariant);

        // Send salt to the client and store the parameters they sent to us
        internal Error Handshake(string I, string Astr)
        {
            _I = I;

            if (Astr == null || !AHexPattern.IsMatch(Astr))
                return new Error(ErrorCode.AUTH_INVALID_PARAM);

            try
            {
                return Calculations(Astr, v);
            }
            catch (ArithmeticException)
            {
                // Not reachable while MaxAHexLength is 128: BigInteger has a fixed capacity (70 x 32 bits) and
                // A * v^u only overflows it for an A of more than about 432 hex digits. Kept as a backstop in
                // case the limit is ever raised, so that an exception can never escape for a bad A.
                return new Error(ErrorCode.AUTH_INVALID_PARAM);
            }
        }

        // Calculate S, M, and M2
        // This is the server side of the SRP specification
        private Error Calculations(string Astr, BigInteger v)
        {
            BigInteger A = new BigInteger(Astr, 16);

	        if (A % N == 0) {
                return new Error(ErrorCode.AUTH_INVALID_PARAM);
            }

            // u = H(A,B)
            BigInteger u = new BigInteger(Utils.Hash(Astr + Bstr));

            //TODO: I think this is an unnecessary check for the server-side
            // and was probably erroneously used instead of the correct check
            // for A % N != 0 above. Since the impact of leaving it here is
            // going to be a very rare failure to authenticate rather than a
            // false positive authentication, we can revisit this in detail
            // when we have more time.
            if (u == 0)
                return new Error(ErrorCode.AUTH_INVALID_PARAM);

            //S = (Av^u) ^ b
            BigInteger Avu = A * (v.modPow(u, N));
            _S = Avu.modPow(b, N);

            // Calculate the auth hash we will expect from the client (M) and the one we will send back in the next step (M2)
            // M = H(A, B, S)
            //M2 = H(A, M, S)
            string Mstr = A.ToString(16) + B.ToString(16) + _S.ToString(16);
            _M = MemUtil.ByteArrayToHexString(Utils.Hash(Mstr));
            M2 = MemUtil.ByteArrayToHexString(Utils.Hash(A.ToString(16) + _M.ToLower() + _S.ToString(16)));
            return new Error(ErrorCode.SUCCESS);
        }

        // Receive M from the client and verify it
        internal void Authenticate(string Mclient)
        {
            // No expected proof (handshake not done or state discarded) or no
            // client proof: nothing can be authenticated.
            if (Mclient == null || _M == null)
                return;

            // Constant time so that timing does not reveal how many leading
            // characters of the proof were correct. Hex is case-insensitive.
            if (Utils.ConstantTimeEqualsIgnoreCase(Mclient, _M))
            {
                _Authenticated = true;
            }
        }


    }
}
