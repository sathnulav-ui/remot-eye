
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
            "YES = ADMIN\n\n" +
            "NO = CLIENT\n\n" +
            "CANCEL = EXIT",
            "REMOTE EYE",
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
