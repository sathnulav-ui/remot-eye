
using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RemoteEye.Client;

public sealed class ScreenSharingService : IDisposable
{
    private readonly ScreenCaptureService captureService = new();
    private readonly VideoFrameEncoder videoEncoder = new();

    private readonly object screenLock = new();

    private CancellationTokenSource? cancellation;
    private Task? captureTask;
    private int selectedScreenIndex;

    public event Action<uint, byte[]>? VideoFrameReady;
    public event Action<string>? ErrorOccurred;

    public bool IsRunning =>
        cancellation != null &&
        !cancellation.IsCancellationRequested;

    public ScreenSharingService()
    {
        Screen[] screens = captureService.GetAvailableScreens();

        selectedScreenIndex = 0;

        for (int i = 0; i < screens.Length; i++)
        {
            if (screens[i].Primary)
            {
                selectedScreenIndex = i;
                break;
            }
        }

        videoEncoder.FrameEncoded += (duration, frame) =>
        {
            VideoFrameReady?.Invoke(duration, frame);
        };
    }

    public Screen[] GetAvailableScreens()
    {
        return captureService.GetAvailableScreens();
    }

    public int SelectedScreenIndex
    {
        get
        {
            lock (screenLock)
            {
                return selectedScreenIndex;
            }
        }
    }

    public void SelectScreen(int screenIndex)
    {
        Screen[] screens = captureService.GetAvailableScreens();

        if (screenIndex < 0 || screenIndex >= screens.Length)
        {
            throw new ArgumentOutOfRangeException(
                nameof(screenIndex),
                "Invalid monitor selection."
            );
        }

        lock (screenLock)
        {
            selectedScreenIndex = screenIndex;
        }
    }

    public bool Start()
    {
        if (IsRunning)
            return true;

        if (!ScreenSharingPermission.RequestPermission())
            return false;

        cancellation = new CancellationTokenSource();

        CancellationToken token = cancellation.Token;

        captureTask = Task.Run(
            () => CaptureLoopAsync(token)
        );

        return true;
    }

    private async Task CaptureLoopAsync(
        CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                int screenIndex;

                lock (screenLock)
                {
                    screenIndex = selectedScreenIndex;
                }

                using Bitmap screenshot =
                    captureService.CaptureScreen(screenIndex);

                videoEncoder.Encode(screenshot);

                await Task.Delay(200, token);
            }
        }
        catch (OperationCanceledException)
        {
            // Screen sharing stopped.
        }
        catch (Exception ex)
        {
            ErrorOccurred?.Invoke(ex.Message);
        }
    }

    public async Task StopAsync()
    {
        if (cancellation == null)
            return;

        CancellationTokenSource current = cancellation;
        cancellation = null;

        current.Cancel();

        if (captureTask != null)
        {
            try
            {
                await captureTask;
            }
            catch (OperationCanceledException)
            {
                // Ignore cancellation.
            }
        }

        current.Dispose();
        captureTask = null;
    }

    public void Dispose()
    {
        cancellation?.Cancel();
        cancellation?.Dispose();
        cancellation = null;

        videoEncoder.Dispose();
    }
}
