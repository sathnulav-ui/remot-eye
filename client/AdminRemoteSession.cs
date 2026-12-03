using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace RemoteEye.Client;

/// <summary>
/// Holds the independent WebRTC and UI state for one approved remote computer.
/// AdminForm keeps one instance per server session ID.
/// </summary>
internal sealed class AdminRemoteSession : IDisposable
{
    public string SessionId { get; }
    public string ClientId { get; }
    public WebRtcPeer Peer { get; }
    public Panel Tile { get; }
    public PictureBox Screen { get; }
    public Label Status { get; }
    public bool ControlPermissionGranted { get; set; }
    public HashSet<int> PressedKeys { get; } = new();

    public AdminRemoteSession(string sessionId, string clientId)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
            throw new ArgumentException("A session ID is required.", nameof(sessionId));

        SessionId = sessionId;
        ClientId = string.IsNullOrWhiteSpace(clientId) ? "Remote computer" : clientId;
        Peer = new WebRtcPeer(receiveOnly: true);

        Tile = new Panel
        {
            Width = 390,
            Height = 250,
            Margin = new Padding(8),
            Padding = new Padding(8),
            BackColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            Tag = sessionId
        };

        Status = new Label
        {
            Text = ClientId + "  •  CONNECTING",
            Dock = DockStyle.Top,
            Height = 25,
            AutoEllipsis = true,
            ForeColor = Color.FromArgb(45, 65, 90),
            Font = new Font("Segoe UI", 9, FontStyle.Bold)
        };

        Screen = new PictureBox
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Black,
            SizeMode = PictureBoxSizeMode.Zoom,
            TabStop = true,
            Tag = sessionId
        };

        Tile.Controls.Add(Screen);
        Tile.Controls.Add(Status);
    }

    public void Dispose()
    {
        Peer.Dispose();

        Image? oldImage = Screen.Image;
        Screen.Image = null;
        oldImage?.Dispose();

        Tile.Dispose();
    }
}
