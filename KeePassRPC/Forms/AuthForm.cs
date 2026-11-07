using System;
using System.Diagnostics;
using System.Linq;
using System.Windows.Forms;
using Fleck2.Interfaces;

namespace KeePassRPC.Forms
{
    public partial class AuthForm : Form
    {
        public AuthForm()
        {
            InitializeComponent();
            FormClosing += AuthForm_FormClosing;
        }

        private string SecurityLevel;
        private string ClientName;
        private string ClientDescription;
        private string Password;
        private KeePassRPCClientConnection Connection;
        private bool _dismissedByPlugin;

        /// <summary>
        /// Close the dialog because its pairing attempt is over (it succeeded, failed, timed out, the
        /// client went away or a newer request replaced it). Unlike the user closing the window this
        /// does not deny the connection. Must be called on the UI thread.
        /// </summary>
        internal void Dismiss()
        {
            if (IsDisposed) return;
            MarkDismissedByPlugin();
            Close();
        }

        // Separate from Dismiss so the FormClosing decision can be tested without a display.
        // Needed because Form.Close() from code reports CloseReason.UserClosing, the same as the
        // title bar close button, so the reason alone can't tell the two apart.
        internal void MarkDismissedByPlugin()
        {
            _dismissedByPlugin = true;
        }

        public AuthForm(KeePassRPCClientConnection connection, string securityLevel, string clientName,
            string clientDescription, string password)
        {
            InitializeComponent();
            FormClosing += AuthForm_FormClosing;
            SecurityLevel = securityLevel;
            // Both come straight from the connecting client, so they are cleaned (and later escaped) before use
            ClientName = AuthDialogText.ClientNameForDisplay(clientName);
            ClientDescription = AuthDialogText.ClientDescriptionForDisplay(clientDescription);
            Password = password;
            Connection = connection;
        }

        private void AuthForm_Load(object sender, EventArgs e)
        {
            // The RTF is assembled (and the client's text escaped) by AuthDialogText
            richTextBoxSecurityLevel.Rtf = AuthDialogText.BuildSecurityLevelRtf(SecurityLevel, ClientName);
            richTextBoxSecurityLevel.LinkClicked += richTextBoxSecurityLevel_LinkClicked;

            richTextBoxClientID.Rtf = AuthDialogText.BuildClientIdRtf(ClientName, ClientDescription);

            richTextBoxPassword.Text = Password;

            richTextBoxConfirmInstruction.Rtf = @"{\rtf1\ansi{\fonttbl\f0\fArial;}\f0 To authorise the client to access your passwords please enter this password into the box it has presented to you.}";
            
        }

        private void richTextBoxSecurityLevel_LinkClicked(object sender, LinkClickedEventArgs e)
        {
            Process p = new Process();
            p = Process.Start(e.LinkText);
        }

        private void buttonDeny_Click(object sender, EventArgs e)
        {
            DenyConnection(Connection);
        }

        private void AuthForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            // The plugin closes the dialog itself (Dismiss) whenever the pairing attempt is over; that is
            // not a denial. Any other close is the user (title bar X, Alt+F4) or the system (KeePass
            // exiting, Windows shutting down, Task Manager) taking the dialog away, and a pairing attempt
            // must never be left running without its dialog, so treat it exactly like Deny.
            // Never cancels the close.
            if (_dismissedByPlugin) return;
            DenyConnection(Connection);
        }

        /// <summary>
        /// Single code path for refusing a pairing request (Deny button and closing the window).
        /// The dialog only exists while its pairing attempt is in progress, so the connection is normally
        /// unauthorised here. If the user denies just as the pairing completes, their choice still wins.
        /// Closing the connection makes Fleck raise OnClose, which in turn queues closing this dialog on
        /// the main thread after the calling handler has finished.
        /// Never throws: Connection is null for the designer-only constructor, WebSocketConnection may be
        /// null, and Fleck's Close() isn't idempotent (a second call re-raises OnClose and touches the
        /// already disposed socket), so the Deny button followed by the form closing must be harmless.
        /// </summary>
        internal static void DenyConnection(KeePassRPCClientConnection connection)
        {
            if (connection == null) return;
            try
            {
                IWebSocketConnection socket = connection.WebSocketConnection;
                if (socket != null)
                    socket.Close();
            }
            catch (Exception)
            {
                // Already closed/disposed or otherwise unusable: either way the connection is gone.
            }
        }

    }
}
