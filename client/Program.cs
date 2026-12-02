
using System;
using System.Windows.Forms;

namespace RemoteEye.Client;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();

        DialogResult choice = MessageBox.Show(
            "Welcome to REMOTE EYE!\n\n" +
            "YES  = ADMIN (Control another computer)\n\n" +
            "NO   = CLIENT (Allow remote connection)\n\n" +
            "CANCEL = EXIT",
            "REMOTE EYE - Select Mode",
            MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Information
        );

        if (choice == DialogResult.Yes)
        {
            Application.Run(new AdminForm());
        }
        else if (choice == DialogResult.No)
        {
            Application.Run(new MainForm());
        }
    }
}
