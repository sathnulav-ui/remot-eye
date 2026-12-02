
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using SIPSorcery.Net;
using SIPSorceryMedia.Abstractions;
using Vpx.Net;

namespace RemoteEye.Client;

public sealed class WebRtcPeer : IDisposable
{
    private readonly RTCPeerConnection peer;
    private readonly Vp8NetVideoEncoderEndPoint videoEndpoint;

    private readonly List<RTCIceCandidateInit> pendingIce = new();
    private readonly object iceLock = new();

    private bool remoteDescriptionSet;
    private bool disposed;

    public event Action<string>? LocalIceCandidateReady;
    public event Action<string>? ConnectionStateChanged;
    public event Action<Bitmap>? VideoFrameReceived;

    public WebRtcPeer(bool receiveOnly = false)
    {
        RTCConfiguration configuration = new RTCConfiguration
        {
            iceServers = new List<RTCIceServer>
            {
                new RTCIceServer
                {
                    urls = "stun:stun.l.google.com:19302"
                }
            }
        };

        peer = new RTCPeerConnection(configuration);
        videoEndpoint = new Vp8NetVideoEncoderEndPoint();

        MediaStreamStatusEnum direction = receiveOnly
            ? MediaStreamStatusEnum.RecvOnly
            : MediaStreamStatusEnum.SendOnly;

        MediaStreamTrack videoTrack = new MediaStreamTrack(
            Vp8NetVideoEncoderEndPoint.SupportedFormats,
            direction
        );

        peer.addTrack(videoTrack);

        peer.OnVideoFrameReceived += videoEndpoint.GotVideoFrame;

        peer.OnVideoFormatsNegotiated += formats =>
        {
            if (formats.Count > 0)
                videoEndpoint.SetVideoSinkFormat(formats[0]);
        };

        videoEndpoint.OnVideoSinkDecodedSample +=
            (sample, width, height, stride, pixelFormat) =>
            {
                if (pixelFormat != VideoPixelFormatsEnum.Bgr)
                    return;

                int frameWidth = checked((int)width);
                int frameHeight = checked((int)height);
                int frameStride = checked((int)stride);

                using Bitmap bitmap = new Bitmap(
                    frameWidth,
                    frameHeight,
                    PixelFormat.Format24bppRgb
                );

                BitmapData data = bitmap.LockBits(
                    new Rectangle(0, 0, frameWidth, frameHeight),
                    ImageLockMode.WriteOnly,
                    PixelFormat.Format24bppRgb
                );

                try
                {
                    int copyLength = Math.Min(
                        frameStride,
                        Math.Abs(data.Stride)
                    );

                    for (int y = 0; y < frameHeight; y++)
                    {
                        Marshal.Copy(
                            sample,
                            checked(y * frameStride),
                            IntPtr.Add(data.Scan0, y * data.Stride),
                            copyLength
                        );
                    }
                }
                finally
                {
                    bitmap.UnlockBits(data);
                }

                VideoFrameReceived?.Invoke(
                    (Bitmap)bitmap.Clone()
                );
            };

        peer.onicecandidate += candidate =>
        {
            if (candidate != null)
            {
                LocalIceCandidateReady?.Invoke(
                    JsonSerializer.Serialize(candidate)
                );
            }
        };

        peer.onconnectionstatechange += state =>
        {
            ConnectionStateChanged?.Invoke(state.ToString());
        };
    }

    public async Task<string> CreateOfferAsync()
    {
        RTCSessionDescriptionInit offer = peer.createOffer();

        await peer.setLocalDescription(offer);

        return JsonSerializer.Serialize(offer);
    }

    public async Task<string> CreateAnswerAsync(
        string offerDescription)
    {
        await SetRemoteDescriptionAsync(offerDescription);

        RTCSessionDescriptionInit answer = peer.createAnswer();

        await peer.setLocalDescription(answer);

        return JsonSerializer.Serialize(answer);
    }

    public async Task SetRemoteDescriptionAsync(
        string description)
    {
        RTCSessionDescriptionInit remote =
            JsonSerializer.Deserialize<RTCSessionDescriptionInit>(
                description
            ) ?? throw new InvalidOperationException(
                "Invalid remote description."
            );

        var result = peer.setRemoteDescription(remote);

        if (result != SetDescriptionResultEnum.OK)
        {
            throw new InvalidOperationException(
                "Remote description failed: " + result
            );
        }

        List<RTCIceCandidateInit> candidates;

        lock (iceLock)
        {
            remoteDescriptionSet = true;
            candidates = new List<RTCIceCandidateInit>(pendingIce);
            pendingIce.Clear();
        }

        foreach (RTCIceCandidateInit candidate in candidates)
        {
            peer.addIceCandidate(candidate);
        }

        await Task.CompletedTask;
    }

    public void AddIceCandidate(string candidateJson)
    {
        RTCIceCandidateInit candidate =
            JsonSerializer.Deserialize<RTCIceCandidateInit>(
                candidateJson
            ) ?? throw new InvalidOperationException(
                "Invalid ICE candidate."
            );

        lock (iceLock)
        {
            if (!remoteDescriptionSet)
            {
                pendingIce.Add(candidate);
                return;
            }
        }

        peer.addIceCandidate(candidate);
    }

    public void SendVideoFrame(uint duration, byte[] frame)
    {
        if (peer.connectionState == RTCPeerConnectionState.connected)
        {
            peer.SendVideo(duration, frame);
        }
    }

    public void Dispose()
    {
        if (disposed)
            return;

        disposed = true;

        peer.Dispose();
        videoEndpoint.Dispose();

        lock (iceLock)
        {
            pendingIce.Clear();
        }
    }
}
