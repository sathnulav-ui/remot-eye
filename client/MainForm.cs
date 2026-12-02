
using System;
using System.Drawing;
using System.Windows.Forms;

namespace RemoteEye.Client;

public class MainForm : Form
{
    private Label idLabel = new();
    private Label statusLabel = new();
    private Button requestButton = new();
    private Button disconnectButton = new();

    private readonly string computerId =
        "RE-" + Guid.NewGuid().ToString("N")[..10].ToUpper();

    public MainForm()
    {
        Text = "REMOT EYE - Client";
        Size = new Size(850, 600);
        MinimumSize = new Size(700, 500);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(8, 14, 27);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 10);

        BuildInterface();
    }

    private void BuildInterface()
    {
        Label logo = new Label
        {
            Text = "REMOT EYE",
            Font = new Font("Segoe UI", 23, FontStyle.Bold),
            ForeColor = Color.DeepSkyBlue,
            Location = new Point(35, 25),
            AutoSize = true
        };

        Controls.Add(logo);

        Label heading = new Label
        {
            Text = "Client Computer",
            Font = new Font("Segoe UI", 20, FontStyle.Bold),
            ForeColor = Color.White,
            Location = new Point(40, 105),
            AutoSize = true
        };

        Controls.Add(heading);

        Panel panel = new Panel
        {
            Location = new Point(40, 165),
            Size = new Size(750, 280),
            BackColor = Color.FromArgb(17, 29, 49),
            BorderStyle = BorderStyle.FixedSingle,
            Anchor = AnchorStyles.Top |
                     AnchorStyles.Left |
                     AnchorStyles.Right
        };

        Controls.Add(panel);

        Label idTitle = new Label
        {
            Text = "YOUR COMPUTER ID",
            Location = new Point(30, 30),
            AutoSize = true,
            ForeColor = Color.LightGray
        };

        panel.Controls.Add(idTitle);

        idLabel = new Label
        {
            Text = computerId,
            Location = new Point(30, 65),
            AutoSize = true,
            Font = new Font("Segoe UI", 25, FontStyle.Bold),
            ForeColor = Color.DeepSkyBlue
        };

        panel.Controls.Add(idLabel);

        Button copyButton = new Button
        {
            Text = "COPY ID",
            Location = new Point(30, 125),
            Size = new Size(120, 40),
            BackColor = Color.FromArgb(2, 132, 199),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat
        };

        copyButton.Click += (s, e) =>
        {
            Clipboard.SetText(computerId);
            MessageBox.Show("Computer ID copied!");
        };

        panel.Controls.Add(copyButton);

        statusLabel = new Label
        {
            Text = "SERVER: NOT CONNECTED",
            Location = new Point(30, 190),
            AutoSize = true,
            ForeColor = Color.Orange
        };

        panel.Controls.Add(statusLabel);

        requestButton = new Button
        {
            Text = "TEST PERMISSION",
            Location = new Point(40, 470),
            Size = new Size(190, 45),
            BackColor = Color.FromArgb(2, 132, 199),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat
        };

        requestButton.Click += (s, e) =>
        {
            DialogResult result = MessageBox.Show(
                "DEMO ADMIN is requesting access.\n\n" +
                "Do you want to accept this test request?",
                "REMOT EYE - Permission Request",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question
            );

            if (result == DialogResult.Yes)
            {
                statusLabel.Text =
                    "DEMO PERMISSION ACCEPTED - NOT CONNECTED";
            }
            else
            {
                statusLabel.Text = "REQUEST REJECTED";
            }
        };

        Controls.Add(requestButton);

        disconnectButton = new Button
        {
            Text = "CLOSE APPLICATION",
            Location = new Point(250, 470),
            Size = new Size(190, 45),
            BackColor = Color.FromArgb(190, 45, 65),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat
        };

        disconnectButton.Click += (s, e) =>
        {
            Close();
        };

        Controls.Add(disconnectButton);
    }
}

