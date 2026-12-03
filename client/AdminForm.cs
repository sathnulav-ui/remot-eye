
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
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
    private TextBox targetPassword = new();
    private TextBox adminToken = new();

    private Label adminIdLabel = new();
    private Label statusLabel = new();
    private Label resultLabel = new();

    private PictureBox screenView = new();
    private ListBox recentComputersList = new();
    private readonly List<string> recentComputerIds = new();
    private readonly string recentComputersFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "REMOTE EYE",
        "recent-computers.json");

    private Button connectButton = new();
    private Button requestButton = new();
    private Button controlButton = new();
    private Button disconnectButton = new();

    private bool controlPermissionGranted;
    private readonly HashSet<int> pressedAdminKeys = new();
    private readonly object pressedAdminKeysLock = new();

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
        LoadRecentComputers();

        connection.StatusChanged += status =>
        {
            SafeUI(() =>
            {
                statusLabel.Text = "● " + status;
                if (status == "SERVER CONNECTED") connectButton.Text = "Connect";
                statusLabel.ForeColor =
                    status == "SERVER CONNECTED"
                    ? Color.LightGreen
                    : Color.Orange;
            });

            bool connectionLost =
                status == "SERVER DISCONNECTED" ||
                status == "CONNECTION CLOSED" ||
                status == "DISCONNECTED" ||
                status.StartsWith("CONNECTION ERROR:", StringComparison.Ordinal);

            if (connectionLost)
            {
                controlPermissionGranted = false;
                ReleaseAdminKeys();
                _ = CleanupPeerAsync();

                SafeUI(() =>
                {
                    controlButton.Enabled = false;
                    controlButton.Text = "REQUEST MOUSE / KEYBOARD";
                    resultLabel.Text = status;
                });
            }
        };

        connection.MessageReceived += message =>
        {
            _ = HandleMessageAsync(message);
        };

        KeyDown += AdminKeyDown;
        KeyUp += AdminKeyUp;
        Deactivate += (_, _) => ReleaseAdminKeys();
    }

    private void BuildInterface()
    {
        BackColor = Color.FromArgb(248, 249, 252);
        ForeColor = Color.FromArgb(35, 39, 47);
        Font = new Font("Segoe UI", 10);
        Text = "REMOTE EYE";
        Size = new Size(1120, 780);
        MinimumSize = new Size(980, 680);

        Panel sidebar = new()
        {
            Location = new Point(0, 0),
            Size = new Size(250, 740),
            BackColor = Color.White,
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left
        };
        Controls.Add(sidebar);

        Label brand = new()
        {
            Text = "◉  Remote EYE",
            Font = new Font("Segoe UI", 19, FontStyle.Bold),
            ForeColor = Color.FromArgb(30, 45, 65),
            Location = new Point(22, 28),
            AutoSize = true
        };
        sidebar.Controls.Add(brand);

        Label powered = new()
        {
            Text = "Powered by REMOTE EYE",
            Font = new Font("Segoe UI", 8),
            ForeColor = Color.Gray,
            Location = new Point(25, 62),
            AutoSize = true
        };
        sidebar.Controls.Add(powered);

        Label desktopTitle = new()
        {
            Text = "Your Desktop",
            Font = new Font("Segoe UI", 18, FontStyle.Bold),
            Location = new Point(22, 112),
            AutoSize = true
        };
        sidebar.Controls.Add(desktopTitle);

        sidebar.Controls.Add(new Label
        {
            Text = "Your computer can be accessed\nwith this ID and password.",
            Location = new Point(22, 153),
            Size = new Size(205, 45),
            ForeColor = Color.DimGray
        });

        sidebar.Controls.Add(new Label
        {
            Text = "ADMIN ID",
            Location = new Point(24, 222),
            AutoSize = true,
            ForeColor = Color.Gray
        });

        adminIdLabel = new Label
        {
            Text = "Not connected",
            Location = new Point(24, 248),
            Size = new Size(205, 42),
            Font = new Font("Segoe UI", 17, FontStyle.Bold),
            ForeColor = Color.FromArgb(35, 95, 160)
        };
        sidebar.Controls.Add(adminIdLabel);

        statusLabel = new Label
        {
            Text = "● SERVER OFFLINE",
            Location = new Point(24, 305),
            Size = new Size(205, 28),
            ForeColor = Color.DarkOrange
        };
        sidebar.Controls.Add(statusLabel);

        Panel notice = new()
        {
            Location = new Point(0, 585),
            Size = new Size(250, 155),
            BackColor = Color.FromArgb(232, 241, 252),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Left
        };
        notice.Controls.Add(new Label
        {
            Text = "Secure remote access\n\nThe other computer must approve the connection before its screen or controls can be accessed.",
            Location = new Point(18, 18),
            Size = new Size(212, 120),
            ForeColor = Color.FromArgb(45, 70, 100)
        });
        sidebar.Controls.Add(notice);

        Label connectTitle = new()
        {
            Text = "Control Remote Desktop  ⓘ",
            Font = new Font("Segoe UI", 18, FontStyle.Bold),
            Location = new Point(285, 35),
            AutoSize = true
        };
        Controls.Add(connectTitle);

        Panel connectCard = new()
        {
            Location = new Point(280, 78),
            Size = new Size(535, 150),
            BackColor = Color.White
        };
        Controls.Add(connectCard);

        targetId = new TextBox
        {
            PlaceholderText = "Enter partner computer ID",
            Location = new Point(22, 22),
            Size = new Size(185, 48),
            Font = new Font("Segoe UI", 16),
            BorderStyle = BorderStyle.FixedSingle
        };
        targetId.PlaceholderText = "Computer ID";
        connectCard.Controls.Add(targetId);

        targetPassword = new TextBox
        {
            PlaceholderText = "6-digit password",
            Location = new Point(220, 22),
            Size = new Size(190, 48),
            Font = new Font("Segoe UI", 16),
            BorderStyle = BorderStyle.FixedSingle,
            MaxLength = 6
        };
        connectCard.Controls.Add(targetPassword);

        connectButton = MakeButton("Connect", 22, 88, Color.FromArgb(0, 112, 230));
        connectButton.Size = new Size(390, 42);
        connectButton.Font = new Font("Segoe UI", 11, FontStyle.Bold);
        connectButton.Click += async (s, e) =>
        {
            if (!connection.IsConnected)
                await ConnectAdminAsync();
            else
                await SendConnectionRequestAsync();
        };
        connectCard.Controls.Add(connectButton);

        requestButton = MakeButton("Send Request", 0, 0, Color.FromArgb(0, 112, 230));
        requestButton.Visible = false;
        Controls.Add(requestButton);

        sidebar.Controls.Add(new Label { Text = "SERVER ADDRESS", Location = new Point(22, 365), AutoSize = true, ForeColor = Color.Gray });
        serverUrl = new TextBox { Text = "wss://remot-eye.fly.dev", Location = new Point(22, 390), Size = new Size(205, 30), Font = new Font("Segoe UI", 8), BorderStyle = BorderStyle.FixedSingle };
        sidebar.Controls.Add(serverUrl);

        sidebar.Controls.Add(new Label { Text = "ADMIN AUTHENTICATION TOKEN", Location = new Point(22, 435), AutoSize = true, ForeColor = Color.Gray, Font = new Font("Segoe UI", 8) });
        adminToken = new TextBox { Location = new Point(22, 460), Size = new Size(205, 30), Font = new Font("Segoe UI", 9), BorderStyle = BorderStyle.FixedSingle, UseSystemPasswordChar = true, PlaceholderText = "Enter server admin token" };
        sidebar.Controls.Add(adminToken);

        Label recentTitle = new()
        {
            Text = "Recent Computers",
            Font = new Font("Segoe UI", 13, FontStyle.Bold),
            Location = new Point(285, 250),
            AutoSize = true
        };
        Controls.Add(recentTitle);

        recentComputersList = new ListBox
        {
            Location = new Point(285, 282),
            Size = new Size(790, 58),
            Font = new Font("Segoe UI", 10),
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Color.White,
            ForeColor = Color.FromArgb(45, 55, 70),
            IntegralHeight = false
        };
        recentComputersList.SelectedIndexChanged += (_, _) =>
        {
            if (recentComputersList.SelectedItem is string selectedId)
            {
                targetId.Text = selectedId;
                targetPassword.Focus();
            }
        };
        Controls.Add(recentComputersList);

        Label recentHint = new()
        {
            Text = "Select a saved ID above. A fresh one-time password is still required.",
            Location = new Point(285, 343),
            Size = new Size(740, 24),
            ForeColor = Color.Gray,
            Font = new Font("Segoe UI", 8)
        };
        Controls.Add(recentHint);

        Label liveTitle = new()
        {
            Text = "Client Live Screen",
            Font = new Font("Segoe UI", 13, FontStyle.Bold),
            Location = new Point(285, 368),
            AutoSize = true
        };
        Controls.Add(liveTitle);

        screenView = new PictureBox
        {
            Location = new Point(285, 400),
            Size = new Size(790, 250),
            BackColor = Color.Black,
            BorderStyle = BorderStyle.FixedSingle,
            SizeMode = PictureBoxSizeMode.Zoom,
            TabStop = true,
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
        };
        screenView.MouseMove += ScreenViewMouseMove;
        screenView.MouseDown += ScreenViewMouseDown;
        screenView.MouseWheel += ScreenViewMouseWheel;
        Controls.Add(screenView);

        disconnectButton = MakeButton("Disconnect", 285, 675, Color.FromArgb(210, 55, 70));
        disconnectButton.Size = new Size(145, 40);
        disconnectButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        disconnectButton.Click += async (s, e) => await DisconnectAdminAsync();
        Controls.Add(disconnectButton);

        controlButton = MakeButton("Request Mouse / Keyboard", 445, 675, Color.FromArgb(0, 112, 230));
        controlButton.Size = new Size(245, 40);
        controlButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        controlButton.Enabled = false;
        controlButton.Click += async (s, e) => await RequestControlAsync();
        Controls.Add(controlButton);

        resultLabel = new Label
        {
            Text = "Waiting for server connection...",
            Location = new Point(710, 685),
            Size = new Size(350, 28),
            ForeColor = Color.FromArgb(45, 120, 75),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
        };
        Controls.Add(resultLabel);

        ApplyDashboardStyling();
    }

    private void ApplyDashboardStyling()
    {
        BackColor = Color.FromArgb(244, 247, 252);
        ForeColor = Color.FromArgb(31, 41, 55);

        foreach (Control control in Controls)
            StyleDashboardControl(control);

        foreach (Control control in Controls)
        {
            if (control is Panel panel)
            {
                panel.Padding = new Padding(8);
                if (panel.BackColor == Color.White)
                    panel.BackColor = Color.White;
            }
        }
    }

    private void StyleDashboardControl(Control control)
    {
        if (control is Panel panel)
        {
            panel.BorderStyle = BorderStyle.None;
            panel.BackColor = Color.White;
            ApplyRoundedCorners(panel, 16);
        }
        else if (control is Button button)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 0;
            button.Cursor = Cursors.Hand;
            button.Font = new Font("Segoe UI", 10, FontStyle.Bold);
            button.Height = Math.Max(button.Height, 40);
            ApplyRoundedCorners(button, 10);
        }
        else if (control is TextBox textBox)
        {
            textBox.BorderStyle = BorderStyle.FixedSingle;
            textBox.BackColor = Color.FromArgb(248, 250, 253);
            textBox.ForeColor = Color.FromArgb(31, 41, 55);
        }
        else if (control is ListBox listBox)
        {
            listBox.BorderStyle = BorderStyle.None;
            listBox.BackColor = Color.White;
            ApplyRoundedCorners(listBox, 10);
        }
        else if (control is PictureBox pictureBox)
        {
            ApplyRoundedCorners(pictureBox, 12);
        }

        foreach (Control child in control.Controls)
            StyleDashboardControl(child);
    }

    private static void ApplyRoundedCorners(Control control, int radius)
    {
        void UpdateRegion()
        {
            if (control.Width <= 0 || control.Height <= 0 || control.IsDisposed)
                return;

            int diameter = Math.Min(radius * 2, Math.Min(control.Width, control.Height));
            Rectangle bounds = new(0, 0, control.Width, control.Height);

            using GraphicsPath path = new();
            path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();

            Region? oldRegion = control.Region;
            control.Region = new Region(path);
            oldRegion?.Dispose();
        }

        UpdateRegion();
        control.Resize += (_, _) => UpdateRegion();
    }

    private void LoadRecentComputers()
    {
        try
        {
            if (!File.Exists(recentComputersFile))
                return;

            string json = File.ReadAllText(recentComputersFile);
            List<string>? saved = JsonSerializer.Deserialize<List<string>>(json);
            if (saved == null)
                return;

            foreach (string id in saved)
            {
                string cleanId = id.Trim().ToUpperInvariant();
                if (!string.IsNullOrWhiteSpace(cleanId) &&
                    !recentComputerIds.Contains(cleanId))
                {
                    recentComputerIds.Add(cleanId);
                    recentComputersList.Items.Add(cleanId);
                }
            }
        }
        catch (Exception ex)
        {
            resultLabel.Text = "Could not load recent computers: " + ex.Message;
        }
    }

    private void AddRecentComputer(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return;

        id = id.Trim().ToUpperInvariant();

        if (recentComputerIds.Contains(id))
            return;

        recentComputerIds.Insert(0, id);

        // Keep a small local history. OTPs are never stored.
        if (recentComputerIds.Count > 10)
            recentComputerIds.RemoveAt(recentComputerIds.Count - 1);

        recentComputersList.Items.Clear();
        foreach (string savedId in recentComputerIds)
            recentComputersList.Items.Add(savedId);

        try
        {
            string? directory = Path.GetDirectoryName(recentComputersFile);
            if (!string.IsNullOrWhiteSpace(directory))
                Directory.CreateDirectory(directory);

            File.WriteAllText(
                recentComputersFile,
                JsonSerializer.Serialize(recentComputerIds));
        }
        catch (Exception ex)
        {
            resultLabel.Text = "Could not save recent computers: " + ex.Message;
        }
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
            string token = adminToken.Text.Trim();
            if (string.IsNullOrWhiteSpace(token))
            {
                MessageBox.Show("Enter the Admin Token configured in the server environment before connecting.");
                return;
            }

            await connection.ConnectAsync(url, "admin", token);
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

        string password = targetPassword.Text.Trim();

        if (string.IsNullOrWhiteSpace(id))
        {
            MessageBox.Show("Enter Client Computer ID.");
            return;
        }

        if (password.Length != 6 || !int.TryParse(password, out _))
        {
            MessageBox.Show("Enter the 6-digit one-time password shown on the Client computer.");
            return;
        }

        await connection.SendAsync(new
        {
            type = "request",
            targetId = id,
            password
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
                    AddRecentComputer(targetId.Text.Trim().ToUpperInvariant());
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
                    if (!allowed) ReleaseAdminKeys();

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
                case "control_permission_timeout":
                    SafeUI(() =>
                    {
                        controlButton.Text = "REQUEST MOUSE / KEYBOARD";
                        resultLabel.Text = "CONTROL PERMISSION REQUEST TIMED OUT";
                    });
                    break;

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
                    ReleaseAdminKeys();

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
                if (IsDisposed || screenView.IsDisposed)
                {
                    bitmap.Dispose();
                    return;
                }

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

        Rectangle display = GetDisplayedImageRectangle();
        if (display.Width <= 0 || display.Height <= 0 ||
            !display.Contains(e.Location))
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

    private void ScreenViewMouseWheel(object? sender, MouseEventArgs e)
    {
        screenView.Focus();

        if (!controlPermissionGranted)
            return;

        SendRemoteInput(new
        {
            action = "mouse_scroll",
            delta = Math.Clamp(e.Delta, -1200, 1200)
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

        int key = (int)e.KeyCode;
        bool added;
        lock (pressedAdminKeysLock)
            added = pressedAdminKeys.Add(key);

        if (added)
            SendRemoteInput(new { action = "key_down", key });

        e.Handled = true;
        e.SuppressKeyPress = true;
    }

    private void AdminKeyUp(object? sender, KeyEventArgs e)
    {
        int key = (int)e.KeyCode;
        bool removed;
        lock (pressedAdminKeysLock)
            removed = pressedAdminKeys.Remove(key);

        if (!removed)
            return;

        if (controlPermissionGranted && connection.IsConnected)
            SendRemoteInput(new { action = "key_up", key });

        e.Handled = true;
        e.SuppressKeyPress = true;
    }

    private void ReleaseAdminKeys()
    {
        int[] keys;
        lock (pressedAdminKeysLock)
        {
            if (pressedAdminKeys.Count == 0)
                return;

            keys = pressedAdminKeys.ToArray();
            pressedAdminKeys.Clear();
        }

        if (controlPermissionGranted && connection.IsConnected)
        {
            foreach (int key in keys)
                SendRemoteInput(new { action = "key_up", key });
        }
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

        SafeUI(() =>
        {
            if (screenView.Image != null)
            {
                Image oldImage = screenView.Image;
                screenView.Image = null;
                oldImage.Dispose();
            }
        });

        await Task.CompletedTask;
    }

    private async Task DisconnectAdminAsync()
    {
        try
        {
            ReleaseAdminKeys();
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
        if (IsDisposed || Disposing || !IsHandleCreated)
            return;

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(action);
            }
            catch (InvalidOperationException)
            {
                // The form may close between the handle check and BeginInvoke.
            }
        }
        else if (!IsDisposed && !Disposing)
        {
            action();
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        ReleaseAdminKeys();
        peer?.Dispose();
        connection.Dispose();

        if (screenView.Image != null)
            screenView.Image.Dispose();

        base.OnFormClosed(e);
    }
}
