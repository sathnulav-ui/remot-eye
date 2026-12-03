
using System;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace RemoteEye.Client;

public sealed class ClientConnection : IDisposable
{
    private ClientWebSocket? socket;
    private CancellationTokenSource? cancellation;
    private readonly SemaphoreSlim sendLock = new(1, 1);

    public event Action<string>? MessageReceived;
    public event Action<string>? StatusChanged;

    public bool IsConnected =>
        socket?.State == WebSocketState.Open;

    public async Task ConnectAsync(
        string serverUrl,
        string role = "client",
        string? adminToken = null)
    {
        if (IsConnected)
            return;

        if (role != "client" && role != "admin")
            throw new ArgumentException("Invalid role.");

        try
        {
            cancellation = new CancellationTokenSource();
            socket = new ClientWebSocket();

            StatusChanged?.Invoke("CONNECTING...");

            await socket.ConnectAsync(
                new Uri(serverUrl),
                cancellation.Token
            );

            StatusChanged?.Invoke("SERVER CONNECTED");

            if (role == "admin")
            {
                await SendAsync(new
                {
                    type = "register",
                    role,
                    token = adminToken ?? ""
                });
            }
            else
            {
                await SendAsync(new
                {
                    type = "register",
                    role
                });
            }

            _ = ReceiveLoopAsync(cancellation.Token);
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke(
                "CONNECTION ERROR: " + ex.Message
            );
        }
    }

    public async Task SendAsync(object message)
    {
        if (!IsConnected || socket == null)
            return;

        string json = JsonSerializer.Serialize(message);
        byte[] bytes = Encoding.UTF8.GetBytes(json);

        await sendLock.WaitAsync();

        try
        {
            if (IsConnected)
            {
                await socket.SendAsync(
                    new ArraySegment<byte>(bytes),
                    WebSocketMessageType.Text,
                    true,
                    cancellation?.Token ?? CancellationToken.None
                );
            }
        }
        finally
        {
            sendLock.Release();
        }
    }

    private async Task ReceiveLoopAsync(CancellationToken token)
    {
        byte[] buffer = new byte[8192];

        try
        {
            while (socket != null &&
                   socket.State == WebSocketState.Open &&
                   !token.IsCancellationRequested)
            {
                using var stream = new System.IO.MemoryStream();

                WebSocketReceiveResult result;

                do
                {
                    result = await socket.ReceiveAsync(
                        new ArraySegment<byte>(buffer),
                        token
                    );

                    if (result.MessageType ==
                        WebSocketMessageType.Close)
                    {
                        StatusChanged?.Invoke("SERVER DISCONNECTED");
                        return;
                    }

                    stream.Write(buffer, 0, result.Count);

                } while (!result.EndOfMessage);

                string message = Encoding.UTF8.GetString(
                    stream.ToArray()
                );

                MessageReceived?.Invoke(message);
            }
        }
        catch (OperationCanceledException)
        {
            StatusChanged?.Invoke("CONNECTION CLOSED");
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke("ERROR: " + ex.Message);
        }
    }

    public async Task DisconnectAsync()
    {
        try
        {
            cancellation?.Cancel();

            if (socket?.State == WebSocketState.Open)
            {
                await socket.CloseAsync(
                    WebSocketCloseStatus.NormalClosure,
                    "Disconnected",
                    CancellationToken.None
                );
            }
        }
        catch
        {
            // Connection may already be closed.
        }

        socket?.Dispose();
        socket = null;

        StatusChanged?.Invoke("DISCONNECTED");
    }

    public void Dispose()
    {
        cancellation?.Cancel();
        cancellation?.Dispose();
        socket?.Dispose();
        sendLock.Dispose();
    }
}
