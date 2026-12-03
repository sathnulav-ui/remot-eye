
using System;
using System.Drawing;
using System.Windows.Forms;

namespace RemoteEye.Client;

public sealed class ScreenCaptureService
{
    public Screen[] GetAvailableScreens()
    {
        return Screen.AllScreens;
    }

    public Bitmap CapturePrimaryScreen()
    {
        Screen screen = Screen.PrimaryScreen
            ?? throw new InvalidOperationException(
                "Primary screen not found."
            );

        return CaptureScreen(screen);
    }

    public Bitmap CaptureScreen(int screenIndex)
    {
        Screen[] screens = Screen.AllScreens;

        if (screenIndex < 0 || screenIndex >= screens.Length)
        {
            throw new ArgumentOutOfRangeException(
                nameof(screenIndex),
                "Invalid monitor selection."
            );
        }

        return CaptureScreen(screens[screenIndex]);
    }

    private Bitmap CaptureScreen(Screen screen)
    {
        Rectangle bounds = screen.Bounds;

        Bitmap screenshot = new Bitmap(
            bounds.Width,
            bounds.Height
        );

        try
        {
            using Graphics graphics =
                Graphics.FromImage(screenshot);

            graphics.CopyFromScreen(
                bounds.Left,
                bounds.Top,
                0,
                0,
                bounds.Size
            );

            return screenshot;
        }
        catch
        {
            screenshot.Dispose();
            throw;
        }
    }
}
