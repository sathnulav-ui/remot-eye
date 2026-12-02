
using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RemoteEye.Client;

public class MainForm : Form
{
    private readonly ClientSession session = new();

    private TextBox serverUrl = new();
    private Label idLabel = new();
    private Label statusLabel = new();
    private Label requestLabel = new();
    private Button connectButton = new();
    private Button disconnectButton = new();

    private string pendingRequestId = "";

    public MainForm()
    {
        Text = "REMOTE EYE - Client";
        Size = new Size(850, 600);
        MinimumSize = new Size(700, 500);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(8, 14, 27);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 10);

        BuildInterface();
        ConnectEvents();
    }

    private void BuildInterface()
    {
        Label logo = new()
        {
            Text = "REMOTE EYE",
            Font = new Font("Segoe UI", 26, FontStyle.Bold),
            ForeColor = Color.DeepSkyBlue,
            Location = new Point(35, 25),
            AutoSize = true
        };

        Controls.Add(logo);

        Label heading = new()
        {
            Text = "CLIENT COMPUTER",
            Font = new Font("Segoe UI", 18, FontStyle.Bold),
            Location = new Point(40, 100),
            AutoSize = true
        };

        Controls.Add(heading);

        Label serverTitle = new()
        {
            Text = "SERVER ADDRESS",
            Location = new Point(40, 160),
            AutoSize = true,
            ForeColor = Color.LightGray
        };

        Controls.Add(serverTitle);

        serverUrl = new TextBox
        {
            Text = "wss://YOUR-SERVER-URL",
            Location = new Point(40, 190),
            Size = new Size(520, 35),
            BackColor = Color.FromArgb(17, 29, 49),
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle
        };

        Controls.Add(serverUrl);

        connectButton = new Button
        {
            Text = "CONNECT",
            Location = new Point(580, 187),
            Size = new Size(150, 40),
            BackColor = Color.FromArgb(2, 132, 199),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat
        };

        connectButton.Click += async (s, e) =>
            await ConnectToServerAsync();

        Controls.Add(connectButton);

        Panel panel = new()
        {
            Location = new Point(40, 260),
            Size = new Size(750, 230),
            BackColor = Color.FromArgb(17, 29, 49),
            BorderStyle = BorderStyle.FixedSingle
        };

        Controls.Add(panel);

        Label idTitle = new()
        {
            Text = "YOUR COMPUTER ID",
            Location = new Point(25, 25),
            AutoSize = true,
            ForeColor = Color.LightGray
        };

        panel.Controls.Add(idTitle);

        idLabel = new Label
        {
            Text = "NOT CONNECTED",
            Location = new Point(25, 55),
            AutoSize = true,
            Font = new Font("Segoe UI", 23, FontStyle.Bold),
            ForeColor = Color.DeepSkyBlue
        };

        panel.Controls.Add(idLabel);

        statusLabel = new Label
        {
            Text = "SERVER: OFFLINE",
            Location = new Point(25, 115),
            AutoSize = true,
            ForeColor = Color.Orange
        };

        panel.Controls.Add(statusLabel);

        requestLabel = new Label
        {
            Text = "Waiting for connection requests...",
            Location = new Point(25, 160),
            AutoSize = true,
            ForeColor = Color.LightGreen
        };

        panel.Controls.Add(requestLabel);

        disconnectButton = new Button
        {
            Text = "DISCONNECT",
            Location = new Point(40, 510),
            Size = new Size(180, 40),
            BackColor = Color.FromArgb(190, 45, 65),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat
        };

        disconnectButton.Click += async (s, e) =>
            await DisconnectFromServerAsync();

        Controls.Add(disconnectButton);
    }

    private void ConnectEvents()
    {
        session.StatusChanged += status =>
        {
            SafeUI(() =>
            {
                statusLabel.Text = "SERVER: " + status;
                statusLabel.ForeColor =
                    status == "ONLINE"
                    ? Color.LightGreen
                    : Color.Orange;
            });
        };

        session.ComputerIdReceived += id =>
        {
            SafeUI(() =>
            {
                idLabel.Text = id;
                requestLabel.Text = "Computer registered successfully";
            });
        };

        session.AccessRequestReceived += (requestId, adminId) =>
        {
            SafeUI(() =>
                HandleConnectionRequest(requestId, adminId));
        };

        session.SessionAccepted += sessionId =>
        {
            SafeUI(() =>
            {
                requestLabel.Text = "SESSION APPROVED";
                MessageBox.Show(
                    "Connection approved.\nSession ID: " + sessionId,
                    "REMOTE EYE",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information
                );
            });
        };

        session.ErrorReceived += error =>
        {
            SafeUI(() =>
            {
                MessageBox.Show(
                    error,
                    "REMOTE EYE ERROR",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error
                );
            });
        };
    }

    private async Task ConnectToServerAsync()
    {
        string url = serverUrl.Text.Trim();

        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) ||
            (uri.Scheme != "ws" && uri.Scheme != "wss"))
        {
            MessageBox.Show(
                "Enter a valid WebSocket URL (ws:// or wss://)."
            );
            return;
        }

        connectButton.Enabled = false;

        try
        {
            await session.ConnectAsync(url);
        }
        finally
        {
            connectButton.Enabled = true;
        }
    }

    private void HandleConnectionRequest(
        string requestId,
        string adminId)
    {
        pendingRequestId = requestId;

        requestLabel.Text = "Connection request from: " + adminId;

        DialogResult result = MessageBox.Show(
            "An Admin wants to connect to your computer.\n\n" +
            "Admin ID: " + adminId +
            "\n\nDo you want to allow this connection?",
            "REMOTE EYE - Permission Request",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question
        );

        _ = RespondToRequestAsync(
            requestId,
            result == DialogResult.Yes
        );
    }

    private async Task RespondToRequestAsync(
        string requestId,
        bool accepted)
    {
        try
        {
            if (accepted)
            {
                await session.AcceptRequestAsync(requestId);
                requestLabel.Text = "CONNECTION APPROVED";
            }
            else
            {
                await session.RejectRequestAsync(requestId);
                requestLabel.Text = "CONNECTION REJECTED";
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Connection Error");
        }
    }

    private async Task DisconnectFromServerAsync()
    {
        await session.DisconnectAsync();

        idLabel.Text = "NOT CONNECTED";
        requestLabel.Text = "Waiting for connection requests...";
    }

    private void SafeUI(Action action)
    {
        if (IsDisposed || !IsHandleCreated)
            return;

        if (InvokeRequired)
            BeginInvoke(action);
        else
            action();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        session.Dispose();
        base.OnFormClosed(e);
    }
}
