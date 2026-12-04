
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RemoteEye.Client;

public class MainForm : Form
{
    private readonly ClientConnection connection = new();

    private WebRtcPeer? peer;
    private ScreenVideoSession? screenSession;
    private ScreenSharingService? sharingService;

    private TextBox serverUrl = new();
    private Label idLabel = new();
    private Label passwordLabel = new();
    private Label statusLabel = new();
    private Label requestLabel = new();
    private Button connectButton = new();
    private Button revokeButton = new();
    private Panel serverSettingsPanel = new();
    private Label settingsLink = new();
    private ComboBox monitorSelector = new();
    private readonly System.Windows.Forms.Timer passwordExpiryTimer = new() { Interval = 1000 };
    private readonly System.Windows.Forms.Timer reconnectTimer = new() { Interval = 5000 };
    private bool userRequestedDisconnect;
    private DateTime passwordExpiresAt;
    private string? pendingOfferDescription;
    private readonly Queue<string> pendingRemoteIceCandidates = new();

    private int selectedMonitorIndex;
    private bool permissionGranted;
    private bool controlPermissionGranted;

    public MainForm()
    {
        Text = "REMOTE EYE — Client Dashboard";
        ClientSize = new Size(430, 820);
        MinimumSize = new Size(390, 700);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(246, 246, 249);
        ForeColor = Color.FromArgb(35, 39, 48);
        Font = new Font("Segoe UI", 9.5F);
        AutoScroll = true;

        BuildInterface();

        passwordExpiryTimer.Tick += (_, _) => UpdatePasswordExpiry();
        reconnectTimer.Tick += async (_, _) =>
        {
            reconnectTimer.Stop();
            if (IsDisposed || Disposing || userRequestedDisconnect || connection.IsConnected)
                return;

            await ConnectToServerAsync(automatic: true);
        };

        connection.StatusChanged += status =>
        {
            SafeUI(() =>
            {
                statusLabel.Text = status == "SERVER CONNECTED"
                    ? "●  Ready — server connected"
                    : "●  Server offline";

                statusLabel.ForeColor = status == "SERVER CONNECTED"
                    ? Color.FromArgb(27, 157, 132)
                    : Color.FromArgb(205, 139, 35);

                if (status == "DISCONNECTED" ||
                    status.StartsWith("CONNECTION ERROR:", StringComparison.Ordinal))
                {
                    _ = HandleUnexpectedDisconnectAsync(status);
                }
            });
        };

        connection.MessageReceived += message =>
        {
            _ = HandleServerMessageAsync(message);
        };

        Shown += async (_, _) => await ConnectToServerAsync();
    }

    private void BuildInterface()
    {
        Controls.Clear();

        Label powered = new()
        {
            Text = "Powered by RemoteEYE.lk",
            Font = new Font("Segoe UI", 8, FontStyle.Underline),
            ForeColor = Color.Gray,
            AutoSize = true,
            Location = new Point(145, 10)
        };
        Controls.Add(powered);

        Panel logoMark = new()
        {
            Location = new Point(22, 38),
            Size = new Size(54, 54),
            BackColor = Color.FromArgb(22, 123, 205)
        };

        logoMark.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            using Pen pen = new(Color.White, 2.5F);

            e.Graphics.DrawEllipse(pen, 7, 15, 40, 24);
            e.Graphics.DrawEllipse(pen, 20, 19, 14, 14);
            e.Graphics.FillEllipse(Brushes.White, 25, 24, 5, 5);
        };

        Controls.Add(logoMark);

        Label brand = new()
        {
            Text = "Remote",
            Font = new Font("Segoe UI", 23, FontStyle.Bold | FontStyle.Italic),
            ForeColor = Color.FromArgb(27, 37, 55),
            AutoSize = true,
            Location = new Point(87, 44)
        };
        Controls.Add(brand);

        Label brandEye = new()
        {
            Text = "EYE",
            Font = new Font("Segoe UI", 23, FontStyle.Bold | FontStyle.Italic),
            ForeColor = Color.FromArgb(0, 126, 220),
            AutoSize = true,
            Location = new Point(176, 44)
        };
        Controls.Add(brandEye);

        Label desktopTitle = new()
        {
            Text = "Your Desktop",
            Font = new Font("Segoe UI", 17, FontStyle.Bold),
            ForeColor = Color.FromArgb(32, 35, 42),
            AutoSize = true,
            Location = new Point(22, 112)
        };
        Controls.Add(desktopTitle);

