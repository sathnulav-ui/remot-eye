
using System;
using System.Drawing;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RemoteEye.Client;

public class MainForm : Form
{
    private readonly ClientConnection connection = new();

    private WebRtcPeer? peer;
    private ScreenVideoSession? screenSession;

    private TextBox serverUrl = new();
    private Label idLabel = new();
    private Label passwordLabel = new();
    private Label statusLabel = new();
    private Label requestLabel = new();
    private Button connectButton = new();
    private Button disconnectButton = new();
    private Button revokeButton = new();

    private bool permissionGranted;
    private bool controlPermissionGranted;

    public MainForm()
    {
        Text = "REMOTE EYE - Client";
        Size = new Size(850, 650);
        MinimumSize = new Size(700, 550);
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

        connection.MessageReceived += message =>
        {
            _ = HandleServerMessageAsync(message);
        };
    }

    private void BuildInterface()
    {
        Controls.Add(new Label
        {
            Text = "REMOTE EYE",
            Font = new Font("Segoe UI", 26, FontStyle.Bold),
            ForeColor = Color.DeepSkyBlue,
            Location = new Point(35, 25),
            AutoSize = true
        });

        Controls.Add(new Label
        {
            Text = "CLIENT COMPUTER",
            Font = new Font("Segoe UI", 18, FontStyle.Bold),
            Location = new Point(40, 100),
            AutoSize = true
        });

        Controls.Add(new Label
        {
            Text = "SERVER ADDRESS",
            Location = new Point(40, 160),
            AutoSize = true,
            ForeColor = Color.LightGray
        });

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
            Size = new Size(750, 250),
            BackColor = Color.FromArgb(17, 29, 49),
            BorderStyle = BorderStyle.FixedSingle
        };
        Controls.Add(panel);

        panel.Controls.Add(new Label
        {
            Text = "YOUR COMPUTER ID",
            Location = new Point(25, 25),
            AutoSize = true,
            ForeColor = Color.LightGray
        });

        idLabel = new Label
        {
            Text = "NOT CONNECTED",
            Location = new Point(25, 55),
            AutoSize = true,
            Font = new Font("Segoe UI", 23, FontStyle.Bold),
            ForeColor = Color.DeepSkyBlue
        };
        panel.Controls.Add(idLabel);

        panel.Controls.Add(new Label
        {
            Text = "ONE-TIME PASSWORD (valid for 5 minutes)",
            Location = new Point(25, 100),
            AutoSize = true,
            ForeColor = Color.LightGray
        });

        passwordLabel = new Label
        {
            Text = "Waiting for server...",
            Location = new Point(300, 88),
            Size = new Size(300, 38),
            Font = new Font("Segoe UI", 19, FontStyle.Bold),
            ForeColor = Color.Gold
        };
        panel.Controls.Add(passwordLabel);

        statusLabel = new Label
        {
            Text = "SERVER: OFFLINE",
            Location = new Point(25, 145),
            AutoSize = true,
            ForeColor = Color.Orange
        };
        panel.Controls.Add(statusLabel);

        requestLabel = new Label
        {
            Text = "Waiting for connection requests...",
            Location = new Point(25, 175),
            AutoSize = true,
            ForeColor = Color.LightGreen
        };
        panel.Controls.Add(requestLabel);

        revokeButton = new Button
        {
            Text = "REVOKE CONTROL",
            Location = new Point(25, 205),
            Size = new Size(190, 38),
            BackColor = Color.FromArgb(190, 45, 65),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Enabled = false
        };
        revokeButton.Click += async (s, e) =>
            await RevokeControlAsync();
        panel.Controls.Add(revokeButton);

