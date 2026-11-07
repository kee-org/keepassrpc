using System;
using Jayrock.Json.Conversion;
using KeePassLib.Utility;
using KeePassRPC.Models.DataExchange;

namespace KeePassRPC
{
    internal class KeyChallengeResponse
    {
        public string cc;
        public string cr;
        public string sc;
        public string sr;
        private static int ProtocolVersion;
        private string[] features;

        public KeyChallengeResponse (int protocolVersion, string[] features)
        {
            ProtocolVersion = protocolVersion;
            this.features = features;
        }

        /// <summary>
        /// True between step 1 (which issues the server challenge) and step 2 (which consumes it).
        /// </summary>
        public bool ChallengeIssued { get { return sc != null; } }

        /// <summary>
        /// Forget the server challenge, so that no step 2 can succeed until a new step 1 has run.
        /// </summary>
        public void ClearChallenge()
        {
            sc = null;
        }

        public string KeyChallengeResponse1(string userName, int securityLevel)
        {
            BigInteger scTemp = new BigInteger(Utils.GetRandomBytes(32));
            sc = scTemp.ToString().ToLower();

            KPRPCMessage data2client = new KPRPCMessage();
            data2client.protocol = "setup";
            data2client.key = new KeyParams();
            data2client.key.sc = sc;
            data2client.key.securityLevel = securityLevel;
            data2client.version = ProtocolVersion;
            data2client.features = features;

            string response = JsonConvert.ExportToString(data2client);
            return response;
        }

        /// <summary>
        /// Step 2: check the client's response to the challenge issued by step 1 against the stored key.
        /// The server challenge (sc) is single use: it is consumed here whether the response is right or
        /// wrong, and without a step 1 on this object there is nothing to check a response against.
        /// </summary>
        public string KeyChallengeResponse2(string cc, string cr, KeyContainerClass kc, int securityLevel, out bool authorised)
        {
            return KeyChallengeResponse2(cc, cr, kc, securityLevel, DateTime.UtcNow, out authorised);
        }

        internal string KeyChallengeResponse2(string cc, string cr, KeyContainerClass kc, int securityLevel, DateTime now, out bool authorised)
        {
            // Take the challenge and clear it straight away so that it can never be used twice, whatever happens next
            string challenge = sc;
            sc = null;
            authorised = false;

            // Without a step 1 on this connection there is no server challenge. The hash would otherwise be
            // taken over an empty challenge, which lets an observed (sc, cc, cr) be replayed as cc' = sc + cc.
            if (challenge == null)
                return Failure(new Error(ErrorCode.AUTH_FAILED, new[] { "Key challenge not started" }));

            if (kc == null || string.IsNullOrEmpty(kc.Key))
                return Failure(new Error(ErrorCode.AUTH_FAILED, new[] { "Stored key not found - Caused by changed Firefox profile or KeePass instance; changed OS user credentials; or KeePass config file may be corrupt" }));

            // The key may have expired since step 1 (or the stored key changed)
            if (kc.AuthExpires < now)
                return Failure(new Error(ErrorCode.AUTH_EXPIRED));

            this.cc = cc;
            this.cr = MemUtil.ByteArrayToHexString(Utils.Hash("1" + kc.Key + challenge + this.cc)).ToLower();
            if (!Utils.ConstantTimeEquals(cr, this.cr))
                return Failure(new Error(ErrorCode.AUTH_FAILED, new[] { "Keys do not match" }));

            sr = MemUtil.ByteArrayToHexString(Utils.Hash("0" + kc.Key + challenge + this.cc)).ToLower();
            authorised = true;

            KPRPCMessage data2client = new KPRPCMessage();
            data2client.protocol = "setup";
            data2client.key = new KeyParams();
            data2client.key.sr = sr;
            data2client.key.securityLevel = securityLevel;
            data2client.version = ProtocolVersion;
            return JsonConvert.ExportToString(data2client);
        }

        private static string Failure(Error error)
        {
            KPRPCMessage data2client = new KPRPCMessage();
            data2client.protocol = "setup";
            data2client.version = ProtocolVersion;
            data2client.error = error;
            return JsonConvert.ExportToString(data2client);
        }

    }
}