        Label subtitle = new()
        {
            Text = "Your desktop can be accessed with this ID\nand password.",
            Font = new Font("Segoe UI", 9.5F),
            ForeColor = Color.FromArgb(83, 86, 94),
            AutoSize = true,
            Location = new Point(22, 148)
        };
        Controls.Add(subtitle);

        Panel idCard = CreateInfoCard(22, 205, 365, 76);
        Controls.Add(idCard);

        Label idCaption = new()
        {
            Text = "ID",
            Font = new Font("Segoe UI", 9),
            ForeColor = Color.Gray,
            AutoSize = true,
            Location = new Point(10, 7)
        };
        idCard.Controls.Add(idCaption);

        idLabel = new Label
        {
            Text = "Not connected",
            Font = new Font("Segoe UI", 18),
            ForeColor = Color.FromArgb(45, 50, 58),
            AutoSize = true,
            Location = new Point(10, 29)
        };
        idCard.Controls.Add(idLabel);

        Button copyIdButton = MakeIconButton("⋮", 322, 15);
        copyIdButton.Click += (_, _) =>
            CopyValue(idLabel.Text, "Computer ID");

        idCard.Controls.Add(copyIdButton);

        Panel passwordCard = CreateInfoCard(22, 294, 365, 76);
        Controls.Add(passwordCard);

        Label passwordCaption = new()
        {
            Text = "One-time password (valid for 5 minutes)",
            Font = new Font("Segoe UI", 9),
            ForeColor = Color.Gray,
            AutoSize = true,
            Location = new Point(10, 7)
        };
        passwordCard.Controls.Add(passwordCaption);

        passwordLabel = new Label
        {
            Text = "Waiting for server...",
            Font = new Font("Segoe UI", 15),
            ForeColor = Color.FromArgb(45, 50, 58),
            AutoSize = true,
            Location = new Point(10, 34)
        };
        passwordCard.Controls.Add(passwordLabel);

        Button copyPasswordButton = MakeIconButton("⧉", 322, 24);
        copyPasswordButton.Click += (_, _) =>
            CopyValue(passwordLabel.Text, "One-time password");

        passwordCard.Controls.Add(copyPasswordButton);

        Label monitorCaption = new()
        {
            Text = "SELECT MONITOR",
            Font = new Font("Segoe UI", 9, FontStyle.Bold),
            ForeColor = Color.FromArgb(65, 72, 85),
            AutoSize = true,
            Location = new Point(22, 380)
        };
        Controls.Add(monitorCaption);

        monitorSelector = new ComboBox
        {
            Location = new Point(145, 376),
            Size = new Size(242, 30),
            DropDownStyle = ComboBoxStyle.DropDownList,
            Font = new Font("Segoe UI", 9.5F),
            BackColor = Color.White,
            ForeColor = Color.FromArgb(35, 39, 48)
        };

        RefreshMonitorOptions();

