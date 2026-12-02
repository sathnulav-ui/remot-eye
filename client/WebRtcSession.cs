
using System;
using System.Text.Json;
using System.Threading.Tasks;

namespace RemoteEye.Client;

public sealed class WebRtcSession
{
    private readonly ClientConnection connection;

    public event Action<string>? SignalReceived;

    public WebRtcSession(ClientConnection clientConnection)
    {
        connection = clientConnection;
        connection.MessageReceived += HandleMessage;
    }

    private void HandleMessage(string message)
    {
        try
        {
            using JsonDocument document =
                JsonDocument.Parse(message);

            JsonElement root = document.RootElement;

            if (!root.TryGetProperty("type", out var type))
                return;

            string messageType = type.GetString() ?? "";

            if (messageType == "offer" ||
                messageType == "answer" ||
                messageType == "ice")
            {
                SignalReceived?.Invoke(message);
            }
        }
        catch (JsonException)
        {
            // Ignore invalid signaling messages.
        }
    }

    public Task SendOfferAsync(object offer)
    {
        return connection.SendAsync(new
        {
            type = "offer",
            payload = offer
        });
    }

    public Task SendAnswerAsync(object answer)
    {
        return connection.SendAsync(new
        {
            type = "answer",
            payload = answer
        });
    }

    public Task SendIceCandidateAsync(object candidate)
    {
        return connection.SendAsync(new
        {
            type = "ice",
            payload = candidate
        });
    }
}

