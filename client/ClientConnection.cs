using System;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace RemoteEye.Client;

public sealed class ClientConnection : IDisposable
{
    private const int MaxMessageBytes = 1024 * 1024;

    private ClientWebSocket? socket;
    private CancellationTokenSource? cancellation;
    private readonly SemaphoreSlim sendLock = new(1, 1);
    private bool disposed;

    public event Action<string>? MessageReceived;
    public event Action<string>? StatusChanged;

    public bool IsConnected =>
        !disposed && socket?.State == WebSocketState.Open;

    public async Task ConnectAsync(
        string serverUrl,
        string role = "client",
        string? adminToken = null)
    {
        if (disposed)
            throw new ObjectDisposedException(nameof(ClientConnection));

        if (IsConnected)
            return;

        if (role != "client" && role != "admin")
            throw new ArgumentException("Invalid role.", nameof(role));

        if (!Uri.TryCreate(serverUrl, UriKind.Absolute, out Uri? serverUri) ||
            (serverUri.Scheme != "ws" && serverUri.Scheme != "wss"))
            throw new ArgumentException("A valid ws:// or wss:// URL is required.", nameof(serverUrl));

        try
        {
            cancellation?.Dispose();
            cancellation = new CancellationTokenSource();
            socket?.Dispose();
            socket = new ClientWebSocket();

            StatusChanged?.Invoke("CONNECTING...");

            await socket.ConnectAsync(serverUri, cancellation.Token);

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

            _ = ReceiveLoopAsync(socket, cancellation);
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke("CONNECTION ERROR: " + ex.Message);

            socket?.Dispose();
            socket = null;

            cancellation?.Cancel();
            cancellation?.Dispose();
            cancellation = null;
        }
    }

    public async Task SendAsync(object message)
    {
        if (disposed)
            return;

        string json = JsonSerializer.Serialize(message);
        byte[] bytes = Encoding.UTF8.GetBytes(json);

        if (bytes.Length > MaxMessageBytes)
            throw new InvalidDataException("The outgoing signaling message exceeded the 1 MB safety limit.");

        await sendLock.WaitAsync();

        try
        {
            // Capture one socket/session while holding the send lock. This prevents
            // a reconnect from switching the socket or cancellation token mid-send.
            ClientWebSocket? activeSocket = socket;
            CancellationToken token = cancellation?.Token ?? CancellationToken.None;

            if (disposed || activeSocket?.State != WebSocketState.Open)
                return;

            await activeSocket.SendAsync(
                new ArraySegment<byte>(bytes),
                WebSocketMessageType.Text,
                true,
                token);
        }
        finally
        {
            sendLock.Release();
        }
    }

    private async Task ReceiveLoopAsync(ClientWebSocket activeSocket, CancellationTokenSource activeCancellation)
    {
        byte[] buffer = new byte[8192];
        CancellationToken token = activeCancellation.Token;

        try
        {
            while (activeSocket.State == WebSocketState.Open &&
                   !token.IsCancellationRequested)
            {
                using MemoryStream stream = new();
                WebSocketReceiveResult result;

                do
                {
                    result = await activeSocket.ReceiveAsync(
                        new ArraySegment<byte>(buffer),
                        token);

                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        StatusChanged?.Invoke("SERVER DISCONNECTED");
                        return;
                    }

                    if (result.MessageType != WebSocketMessageType.Text)
                        throw new InvalidDataException("The signaling server sent a non-text message.");

                    if (stream.Length + result.Count > MaxMessageBytes)
                        throw new InvalidDataException("The signaling message exceeded the 1 MB safety limit.");

                    stream.Write(buffer, 0, result.Count);
                }
                while (!result.EndOfMessage);

                string message = Encoding.UTF8.GetString(stream.ToArray());
                MessageReceived?.Invoke(message);
            }
        }
        catch (OperationCanceledException)
        {
            StatusChanged?.Invoke("CONNECTION CLOSED");
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke("CONNECTION ERROR: " + ex.Message);
        }
        finally
        {
            // Only clean up the connection owned by this receive loop.
            if (ReferenceEquals(socket, activeSocket))
            {
                socket = null;
                activeSocket.Dispose();

                if (ReferenceEquals(cancellation, activeCancellation))
                {
                    cancellation = null;
                    activeCancellation.Dispose();
                }

                if (!disposed)
                    StatusChanged?.Invoke("DISCONNECTED");
            }
        }
    }

    public async Task DisconnectAsync()
    {
        cancellation?.Cancel();

        try
        {
            if (socket?.State == WebSocketState.Open)
            {
                await socket.CloseAsync(
                    WebSocketCloseStatus.NormalClosure,
                    "Disconnected",
                    CancellationToken.None);
            }
        }
        catch
        {
            // The connection may already be closed.
        }
        finally
        {
            socket?.Dispose();
            socket = null;

            cancellation?.Dispose();
            cancellation = null;

            StatusChanged?.Invoke("DISCONNECTED");
        }
    }

    public void Dispose()
    {
        if (disposed)
            return;

        disposed = true;

        cancellation?.Cancel();
        cancellation?.Dispose();
        cancellation = null;

        socket?.Dispose();
        socket = null;

        MessageReceived = null;
        StatusChanged = null;

        sendLock.Dispose();
    }
}
