using System.Collections.Concurrent;
using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MsqToGc.Coordinator;
using MsqToGc.Shared;

var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MsqToGc");
var dataArg = Array.IndexOf(args, "--data");
if (dataArg >= 0 && dataArg + 1 < args.Length) dataDir = Path.GetFullPath(args[dataArg + 1]);
Directory.CreateDirectory(dataDir);

var configPath = Path.Combine(dataDir, "coordinator.json");
var eventsPath = Path.Combine(dataDir, "events.jsonl");
var jsonOptions = new JsonSerializerOptions(Wire.Options) { WriteIndented = true };
var config = File.Exists(configPath)
    ? JsonSerializer.Deserialize<CoordinatorConfig>(File.ReadAllText(configPath), jsonOptions)!
    : new CoordinatorConfig();

// Tailscale で待ち受ける場合はトークン必須
IPAddress? tailscale = null;
if (config.TailscaleEnabled)
{
    if (!IPAddress.TryParse(config.TailscaleAddress, out tailscale) || !IsTailscale(tailscale))
        throw new InvalidOperationException($"TailscaleAddress には Tailscale の IP（100.64.0.0/10）を指定してください: {configPath}");
    if (config.Token.Length < 16) config.Token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
}

var gate = new object();
var scheduler = new Scheduler(config.Rules, config.Windows,
    e => File.AppendAllText(eventsPath, JsonSerializer.Serialize(e, Wire.Options) + Environment.NewLine), config.Fc);
var sockets = new ConcurrentDictionary<string, Connection>();

void SaveConfig()
{
    config.Rules = scheduler.Rules;
    config.Fc = scheduler.Fc;
    var temp = configPath + ".tmp";
    File.WriteAllText(temp, JsonSerializer.Serialize(config, jsonOptions));
    File.Move(temp, configPath, true);
    scheduler.Dirty = false;
}
SaveConfig();

var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.WebHost.ConfigureKestrel(k =>
{
    k.Listen(IPAddress.Loopback, config.Port);
    if (tailscale != null) k.Listen(tailscale, config.Port);
});
var app = builder.Build();
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(10) });

var allowedHosts = new List<string> { "127.0.0.1", "localhost" };
if (tailscale != null) allowedHosts.Add(config.TailscaleAddress);

app.Use(async (context, next) =>
{
    // DNS リバインディング対策
    if (!allowedHosts.Contains(context.Request.Host.Host, StringComparer.OrdinalIgnoreCase))
    {
        context.Response.StatusCode = StatusCodes.Status421MisdirectedRequest;
        return;
    }
    var remote = context.Connection.RemoteIpAddress;
    var local = remote != null && IPAddress.IsLoopback(remote);
    var isPage = context.Request.Path == "/";
    if (!local && !isPage && !TokenMatches(context.Request.Headers.Authorization.ToString(), config.Token))
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return;
    }
    // 他サイトのページからの操作を防ぐ（独自ヘッダーはCORSの事前確認が必要になる）
    if (HttpMethods.IsPost(context.Request.Method) && !context.Request.Headers.ContainsKey("X-MsqToGc"))
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }
    await next();
});

var page = ReadPage();
app.MapGet("/", () => Results.Content(page, "text/html; charset=utf-8"));
app.MapGet("/api/state", () => { lock (gate) return Results.Json(scheduler.View(DateTimeOffset.Now), Wire.Options); });

app.MapPost("/api/start-all", () => { lock (gate) scheduler.StartAll(DateTimeOffset.Now); return Results.Ok(); });

app.MapPost("/api/windows/{id}/command/{command}", async (string id, CommandKind command) =>
{
    CommandMessage message;
    lock (gate) message = scheduler.Command(id, command, DateTimeOffset.Now);
    return sockets.TryGetValue(id, out var c) && await c.SendAsync(message) ? Results.Ok() : Results.NotFound();
});

app.MapPost("/api/windows/{id}/release", (string id) =>
{
    lock (gate) scheduler.ForceRelease(id, DateTimeOffset.Now);
    return Results.Ok();
});

app.MapPost("/api/windows/{id}/settings", (string id, WindowSettings body) =>
{
    lock (gate) { scheduler.SetWindow(id, body.Order, body.StartDelayMinutes); SaveConfig(); }
    return Results.Ok();
});