        monitorSelector.SelectedIndexChanged += (_, _) =>
        {
            if (monitorSelector.SelectedIndex < 0)
                return;

            selectedMonitorIndex = monitorSelector.SelectedIndex;
            RemoteInputController.SetTargetScreen(selectedMonitorIndex);

            try
            {
                sharingService?.SelectScreen(selectedMonitorIndex);

                requestLabel.Text =
                    "Selected " + monitorSelector.SelectedItem;
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    ex.Message,
                    "Monitor Selection Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        };

        Controls.Add(monitorSelector);

        GradientPanel securityPanel = new()
        {
            Location = new Point(0, 425),
            Size = new Size(410, 195),
            StartColor = Color.FromArgb(22, 119, 205),
            EndColor = Color.FromArgb(56, 157, 220)
        };

        securityPanel.Paint += (_, e) =>
        {
            using LinearGradientBrush brush = new(
                securityPanel.ClientRectangle,
                securityPanel.StartColor,
                securityPanel.EndColor,
                LinearGradientMode.Horizontal);

            e.Graphics.FillRectangle(
                brush,
                securityPanel.ClientRectangle);
        };

        Controls.Add(securityPanel);

        Label securityText = new()
        {
            Text = "For your security, the other computer must\n" +
                   "approve every connection before its screen\n" +
                   "can be viewed. Mouse and keyboard control\n" +
                   "require separate permission. You can revoke\n" +
                   "control at any time.",
            Font = new Font("Segoe UI", 9.5F),
            ForeColor = Color.White,
            AutoSize = true,
            Location = new Point(20, 20)
        };
        securityPanel.Controls.Add(securityText);

        Button securityButton = new()
        {
            Text = "SECURITY INFO",
            Font = new Font("Segoe UI", 11, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            FlatStyle = FlatStyle.Flat,
            Size = new Size(190, 42),
            Location = new Point(105, 135),
            Cursor = Cursors.Hand
        };

        securityButton.FlatAppearance.BorderColor = Color.White;
        securityButton.FlatAppearance.BorderSize = 1;

        securityButton.Click += (_, _) => MessageBox.Show(
            "REMOTE EYE only shares your screen after you approve a connection. " +
            "Mouse and keyboard control require a separate approval. " +
            "Windows UAC and secure desktop prompts are protected by Windows and cannot be bypassed.",
            "REMOTE EYE Security",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);

        securityPanel.Controls.Add(securityButton);

        statusLabel = new Label
        {
            Text = "●  Server offline",
            Font = new Font("Segoe UI", 9.5F),
            ForeColor = Color.FromArgb(205, 139, 35),
            AutoSize = true,
            Location = new Point(22, 625)
        };
        Controls.Add(statusLabel);

        requestLabel = new Label
        {
            Text = "Waiting for connection requests...",
            Font = new Font("Segoe UI", 8.5F),
            ForeColor = Color.FromArgb(90, 94, 102),
            AutoSize = true,
            Location = new Point(22, 650)
        };
        Controls.Add(requestLabel);

        revokeButton = new Button
        {
            Text = "REVOKE REMOTE CONTROL",
            Font = new Font("Segoe UI", 9, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = Color.FromArgb(194, 48, 72),
            FlatStyle = FlatStyle.Flat,
            Size = new Size(365, 38),
            Location = new Point(22, 678),
            Enabled = false
        };

        revokeButton.FlatAppearance.BorderSize = 0;
        revokeButton.Click += async (_, _) => await RevokeControlAsync();
        Controls.Add(revokeButton);

        settingsLink = new Label
        {
            Text = "Server settings  ▾",
            Font = new Font("Segoe UI", 9, FontStyle.Underline),
            ForeColor = Color.FromArgb(55, 91, 145),
            AutoSize = true,
            Cursor = Cursors.Hand,
            Location = new Point(22, 735)
        };

        settingsLink.Click += (_, _) => ToggleServerSettings();
        Controls.Add(settingsLink);

        serverSettingsPanel = new Panel
        {
            Location = new Point(22, 760),
            Size = new Size(365, 112),
            BackColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            Visible = false
        };
        Controls.Add(serverSettingsPanel);

        Label serverCaption = new()
        {
            Text = "SERVER ADDRESS",
            Font = new Font("Segoe UI", 8, FontStyle.Bold),
            ForeColor = Color.Gray,
            AutoSize = true,
            Location = new Point(10, 8)
        };
        serverSettingsPanel.Controls.Add(serverCaption);

        serverUrl = new TextBox
        {
            Text = "wss://vihans.eye.lk",
            Font = new Font("Segoe UI", 9),
            Location = new Point(10, 30),
            Size = new Size(340, 27),
            BorderStyle = BorderStyle.FixedSingle
        };
        serverSettingsPanel.Controls.Add(serverUrl);

        connectButton = new Button
        {
            Text = "CONNECT",
            Font = new Font("Segoe UI", 9, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = Color.FromArgb(0, 125, 205),
            FlatStyle = FlatStyle.Flat,
            Location = new Point(10, 65),
            Size = new Size(165, 34)
        };

        connectButton.FlatAppearance.BorderSize = 0;
        connectButton.Click += async (_, _) => await ConnectToServerAsync();
        serverSettingsPanel.Controls.Add(connectButton);

        Button disconnectButton = new()
        {
            Text = "DISCONNECT",
            Font = new Font("Segoe UI", 9, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = Color.FromArgb(190, 52, 70),
            FlatStyle = FlatStyle.Flat,
            Location = new Point(185, 65),
            Size = new Size(165, 34)
        };

        disconnectButton.FlatAppearance.BorderSize = 0;
        disconnectButton.Click += async (_, _) => await DisconnectFromServerAsync();
        serverSettingsPanel.Controls.Add(disconnectButton);

        Label footer = new()
        {
            Text = "Ready  •  For faster connection, set up your own server",
            Font = new Font("Segoe UI", 8),
            ForeColor = Color.FromArgb(85, 90, 98),
            AutoSize = true,
            Location = new Point(22, 885)
        };
        Controls.Add(footer);

        ApplyClientDashboardStyle();
    }

    private void ApplyClientDashboardStyle()
    {
        BackColor = Color.FromArgb(244, 247, 252);
        ForeColor = Color.FromArgb(31, 41, 55);

        foreach (Control control in Controls)
            StyleClientControl(control);
    }

    private void StyleClientControl(Control control)
    {
        if (control is Panel panel)
        {
            panel.BorderStyle = BorderStyle.None;
            ApplyRoundedCorners(panel, panel is GradientPanel ? 18 : 14);
        }
        else if (control is Button button)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 0;
            button.Cursor = Cursors.Hand;
            ApplyRoundedCorners(button, 9);
        }
        else if (control is TextBox textBox)
        {
            textBox.BorderStyle = BorderStyle.FixedSingle;
            textBox.BackColor = Color.FromArgb(248, 250, 253);
            textBox.ForeColor = Color.FromArgb(31, 41, 55);
        }
        else if (control is ComboBox comboBox)
        {
            comboBox.FlatStyle = FlatStyle.Flat;
            comboBox.BackColor = Color.White;
        }

        foreach (Control child in control.Controls)
            StyleClientControl(child);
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

    private void RefreshMonitorOptions()
    {
        Screen[] screens = Screen.AllScreens;

        monitorSelector.Items.Clear();

        selectedMonitorIndex = 0;

        for (int i = 0; i < screens.Length; i++)
        {
            string monitorName = screens[i].Primary
                ? $"Monitor {i + 1} - Primary"
                : $"Monitor {i + 1}";

            monitorSelector.Items.Add(monitorName);

            if (screens[i].Primary)
                selectedMonitorIndex = i;
        }

        if (monitorSelector.Items.Count > 0)
            monitorSelector.SelectedIndex = selectedMonitorIndex;
    }

    private Panel CreateInfoCard(int x, int y, int width, int height)
    {
        Panel card = new()
        {
            Location = new Point(x, y),
            Size = new Size(width, height),
            BackColor = Color.White,
            BorderStyle = BorderStyle.None
        };

        card.Paint += (_, e) =>
        {
            using Pen border = new(Color.FromArgb(225, 228, 233));

            e.Graphics.DrawRectangle(
                border,
                0,
                0,
                card.Width - 1,
                card.Height - 1);

            using Pen accent = new(Color.FromArgb(0, 126, 220), 3);

            e.Graphics.DrawLine(
                accent,
                1,
                1,
                1,
                card.Height - 2);
        };

        return card;
    }

    private Button MakeIconButton(string text, int x, int y)
    {
        return new Button
        {
            Text = text,
            Font = new Font("Segoe UI Symbol", 13),
            ForeColor = Color.FromArgb(145, 150, 158),
            BackColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Size = new Size(30, 30),
            Location = new Point(x, y),
            Cursor = Cursors.Hand
        };
    }

    private void CopyValue(string value, string label)
    {
        if (string.IsNullOrWhiteSpace(value) ||
            value == "Not connected" ||
            value == "Waiting for server...")
        {
            MessageBox.Show(label + " is not available yet.");
            return;
        }

        if (label == "One-time password" && value == "Expired")
        {
            MessageBox.Show(
                "This one-time password has expired. Reconnect to the server to get a new password.",
                "REMOTE EYE",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        Clipboard.SetText(value);

        MessageBox.Show(
            label + " copied.",
            "REMOTE EYE",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    private void ToggleServerSettings()
    {
        serverSettingsPanel.Visible = !serverSettingsPanel.Visible;

        settingsLink.Text = serverSettingsPanel.Visible
            ? "Server settings  ▴"
            : "Server settings  ▾";

        AutoScrollMinSize = new Size(
            0,
            serverSettingsPanel.Visible ? 890 : 760);
    }

    private async Task ConnectToServerAsync(bool automatic = false)
    {
        if (!automatic)
        {
            userRequestedDisconnect = false;
            reconnectTimer.Stop();
        }

        string url = serverUrl.Text.Trim();

        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) ||
            (uri.Scheme != "ws" && uri.Scheme != "wss"))
        {
            MessageBox.Show("Enter a valid WebSocket URL.");
            return;
        }

        connectButton.Enabled = false;
        if (automatic)
            SafeUI(() => requestLabel.Text = "RECONNECTING TO SERVER...");

        try
        {
            await connection.ConnectAsync(url, "client");
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Connection Error");
        }
        finally
        {
            connectButton.Enabled = true;
        }
    }

    private async Task HandleServerMessageAsync(string message)
    {
        // WebSocket callbacks run on a background thread. Marshal the entire
        // message handler to the WinForms UI thread before touching controls
        // or creating/cleaning up screen-sharing sessions.
        if (IsDisposed || Disposing)
            return;

        if (InvokeRequired)
        {
            try
            {
                Task handlerTask = (Task)Invoke(
                    new Func<Task>(() => HandleServerMessageAsync(message)));

                await handlerTask;
            }
            catch (InvalidOperationException)
            {
                // The form may close while a server message is being dispatched.
            }

            return;
        }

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

                    string otp = root.TryGetProperty(
                        "oneTimePassword",
                        out JsonElement passwordElement)
                            ? passwordElement.GetString() ?? "Unavailable"
                            : "Not provided";

                    int passwordLifetime = root.TryGetProperty(
                        "passwordExpiresInSeconds",
                        out JsonElement lifetimeElement) &&
                        lifetimeElement.TryGetInt32(out int seconds)
                            ? Math.Clamp(seconds, 1, 3600)
                            : 300;

                    SafeUI(() =>
                    {
                        idLabel.Text = id;
                        passwordLabel.Text = otp;
                        passwordExpiresAt = DateTime.UtcNow.AddSeconds(passwordLifetime);
                        passwordExpiryTimer.Start();
                        requestLabel.Text = "Computer registered successfully";
                    });

                    break;
                }

                case "credentials_refreshed":
                {
                    string id = root.TryGetProperty("id", out JsonElement refreshedId)
                        ? refreshedId.GetString() ?? ""
                        : "";
                    string otp = root.TryGetProperty("oneTimePassword", out JsonElement refreshedPassword)
                        ? refreshedPassword.GetString() ?? "Unavailable"
                        : "Unavailable";
                    int lifetime = root.TryGetProperty("passwordExpiresInSeconds", out JsonElement refreshedLifetime) &&
                        refreshedLifetime.TryGetInt32(out int refreshedSeconds)
                            ? Math.Clamp(refreshedSeconds, 1, 3600)
                            : 300;

                    SafeUI(() =>
                    {
                        if (!string.IsNullOrWhiteSpace(id))
                            idLabel.Text = id;
                        passwordLabel.Text = otp;
                        passwordExpiresAt = DateTime.UtcNow.AddSeconds(lifetime);
                        passwordExpiryTimer.Start();
                        requestLabel.Text = "NEW ONE-TIME PASSWORD READY";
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
                {
                    pendingOfferDescription = null;
                    pendingRemoteIceCandidates.Clear();
                    SafeUI(() => requestLabel.Text = "CONNECTION APPROVED");
                    await PrepareVideoSessionAsync();
                    break;
                }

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

                case "control_permission_result":
                {
                    bool allowed =
                        root.TryGetProperty("allowed", out JsonElement value) &&
                        value.GetBoolean();

                    controlPermissionGranted = allowed;

                    if (!allowed)
                        RemoteInputController.ReleaseAllKeys();

                    SafeUI(() =>
                    {
                        revokeButton.Enabled = allowed;

                        requestLabel.Text = allowed
                            ? "REMOTE CONTROL ALLOWED"
                            : "REMOTE CONTROL DENIED";
                    });

                    break;
                }

                case "control_permission_expired":
                    controlPermissionGranted = false;
                    RemoteInputController.ReleaseAllKeys();

                    SafeUI(() =>
                    {
                        revokeButton.Enabled = false;
                        requestLabel.Text = "CONTROL PERMISSION REQUEST EXPIRED";
                    });

                    break;

                case "connection_request_expired":
                    SafeUI(() =>
                        requestLabel.Text = "CONNECTION REQUEST EXPIRED");

                    break;

                case "remote_input":
                {
                    if (!controlPermissionGranted)
                        return;

                    if (!root.TryGetProperty(
                        "payload",
                        out JsonElement payload))
                        return;

                    HandleRemoteInput(payload);

                    break;
                }

                case "offer":
                {
                    string offer = GetPayloadJson(root);

                    // The Admin can send its offer immediately after approval.
                    // Keep it if the Client is still creating its WebRTC peer.
                    if (peer == null)
                    {
                        pendingOfferDescription = offer;
                        break;
                    }

                    await SendAnswerForOfferAsync(offer);
                    break;
                }

                case "answer":
                    if (peer != null)
                        await peer.SetRemoteDescriptionAsync(GetPayloadJson(root));

                    break;

                case "ice":
                {
                    string candidate = GetPayloadJson(root);

                    // ICE can arrive before the WebRTC peer is ready.
                    if (peer == null)
                        pendingRemoteIceCandidates.Enqueue(candidate);
                    else
                        peer.AddIceCandidate(candidate);

                    break;
                }

                case "rejected":
                    pendingOfferDescription = null;
                    pendingRemoteIceCandidates.Clear();
                    SafeUI(() => requestLabel.Text = "CONNECTION REJECTED");
                    await CleanupVideoSessionAsync();
                    break;

                case "disconnected":
                    pendingOfferDescription = null;
                    pendingRemoteIceCandidates.Clear();
                    controlPermissionGranted = false;
                    RemoteInputController.ReleaseAllKeys();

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

    private void UpdatePasswordExpiry()
    {
        if (string.IsNullOrWhiteSpace(passwordLabel.Text) ||
            passwordLabel.Text == "Waiting for server..." ||
            passwordLabel.Text == "Expired")
        {
            passwordExpiryTimer.Stop();
            return;
        }

        if (DateTime.UtcNow < passwordExpiresAt)
            return;

        passwordExpiryTimer.Stop();
        passwordLabel.Text = "Expired";
        requestLabel.Text = "One-time password expired. Reconnect to get a new password.";
    }

    private void HandleRemoteInput(JsonElement payload)
    {
        if (!payload.TryGetProperty(
            "action",
            out JsonElement actionElement))
            return;

        string action = actionElement.GetString() ?? "";

        switch (action)
        {
            case "mouse_move":
                RemoteInputController.MoveMouse(
                    payload.GetProperty("x").GetDouble(),
                    payload.GetProperty("y").GetDouble());
                break;

            case "mouse_click":
                RemoteInputController.MouseClick(
                    payload.GetProperty("button").GetString() ?? "");
                break;

            case "mouse_scroll":
                RemoteInputController.MouseScroll(
                    payload.GetProperty("delta").GetInt32());
                break;

            case "key_down":
                RemoteInputController.KeyDown(
                    payload.GetProperty("key").GetInt32());
                break;

            case "key_up":
                RemoteInputController.KeyUp(
                    payload.GetProperty("key").GetInt32());
                break;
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
            MessageBoxIcon.Warning);

        bool allowed = result == DialogResult.Yes;

        controlPermissionGranted = false;

        await connection.SendAsync(new
        {
            type = "control_permission",
            allowed
        });

        if (!allowed)
        {
            SafeUI(() =>
            {
                revokeButton.Enabled = false;
                requestLabel.Text = "REMOTE CONTROL DENIED";
            });
        }
        else
        {
            SafeUI(() =>
            {
                revokeButton.Enabled = false;
                requestLabel.Text = "WAITING FOR SERVER CONFIRMATION";
            });
        }
    }

    private async Task RevokeControlAsync()
    {
        controlPermissionGranted = false;

        RemoteInputController.ReleaseAllKeys();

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
        if (!root.TryGetProperty(
            "payload",
            out JsonElement payload))
        {
            throw new InvalidOperationException(
                "Missing signaling payload.");
        }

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
            MessageBoxIcon.Question);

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
            using JsonDocument candidateDoc =
                JsonDocument.Parse(candidate);

            _ = connection.SendAsync(new
            {
                type = "ice",
                payload = candidateDoc.RootElement.Clone()
            });
        };

        peer.ConnectionStateChanged += state =>
            SafeUI(() => requestLabel.Text = "WEBRTC: " + state);

        // Apply any signaling messages that arrived during peer creation.
        while (pendingRemoteIceCandidates.Count > 0)
            peer.AddIceCandidate(pendingRemoteIceCandidates.Dequeue());

        if (!string.IsNullOrWhiteSpace(pendingOfferDescription))
        {
            string pendingOffer = pendingOfferDescription;
            pendingOfferDescription = null;
            await SendAnswerForOfferAsync(pendingOffer);
        }

        sharingService = new ScreenSharingService();

        Screen[] screens = sharingService.GetAvailableScreens();

        if (screens.Length == 0)
        {
            requestLabel.Text = "NO MONITOR FOUND";

            await connection.SendAsync(new
            {
                type = "disconnect"
            });

            await CleanupVideoSessionAsync();

            return;
        }

        if (selectedMonitorIndex >= screens.Length)
            selectedMonitorIndex = 0;

        sharingService.SelectScreen(selectedMonitorIndex);
        RemoteInputController.SetTargetScreen(selectedMonitorIndex);

        screenSession = new ScreenVideoSession(
            peer,
            sharingService);

        screenSession.ErrorOccurred += error =>
            SafeUI(() => MessageBox.Show(
                error,
                "Screen Sharing Error"));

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

        requestLabel.Text =
            "SCREEN SHARING STARTED - MONITOR " +
            (selectedMonitorIndex + 1);
    }

    private async Task SendAnswerForOfferAsync(string offer)
    {
        WebRtcPeer? activePeer = peer;
        if (activePeer == null)
        {
            pendingOfferDescription = offer;
            return;
        }

        string answer = await activePeer.CreateAnswerAsync(offer);
        using JsonDocument answerDoc = JsonDocument.Parse(answer);

        await connection.SendAsync(new
        {
            type = "answer",
            payload = answerDoc.RootElement.Clone()
        });

        SafeUI(() => requestLabel.Text = "WEBRTC ANSWER SENT");
    }

    private async Task CleanupVideoSessionAsync()
    {
        controlPermissionGranted = false;

        RemoteInputController.ReleaseAllKeys();

        revokeButton.Enabled = false;

        if (screenSession != null)
        {
            await screenSession.StopAsync();

            screenSession.Dispose();

            screenSession = null;
            sharingService = null;
        }

        peer?.Dispose();
        peer = null;

        permissionGranted = false;
    }

    private async Task HandleUnexpectedDisconnectAsync(string status)
    {
        controlPermissionGranted = false;
        permissionGranted = false;

        RemoteInputController.ReleaseAllKeys();

        try
        {
            await CleanupVideoSessionAsync();
        }
        catch
        {
            // The connection is already lost; continue resetting the UI.
        }

        SafeUI(() =>
        {
            passwordExpiryTimer.Stop();
            passwordExpiresAt = DateTime.MinValue;
            idLabel.Text = "Not connected";
            passwordLabel.Text = "Waiting for server...";
            revokeButton.Enabled = false;
            requestLabel.Text = status.StartsWith(
                "CONNECTION ERROR:",
                StringComparison.Ordinal)
                    ? "SERVER CONNECTION FAILED"
                    : "SERVER DISCONNECTED";
        });

        if (!userRequestedDisconnect && !IsDisposed && !Disposing)
            reconnectTimer.Start();
    }

    private async Task DisconnectFromServerAsync()
    {
        userRequestedDisconnect = true;
        reconnectTimer.Stop();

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

            RemoteInputController.ReleaseAllKeys();

            await connection.SendAsync(new
            {
                type = "disconnect"
            });

            await CleanupVideoSessionAsync();

            await connection.DisconnectAsync();

            passwordExpiryTimer.Stop();
            passwordExpiresAt = DateTime.MinValue;
            idLabel.Text = "Not connected";
            passwordLabel.Text = "Waiting for server...";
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
        passwordExpiryTimer.Stop();
        passwordExpiryTimer.Dispose();
        reconnectTimer.Stop();
        reconnectTimer.Dispose();
        screenSession?.Dispose();
        peer?.Dispose();
        connection.Dispose();

        base.OnFormClosed(e);
    }

    private sealed class GradientPanel : Panel
    {
        public Color StartColor;
        public Color EndColor;
    }
}
