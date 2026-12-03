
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
    private readonly object lifecycleLock = new();

    private CancellationTokenSource? cancellation;
    private Task? captureTask;

    private int selectedScreenIndex;
    private bool disposed;

    public event Action<uint, byte[]>? VideoFrameReady;
    public event Action<string>? ErrorOccurred;

    public bool IsRunning
    {
        get
        {
            lock (lifecycleLock)
            {
                return !disposed &&
                       cancellation != null &&
                       !cancellation.IsCancellationRequested &&
                       captureTask != null &&
                       !captureTask.IsCompleted;
            }
        }
    }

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
                "Invalid monitor selection.");
        }

        lock (screenLock)
        {
            selectedScreenIndex = screenIndex;
        }
    }

    public bool Start()
    {
        lock (lifecycleLock)
        {
            if (disposed)
                throw new ObjectDisposedException(
                    nameof(ScreenSharingService));

            if (captureTask != null && !captureTask.IsCompleted)
                return true;

            if (!ScreenSharingPermission.RequestPermission())
                return false;

            cancellation?.Dispose();

            cancellation = new CancellationTokenSource();

            CancellationToken token = cancellation.Token;

            captureTask = Task.Run(
                () => CaptureLoopAsync(token));

            return true;
        }
    }

    private async Task CaptureLoopAsync(CancellationToken token)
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
            // Screen sharing was stopped.
        }
        catch (Exception ex)
        {
            ErrorOccurred?.Invoke(
                "Screen sharing stopped: " + ex.Message);
        }
    }

    public async Task StopAsync()
    {
        CancellationTokenSource? currentCancellation;
        Task? currentTask;

        lock (lifecycleLock)
        {
            currentCancellation = cancellation;
            currentTask = captureTask;

            cancellation = null;
            captureTask = null;

            currentCancellation?.Cancel();
        }

        if (currentTask != null)
        {
            try
            {
                await currentTask;
            }
            catch (OperationCanceledException)
            {
                // Expected when stopping.
            }
            catch (Exception ex)
            {
                ErrorOccurred?.Invoke(ex.Message);
            }
        }

        currentCancellation?.Dispose();
    }

    public void Dispose()
    {
        lock (lifecycleLock)
        {
            if (disposed)
                return;

            disposed = true;
        }

        StopAsync().GetAwaiter().GetResult();

        videoEncoder.Dispose();

        VideoFrameReady = null;
        ErrorOccurred = null;
    }
}
