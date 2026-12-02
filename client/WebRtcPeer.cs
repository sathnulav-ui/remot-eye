
using System;
using System.Threading.Tasks;
using SIPSorcery.Net;

namespace RemoteEye.Client;

public sealed class WebRtcPeer : IDisposable
{
    private readonly RTCPeerConnection peer;

    public event Action<string>? LocalIceCandidateReady;

    public WebRtcPeer()
    {
        peer = new RTCPeerConnection();

        peer.onicecandidate += candidate =>
        {
            if (candidate != null)
            {
                LocalIceCandidateReady?.Invoke(
                    System.Text.Json.JsonSerializer.Serialize(candidate)
                );
            }
        };
    }

    public async Task<string> CreateOfferAsync()
    {
        RTCSessionDescriptionInit offer =
            peer.createOffer();

        await peer.setLocalDescription(offer);

        return System.Text.Json.JsonSerializer.Serialize(offer);
    }

    public async Task SetRemoteDescriptionAsync(string description)
    {
        RTCSessionDescriptionInit remote =
            System.Text.Json.JsonSerializer.Deserialize<RTCSessionDescriptionInit>(
                description
            ) ?? throw new InvalidOperationException(
                "Invalid remote description."
            );

        await peer.setRemoteDescription(remote);
    }

    public void AddIceCandidate(string candidateJson)
    {
        RTCIceCandidateInit candidate =
            System.Text.Json.JsonSerializer.Deserialize<RTCIceCandidateInit>(
                candidateJson
            ) ?? throw new InvalidOperationException(
                "Invalid ICE candidate."
            );

        peer.addIceCandidate(candidate);
    }

    public void Dispose()
    {
        peer.close("Application closed");
        peer.Dispose();
    }
}

