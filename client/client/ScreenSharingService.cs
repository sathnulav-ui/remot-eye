
using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;

namespace RemoteEye.Client;

public sealed class ScreenSharingService : IDisposable
{
    private readonly ScreenCaptureService captureService = new();
    private readonly VideoFrameEncoder videoEncoder = new();

    private CancellationTokenSource? cancellation;
    private Task? captureTask;

    public event Action<uint, byte[]>? VideoFrameReady;
    public event Action<string>? ErrorOccurred;

    public bool IsRunning =>
        cancellation != null &&
        !cancellation.IsCancellationRequested;

    public ScreenSharingService()
    {
        videoEncoder.FrameEncoded +=
            (duration, frame) =>
            {
                VideoFrameReady?.Invoke(duration, frame);
            };
    }

    public bool Start()
    {
        if (IsRunning)
            return true;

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
