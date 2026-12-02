
using System;
using System.Drawing;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RemoteEye.Client;

public class AdminForm : Form
{
    private readonly ClientConnection connection = new();

    private WebRtcPeer? peer;

    private TextBox serverUrl = new();
    private TextBox targetId = new();

    private Label adminIdLabel = new();
    private Label statusLabel = new();
    private Label resultLabel = new();

    private PictureBox screenView = new();

    private Button connectButton = new();
    private Button requestButton = new();
    private Button controlButton = new();
    private Button disconnectButton = new();

    private bool controlPermissionGranted;

    public AdminForm()
    {
        Text = "REMOTE EYE - Admin";
        Size = new Size(1100, 780);
        MinimumSize = new Size(900, 650);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(8, 14, 27);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 10);
        KeyPreview = true;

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

        connection.MessageReceived += message =>
        {
            _ = HandleMessageAsync(message);
        };

        KeyDown += AdminKeyDown;
        KeyUp += AdminKeyUp;
    }

    private void BuildInterface()
    {
        Controls.Add(new Label
        {
            Text = "REMOTE EYE",
            Font = new Font("Segoe UI", 26, FontStyle.Bold),
            ForeColor = Color.DeepSkyBlue,
            Location = new Point(30, 20),
            AutoSize = true
        });

        Controls.Add(new Label
        {
            Text = "ADMIN CONTROL PANEL",
            Location = new Point(35, 75),
            AutoSize = true
        });

        AddLabel("SERVER ADDRESS", 35, 115);

        serverUrl = new TextBox
        {
            Text = "wss://YOUR-SERVER-URL",
            Location = new Point(35, 145),
            Size = new Size(500, 32),
            BackColor = Color.FromArgb(17, 29, 49),
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle
        };
        Controls.Add(serverUrl);

        connectButton = MakeButton(
            "CONNECT", 550, 142,
            Color.FromArgb(2, 132, 199)
        );

        connectButton.Click += async (s, e) =>
            await ConnectAdminAsync();

        Controls.Add(connectButton);

        Panel controlPanel = new()
        {
            Location = new Point(35, 195),
            Size = new Size(1000, 150),
            BackColor = Color.FromArgb(17, 29, 49)
        };
        Controls.Add(controlPanel);

        controlPanel.Controls.Add(new Label
        {
            Text = "YOUR ADMIN ID",
            Location = new Point(20, 15),
            AutoSize = true,
            ForeColor = Color.LightGray
        });

        adminIdLabel = new Label
        {
            Text = "NOT CONNECTED",
            Location = new Point(20, 42),
            AutoSize = true,
            Font = new Font("Segoe UI", 18, FontStyle.Bold),
            ForeColor = Color.DeepSkyBlue
        };
        controlPanel.Controls.Add(adminIdLabel);

        controlPanel.Controls.Add(new Label
        {
            Text = "CLIENT COMPUTER ID",
            Location = new Point(400, 15),
            AutoSize = true,
            ForeColor = Color.LightGray
        });

        targetId = new TextBox
        {
            Location = new Point(400, 45),
            Size = new Size(300, 32),
            BackColor = Color.FromArgb(8, 14, 27),
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle
        };
        controlPanel.Controls.Add(targetId);

        requestButton = MakeButton(
            "SEND REQUEST", 720, 42,
            Color.FromArgb(2, 132, 199)
        );

        requestButton.Click += async (s, e) =>
            await SendConnectionRequestAsync();

        controlPanel.Controls.Add(requestButton);

        statusLabel = new Label
        {
            Text = "SERVER: OFFLINE",
            Location = new Point(20, 95),
            AutoSize = true,
            ForeColor = Color.Orange
        };
        controlPanel.Controls.Add(statusLabel);

        resultLabel = new Label
        {
            Text = "Waiting for connection...",
            Location = new Point(400, 95),
            AutoSize = true,
            ForeColor = Color.LightGreen
        };
        controlPanel.Controls.Add(resultLabel);

        Controls.Add(new Label
        {
            Text = "CLIENT LIVE SCREEN",
            Location = new Point(35, 365),
            AutoSize = true,
            Font = new Font("Segoe UI", 14, FontStyle.Bold),
            ForeColor = Color.DeepSkyBlue
        });

        screenView = new PictureBox
        {
            Location = new Point(35, 400),
            Size = new Size(1000, 270),
            BackColor = Color.Black,
            BorderStyle = BorderStyle.FixedSingle,
            SizeMode = PictureBoxSizeMode.Zoom,
            TabStop = true
        };

        screenView.MouseMove += ScreenViewMouseMove;
        screenView.MouseDown += ScreenViewMouseDown;

        Controls.Add(screenView);

        controlButton = MakeButton(
            "REQUEST MOUSE / KEYBOARD", 230, 690,
            Color.FromArgb(2, 132, 199)
        );
        controlButton.Size = new Size(260, 38);
        controlButton.Enabled = false;
        controlButton.Click += async (s, e) =>
            await RequestControlAsync();
        Controls.Add(controlButton);

        disconnectButton = MakeButton(
            "DISCONNECT", 35, 690,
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
            Size = new Size(150, 38),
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

        resultLabel.Text = "REQUEST SENDING...";
    }

    private async Task HandleMessageAsync(string message)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(message);
            JsonElement root = doc.RootElement;

            if (!root.TryGetProperty("type", out JsonElement typeElement))
                return;

            string type = typeElement.GetString() ?? "";

            switch (type)
            {
                case "registered":
                {
                    string id = root.GetProperty("id").GetString() ?? "";

                    SafeUI(() =>
                    {
                        adminIdLabel.Text = id;
                        resultLabel.Text = "ADMIN REGISTERED";
                    });
                    break;
                }

                case "request_sent":
                    SafeUI(() =>
                        resultLabel.Text = "WAITING FOR CLIENT APPROVAL");
                    break;

                case "accepted":
                    SafeUI(() =>
                    {
                        resultLabel.Text = "CLIENT APPROVED - CONNECTING";
                        controlButton.Enabled = true;
                    });

                    await StartVideoConnectionAsync();
                    break;

                case "control_permission":
                {
                    bool allowed =
                        root.TryGetProperty("allowed", out JsonElement value) &&
                        value.GetBoolean();

                    controlPermissionGranted = allowed;

                    SafeUI(() =>
                    {
                        controlButton.Text = allowed
                            ? "CONTROL ENABLED"
                            : "REQUEST MOUSE / KEYBOARD";

                        resultLabel.Text = allowed
                            ? "CLIENT ALLOWED REMOTE CONTROL"
                            : "CLIENT DENIED OR REVOKED CONTROL";
                    });
                    break;
                }

                case "answer":
                {
                    if (peer == null)
                        return;

                    await peer.SetRemoteDescriptionAsync(
                        GetPayloadJson(root)
                    );

                    SafeUI(() =>
                        resultLabel.Text = "WEBRTC ANSWER RECEIVED");
                    break;
                }

                case "ice":
                {
                    if (peer == null)
                        return;

                    peer.AddIceCandidate(GetPayloadJson(root));
                    break;
                }

                case "rejected":
                    SafeUI(() =>
                        resultLabel.Text = "CLIENT REJECTED REQUEST");

                    await CleanupPeerAsync();
                    break;

                case "disconnected":
                    controlPermissionGranted = false;

                    SafeUI(() =>
                    {
                        controlButton.Enabled = false;
                        controlButton.Text = "REQUEST MOUSE / KEYBOARD";
                        resultLabel.Text = "SESSION DISCONNECTED";
                    });

                    await CleanupPeerAsync();
                    break;

                case "error":
                {
                    string error =
                        root.TryGetProperty("message", out JsonElement msg)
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
        }
        catch (Exception ex)
        {
            SafeUI(() =>
                MessageBox.Show(ex.Message, "REMOTE EYE ERROR"));
        }
    }

    private string GetPayloadJson(JsonElement root)
    {
        if (!root.TryGetProperty("payload", out JsonElement payload))
            throw new InvalidOperationException(
                "Missing signaling payload."
            );

        return payload.ValueKind == JsonValueKind.String
            ? payload.GetString() ?? ""
            : payload.GetRawText();
    }

    private async Task StartVideoConnectionAsync()
    {
        await CleanupPeerAsync();

        peer = new WebRtcPeer(receiveOnly: true);

        peer.LocalIceCandidateReady += candidate =>
        {
            using JsonDocument candidateDoc =
                JsonDocument.Parse(candidate);

            _ = connection.SendAsync(new
            {
                type = "ice",
                payload = candidateDoc.RootElement.Clone()
            });
        };

        peer.ConnectionStateChanged += state =>
        {
            SafeUI(() =>
                resultLabel.Text = "WEBRTC: " + state);
        };

        peer.VideoFrameReceived += bitmap =>
        {
            SafeUI(() =>
            {
                Image? oldImage = screenView.Image;
                screenView.Image = bitmap;
                oldImage?.Dispose();
            });
        };

        string offer = await peer.CreateOfferAsync();

        using JsonDocument offerDoc = JsonDocument.Parse(offer);

        await connection.SendAsync(new
        {
            type = "offer",
            payload = offerDoc.RootElement.Clone()
        });

        SafeUI(() =>
            resultLabel.Text = "VIDEO OFFER SENT - WAITING...");
    }

    private async Task RequestControlAsync()
    {
        if (!connection.IsConnected || peer == null)
        {
            MessageBox.Show("Connect to a client first.");
            return;
        }

        if (controlPermissionGranted)
        {
            MessageBox.Show(
                "Remote control is already enabled. " +
                "The Client can revoke permission at any time."
            );
            return;
        }

        await connection.SendAsync(new
        {
            type = "control_request"
        });

        resultLabel.Text = "WAITING FOR MOUSE / KEYBOARD APPROVAL";
    }

    private void ScreenViewMouseMove(object? sender, MouseEventArgs e)
    {
        if (!controlPermissionGranted || screenView.Image == null)
            return;

        Rectangle display = GetDisplayedImageRectangle();

        if (display.Width <= 0 || display.Height <= 0)
            return;

        if (!display.Contains(e.Location))
            return;

        double x = (double)(e.X - display.X) / display.Width;
        double y = (double)(e.Y - display.Y) / display.Height;

        SendRemoteInput(new
        {
            action = "mouse_move",
            x,
            y
        });
    }

    private void ScreenViewMouseDown(object? sender, MouseEventArgs e)
    {
        screenView.Focus();

        if (!controlPermissionGranted)
            return;

        string button = e.Button switch
        {
            MouseButtons.Left => "left",
            MouseButtons.Right => "right",
            MouseButtons.Middle => "middle",
            _ => ""
        };

        if (button == "")
            return;

        SendRemoteInput(new
        {
            action = "mouse_click",
            button
        });
    }

    private Rectangle GetDisplayedImageRectangle()
    {
        if (screenView.Image == null)
            return Rectangle.Empty;

        float imageWidth = screenView.Image.Width;
        float imageHeight = screenView.Image.Height;

        float scale = Math.Min(
            (float)screenView.ClientSize.Width / imageWidth,
            (float)screenView.ClientSize.Height / imageHeight
        );

        int width = (int)(imageWidth * scale);
        int height = (int)(imageHeight * scale);

        int x = (screenView.ClientSize.Width - width) / 2;
        int y = (screenView.ClientSize.Height - height) / 2;

        return new Rectangle(x, y, width, height);
    }

    private void AdminKeyDown(object? sender, KeyEventArgs e)
    {
        if (!controlPermissionGranted || !screenView.Focused)
            return;

        SendRemoteInput(new
        {
            action = "key_down",
            key = (int)e.KeyCode
        });

        e.Handled = true;
        e.SuppressKeyPress = true;
    }

    private void AdminKeyUp(object? sender, KeyEventArgs e)
    {
        if (!controlPermissionGranted || !screenView.Focused)
            return;

        SendRemoteInput(new
        {
            action = "key_up",
            key = (int)e.KeyCode
        });

        e.Handled = true;
        e.SuppressKeyPress = true;
    }

    private void SendRemoteInput(object payload)
    {
        if (!controlPermissionGranted || !connection.IsConnected)
            return;

        _ = connection.SendAsync(new
        {
            type = "remote_input",
            payload
        });
    }

    private async Task CleanupPeerAsync()
    {
        controlPermissionGranted = false;

        SafeUI(() =>
        {
            controlButton.Enabled = false;
            controlButton.Text = "REQUEST MOUSE / KEYBOARD";
        });

        if (peer != null)
        {
            peer.Dispose();
            peer = null;
        }

        if (screenView.Image != null)
        {
            Image oldImage = screenView.Image;
            screenView.Image = null;
            oldImage.Dispose();
        }

        await Task.CompletedTask;
    }

    private async Task DisconnectAdminAsync()
    {
        try
        {
            controlPermissionGranted = false;

            await connection.SendAsync(new
            {
                type = "disconnect"
            });

            await CleanupPeerAsync();
            await connection.DisconnectAsync();

            adminIdLabel.Text = "NOT CONNECTED";
            resultLabel.Text = "DISCONNECTED";
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Disconnect Error");
        }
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
        peer?.Dispose();
        connection.Dispose();

        if (screenView.Image != null)
            screenView.Image.Dispose();

        base.OnFormClosed(e);
    }
}
