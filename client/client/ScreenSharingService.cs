
using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;

namespace RemoteEye.Client;

public sealed class ScreenSharingService : IDisposable
{
    private readonly ScreenCaptureService captureService = new();

    private CancellationTokenSource? cancellation;
    private Task? captureTask;

    public event Action<byte[]>? FrameReady;
    public event Action<string>? ErrorOccurred;

    public bool IsRunning =>
        cancellation != null &&
        !cancellation.IsCancellationRequested;

    public bool Start()
    {
        if (IsRunning)
            return true;

        // Ask the client before capturing their screen.
        if (!ScreenSharingPermission.RequestPermission())
            return false;

        cancellation = new CancellationTokenSource();

        captureTask = Task.Run(
            () => CaptureLoopAsync(cancellation.Token)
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
                using Bitmap screenshot =
                    captureService.CapturePrimaryScreen();

                byte[] frame =
                    ScreenFrameEncoder.EncodeJpeg(screenshot, 50);

                FrameReady?.Invoke(frame);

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
    }
}
