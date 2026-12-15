using MsqToGc.Shared;

// ゲームなしで司令塔を確認する。
//   dotnet run --project src/MsqToGc.MockClient -- [--count 3] [--url ws://127.0.0.1:5757/ws]
//       [--token X] [--autostart] [--drop 2 --after 30] [--stuck 3]
string Arg(string name, string fallback)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
}

var count = int.Parse(Arg("--count", "3"));
var url = new Uri(Arg("--url", "ws://127.0.0.1:5757/ws"));
var token = Arg("--token", "");
var drop = int.Parse(Arg("--drop", "0"));
var after = int.Parse(Arg("--after", "30"));
var stuck = int.Parse(Arg("--stuck", "0"));
var options = new RunnerOptions { StallTimeout = TimeSpan.FromSeconds(20) };

var windows = Enumerable.Range(1, count).Select(n =>
{
    var game = new SimulatedGame($"mock-{n}", $"Mock {n}", ticksPerQuest: 5, dutyTicks: 15) { Log = Console.WriteLine, Stuck = n == stuck };
    var link = new CoordinatorLink(url, token);
    return (Number: n, Game: game, Link: link, Agent: new WindowAgent(game, link, options));
}).ToList();

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
var started = DateTimeOffset.Now;
var autostart = args.Contains("--autostart");
Console.WriteLine($"{count} 窓の模擬を開始。Ctrl+C で終了。");

using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
try
{
    while (await timer.WaitForNextTickAsync(cts.Token))
    {
        var now = DateTimeOffset.Now;
        foreach (var w in windows.ToList())
        {
            if (w.Number == drop && now - started > TimeSpan.FromSeconds(after))
            {
                Console.WriteLine($"[Mock {w.Number}] 落とします");
                w.Link.Dispose();
                windows.Remove(w);
                continue;
            }
            w.Game.Advance();
            w.Agent.Tick(now);
            if (autostart && w.Link.Connected && w.Agent.Machine.State == RunState.Idle)
                w.Agent.Command(CommandKind.Start, now);
        }
        if (autostart && windows.All(w => w.Agent.Machine.State != RunState.Idle)) autostart = false;
        Console.WriteLine(string.Join("  ", windows.Select(w => $"{w.Number}:{w.Agent.Machine.State}({w.Game.Done})")));
    }
}
catch (OperationCanceledException) { }
