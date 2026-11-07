using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Fleck2;
using Fleck2.Interfaces;
using Jayrock.Json.Conversion;
using KeePassRPC;
using KeePassRPC.Models.DataExchange;

namespace KeePassRPCTest
{
    /// <summary>
    /// A socket that remembers what it was asked to do, in order.
    /// </summary>
    internal class RecordingSocket : IWebSocketConnection
    {
        public readonly List<string> Events = new List<string>();
        public readonly List<string> Sent = new List<string>();
        public int CloseCount;

        public Fleck2Extensions.Action OnOpen { get; set; }
        public Fleck2Extensions.Action OnClose { get; set; }
        public Action<string> OnMessage { get; set; }
        public Action<byte[]> OnBinary { get; set; }
        public Action<Exception> OnError { get; set; }
        public IWebSocketConnectionInfo ConnectionInfo { get { return null; } }

        public void Send(string message)
        {
            Sent.Add(message);
            Events.Add("send");
        }

        public void Send(byte[] message) { }

        public void Close()
        {
            CloseCount++;
            Events.Add("close");
        }

        public KPRPCMessage LastSent()
        {
            return (KPRPCMessage)JsonConvert.Import(typeof(KPRPCMessage), Sent[Sent.Count - 1]);
        }
    }

    /// <summary>
    /// Builds KeePassRPCClientConnection objects without a running KeePassRPCExt (the real constructor needs
    /// one) and reaches the private state the tests need. The private names used here are the same ones the
    /// Dart vector harness relies on, plus _keyUserName and userName.
    /// </summary>
    internal static class TestConnection
    {
        public static KeePassRPCClientConnection Make(RecordingSocket socket, bool authorised, KeyContainerClass key)
        {
            object conn = FormatterServices.GetUninitializedObject(typeof(KeePassRPCClientConnection));
            Set(conn, "_webSocketConnection", socket);
            Set(conn, "_srpPairing", new SrpPairing());
            Set(conn, "_kcp", new KeyChallengeResponse(1, new string[0]));
            Set(conn, "_keyContainer", key);
            KeePassRPCClientConnection c = (KeePassRPCClientConnection)conn;
            c.Authorised = authorised;
            return c;
        }

        public static KeyContainerClass Key(string username, string keyHex, DateTime expires)
        {
            return new KeyContainerClass(keyHex, expires, username, "Test client");
        }

        public static void Set(object target, string field, object value)
        {
            FieldInfo f = target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic);
            if (f == null) throw new InvalidOperationException("No private field " + field);
            f.SetValue(target, value);
        }

        public static T Get<T>(object target, string field)
        {
            FieldInfo f = target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic);
            if (f == null) throw new InvalidOperationException("No private field " + field);
            return (T)f.GetValue(target);
        }

        public static object Call(object target, string method, params object[] args)
        {
            MethodInfo m = target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic);
            if (m == null) throw new InvalidOperationException("No private method " + method);
            try
            {
                return m.Invoke(target, args);
            }
            catch (TargetInvocationException e)
            {
                // Show the real exception rather than the reflection wrapper
                throw e.InnerException;
            }
        }
    }
}
