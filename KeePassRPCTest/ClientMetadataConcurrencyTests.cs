using System;
using System.Collections.Generic;
using System.Threading;
using Jayrock.JsonRpc;
using KeePassRPC.JsonRpc;
using NUnit.Framework;

namespace KeePassRPCTest
{
    /// <summary>
    /// One service instance is shared by every client connection, so the
    /// ClientMetadata a service method sees must be the metadata of the
    /// client whose request it is handling, however many clients are active.
    /// </summary>
    [TestFixture]
    public class ClientMetadataConcurrencyTests
    {
        public class ProbeService : KprpcJsonRpcService
        {
            // Reports what the service method sees. Sleeps inside the method so
            // that other clients' requests start and finish while this one runs.
            [JsonRpcMethod]
            public string WhoAmI()
            {
                Thread.Sleep(1);
                ClientMetadata cm = ClientMetadata;
                if (cm == null) return "null-metadata";
                if (cm.Features == null) return "null-features";
                return string.Join(",", cm.Features);
            }
        }

        private static string Call(ProbeService service, ClientMetadata cm)
        {
            var dispatcher = new KprpcJsonRpcDispatcher(service);
            dispatcher.ClientMetadata = cm;
            string response = dispatcher.Process(
                "{\"id\":1,\"method\":\"WhoAmI\",\"params\":[]}", true);
            // response looks like {"id":1,"result":"..."}
            const string marker = "\"result\":\"";
            int start = response.IndexOf(marker, StringComparison.Ordinal);
            Assert.GreaterOrEqual(start, 0, "Unexpected response: " + response);
            start += marker.Length;
            return response.Substring(start, response.IndexOf('"', start) - start);
        }

        [Test]
        public void SingleClientSeesItsOwnMetadata()
        {
            var service = new ProbeService();
            Assert.AreEqual("A1,A2", Call(service, new ClientMetadata { Features = new[] { "A1", "A2" } }));
            Assert.IsNull(service.ClientMetadata, "metadata must not outlive the request");
        }

        [Test]
        public void ConcurrentClientsEachSeeTheirOwnMetadata()
        {
            const int clients = 8;
            const int callsPerClient = 200;
            var service = new ProbeService();
            var failures = new List<string>();
            var threads = new List<Thread>();
            var start = new ManualResetEvent(false);

            for (int c = 0; c < clients; c++)
            {
                string expected = "client" + c;
                var cm = new ClientMetadata { Features = new[] { expected } };
                var t = new Thread(delegate ()
                {
                    start.WaitOne();
                    for (int i = 0; i < callsPerClient; i++)
                    {
                        string seen = Call(service, cm);
                        if (seen != expected)
                            lock (failures) failures.Add(expected + " saw " + seen);
                    }
                });
                threads.Add(t);
                t.Start();
            }

            start.Set();
            foreach (Thread t in threads) t.Join();

            Assert.AreEqual(0, failures.Count,
                failures.Count + " calls saw the wrong metadata, e.g. " +
                (failures.Count > 0 ? failures[0] : ""));
        }
    }
}
