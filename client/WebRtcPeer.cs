
using System;
using System.Text.Json;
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
                    JsonSerializer.Serialize(candidate)
                );
            }
        };
    }

    public async Task<string> CreateOfferAsync()
    {
        RTCSessionDescriptionInit offer =
            peer.createOffer();

        await peer.setLocalDescription(offer);

        return JsonSerializer.Serialize(offer);
    }

    public async Task<string> CreateAnswerAsync(
        string offerDescription)
    {
        await SetRemoteDescriptionAsync(offerDescription);

        RTCSessionDescriptionInit answer =
            peer.createAnswer();

        await peer.setLocalDescription(answer);

        return JsonSerializer.Serialize(answer);
    }

    public Task SetRemoteDescriptionAsync(string description)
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

        return Task.CompletedTask;
    }

    public void AddIceCandidate(string candidateJson)
    {
        RTCIceCandidateInit candidate =
            JsonSerializer.Deserialize<RTCIceCandidateInit>(
                candidateJson
            ) ?? throw new InvalidOperationException(
                "Invalid ICE candidate."
            );

        peer.addIceCandidate(candidate);
    }

    public void Dispose()
    {
        peer.Dispose();
    }
}