        disconnectButton = new Button
        {
            Text = "DISCONNECT",
            Location = new Point(40, 535),
            Size = new Size(180, 40),
            BackColor = Color.FromArgb(190, 45, 65),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat
        };
        disconnectButton.Click += async (s, e) =>
            await DisconnectFromServerAsync();
        Controls.Add(disconnectButton);
    }

    private async Task ConnectToServerAsync()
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
            await connection.ConnectAsync(url, "client");
        }
        finally
        {
            connectButton.Enabled = true;
        }
    }

    private async Task HandleServerMessageAsync(string message)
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
                    string otp = root.TryGetProperty("oneTimePassword", out JsonElement passwordElement)
                        ? passwordElement.GetString() ?? "Unavailable"
                        : "Not provided";

                    SafeUI(() =>
                    {
                        idLabel.Text = id;
                        passwordLabel.Text = otp;
                        requestLabel.Text = "Computer registered successfully";
                    });
                    break;
                }

                case "connection_request":
                {
                    string requestId =
                        root.GetProperty("requestId").GetString() ?? "";

                    string adminId =
                        root.GetProperty("adminId").GetString() ?? "";

                    SafeUI(() =>
                        _ = HandleConnectionRequestAsync(requestId, adminId));
                    break;
                }

                case "accepted":
                    SafeUI(() =>
                        requestLabel.Text = "CONNECTION APPROVED");

                    await PrepareVideoSessionAsync();
                    break;

                case "control_permission_request":
                {
                    string adminId =
                        root.TryGetProperty("adminId", out JsonElement admin)
                        ? admin.GetString() ?? "Unknown"
                        : "Unknown";

                    SafeUI(() =>
                        _ = HandleControlPermissionRequestAsync(adminId));
                    break;
                }

                case "control_permission":
                    break;

                case "remote_input":
                {
                    if (!controlPermissionGranted)
                        return;

                    if (!root.TryGetProperty("payload", out JsonElement payload))
                        return;

                    HandleRemoteInput(payload);
                    break;
                }

                case "offer":
                {
                    if (peer == null)
                        return;

                    string offer = GetPayloadJson(root);
                    string answer = await peer.CreateAnswerAsync(offer);

                    using JsonDocument answerDoc = JsonDocument.Parse(answer);

                    await connection.SendAsync(new
                    {
                        type = "answer",
                        payload = answerDoc.RootElement.Clone()
                    });

                    SafeUI(() =>
                        requestLabel.Text = "WEBRTC ANSWER SENT");
                    break;
                }

                case "answer":
                    if (peer != null)
                        await peer.SetRemoteDescriptionAsync(GetPayloadJson(root));
                    break;

                case "ice":
                    if (peer != null)
                        peer.AddIceCandidate(GetPayloadJson(root));
                    break;

                case "rejected":
                    SafeUI(() =>
                        requestLabel.Text = "CONNECTION REJECTED");

                    await CleanupVideoSessionAsync();
                    break;

                case "disconnected":
                    controlPermissionGranted = false;

                    SafeUI(() =>
                    {
                        revokeButton.Enabled = false;
                        requestLabel.Text = "SESSION DISCONNECTED";
                    });

                    await CleanupVideoSessionAsync();
                    break;

                case "error":
                {
                    string error =
                        root.TryGetProperty("message", out JsonElement msg)
                        ? msg.GetString() ?? "Unknown error"
                        : "Unknown error";

                    SafeUI(() =>
                        MessageBox.Show(error, "REMOTE EYE ERROR"));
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

    private void HandleRemoteInput(JsonElement payload)
    {
        if (!payload.TryGetProperty("action", out JsonElement actionElement))
            return;

        string action = actionElement.GetString() ?? "";

        switch (action)
        {
            case "mouse_move":
            {
                double x = payload.GetProperty("x").GetDouble();
                double y = payload.GetProperty("y").GetDouble();
                RemoteInputController.MoveMouse(x, y);
                break;
            }

            case "mouse_click":
            {
                string button = payload.GetProperty("button").GetString() ?? "";
                RemoteInputController.MouseClick(button);
                break;
            }

            case "key_down":
            {
                int key = payload.GetProperty("key").GetInt32();
                RemoteInputController.KeyDown(key);
                break;
            }

            case "key_up":
            {
                int key = payload.GetProperty("key").GetInt32();
                RemoteInputController.KeyUp(key);
                break;
            }
        }
    }

    private async Task HandleControlPermissionRequestAsync(string adminId)
    {
        if (!permissionGranted)
        {
            await connection.SendAsync(new
            {
                type = "control_permission",
                allowed = false
            });
            return;
        }

        DialogResult result = MessageBox.Show(
            "Admin ID: " + adminId +
            "\n\nThis Admin wants to control your mouse and keyboard." +
            "\n\nAllow remote mouse and keyboard control?",
            "REMOTE EYE - CONTROL PERMISSION",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning
        );

        controlPermissionGranted = result == DialogResult.Yes;

        await connection.SendAsync(new
        {
            type = "control_permission",
            allowed = controlPermissionGranted
        });

        SafeUI(() =>
        {
            revokeButton.Enabled = controlPermissionGranted;
            requestLabel.Text = controlPermissionGranted
                ? "REMOTE CONTROL ALLOWED"
                : "REMOTE CONTROL DENIED";
        });
    }

    private async Task RevokeControlAsync()
    {
        controlPermissionGranted = false;

        await connection.SendAsync(new
        {
            type = "control_permission",
            allowed = false
        });

        revokeButton.Enabled = false;
        requestLabel.Text = "REMOTE CONTROL REVOKED";
    }

    private string GetPayloadJson(JsonElement root)
    {
        if (!root.TryGetProperty("payload", out JsonElement payload))
            throw new InvalidOperationException("Missing signaling payload.");

        return payload.ValueKind == JsonValueKind.String
            ? payload.GetString() ?? ""
            : payload.GetRawText();
    }

    private async Task HandleConnectionRequestAsync(
        string requestId,
        string adminId)
    {
        DialogResult result = MessageBox.Show(
            "An Admin wants to connect to your computer.\n\n" +
            "Admin ID: " + adminId +
            "\n\nDo you want to allow this connection?",
            "REMOTE EYE - Permission Request",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question
        );

        try
        {
            if (result == DialogResult.Yes)
            {
                await connection.SendAsync(new
                {
                    type = "accept",
                    requestId
                });

                requestLabel.Text = "CONNECTION APPROVED";
            }
            else
            {
                await connection.SendAsync(new
                {
                    type = "reject",
                    requestId
                });

                requestLabel.Text = "CONNECTION REJECTED";
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Connection Error");
        }
    }

    private async Task PrepareVideoSessionAsync()
    {
        await CleanupVideoSessionAsync();

        peer = new WebRtcPeer();

        peer.LocalIceCandidateReady += candidate =>
        {
            using JsonDocument candidateDoc = JsonDocument.Parse(candidate);

            _ = connection.SendAsync(new
            {
                type = "ice",
                payload = candidateDoc.RootElement.Clone()
            });
        };

        peer.ConnectionStateChanged += state =>
        {
            SafeUI(() => requestLabel.Text = "WEBRTC: " + state);
        };

        ScreenSharingService sharing = new();

        screenSession = new ScreenVideoSession(peer, sharing);

        screenSession.ErrorOccurred += error =>
        {
            SafeUI(() => MessageBox.Show(error, "Screen Sharing Error"));
        };

        permissionGranted = screenSession.Start();

        if (!permissionGranted)
        {
            requestLabel.Text = "SCREEN SHARING NOT ALLOWED";

            await connection.SendAsync(new
            {
                type = "disconnect"
            });

            await CleanupVideoSessionAsync();
            return;
        }

        requestLabel.Text = "SCREEN SHARING STARTED";
    }

    private async Task CleanupVideoSessionAsync()
    {
        controlPermissionGranted = false;
        revokeButton.Enabled = false;

        if (screenSession != null)
        {
            await screenSession.StopAsync();
            screenSession.Dispose();
            screenSession = null;
        }

        peer?.Dispose();
        peer = null;

        permissionGranted = false;
    }

    private async Task DisconnectFromServerAsync()
    {
        try
        {
            if (controlPermissionGranted)
            {
                await connection.SendAsync(new
                {
                    type = "control_permission",
                    allowed = false
                });
            }

            controlPermissionGranted = false;

            await connection.SendAsync(new
            {
                type = "disconnect"
            });

            await CleanupVideoSessionAsync();
            await connection.DisconnectAsync();

            idLabel.Text = "NOT CONNECTED";
            requestLabel.Text = "Waiting for connection requests...";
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
        screenSession?.Dispose();
        peer?.Dispose();
        connection.Dispose();

        base.OnFormClosed(e);
    }
}
