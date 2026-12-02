
using System;
using System.Drawing;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RemoteEye.Client;

public class AdminForm : Form
{
    private readonly ClientConnection connection = new();

    private TextBox serverUrl = new();
    private TextBox targetId = new();
    private Label adminIdLabel = new();
    private Label statusLabel = new();
    private Label resultLabel = new();

    private Button connectButton = new();
    private Button requestButton = new();
    private Button disconnectButton = new();

    public AdminForm()
    {
        Text = "REMOTE EYE - Admin";
        Size = new Size(850, 600);
        MinimumSize = new Size(700, 500);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(8, 14, 27);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 10);

        BuildInterface();

        connection.StatusChanged += status =>
        {
            SafeUI(() =>
            {
                statusLabel.Text = "SERVER: " + status;
                statusLabel.ForeColor =
                    status == "SERVER CONNECTED"
                    ? Color.LightGreen
                    : Color.Orange;
            });
        };

        connection.MessageReceived += HandleMessage;
    }

    private void BuildInterface()
    {
        Label title = new()
        {
            Text = "REMOTE EYE",
            Font = new Font("Segoe UI", 28, FontStyle.Bold),
            ForeColor = Color.DeepSkyBlue,
            Location = new Point(35, 25),
            AutoSize = true
        };

        Controls.Add(title);

        Label subtitle = new()
        {
            Text = "ADMIN CONTROL PANEL",
            Font = new Font("Segoe UI", 16, FontStyle.Bold),
            Location = new Point(40, 100),
            AutoSize = true
        };

        Controls.Add(subtitle);

        AddLabel("SERVER ADDRESS", 40, 155);

        serverUrl = new TextBox
        {
            Text = "wss://YOUR-SERVER-URL",
            Location = new Point(40, 185),
            Size = new Size(520, 35),
            BackColor = Color.FromArgb(17, 29, 49),
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle
        };

        Controls.Add(serverUrl);

        connectButton = MakeButton(
            "CONNECT",
            580, 182,
            Color.FromArgb(2, 132, 199)
        );

        connectButton.Click += async (s, e) =>
            await ConnectAdminAsync();

        Controls.Add(connectButton);

        Panel panel = new()
        {
            Location = new Point(40, 250),
            Size = new Size(750, 260),
            BackColor = Color.FromArgb(17, 29, 49),
            BorderStyle = BorderStyle.FixedSingle
        };

        Controls.Add(panel);

        Label adminTitle = new()
        {
            Text = "YOUR ADMIN ID",
            Location = new Point(25, 20),
            AutoSize = true,
            ForeColor = Color.LightGray
        };

        panel.Controls.Add(adminTitle);

        adminIdLabel = new Label
        {
            Text = "NOT CONNECTED",
            Location = new Point(25, 48),
            AutoSize = true,
            Font = new Font("Segoe UI", 22, FontStyle.Bold),
            ForeColor = Color.DeepSkyBlue
        };

        panel.Controls.Add(adminIdLabel);

        Label clientTitle = new()
        {
            Text = "CLIENT COMPUTER ID",
            Location = new Point(25, 105),
            AutoSize = true,
            ForeColor = Color.LightGray
        };

        panel.Controls.Add(clientTitle);

        targetId = new TextBox
        {
            Location = new Point(25, 135),
            Size = new Size(400, 35),
            BackColor = Color.FromArgb(8, 14, 27),
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle
        };

        panel.Controls.Add(targetId);

        requestButton = MakeButton(
            "SEND REQUEST",
            445, 132,
            Color.FromArgb(2, 132, 199)
        );

        requestButton.Click += async (s, e) =>
            await SendConnectionRequestAsync();

        panel.Controls.Add(requestButton);

        statusLabel = new Label
        {
            Text = "SERVER: OFFLINE",
            Location = new Point(25, 190),
            AutoSize = true,
            ForeColor = Color.Orange
        };

        panel.Controls.Add(statusLabel);

        resultLabel = new Label
        {
            Text = "Waiting for connection...",
            Location = new Point(25, 220),
            AutoSize = true,
            ForeColor = Color.LightGreen
        };

        panel.Controls.Add(resultLabel);

        disconnectButton = MakeButton(
            "DISCONNECT",
            40, 525,
            Color.FromArgb(190, 45, 65)
        );

        disconnectButton.Click += async (s, e) =>
            await DisconnectAdminAsync();

        Controls.Add(disconnectButton);
    }

    private void AddLabel(string text, int x, int y)
    {
        Controls.Add(new Label
        {
            Text = text,
            Location = new Point(x, y),
            AutoSize = true,
            ForeColor = Color.LightGray
        });
    }

    private Button MakeButton(
        string text,
        int x,
        int y,
        Color color)
    {
        return new Button
        {
            Text = text,
            Location = new Point(x, y),
            Size = new Size(150, 40),
            BackColor = color,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat
        };
    }

    private async Task ConnectAdminAsync()
    {
        string url = serverUrl.Text.Trim();

        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) ||
            (uri.Scheme != "ws" && uri.Scheme != "wss"))
        {
            MessageBox.Show("Enter a valid WebSocket URL.");
            return;
        }

        connectButton.Enabled = false;

        try
        {
            await connection.ConnectAsync(url, "admin");
        }
        finally
        {
            connectButton.Enabled = true;
        }
    }

    private async Task SendConnectionRequestAsync()
    {
        if (!connection.IsConnected)
        {
            MessageBox.Show("Connect to server first.");
            return;
        }

        string id = targetId.Text.Trim().ToUpperInvariant();

        if (string.IsNullOrWhiteSpace(id))
        {
            MessageBox.Show("Enter Client Computer ID.");
            return;
        }

        await connection.SendAsync(new
        {
            type = "request",
            targetId = id
        });

        resultLabel.Text = "Connection request sending...";
    }

    private void HandleMessage(string message)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(message);

            JsonElement root = doc.RootElement;

            if (!root.TryGetProperty("type", out var typeElement))
                return;

            string type = typeElement.GetString() ?? "";

            switch (type)
            {
                case "registered":
                    string id = root.GetProperty("id").GetString() ?? "";

                    SafeUI(() =>
                    {
                        adminIdLabel.Text = id;
                        resultLabel.Text = "ADMIN REGISTERED";
                    });
                    break;

                case "request_sent":
                    SafeUI(() =>
                        resultLabel.Text = "REQUEST SENT - WAITING FOR CLIENT");
                    break;

                case "accepted":
                    SafeUI(() =>
                    {
                        resultLabel.Text = "CONNECTION APPROVED";
                        MessageBox.Show(
                            "Client approved the connection.",
                            "REMOTE EYE",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information
                        );
                    });
                    break;

                case "rejected":
                    SafeUI(() =>
                        resultLabel.Text = "CLIENT REJECTED REQUEST");
                    break;

                case "disconnected":
                    SafeUI(() =>
                        resultLabel.Text = "SESSION DISCONNECTED");
                    break;

                case "error":
                    string error = root.TryGetProperty(
                        "message", out var msg)
                        ? msg.GetString() ?? "Unknown error"
                        : "Unknown error";

                    SafeUI(() =>
                    {
                        resultLabel.Text = "ERROR: " + error;
                        MessageBox.Show(error, "REMOTE EYE");
                    });
                    break;
            }
        }
        catch (JsonException)
        {
            SafeUI(() =>
                resultLabel.Text = "Invalid server message");
        }
    }

    private async Task DisconnectAdminAsync()
    {
        await connection.DisconnectAsync();

        adminIdLabel.Text = "NOT CONNECTED";
        resultLabel.Text = "DISCONNECTED";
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
        connection.Dispose();
        base.OnFormClosed(e);
    }
}

