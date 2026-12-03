
using System;
using System.Threading.Tasks;

namespace RemoteEye.Client;

public sealed class ScreenVideoSession : IDisposable
{
    private readonly WebRtcPeer peer;
    private readonly ScreenSharingService screenSharing;

    private bool disposed;
    private readonly object sessionLock = new();

    public event Action<string>? ErrorOccurred;

    public ScreenVideoSession(
        WebRtcPeer webRtcPeer,
        ScreenSharingService sharingService)
    {
        peer = webRtcPeer ??
            throw new ArgumentNullException(nameof(webRtcPeer));

        screenSharing = sharingService ??
            throw new ArgumentNullException(nameof(sharingService));

        screenSharing.VideoFrameReady += HandleVideoFrame;
        screenSharing.ErrorOccurred += HandleError;
    }

    private void HandleVideoFrame(
        uint duration,
        byte[] frame)
    {
        lock (sessionLock)
        {
            if (disposed)
                return;
        }

        try
        {
            peer.SendVideoFrame(duration, frame);
        }
        catch (Exception ex)
        {
            HandleError("Video frame sending failed: " + ex.Message);
        }
    }

    private void HandleError(string message)
    {
        lock (sessionLock)
        {
            if (disposed)
                return;
        }

        ErrorOccurred?.Invoke(message);
    }

    public bool Start()
    {
        lock (sessionLock)
        {
            if (disposed)
                throw new ObjectDisposedException(
                    nameof(ScreenVideoSession));
        }

        try
        {
            return screenSharing.Start();
        }
        catch (Exception ex)
        {
            HandleError("Could not start screen sharing: " + ex.Message);
            return false;
        }
    }

    public async Task StopAsync()
    {
        lock (sessionLock)
        {
            if (disposed)
                return;
        }

        try
        {
            await screenSharing.StopAsync();
        }
        catch (Exception ex)
        {
            HandleError("Could not stop screen sharing: " + ex.Message);
        }
    }

    public void Dispose()
    {
        lock (sessionLock)
        {
            if (disposed)
                return;

            disposed = true;
        }

        screenSharing.VideoFrameReady -= HandleVideoFrame;
        screenSharing.ErrorOccurred -= HandleError;

        screenSharing.Dispose();

        ErrorOccurred = null;
    }
}