app.MapPost("/api/fc", (FcSettings fc) =>
{
    lock (gate) { scheduler.SetFc(fc); SaveConfig(); }
    return Results.Ok();
});

app.MapPost("/api/rules", (Rules rules) =>
{
    lock (gate) { scheduler.SetRules(rules); SaveConfig(); }
    return Results.Ok();
});

app.Map("/ws", async context =>
{
    // ブラウザからの接続（Origin 付き）は受け付けない
    if (!context.WebSockets.IsWebSocketRequest || context.Request.Headers.ContainsKey("Origin"))
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }
    using var socket = await context.WebSockets.AcceptWebSocketAsync();
    var connection = new Connection(socket);
    string? id = null;
    var buffer = new byte[64 * 1024];
    var length = 0;
    var stopping = app.Lifetime.ApplicationStopping;
    try
    {
        while (socket.State == WebSocketState.Open)
        {
            var result = await socket.ReceiveAsync(buffer.AsMemory(length), stopping);
            if (result.MessageType == WebSocketMessageType.Close) break;
            length += result.Count;
            if (!result.EndOfMessage)
            {
                if (length == buffer.Length) break;
                continue;
            }
            var message = Wire.Deserialize(buffer.AsSpan(0, length));
            length = 0;
            if (message is ReportMessage report)
            {
                id = report.Report.Id;
                sockets[id] = connection;
                PolicyMessage policy;
                lock (gate)
                {
                    policy = scheduler.OnReport(report.Report, DateTimeOffset.Now);
                    if (scheduler.Dirty) SaveConfig();
                }
                await connection.SendAsync(policy);
            }
            else if (message is EventMessage e)
            {
                lock (gate) scheduler.OnEvent(e, DateTimeOffset.Now);
            }
        }
    }
    catch (Exception e) when (e is WebSocketException or OperationCanceledException or IOException) { }
    finally
    {
        // 新しい接続に置き換わっていなければ切断扱い
        if (id != null && sockets.TryRemove(new KeyValuePair<string, Connection>(id, connection)))
            lock (gate) scheduler.OnDisconnect(id, DateTimeOffset.Now);
    }
});

_ = Task.Run(async () =>
{
    using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
    while (await timer.WaitForNextTickAsync(app.Lifetime.ApplicationStopping))
    {
        IReadOnlyList<string> due;
        lock (gate) due = scheduler.Tick(DateTimeOffset.Now);
        foreach (var id in due)
            if (sockets.TryGetValue(id, out var c)) await c.SendAsync(new CommandMessage(CommandKind.Start));
    }
});

Console.WriteLine($"管理画面: http://127.0.0.1:{config.Port}/");
if (tailscale != null) Console.WriteLine($"Tailscale: http://{config.TailscaleAddress}:{config.Port}/?token={config.Token}");
Console.WriteLine($"設定と記録: {dataDir}");
app.Run();

static bool IsTailscale(IPAddress ip)
{
    var b = ip.GetAddressBytes();
    return b.Length == 4 && b[0] == 100 && b[1] >= 64 && b[1] <= 127;
}

static bool TokenMatches(string header, string token) =>
    token.Length > 0 && CryptographicOperations.FixedTimeEquals(
        Encoding.UTF8.GetBytes(header), Encoding.UTF8.GetBytes("Bearer " + token));

static string ReadPage()
{
    using var stream = typeof(Scheduler).Assembly.GetManifestResourceStream("index.html")!;
    return new StreamReader(stream, Encoding.UTF8).ReadToEnd();
}

internal sealed class CoordinatorConfig
{
    public int Port { get; set; } = 5757;
    public bool TailscaleEnabled { get; set; }
    public string TailscaleAddress { get; set; } = "";
    public string Token { get; set; } = "";
    public Rules Rules { get; set; } = new();
    public FcSettings Fc { get; set; } = new();
    public Dictionary<string, WindowSettings> Windows { get; set; } = [];
}

/// <summary>WebSocket への送信を1本ずつにする。</summary>
internal sealed class Connection(WebSocket socket)
{
    private readonly SemaphoreSlim sending = new(1, 1);

    public async Task<bool> SendAsync(Message message)
    {
        await sending.WaitAsync();
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await socket.SendAsync(Wire.Serialize(message), WebSocketMessageType.Text, true, timeout.Token);
            return true;
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException or IOException)
        {
            return false;
        }
        finally { sending.Release(); }
    }
}
