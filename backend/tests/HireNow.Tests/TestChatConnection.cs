using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace HireNow.Tests;

internal sealed class TestChatConnection : IDisposable
{
    private readonly WebSocket _socket;
    private readonly Channel<JsonElement> _frames = Channel.CreateUnbounded<JsonElement>();
    private readonly CancellationTokenSource _stop = new();
    private readonly List<JsonElement> _received = [];
    private int _invocation;

    private TestChatConnection(WebSocket socket)
    {
        _socket = socket;
        _ = ReceiveAsync();
    }

    public static async Task<TestChatConnection> ConnectAsync(TestApi api, HttpClient client)
    {
        var webSocketClient = api.Server.CreateWebSocketClient();
        webSocketClient.ConfigureRequest = request => request.Headers.Authorization = client.DefaultRequestHeaders.Authorization!.ToString();
        var socket = await webSocketClient.ConnectAsync(new Uri("ws://localhost/hubs/chat"), CancellationToken.None);
        var connection = new TestChatConnection(socket);
        await connection.SendAsync(new { protocol = "json", version = 1 });
        await connection.ReadAsync(frame => !frame.TryGetProperty("type", out _));
        return connection;
    }

    public async Task<JsonElement> InvokeAsync(string target, params object?[] arguments)
    {
        var id = (++_invocation).ToString();
        await SendAsync(new { type = 1, invocationId = id, target, arguments });
        var result = await ReadAsync(frame => frame.TryGetProperty("invocationId", out var value) && value.GetString() == id);
        return result;
    }

    public async Task<JsonElement> EventAsync(string target)
    {
        var frame = await ReadAsync(frame => frame.TryGetProperty("target", out var value) && value.GetString() == target);
        return frame.GetProperty("arguments")[0];
    }

    private Task SendAsync(object value) => _socket.SendAsync(
        new ArraySegment<byte>(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value) + '\u001e')),
        WebSocketMessageType.Text, true, CancellationToken.None);

    private async Task<JsonElement> ReadAsync(Func<JsonElement, bool> predicate)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (true)
        {
            var index = _received.FindIndex(frame => predicate(frame));
            if (index >= 0)
            {
                var frame = _received[index];
                _received.RemoveAt(index);
                return frame;
            }

            try
            {
                _received.Add(await _frames.Reader.ReadAsync(timeout.Token));
            }
            catch (OperationCanceledException)
            {
                throw new TimeoutException($"No matching hub frame. Received: {JsonSerializer.Serialize(_received)}");
            }
        }
    }

    private async Task ReceiveAsync()
    {
        try
        {
            var pending = string.Empty;
            var buffer = new byte[16384];
            var characters = new char[16384];
            var decoder = Encoding.UTF8.GetDecoder();
            while (!_stop.IsCancellationRequested)
            {
                var result = await _socket.ReceiveAsync(new ArraySegment<byte>(buffer), _stop.Token);
                if (result.MessageType == WebSocketMessageType.Close) break;
                pending += new string(characters, 0, decoder.GetChars(buffer, 0, result.Count, characters, 0));
                int separator;
                while ((separator = pending.IndexOf('\u001e')) >= 0)
                {
                    using var document = JsonDocument.Parse(pending[..separator]);
                    await _frames.Writer.WriteAsync(document.RootElement.Clone());
                    pending = pending[(separator + 1)..];
                }
            }
            _frames.Writer.TryComplete();
        }
        catch (Exception exception)
        {
            _frames.Writer.TryComplete(exception);
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _socket.Dispose();
        _stop.Dispose();
    }
}
