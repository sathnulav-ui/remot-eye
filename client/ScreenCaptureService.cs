
using System;
using System.Drawing;
using System.Windows.Forms;

namespace RemoteEye.Client;

public sealed class ScreenCaptureService
{
    public Bitmap CapturePrimaryScreen()
    {
        Screen screen = Screen.PrimaryScreen
            ?? throw new InvalidOperationException(
                "Primary screen not found."
            );

        Rectangle bounds = screen.Bounds;

        Bitmap screenshot = new Bitmap(
            bounds.Width,
            bounds.Height
        );

        using (Graphics graphics = Graphics.FromImage(screenshot))
        {
            graphics.CopyFromScreen(
                bounds.Left,
                bounds.Top,
                0,
                0,
                bounds.Size
            );
        }

        return screenshot;
    }
}

