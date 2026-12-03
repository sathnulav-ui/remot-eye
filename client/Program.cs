using System;
using System.IO;
using System.Windows.Forms;

namespace RemoteEye.Client;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();

        string executableName = Path.GetFileNameWithoutExtension(
            Environment.ProcessPath ?? ""
        );

        if (string.Equals(executableName, "RemoteEYE Admin", StringComparison.OrdinalIgnoreCase))
        {
            Application.Run(new AdminForm());
            return;
        }

        if (string.Equals(executableName, "RemoteEYE Client", StringComparison.OrdinalIgnoreCase))
        {
            Application.Run(new MainForm());
            return;
        }

        // Backward-compatible menu for the original combined executable.
        DialogResult choice = MessageBox.Show(
            "Welcome to REMOTE EYE!\n\n" +
            "YES = ADMIN\n\n" +
            "NO = CLIENT\n\n" +
            "CANCEL = EXIT",
            "REMOTE EYE",
            MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Information
        );

        if (choice == DialogResult.Yes)
            Application.Run(new AdminForm());
        else if (choice == DialogResult.No)
            Application.Run(new MainForm());
    }
}
