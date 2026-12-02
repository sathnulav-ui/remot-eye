
using System;
using System.Threading.Tasks;

namespace RemoteEye.Client;

public sealed class ScreenVideoSession : IDisposable
{
    private readonly WebRtcPeer peer;
    private readonly ScreenSharingService screenSharing;

    public event Action<string>? ErrorOccurred;

    public ScreenVideoSession(
        WebRtcPeer webRtcPeer,
        ScreenSharingService sharingService)
    {
        peer = webRtcPeer;
        screenSharing = sharingService;

        screenSharing.VideoFrameReady += HandleVideoFrame;
        screenSharing.ErrorOccurred += HandleError;
    }

    private void HandleVideoFrame(
        uint duration,
        byte[] frame)
    {
        try
        {
            peer.SendVideoFrame(duration, frame);
        }
        catch (Exception ex)
        {
            ErrorOccurred?.Invoke(ex.Message);
        }
    }

    private void HandleError(string message)
    {
        ErrorOccurred?.Invoke(message);
    }

    public bool Start()
    {
        return screenSharing.Start();
    }

    public async Task StopAsync()
    {
        await screenSharing.StopAsync();
    }

    public void Dispose()
    {
        screenSharing.VideoFrameReady -= HandleVideoFrame;
        screenSharing.ErrorOccurred -= HandleError;

        screenSharing.Dispose();
    }
}

