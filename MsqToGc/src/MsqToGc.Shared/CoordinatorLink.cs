using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Threading.Channels;

namespace MsqToGc.Shared;

public interface ICoordinatorLink : IDisposable
{
    /// <summary>接続中で、最近返事があった。</summary>
    bool Connected { get; }
    void Send(Message message);
    bool TryReceive(out Message message);
}

/// <summary>司令塔への WebSocket。切れたら数秒おきにつなぎ直す。</summary>
public sealed class CoordinatorLink : ICoordinatorLink
{
    private static readonly TimeSpan Silence = TimeSpan.FromSeconds(20);
    private readonly Uri uri;
    private readonly string token;
    private readonly CancellationTokenSource cts = new();
    private readonly ConcurrentQueue<Message> inbox = new();
    private readonly Channel<byte[]> outbox = Channel.CreateBounded<byte[]>(
        new BoundedChannelOptions(32) { FullMode = BoundedChannelFullMode.DropOldest });
    private volatile bool open;
    private long lastReceived;

    public CoordinatorLink(Uri uri, string token = "")
    {
        this.uri = uri;
        this.token = token;
        _ = Task.Run(RunAsync);
    }

    public bool Connected => open && Environment.TickCount64 - Interlocked.Read(ref lastReceived) < Silence.TotalMilliseconds;

    public void Send(Message message)
    {
        if (open) outbox.Writer.TryWrite(Wire.Serialize(message));
    }

    public bool TryReceive(out Message message) => inbox.TryDequeue(out message!);

    private async Task RunAsync()
    {
        while (!cts.IsCancellationRequested)
        {
            try
            {
                using var ws = new ClientWebSocket();
                if (token.Length > 0) ws.Options.SetRequestHeader("Authorization", "Bearer " + token);
                ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(10);
                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cts.Token))
                {
                    timeout.CancelAfter(TimeSpan.FromSeconds(5));
                    await ws.ConnectAsync(uri, timeout.Token);
                }
                while (outbox.Reader.TryRead(out _)) { }
                Interlocked.Exchange(ref lastReceived, 0);
                open = true;

                using var session = CancellationTokenSource.CreateLinkedTokenSource(cts.Token);
                var send = SendLoop(ws, session.Token);
                var receive = ReceiveLoop(ws, session.Token);
                await Task.WhenAny(send, receive);
                session.Cancel();
                try { await Task.WhenAll(send, receive); }
                catch { /* 切断 */ }
            }
            catch { /* 接続失敗。あとで再試行 */ }
            open = false;
            try { await Task.Delay(TimeSpan.FromSeconds(3), cts.Token); }
            catch (OperationCanceledException) { return; }
        }
    }

    private async Task SendLoop(ClientWebSocket ws, CancellationToken token_)
    {
        await foreach (var bytes in outbox.Reader.ReadAllAsync(token_))
            await ws.SendAsync(bytes, WebSocketMessageType.Text, true, token_);
    }

    private async Task ReceiveLoop(ClientWebSocket ws, CancellationToken token_)
    {
        var buffer = new byte[16 * 1024];
        var length = 0;
        while (ws.State == WebSocketState.Open)
        {
            var result = await ws.ReceiveAsync(buffer.AsMemory(length), token_);
            if (result.MessageType == WebSocketMessageType.Close) return;
            length += result.Count;
            if (!result.EndOfMessage)
            {
                if (length == buffer.Length) return;
                continue;
            }
            if (Wire.Deserialize(buffer.AsSpan(0, length)) is { } message)
            {
                inbox.Enqueue(message);
                Interlocked.Exchange(ref lastReceived, Environment.TickCount64);
            }
            length = 0;
        }
    }

    public void Dispose()
    {
        cts.Cancel();
        open = false;
    }
}
