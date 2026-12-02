

using System.Windows.Forms;

namespace RemoteEye.Client;

public static class ScreenSharingPermission
{
    public static bool RequestPermission()
    {
        DialogResult result = MessageBox.Show(
            "REMOTE EYE is requesting permission to share your screen.\n\n" +
            "Do you want to allow screen sharing?",
            "REMOTE EYE - Permission Required",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2
        );

        return result == DialogResult.Yes;
    }
}
