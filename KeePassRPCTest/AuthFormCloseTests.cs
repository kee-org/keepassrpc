using System;
using System.Reflection;
using System.Runtime.Serialization;
using System.Windows.Forms;
using Fleck2;
using Fleck2.Interfaces;
using KeePassRPC;
using KeePassRPC.Forms;
using NUnit.Framework;

namespace KeePassRPCTest
{
    [TestFixture]
    public class AuthFormCloseTests
    {
        private class FakeWebSocketConnection : IWebSocketConnection
        {
            public int CloseCount;
            public Exception ThrowOnClose;

            public Fleck2Extensions.Action OnOpen { get; set; }
            public Fleck2Extensions.Action OnClose { get; set; }
            public Action<string> OnMessage { get; set; }
            public Action<byte[]> OnBinary { get; set; }
            public Action<Exception> OnError { get; set; }
            public IWebSocketConnectionInfo ConnectionInfo { get { return null; } }
            public void Send(string message) { }
            public void Send(byte[] message) { }

            public void Close()
            {
                CloseCount++;
                if (ThrowOnClose != null) throw ThrowOnClose;
            }
        }

        private static KeePassRPCClientConnection MakeConnection(IWebSocketConnection socket)
        {
            // The real constructor needs a running KeePassRPCExt; we only need the socket field.
            object conn = FormatterServices.GetUninitializedObject(typeof(KeePassRPCClientConnection));
            FieldInfo f = typeof(KeePassRPCClientConnection).GetField("_webSocketConnection",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(f, "backing field for WebSocketConnection not found");
            f.SetValue(conn, socket);
            return (KeePassRPCClientConnection)conn;
        }

        private static KeePassRPCClientConnection MakeAuthorisedConnection(IWebSocketConnection socket)
        {
            KeePassRPCClientConnection conn = MakeConnection(socket);
            conn.Authorised = true; // plain property over a bool field, no side effects
            return conn;
        }

        private static AuthForm MakeUninitialisedForm(KeePassRPCClientConnection connection)
        {
            // Skips the constructor (and so the need for a display); enough to exercise the handler logic.
            object form = FormatterServices.GetUninitializedObject(typeof(AuthForm));
            FieldInfo f = typeof(AuthForm).GetField("Connection", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(f, "Connection field not found");
            f.SetValue(form, connection);
            return (AuthForm)form;
        }

        private static void InvokeClosingHandler(AuthForm form, FormClosingEventArgs args)
        {
            MethodInfo m = typeof(AuthForm).GetMethod("AuthForm_FormClosing",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(m, "FormClosing handler not found");
            m.Invoke(form, new object[] { null, args });
        }

        // ---- shared deny path ----

        [Test]
        public void DenyConnection_ClosesSocket()
        {
            FakeWebSocketConnection socket = new FakeWebSocketConnection();
            AuthForm.DenyConnection(MakeConnection(socket));
            Assert.AreEqual(1, socket.CloseCount);
        }

        [Test]
        public void DenyConnection_NullConnection_DoesNotThrow()
        {
            Assert.DoesNotThrow(() => AuthForm.DenyConnection(null));
        }

        [Test]
        public void DenyConnection_NullSocket_DoesNotThrow()
        {
            Assert.DoesNotThrow(() => AuthForm.DenyConnection(MakeConnection(null)));
        }

        [Test]
        public void DenyConnection_SocketThrows_DoesNotThrow()
        {
            // e.g. Fleck's second Close() touches an already disposed socket
            FakeWebSocketConnection socket = new FakeWebSocketConnection();
            socket.ThrowOnClose = new ObjectDisposedException("socket");
            Assert.DoesNotThrow(() => AuthForm.DenyConnection(MakeConnection(socket)));
            Assert.AreEqual(1, socket.CloseCount);
        }

        [Test]
        public void DenyConnection_CalledTwice_DoesNotThrow()
        {
            FakeWebSocketConnection socket = new FakeWebSocketConnection();
            KeePassRPCClientConnection conn = MakeConnection(socket);
            socket.ThrowOnClose = null;
            AuthForm.DenyConnection(conn);
            socket.ThrowOnClose = new ObjectDisposedException("socket");
            Assert.DoesNotThrow(() => AuthForm.DenyConnection(conn));
        }

        // ---- the dialog only lives as long as its pairing attempt ----

        // A Deny/close that races with the pairing completing still honours the user's choice.
        [Test]
        public void DenyConnection_AuthorisedConnection_StillClosesSocket()
        {
            FakeWebSocketConnection socket = new FakeWebSocketConnection();
            AuthForm.DenyConnection(MakeAuthorisedConnection(socket));
            Assert.AreEqual(1, socket.CloseCount);
        }

        [TestCase(CloseReason.UserClosing)]
        [TestCase(CloseReason.ApplicationExitCall)]
        [TestCase(CloseReason.WindowsShutDown)]
        [TestCase(CloseReason.TaskManagerClosing)]
        [TestCase(CloseReason.FormOwnerClosing)]
        public void FormClosing_DismissedByPlugin_DoesNotCloseSocket_AndDoesNotCancel(CloseReason reason)
        {
            // The plugin closes the dialog itself when the pairing ends (success, failure, timeout,
            // disconnect, superseded). That must never be mistaken for the user pressing Deny.
            // Note Form.Close() from code reports CloseReason.UserClosing, hence every reason here.
            FakeWebSocketConnection socket = new FakeWebSocketConnection();
            AuthForm form = MakeUninitialisedForm(MakeAuthorisedConnection(socket));
            form.MarkDismissedByPlugin();
            FormClosingEventArgs args = new FormClosingEventArgs(reason, false);

            InvokeClosingHandler(form, args);

            Assert.AreEqual(0, socket.CloseCount, "a plugin-initiated close must not deny the connection");
            Assert.IsFalse(args.Cancel);
        }

        [Test]
        public void FormClosing_DismissedByPlugin_UnauthorisedConnection_DoesNotCloseSocket()
        {
            // e.g. a superseded dialog whose connection is about to show a newer one
            FakeWebSocketConnection socket = new FakeWebSocketConnection();
            AuthForm form = MakeUninitialisedForm(MakeConnection(socket));
            form.MarkDismissedByPlugin();

            InvokeClosingHandler(form, new FormClosingEventArgs(CloseReason.UserClosing, false));

            Assert.AreEqual(0, socket.CloseCount);
        }

        [TestCase(CloseReason.UserClosing)]
        [TestCase(CloseReason.ApplicationExitCall)]
        public void FormClosing_NotDismissed_AuthorisedConnection_ClosesSocket(CloseReason reason)
        {
            // Only reachable if the user closes the dialog just as the pairing completes
            FakeWebSocketConnection socket = new FakeWebSocketConnection();
            AuthForm form = MakeUninitialisedForm(MakeAuthorisedConnection(socket));
            InvokeClosingHandler(form, new FormClosingEventArgs(reason, false));
            Assert.AreEqual(1, socket.CloseCount);
        }

        [TestCase(CloseReason.UserClosing)]
        [TestCase(CloseReason.ApplicationExitCall)]
        [TestCase(CloseReason.WindowsShutDown)]
        [TestCase(CloseReason.TaskManagerClosing)]
        [TestCase(CloseReason.FormOwnerClosing)]
        public void FormClosing_UnauthorisedConnection_ClosesSocket_ForEveryReason(CloseReason reason)
        {
            FakeWebSocketConnection socket = new FakeWebSocketConnection();
            AuthForm form = MakeUninitialisedForm(MakeConnection(socket));
            InvokeClosingHandler(form, new FormClosingEventArgs(reason, false));
            Assert.AreEqual(1, socket.CloseCount);
        }

        // ---- FormClosing handler ----

        [Test]
        public void FormClosing_UserClosing_ClosesSocket_AndDoesNotCancel()
        {
            FakeWebSocketConnection socket = new FakeWebSocketConnection();
            AuthForm form = MakeUninitialisedForm(MakeConnection(socket));
            FormClosingEventArgs args = new FormClosingEventArgs(CloseReason.UserClosing, false);

            InvokeClosingHandler(form, args);

            Assert.AreEqual(1, socket.CloseCount, "socket should be closed");
            Assert.IsFalse(args.Cancel, "close must not be cancelled");
        }

        [Test]
        public void FormClosing_NullConnection_DoesNotThrow()
        {
            AuthForm form = MakeUninitialisedForm(null);
            FormClosingEventArgs args = new FormClosingEventArgs(CloseReason.UserClosing, false);
            Assert.DoesNotThrow(() => InvokeClosingHandler(form, args));
            Assert.IsFalse(args.Cancel);
        }

        [Test]
        public void FormClosing_AfterDenyButton_DoesNotThrow()
        {
            FakeWebSocketConnection socket = new FakeWebSocketConnection();
            AuthForm form = MakeUninitialisedForm(MakeConnection(socket));
            MethodInfo deny = typeof(AuthForm).GetMethod("buttonDeny_Click",
                BindingFlags.Instance | BindingFlags.NonPublic);
            deny.Invoke(form, new object[] { null, EventArgs.Empty });
            Assert.AreEqual(1, socket.CloseCount, "Deny button should close the socket");

            socket.ThrowOnClose = new ObjectDisposedException("socket");
            FormClosingEventArgs args = new FormClosingEventArgs(CloseReason.UserClosing, false);
            Assert.DoesNotThrow(() => InvokeClosingHandler(form, args));
            Assert.IsFalse(args.Cancel);
        }

        // ---- event wiring (needs a working WinForms backend) ----

        [Test]
        public void RealForm_RaisingFormClosing_ClosesSocket()
        {
            FakeWebSocketConnection socket = new FakeWebSocketConnection();
            AuthForm form;
            try
            {
                form = new AuthForm(MakeConnection(socket), "High", "Test client", "desc", "abc12");
            }
            catch (Exception ex)
            {
                Assert.Ignore("WinForms not usable in this environment: " + ex.GetType().Name);
                return;
            }
            using (form)
            {
                FormClosingEventArgs args = new FormClosingEventArgs(CloseReason.UserClosing, false);
                MethodInfo raise = typeof(Form).GetMethod("OnFormClosing",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                raise.Invoke(form, new object[] { args });
                Assert.AreEqual(1, socket.CloseCount, "FormClosing handler should be wired up in the constructor");
                Assert.IsFalse(args.Cancel);
            }
        }
    }
}
