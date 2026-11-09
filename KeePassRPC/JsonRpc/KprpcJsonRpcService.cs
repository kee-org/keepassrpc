using Jayrock.JsonRpc;

namespace KeePassRPC.JsonRpc
{
    public class KprpcJsonRpcService : JsonRpcService,
        IJsonRpcRequestLifetimeNotice,
        IJsonRpcClientMetadataProperty
    {
        // Request-scoped and per thread: a single service instance is shared by
        // every client connection, and each request runs from OnStart to OnEnd
        // on one thread. Storing this in an instance field let concurrent clients
        // overwrite (or null out) each other's metadata. If service methods ever
        // become async or hand work to another thread, the metadata must be
        // captured and passed explicitly instead.
        [System.ThreadStatic]
        private static ClientMetadata _clientMetadata;

        public ClientMetadata ClientMetadata
        {
            get { return _clientMetadata; }
        }

        void IJsonRpcRequestLifetimeNotice.OnStart(ClientMetadata cm)
        {
            _clientMetadata = cm;
        }

        void IJsonRpcRequestLifetimeNotice.OnEnd()
        {
            _clientMetadata = null;
        }
    }
}