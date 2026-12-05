
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RemoteEye.Client;

public class AdminForm : Form
{
    private readonly ClientConnection connection = new();

    private readonly Dictionary<string, AdminRemoteSession> sessions = new();
    private string? selectedSessionId;
    private FlowLayoutPanel sessionPanel = new();

    private TextBox serverUrl = new();
    private TextBox targetId = new();
    private TextBox targetPassword = new();
    private TextBox adminToken = new();

    private Label adminIdLabel = new();
    private Label statusLabel = new();
    private Label resultLabel = new();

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

    private readonly object pressedAdminKeysLock = new();

    public AdminForm()
    {
        Text = "REMOTE EYE — Admin Dashboard";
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
                _ = CleanupAllSessionsAsync();
                SafeUI(() => { controlButton.Enabled = false; controlButton.Text = "REQUEST MOUSE / KEYBOARD"; resultLabel.Text = status; });
            }
        };

        connection.MessageReceived += message =>
        {
            _ = HandleMessageAsync(message);
        };

        KeyDown += AdminKeyDown;
        KeyUp += AdminKeyUp;
        Deactivate += (_, _) => { foreach (AdminRemoteSession session in sessions.Values) ReleaseSessionKeys(session); };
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

        sidebar.Controls.Add(BrandLogo.Create(22, 22, 38));

        Label brand = new()
        {
            Text = "Remote EYE",
            Font = new Font("Segoe UI", 19, FontStyle.Bold),
            ForeColor = Color.FromArgb(30, 45, 65),
            Location = new Point(68, 28),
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
        serverUrl = new TextBox { Text = "wss://vihans.center.lk", Location = new Point(22, 390), Size = new Size(205, 30), Font = new Font("Segoe UI", 8), BorderStyle = BorderStyle.FixedSingle };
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

        sessionPanel = new FlowLayoutPanel
        {
            Location = new Point(285, 400), Size = new Size(790, 250),
            BackColor = Color.FromArgb(235, 239, 246), BorderStyle = BorderStyle.FixedSingle,
            AutoScroll = true, WrapContents = true,
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
            Padding = new Padding(5)
        };
        Controls.Add(sessionPanel);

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
        // WebSocket messages arrive on a background thread. Keep session state
        // and WinForms controls on the UI thread to avoid cross-thread races.
        if (IsDisposed || Disposing)
            return;

        if (InvokeRequired)
        {
            TaskCompletionSource<bool> completion =
                new(TaskCreationOptions.RunContinuationsAsynchronously);

            try
            {
                BeginInvoke(new Action(async () =>
                {
                    try
                    {
                        await HandleMessageAsync(message);
                        completion.TrySetResult(true);
                    }
                    catch (Exception ex)
                    {
                        completion.TrySetException(ex);
                    }
                }));
            }
            catch (Exception ex)
            {
                completion.TrySetException(ex);
            }

            await completion.Task;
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
                {
                    string sessionId = root.TryGetProperty("sessionId", out JsonElement sid) ? sid.GetString() ?? "" : "";
                    string clientId = root.TryGetProperty("clientId", out JsonElement cid) ? cid.GetString() ?? targetId.Text.Trim().ToUpperInvariant() : targetId.Text.Trim().ToUpperInvariant();
                    if (string.IsNullOrWhiteSpace(sessionId)) throw new InvalidOperationException("Server did not provide a session ID.");
                    AddRecentComputer(clientId);
                    SafeUI(() => { resultLabel.Text = "CLIENT APPROVED - CONNECTING " + clientId; controlButton.Enabled = true; });
                    await StartVideoConnectionAsync(sessionId, clientId);
                    break;
                }

                case "control_permission":
                {
                    AdminRemoteSession? session = FindSession(root);
                    if (session == null) return;
                    bool allowed = root.TryGetProperty("allowed", out JsonElement value) && value.GetBoolean();
                    if (!allowed) ReleaseSessionKeys(session);
                    session.ControlPermissionGranted = allowed;
                    SafeUI(() => { session.Status.Text = session.ClientId + (allowed ? "  •  CONTROL ENABLED" : "  •  VIEW ONLY"); resultLabel.Text = allowed ? "CLIENT ALLOWED REMOTE CONTROL" : "CLIENT DENIED OR REVOKED CONTROL"; UpdateSelectedControls(); });
                    break;
                }
                case "control_permission_timeout":
                {
                    AdminRemoteSession? session = FindSession(root);
                    if (session == null) return;

                    // A timed-out request must never leave this session in a
                    // remotely controllable state, even if an older response
                    // or reconnect race changed the local flag.
                    ReleaseSessionKeys(session);
                    session.ControlPermissionGranted = false;

                    SafeUI(() =>
                    {
                        session.Status.Text = session.ClientId + "  •  PERMISSION TIMEOUT";
                        resultLabel.Text = "CONTROL PERMISSION REQUEST TIMED OUT";
                        UpdateSelectedControls();
                    });
                    break;
                }
                case "answer":
                {
                    AdminRemoteSession? session = FindSession(root);
                    if (session == null) return;
                    await session.Peer.SetRemoteDescriptionAsync(GetPayloadJson(root));
                    SafeUI(() => resultLabel.Text = "WEBRTC ANSWER RECEIVED: " + session.ClientId);
                    break;
                }
                case "ice":
                {
                    AdminRemoteSession? session = FindSession(root);
                    if (session == null) return;
                    session.Peer.AddIceCandidate(GetPayloadJson(root));
                    break;
                }
                case "rejected":
                {
                    AdminRemoteSession? session = FindSession(root);
                    if (session != null) await RemoveSessionAsync(session.SessionId);
                    SafeUI(() => resultLabel.Text = "CLIENT REJECTED REQUEST");
                    break;
                }

                case "disconnected":
                {
                    AdminRemoteSession? session = FindSession(root);
                    if (session != null) await RemoveSessionAsync(session.SessionId);
                    SafeUI(() => { resultLabel.Text = "SESSION DISCONNECTED"; UpdateSelectedControls(); });
                    break;
                }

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

    private AdminRemoteSession? FindSession(JsonElement root)
    {
        if (!root.TryGetProperty("sessionId", out JsonElement el)) return null;
        string id = el.GetString() ?? "";
        return sessions.TryGetValue(id, out AdminRemoteSession? found) ? found : null;
    }

    private AdminRemoteSession? SelectedSession =>
        selectedSessionId != null && sessions.TryGetValue(selectedSessionId, out AdminRemoteSession? found) ? found : null;

    private void UpdateSelectedControls()
    {
        AdminRemoteSession? selected = SelectedSession;
        controlButton.Enabled = selected != null && connection.IsConnected;
        controlButton.Text = selected?.ControlPermissionGranted == true ? "CONTROL ENABLED" : "REQUEST MOUSE / KEYBOARD";
    }

    private async Task StartVideoConnectionAsync(string sessionId, string clientId)
    {
        if (sessions.ContainsKey(sessionId)) return;
        AdminRemoteSession session = new(sessionId, clientId);
        sessions.Add(sessionId, session);
        selectedSessionId = sessionId;
        sessionPanel.Controls.Add(session.Tile);
        session.Screen.MouseClick += (_, _) => SelectSession(sessionId);
        session.Screen.MouseMove += ScreenViewMouseMove;
        session.Screen.MouseDown += ScreenViewMouseDown;
        session.Screen.MouseWheel += ScreenViewMouseWheel;
        session.Screen.GotFocus += (_, _) => SelectSessionWithoutFocus(sessionId);
        session.Peer.LocalIceCandidateReady += candidate =>
        {
            using JsonDocument d = JsonDocument.Parse(candidate);
            _ = connection.SendAsync(new { type = "ice", sessionId, payload = d.RootElement.Clone() });
        };
        session.Peer.ConnectionStateChanged += state => SafeUI(() => session.Status.Text = session.ClientId + "  •  " + state);
        session.Peer.VideoFrameReceived += bitmap => SafeUI(() =>
        {
            if (IsDisposed || session.Screen.IsDisposed) { bitmap.Dispose(); return; }
            Image? old = session.Screen.Image; session.Screen.Image = bitmap; old?.Dispose();
        });
        UpdateSelectedControls();
        string offer = await session.Peer.CreateOfferAsync();
        using JsonDocument offerDoc = JsonDocument.Parse(offer);
        await connection.SendAsync(new { type = "offer", sessionId, payload = offerDoc.RootElement.Clone() });
        SafeUI(() => resultLabel.Text = "VIDEO OFFER SENT: " + clientId);
    }

    private void SelectSession(string id) { SelectSessionWithoutFocus(id); if (sessions.TryGetValue(id, out AdminRemoteSession? session)) session.Screen.Focus(); }
    private void SelectSessionWithoutFocus(string id)
    {
        if (!sessions.ContainsKey(id))
            return;

        if (selectedSessionId != id &&
            SelectedSession is AdminRemoteSession previous)
        {
            // Do not leave a key held on the previously selected computer
            // when the Admin switches to another screen.
            ReleaseSessionKeys(previous);
        }

        selectedSessionId = id;
        UpdateSelectedControls();
    }

    private async Task RequestControlAsync()
    {
        AdminRemoteSession? session = SelectedSession;
        if (!connection.IsConnected || session == null) { MessageBox.Show("Select a connected client first."); return; }
        if (session.ControlPermissionGranted) { MessageBox.Show("Remote control is already enabled. The Client can revoke permission at any time."); return; }
        await connection.SendAsync(new { type = "control_request", sessionId = session.SessionId });
        resultLabel.Text = "WAITING FOR CONTROL APPROVAL: " + session.ClientId;
    }

    private void ScreenViewMouseMove(object? sender, MouseEventArgs e)
    {
        if (sender is not PictureBox view || view.Tag is not string id || !sessions.TryGetValue(id, out AdminRemoteSession? session) || !session.ControlPermissionGranted || view.Image == null) return;
        SelectSessionWithoutFocus(id);
        Rectangle r = GetDisplayedImageRectangle(view);
        if (r.Width <= 0 || r.Height <= 0 || !r.Contains(e.Location)) return;
        SendRemoteInput(session, new { action = "mouse_move", x = (double)(e.X-r.X)/r.Width, y = (double)(e.Y-r.Y)/r.Height });
    }
    private void ScreenViewMouseDown(object? sender, MouseEventArgs e)
    {
        if (sender is not PictureBox view || view.Tag is not string id || !sessions.TryGetValue(id, out AdminRemoteSession? session)) return;
        SelectSessionWithoutFocus(id); view.Focus(); if (!session.ControlPermissionGranted) return;
        Rectangle r=GetDisplayedImageRectangle(view); if(r.Width<=0||r.Height<=0||!r.Contains(e.Location))return;
        string button=e.Button switch { MouseButtons.Left=>"left", MouseButtons.Right=>"right", MouseButtons.Middle=>"middle", _=>"" };
        if(button!="")SendRemoteInput(session,new{action="mouse_click",button});
    }
    private void ScreenViewMouseWheel(object? sender, MouseEventArgs e)
    {
        if(sender is not PictureBox view||view.Tag is not string id||!sessions.TryGetValue(id,out AdminRemoteSession? session))return;
        SelectSessionWithoutFocus(id);view.Focus();if(session.ControlPermissionGranted)SendRemoteInput(session,new{action="mouse_scroll",delta=Math.Clamp(e.Delta,-1200,1200)});
    }
    private static Rectangle GetDisplayedImageRectangle(PictureBox view)
    {
        if(view.Image==null)return Rectangle.Empty;
        float scale=Math.Min((float)view.ClientSize.Width/view.Image.Width,(float)view.ClientSize.Height/view.Image.Height);
        int w=(int)(view.Image.Width*scale),h=(int)(view.Image.Height*scale);
        return new Rectangle((view.ClientSize.Width-w)/2,(view.ClientSize.Height-h)/2,w,h);
    }
    private void AdminKeyDown(object? sender, KeyEventArgs e)
    {
        AdminRemoteSession? session=SelectedSession;if(session==null||!session.ControlPermissionGranted||!session.Screen.Focused)return;
        int key=(int)e.KeyCode;bool added;lock(pressedAdminKeysLock)added=session.PressedKeys.Add(key);
        if(added)SendRemoteInput(session,new{action="key_down",key});e.Handled=true;e.SuppressKeyPress=true;
    }
    private void AdminKeyUp(object? sender, KeyEventArgs e)
    {
        int key = (int)e.KeyCode;
        bool releasedAny = false;

        // The selected screen may have changed since KeyDown. Release the key
        // on whichever session originally received it, not just the new one.
        foreach (AdminRemoteSession session in sessions.Values.ToArray())
        {
            bool removed;
            lock (pressedAdminKeysLock)
                removed = session.PressedKeys.Remove(key);

            if (!removed)
                continue;

            releasedAny = true;
            if (session.ControlPermissionGranted && connection.IsConnected)
                SendRemoteInput(session, new { action = "key_up", key });
        }

        if (releasedAny)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
    }
    private void ReleaseSessionKeys(AdminRemoteSession session)
    {
        int[] keys;lock(pressedAdminKeysLock){keys=session.PressedKeys.ToArray();session.PressedKeys.Clear();}
        if(session.ControlPermissionGranted&&connection.IsConnected)foreach(int key in keys)SendRemoteInput(session,new{action="key_up",key});
    }
    private void SendRemoteInput(AdminRemoteSession session,object payload)
    { if(session.ControlPermissionGranted&&connection.IsConnected)_=connection.SendAsync(new{type="remote_input",sessionId=session.SessionId,payload}); }

    private async Task RemoveSessionAsync(string id)
    {
        if(!sessions.TryGetValue(id,out AdminRemoteSession? session))return;
        ReleaseSessionKeys(session);sessions.Remove(id);SafeUI(()=>sessionPanel.Controls.Remove(session.Tile));session.Dispose();
        if(selectedSessionId==id)selectedSessionId=sessions.Count>0?sessions.Keys.First():null;
        SafeUI(UpdateSelectedControls);await Task.CompletedTask;
    }
    private async Task CleanupAllSessionsAsync()
    { foreach(string id in new List<string>(sessions.Keys))await RemoveSessionAsync(id);selectedSessionId=null;SafeUI(UpdateSelectedControls); }
    private async Task DisconnectAdminAsync()
    {
        try
        {
            foreach(AdminRemoteSession session in sessions.Values)ReleaseSessionKeys(session);
            if(connection.IsConnected)await connection.SendAsync(new{type="disconnect"});
            await CleanupAllSessionsAsync();await connection.DisconnectAsync();
            adminIdLabel.Text="NOT CONNECTED";resultLabel.Text="DISCONNECTED";
        }
        catch(Exception ex){MessageBox.Show(ex.Message,"Disconnect Error");}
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
        foreach (AdminRemoteSession session in sessions.Values) session.Dispose();
        sessions.Clear();
        connection.Dispose();
        base.OnFormClosed(e);
    }
}
