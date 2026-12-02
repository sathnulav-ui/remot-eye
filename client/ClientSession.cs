
using System;
using System.Text.Json;
using System.Threading.Tasks;

namespace RemoteEye.Client;

public sealed class ClientSession
{
    private readonly ClientConnection connection;

    public string ComputerId { get; private set; } = "";

    public string Status { get; private set; } = "DISCONNECTED";

    public event Action<string>? StatusChanged;
    public event Action<string>? ComputerIdReceived;
    public event Action<string, string>? AccessRequestReceived;
    public event Action<string>? SessionAccepted;
    public event Action<string>? ErrorReceived;

    public ClientSession()
    {
        connection = new ClientConnection();

        connection.StatusChanged += status =>
        {
            Status = status;
            StatusChanged?.Invoke(status);
        };

        connection.MessageReceived += HandleMessage;
    }

    public Task ConnectAsync(string serverUrl)
    {
        return connection.ConnectAsync(serverUrl);
    }

    private void HandleMessage(string message)
    {
        try
        {
            using JsonDocument document =
                JsonDocument.Parse(message);

            JsonElement root = document.RootElement;

            if (!root.TryGetProperty("type", out var typeElement))
                return;

            string type = typeElement.GetString() ?? "";

            switch (type)
            {
                case "registered":
                    ComputerId = root.TryGetProperty("id", out var id)
                        ? id.GetString() ?? ""
                        : "";

                    Status = "ONLINE";
                    ComputerIdReceived?.Invoke(ComputerId);
                    StatusChanged?.Invoke(Status);
                    break;

                case "connection_request":
                    string requestId =
                        root.TryGetProperty("requestId", out var request)
                            ? request.GetString() ?? ""
                            : "";

                    string adminId =
                        root.TryGetProperty("adminId", out var admin)
                            ? admin.GetString() ?? ""
                            : "";

                    if (!string.IsNullOrWhiteSpace(requestId))
                    {
                        AccessRequestReceived?.Invoke(
                            requestId,
                            adminId
                        );
                    }
                    break;

                case "accepted":
                    string sessionId =
                        root.TryGetProperty("sessionId", out var session)
                            ? session.GetString() ?? ""
                            : "";

                    Status = "SESSION APPROVED";
                    StatusChanged?.Invoke(Status);
                    SessionAccepted?.Invoke(sessionId);
                    break;

                case "rejected":
                    Status = "REQUEST REJECTED";
                    StatusChanged?.Invoke(Status);
                    break;

                case "disconnected":
                    Status = "DISCONNECTED";
                    StatusChanged?.Invoke(Status);
                    break;

                case "error":
                    string error =
                        root.TryGetProperty("message", out var errorMessage)
                            ? errorMessage.GetString() ?? "Unknown error"
                            : "Unknown error";

                    ErrorReceived?.Invoke(error);
                    break;
            }
        }
        catch (JsonException)
        {
            ErrorReceived?.Invoke("Invalid server message.");
        }
    }

    public Task AcceptRequestAsync(string requestId)
    {
        return connection.SendAsync(new
        {
            type = "accept",
            requestId = requestId
        });
    }

    public Task RejectRequestAsync(string requestId)
    {
        return connection.SendAsync(new
        {
            type = "reject",
            requestId = requestId
        });
    }

    public async Task DisconnectAsync()
    {
        if (connection.IsConnected)
        {
            await connection.SendAsync(new
            {
                type = "disconnect"
            });
        }

        await connection.DisconnectAsync();
        Status = "DISCONNECTED";
    }

    public void Dispose()
    {
        connection.Dispose();
    }
}

